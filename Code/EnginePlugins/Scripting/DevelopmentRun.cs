// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Graph.Compiler;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// A game run while it is developed, as <c>fluxion run</c> runs it. The project's Plugins and Game projects are built
/// and loaded as the modules of a scripting host, and the Game assembly's own program runs. While it runs, each saved
/// change to the project's C# files is built on another thread and loaded between two frames, and what is made of its other files, as
/// pictures and materials, is made again as they change. The scripts, systems and
/// game state go on with the newer code, their fields kept; a build that fails is said with file, line and column,
/// and the older code runs on.
/// <para>A changed source is compiled in this process by the project's <see cref="ProjectCompiler"/>, made from what
/// its last MSBuild build was given; a changed project file, or a source added or taken away, is built with MSBuild,
/// which then makes the compiler again.</para>
/// <code>
/// using var run = DevelopmentRun.Start("Meadow");
/// return run.Loaded ? run.RunGame(args) : 1;
/// </code>
/// </summary>
public sealed class DevelopmentRun : IDisposable
{
    private const string RunsCode = "A development run builds and loads the project's code, which only a build run by the JIT can do.";
    /// <summary>How long the files must stay unchanged before a build: an editor's save writes more than once.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

    private readonly string _game, _plugins;
    private string? _output;
    private string? _gameAssembly;
    private DevelopmentIcons? _icons;
    private readonly Lock _guard = new();
    private readonly AutoResetEvent _changed = new(false);
    private readonly List<ulong> _ready = [];
    private readonly HashSet<string> _graphsChanged = new(StringComparer.OrdinalIgnoreCase), _graphsReady = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The project's other files, by their <c>res://</c> paths, and when each was written last: one that is written all the while holds up nothing.</summary>
    private readonly Dictionary<string, long> _filesChanged = new(StringComparer.Ordinal);
    /// <summary>Those that the game reads again just now.</summary>
    private readonly List<(long Began, FilesReadAgain Files)> _reading = [];
    private FileSystemWatcher? _watcher;
    private Thread? _builder;
    private readonly Dictionary<string, ProjectCompiler> _compilers = new(StringComparer.OrdinalIgnoreCase);
    private bool _gameChanged, _pluginsChanged, _projectFileChanged, _sourcesMoved, _idsChanged, _disposed;
    /// <summary>Files came or were renamed whose ids the game does not know yet: what names them is read after that.</summary>
    private bool _idsUnknown;
    private GameApplication? _application;
    private long _changedAt;

    private DevelopmentRun(string folder)
    {
        ProjectFolder = Path.GetFullPath(folder);
        _game = Path.GetFullPath(ProjectTemplate.GameProject, ProjectFolder);
        _plugins = Path.GetFullPath(ProjectTemplate.PluginsProject, ProjectFolder);
        Scripting = new ScriptingHost();
        ScriptingHost.Development = Scripting;
        Scripting.Host.Reloaded += Said;
    }

    public string ProjectFolder { get; }

    public ScriptingHost Scripting { get; }

    public ulong PluginsModule { get; private set; }

    public ulong GameModule { get; private set; }

    /// <summary>Whether the Game project built and loaded: its errors are the module's diagnostics.</summary>
    public bool Loaded => Scripting.CSharp.CodeOf(GameModule) is not null;

    /// <summary>The Game project's code loaded now.</summary>
    public Assembly? Game => Scripting.CSharp.CodeOf(GameModule)?.Assembly;

    /// <summary>Builds and loads the project in <paramref name="folder"/>, made by <c>fluxion new</c>: its Plugins
    /// project, then its Game project. What went wrong is in the log and in each module's diagnostics.</summary>
    public static DevelopmentRun Start(string folder)
    {
        var run = new DevelopmentRun(folder);
        AssemblyLoadContext.Default.Resolving += run.ResolveAssembly;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += run.ResolveNative;
        try
        {
            if (File.Exists(run._plugins))
            {
                // Building the Game project builds the Plugins one it references; where it fails, each says its own errors.
                var (game, plugins) = ProjectBuild.RunWith(run._game, run._plugins);
                run.PluginsModule = run.Load(plugins ?? ProjectBuild.Run(run._plugins));
                run.GameModule = run.Load(game);
            }
            else run.GameModule = run.Load(ProjectBuild.Run(run._game));
            return run;
        }
        catch
        {
            run.Dispose();
            throw;
        }
    }

