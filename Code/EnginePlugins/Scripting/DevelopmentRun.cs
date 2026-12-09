// SPDX-License-Identifier: BSD-3-Clause
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// A game run while it is developed, as <c>fluxion run</c> runs it. The project's Plugins and Game projects are built
/// and loaded as the modules of a scripting host, and the Game assembly's own program runs. While it runs, each saved
/// change to the project's C# files is built on another thread and loaded between two frames. The scripts, systems and
/// game state go on with the newer code, their fields kept; a build that fails is said with file, line and column,
/// and the older code runs on.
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
    private readonly Lock _guard = new();
    private readonly AutoResetEvent _changed = new(false);
    private readonly List<ulong> _ready = [];
    private FileSystemWatcher? _watcher;
    private Thread? _builder;
    private bool _gameChanged, _pluginsChanged, _projectFileChanged, _disposed;
    private long _changedAt;

    private DevelopmentRun(string folder)
    {
        ProjectFolder = Path.GetFullPath(folder);
        _game = Path.Combine(ProjectFolder, ProjectTemplate.GameFolder, ProjectTemplate.GameFolder + ".csproj");
        _plugins = Path.Combine(ProjectFolder, ProjectTemplate.PluginsFolder, ProjectTemplate.PluginsFolder + ".csproj");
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
        if (File.Exists(run._plugins))
        {
            run.Scripting.Host.Load(run._plugins, [], out var plugins);
            run.PluginsModule = plugins;
        }
        run.Scripting.Host.Load(run._game, [], out var game);
        run.GameModule = game;
        if (run.Scripting.CSharp.CodeOf(game)?.OutputFolder is { } output) run.FindEngineIn(output);
        return run;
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
        Scripting.CSharp.Attach(application);
        application.FrameStarting += LoadBuilt;
    }

    /// <summary>The engine's plugins the game references, and their native libraries, are found in its output folder:
    /// the engine's core is this program's own.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = RunsCode)]
    private void FindEngineIn(string output)
    {
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(output, name.Name + ".dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>
            Path.Combine(output, name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll") is var path && File.Exists(path)
                ? NativeLibrary.Load(path)
                : 0;
    }

    /// <summary>Watches the project's C# files; each change is built after the files stay quiet.</summary>
    public void Watch()
    {
        if (_watcher is not null) return;
        _watcher = new FileSystemWatcher(ProjectFolder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
        _watcher.Changed += (_, change) => Changed(change.FullPath);
        _watcher.Created += (_, change) => Changed(change.FullPath);
        _watcher.Deleted += (_, change) => Changed(change.FullPath);
        _watcher.Renamed += (_, change) => Changed(change.FullPath);
        _watcher.EnableRaisingEvents = true;
        _builder = new Thread(BuildChanges) { IsBackground = true, Name = "fluxion run: builds" };
        _builder.Start();
    }

    private void Changed(string path)
    {
        var extension = Path.GetExtension(path);
        if (!extension.Equals(".cs", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)) return;
        var relative = Path.GetRelativePath(ProjectFolder, path).Replace('\\', '/');
        if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) return;
        lock (_guard)
        {
            if (relative.StartsWith(ProjectTemplate.PluginsFolder + "/", StringComparison.OrdinalIgnoreCase)) _pluginsChanged = true;
            else _gameChanged = true;
            _projectFileChanged |= extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase);
            _changedAt = Stopwatch.GetTimestamp();
        }
        _changed.Set();
    }

    private void BuildChanges()
    {
        while (!_disposed)
        {
            _changed.WaitOne();
            while (!_disposed && Stopwatch.GetElapsedTime(Volatile.Read(ref _changedAt)) < Quiet) Thread.Sleep(Quiet / 4);
            bool game, plugins, restore;
            lock (_guard)
            {
                (game, plugins, restore) = (_gameChanged, _pluginsChanged, _projectFileChanged);
                _gameChanged = _pluginsChanged = _projectFileChanged = false;
            }
            if (_disposed) return;
            if (plugins && PluginsModule != 0) Build(_plugins, PluginsModule, restore);
            if (game) Build(_game, GameModule, restore);
        }
    }

    private void Build(string project, ulong module, bool restore)
    {
        Log.Info($"building {Path.GetFileName(project)}");
        Scripting.CSharp.Built(ProjectBuild.Run(project, restore));
        lock (_guard) _ready.Add(module);
    }

    /// <summary>Between two frames: each project built since is loaded, taking its older code's place.</summary>
    public void LoadBuilt()
    {
        ulong[] ready;
        lock (_guard)
        {
            if (_ready.Count == 0) return;
            ready = [.. _ready];
            _ready.Clear();
        }
        foreach (var module in ready) Scripting.Host.Reload(module, []);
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
        if (loaded) Log.Info($"{name} reloaded: {Scripting.CSharp.CodeOf(module)?.Remade ?? 0} objects went on in the newer code");
        else Log.Error($"{name} did not load, so the code before runs on");
    }

    public void Dispose()
    {
        _disposed = true;
        _changed.Set();
        _watcher?.Dispose();
        Scripting.Dispose();
        _changed.Dispose();
    }
}