    // The host checks API stamps and initializes plugins during Load, so its dependencies
    // must already be resolvable. Hand it the same build to avoid building twice.
    private ulong Load(ProjectBuildResult built)
    {
        var project = built.Project;
        _output = Path.GetDirectoryName(built.AssemblyPath);
        if (project == _game) _gameAssembly = built.AssemblyPath;
        Scripting.CSharp.Built(built);
        Scripting.Host.Load(project, [], out var module);
        return module;
    }

    /// <summary>Runs the Game assembly's program with <paramref name="arguments"/>, reloading its code as the files
    /// change, until it ends; gives what it returned.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = RunsCode)]
    public int RunGame(string[] arguments)
    {
        var entry = Game?.EntryPoint ?? throw new InvalidOperationException($"{_game} has no program to run: it builds a library");
        GameApplication.Opened += Joined;
        Watch();
        try
        {
            var returned = entry.Invoke(null, entry.GetParameters().Length == 0 ? null : [arguments]);
            return returned is int code ? code : 0;
        }
        catch (TargetInvocationException failure) when (failure.InnerException is { } thrown)
        {
            ExceptionDispatchInfo(thrown);
            throw;
        }
        finally
        {
            GameApplication.Opened -= Joined;
        }
    }

    private static void ExceptionDispatchInfo(Exception thrown) => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(thrown);

    private void Joined(GameApplication application)
    {
        _application = application;
        if (OperatingSystem.IsWindows() && application.Window is { } window && _gameAssembly is not null)
            (_icons ??= new DevelopmentIcons(_gameAssembly)).Apply(window.NativeHandle);
        Scripting.CSharp.Attach(application);
        application.FrameStarting += LoadBuilt;
    }

    /// <summary>The engine's plugins the game references, and their native libraries, are found in its output folder:
    /// the engine's core is this program's own.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = RunsCode)]
    private Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name) =>
        _output is { } output && Path.Combine(output, name.Name + ".dll") is var path && File.Exists(path)
            ? context.LoadFromAssemblyPath(path) : null;

    private nint ResolveNative(Assembly _, string name) =>
        _output is { } output && Path.Combine(output, name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll") is var path
            && File.Exists(path) ? NativeLibrary.Load(path) : 0;

    /// <summary>Watches the project's C# files and the ids of its assets; each change is built after the files stay quiet.</summary>
    public void Watch()
    {
        if (_watcher is not null) return;
        _watcher = new FileSystemWatcher(ProjectFolder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName };
        _watcher.Changed += (_, change) => FileChanged(change.FullPath, change.ChangeType);
        _watcher.Created += (_, change) => Came(change.FullPath);
        _watcher.Deleted += (_, change) => FileChanged(change.FullPath, change.ChangeType);
        _watcher.Renamed += (_, change) =>
        {
            FileChanged(change.OldFullPath, WatcherChangeTypes.Deleted);
            Came(change.FullPath);
        };
        _watcher.EnableRaisingEvents = true;
        _builder = new Thread(BuildChanges) { IsBackground = true, Name = "fluxion run: builds" };
        _builder.Start();
    }

    /// <summary>A file is there that was not, or a folder: of what is in one that was moved, Windows tells nothing.</summary>
    private void Came(string path)
    {
        if (ProjectCompiler.IsBuilt(Path.GetRelativePath(ProjectFolder, Path.Combine(path, "any")))) return;
        try
        {
            foreach (var file in Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories) : [path]) FileChanged(file, WatcherChangeTypes.Created);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A file of the project's that was written, made, taken away or renamed: what the next build takes.
    /// The watcher says it; a tool that writes the files itself may too.</summary>
    public void FileChanged(string path, WatcherChangeTypes change)
    {
        var extension = Path.GetExtension(path);
        var relative = Path.GetRelativePath(ProjectFolder, path).Replace('\\', '/');
        if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) return;
        if (extension.Equals(GraphFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            lock (_guard)
            {
                if (change != WatcherChangeTypes.Deleted) _graphsChanged.Add(Path.GetFullPath(path));
                _changedAt = Stopwatch.GetTimestamp();
            }
            _changed.Set();
            return;
        }
        if (extension.Equals(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase))
        {
            lock (_guard)
            {
                _idsChanged = _idsUnknown = true;
                _changedAt = Stopwatch.GetTimestamp();
            }
            _changed.Set();
            return;
        }
        if (!extension.Equals(".cs", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            if (change == WatcherChangeTypes.Deleted || relative.Split('/').SkipLast(1).Any(AssetDatabase.IsPassedOver)) return;
            lock (_guard) _filesChanged[AssetDatabase.ProjectScheme + relative] = Stopwatch.GetTimestamp();
            return;
        }
        lock (_guard)
        {
            if (relative.StartsWith(ProjectTemplate.PluginsFolder + "/", StringComparison.OrdinalIgnoreCase)) _pluginsChanged = true;
            else _gameChanged = true;
            _projectFileChanged |= extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase);
            _sourcesMoved |= change != WatcherChangeTypes.Changed;
            _changedAt = Stopwatch.GetTimestamp();
        }
        _changed.Set();
    }

    private void BuildChanges()
    {
        PrepareCompilers();
        while (!_disposed)
        {
            _changed.WaitOne();
            while (!_disposed && Stopwatch.GetElapsedTime(Volatile.Read(ref _changedAt)) < Quiet) Thread.Sleep(Quiet / 4);
            if (_disposed) return;
            BuildPending();
        }
    }

    /// <summary>Makes each project's compiler from its last build, and compiles once with it, so that the first save
    /// is as quick as the next: the compiler's own code is made ready then.</summary>
    public void PrepareCompilers()
    {
        foreach (var project in (string[])[_plugins, _game])
            if (!_compilers.ContainsKey(project) && File.Exists(project)) Prepare(project);
    }

    /// <summary>Builds, on this thread, what changed since the last build; <see cref="LoadBuilt"/> then loads it.</summary>
    public void BuildPending()
    {
        bool game, plugins, restore, moved, ids;
        lock (_guard)
        {
            (game, plugins, restore, moved, ids) = (_gameChanged, _pluginsChanged, _projectFileChanged, _sourcesMoved, _idsChanged);
            _gameChanged = _pluginsChanged = _projectFileChanged = _sourcesMoved = _idsChanged = false;
            _graphsReady.UnionWith(_graphsChanged);
            _graphsChanged.Clear();
        }
        if (ids)
        {
            TakeAssets();
            (game, plugins) = (game || TakesIds(_game), plugins || TakesIds(_plugins));
        }
        lock (_guard) _idsUnknown = _idsChanged;
        if (plugins && PluginsModule != 0)
        {
            var built = Build(_plugins, PluginsModule, restore, moved);
            if (built.Succeeded && Scripting.CSharp.CodeOf(PluginsModule) is { } pluginsCode)
            {
                // The game is compiled against the plugins' newer code from now on.
                var image = built.Image ?? File.ReadAllBytes(built.AssemblyPath!);
                var against = _compilers.TryGetValue(_game, out var compiler) && compiler.Reference(pluginsCode.Assembly.GetName().Name!, image);
                // A game that uses the plugins' code is built again against the newer one, and the plugins' reload
                // takes both as one.
                if (Scripting.CSharp.UserOf(pluginsCode) is { } user && user.Module == GameModule)
                {
                    Build(_game, GameModule, restore, moved || !against, load: false);
                    game = false;
                }
            }
        }
        if (game) Build(_game, GameModule, restore, moved);
    }

    /// <summary>An asset was renamed, came or went: the running game finds it where it is now, and the projects whose code
    /// names assets are given the <c>.uid</c> files there are now. The folder is gone through here, on the building thread.</summary>
    private void TakeAssets()
    {
        try
        {
            if (_application?.Files.Assets is { } assets) assets.Take(new AssetDatabase(assets.ProjectRoot, assets.OverlayRoot).List());
            foreach (var (project, compiler) in _compilers)
                if (ProjectCompiler.EndingsTaken(File.ReadAllText(project)) is { Count: > 0 } endings)
                    compiler.TakeFiles(null, [.. GameCode.FilesIn(ProjectFolder, endings.Contains).Select(file => file.FullName)]);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            // Files still come and go: whoever moves them is not done, and the next change looks again.
            Log.Warning($"the assets could not be followed: {gone.Message}");
        }
    }

    private static bool TakesIds(string project) =>
        File.Exists(project) && ProjectCompiler.EndingsTaken(File.ReadAllText(project)).Contains(AssetDatabase.UidExtension);

    /// <summary>Builds a project, in this process unless MSBuild is needed, and hands the build to the C# runtime:
    /// loaded by <see cref="LoadBuilt"/> when <paramref name="load"/>, otherwise taken by the reload of the project
    /// it uses.</summary>
    private ProjectBuildResult Build(string project, ulong module, bool restore, bool moved, bool load = true)
    {
        var began = Stopwatch.GetTimestamp();
        var compiler = restore || moved ? null : _compilers.GetValueOrDefault(project);
        var result = compiler?.Compile() ?? ProjectBuild.Run(project, restore);
        Log.Info($"{Path.GetFileName(project)} {(result.Succeeded ? "built" : "did not build")} in {Stopwatch.GetElapsedTime(began).TotalMilliseconds:F0} ms"
                 + (compiler is null ? " by MSBuild" : ""));
        Scripting.CSharp.Built(result);
        if (load) lock (_guard) _ready.Add(module);
        if (compiler is null && result.Succeeded) Prepare(project);
        return result;
    }

    /// <summary>The project's compiler, made again from what its last MSBuild build was given.</summary>
    private void Prepare(string project)
    {
        if (_compilers.Remove(project, out var older)) older.Dispose();
        if (ProjectCompiler.For(project) is not { } compiler) return;
        compiler.Compile();
        _compilers[project] = compiler;
    }

    /// <summary>Between two frames: each project built since is loaded, taking its older code's place.</summary>
    public void LoadBuilt()
    {
        ReadFiles();
        SayRead();
        ulong[] ready;
        string[] graphs;
        lock (_guard)
        {
            if (_ready.Count == 0 && _graphsReady.Count == 0) return;
            (ready, graphs) = ([.. _ready], [.. _graphsReady]);
            _ready.Clear();
            _graphsReady.Clear();
        }
        foreach (var module in ready) Scripting.Host.Reload(module, []);
        foreach (var graph in graphs)
            if (Scripting.Graphs.ReloadFile(graph)) Log.Info($"{Path.GetFileName(graph)} reloaded");
    }

    /// <summary>Has the game read again what was written and is left alone by now.</summary>
    private void ReadFiles()
    {
        string[] files;
        lock (_guard)
        {
            if (_filesChanged.Count == 0 || _idsUnknown || _application is null) return;
            files = [.. _filesChanged.Where(static file => Stopwatch.GetElapsedTime(file.Value) >= Quiet).Select(static file => file.Key)];
            foreach (var file in files) _filesChanged.Remove(file);
        }
        if (files.Length > 0) _reading.Add((Stopwatch.GetTimestamp(), new(_application, files)));
    }

    /// <summary>Says which files were read again, once they were. Of one that could not be, the log says why.</summary>
    private void SayRead()
    {
        for (var index = 0; index < _reading.Count; index++)
        {
            var (began, files) = _reading[index];
            if (!files.Outcome.IsDone) continue;
            _reading.RemoveAt(index--);
            if (files.Outcome.Read is { Count: > 0 } read) Log.Info($"{read[0]}{(read.Count == 1 ? "" : $" and {read.Count - 1} more")} read again in {Stopwatch.GetElapsedTime(began).TotalMilliseconds:F0} ms");
            foreach (var kept in files.Outcome.Kept) Log.Info($"{kept} is read only once: start the game again to have it as it is now");
            foreach (var scene in files.Loaded) Log.Info($"{scene} was changed: the running game keeps its own");
        }
    }

    private void Said(ulong module, bool loaded)
    {
        var name = Path.GetFileName(Scripting.CSharp.CodeOf(module)?.Project ?? (module == PluginsModule ? _plugins : _game));
        foreach (var said in Scripting.Host.Diagnostics(module))
        {
            var where = said.Line == 0 ? said.File : $"{said.File}({said.Line},{said.Column})";
            if (said.Severity == Severity.Error) Log.Error($"{where}: {said.Message}");
            else Log.Warning($"{where}: {said.Message}");
        }
        if (Scripting.Host.Version(module) <= 1 && loaded) return;
        if (loaded) Log.Info($"{name} reloaded: {WentOn(Scripting.CSharp.CodeOf(module))} went on in the newer code");
        else Log.Error($"{name} did not load, so the code before runs on");
    }

    private static string WentOn(ProjectCode? code) => code switch
    {
        null => "nothing",
        { RemadeComponents: 0 } => $"{code.Remade} objects",
        _ => $"{code.Remade} objects and {code.RemadeComponents} components whose fields changed",
    };

    public void Dispose()
    {
        _disposed = true;
        AssemblyLoadContext.Default.Resolving -= ResolveAssembly;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll -= ResolveNative;
        _icons?.Dispose();
        _changed.Set();
        _watcher?.Dispose();
        foreach (var compiler in _compilers.Values) compiler.Dispose();
        Scripting.Dispose();
        _changed.Dispose();
    }
}
