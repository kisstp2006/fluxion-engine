// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>A game's projects as they compiled, the last of them the Game project, and what was wrong.</summary>
internal sealed record CompiledGame(IReadOnlyList<ProjectBuildResult> Projects, IReadOnlyList<CodeProblem> Problems)
{
    public bool Succeeded => Projects.All(project => project.Succeeded);

    public static CompiledGame Of(IReadOnlyList<ProjectBuildResult> projects) => new(projects, [.. projects.SelectMany(project => project.Diagnostics).Select(CodeProblem.Of)]);
}

/// <summary>What is kept beside the code compiled last: the files it is of, and the compiler's warnings.</summary>
internal sealed record CompiledFiles(string Id, IReadOnlyList<CodeProblem> Problems);

/// <summary>A game's Plugins and Game projects as a tool compiles them, over and over as they are saved: beside any
/// build of theirs, everything written inside <paramref name="codeFolder"/>. MSBuild says what the compilers are given,
/// asked again only when a project file changes; the compiling is done in this process. What it writes is the game's
/// whole program, which can be played (<see cref="Program"/>).</summary>
/// <param name="tell">Is told how far a compile is, on the thread that it was asked on; null where nobody wants to know.</param>
internal sealed partial class GameCode(string root, string codeFolder, Action<BuildProgress>? tell = null) : IDisposable
{
    /// <summary>What another build holds a file open for is tried again: this often, this long after.</summary>
    private const int MostTries = 5;
    private static readonly TimeSpan TryAgain = TimeSpan.FromSeconds(1);

    private const string Unsaid = "MSBuild did not say how it is compiled: does its Directory.Build.props name this engine, and not an older one?";

    internal static readonly HashSet<string> SourceEnding = new(StringComparer.OrdinalIgnoreCase) { ".cs" };
    private const string SharedProjectFiles = "Directory.*", Libraries = "*.dll";
    private static readonly string[] ProjectFilePatterns = [SharedProjectFiles, EngineFolders.LocalProps, "*.config", "global.json", ".editorconfig", "*.csproj.user"];
    /// <summary>By which a project finds the engine, whatever its files say.</summary>
    private static readonly string[] EngineVariables = ["FluxionEngine", "FluxionDeps", "FLUXION_ENGINE", EngineFolders.SourceProperty, EngineFolders.EnginesVariable];
    private static readonly EnumerationOptions AllThatMayBeSeen = new() { IgnoreInaccessible = true, AttributesToSkip = 0 };

    private readonly List<Project> _projects =
        [.. new[] { ProjectTemplate.PluginsProject, ProjectTemplate.GameProject }
            .Where(path => path == ProjectTemplate.GameProject || File.Exists(Path.Combine(root, path))).Select(path => new Project(Path.GetFullPath(path, root)))];
    private readonly Dictionary<string, DateTime> _engine = [];
    /// <summary>What the generators read of the whole game beside its sources.</summary>
    private List<FileInfo> _others = [];

    private sealed class Project(string path)
    {
        public readonly string Path = path, Folder = System.IO.Path.GetDirectoryName(path)!;
        public List<FileInfo> Sources = [];
        /// <summary>Whether its project file picks them, which only MSBuild can say.</summary>
        public bool PicksSources;
        public ProjectCompiler? Compiler;
        /// <summary>Its code as last compiled, the files that was of, and the other project's code it was compiled
        /// with.</summary>
        public ProjectBuildResult? Built;
        public string BuiltOf = "";
        public List<ProjectBuildResult> BuiltWith = [];
    }

    /// <summary>Stands for the files as last looked at: the same for the same files.</summary>
    public string Id { get; private set; } = "";

    /// <summary>The assemblies the game runs with, the engine's and the packages'.</summary>
    public IEnumerable<ProjectCompiler.UsedAssembly> Uses =>
        _projects.SelectMany(project => project.Compiler?.Uses ?? []).Where(used => _projects.All(project => !used.Project.Equals(project.Path, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(used => used.File, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a project was not compiled yet, so that its next compile takes the longest.</summary>
    public bool IsCold => _projects.Any(project => project is { Compiler: not null, Built: null });

    /// <summary>Whether an engine assembly was built again since the code was first compiled: what this process loaded is
    /// then the older one.</summary>
    public bool EngineChanged => _engine.Any(file => File.GetLastWriteTimeUtc(file.Key) != file.Value);

    /// <summary>What a look at the files found: each project's sources and whether its project file picks them, what the generators
    /// read beside them, and what stands for it all.</summary>
    private sealed record Seen(List<FileInfo>[] Sources, bool[] Picks, List<FileInfo> Others, string Id);

    /// <summary>Looks at the files: whether any is another than at the last look.</summary>
    public bool Look()
    {
        var seen = See();
        for (var index = 0; index < _projects.Count; index++) (_projects[index].Sources, _projects[index].PicksSources) = (seen.Sources[index], seen.Picks[index]);
        var changed = seen.Id != Id;
        (_others, Id) = (seen.Others, seen.Id);
        return changed;
    }

    /// <summary>Whether the files are still as at the last look, which stays the last. It can be asked while the code is compiled.</summary>
    public bool IsAsSeen() => See().Id == Id;

    private Seen See()
    {
        var endings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sharedPicks = Directory.EnumerateFiles(root, SharedProjectFiles).Any(file => ProjectCompiler.PicksSources(File.ReadAllText(file)));
        var picks = new bool[_projects.Count];
        for (var index = 0; index < picks.Length; index++)
        {
            var said = File.ReadAllText(_projects[index].Path);
            endings.UnionWith(ProjectCompiler.EndingsTaken(said));
            picks[index] = sharedPicks || ProjectCompiler.PicksSources(said);
        }
        var others = endings.Count == 0 ? [] : FilesIn(root, endings.Contains);
        List<FileInfo>[] sources = [.. _projects.Select(project => FilesIn(project.Folder, SourceEnding.Contains).FindAll(IsOfGame))];
        return new(sources, picks, others, IdOf(sources.SelectMany(files => files).Concat(others).Concat(ProjectFiles())));
    }

    /// <summary>Whether a source is compiled into the game, and is not one of a plugin's half for the editor or of what came compiled.</summary>
    private bool IsOfGame(FileInfo source) => PluginParts.IsForGame(Path.GetRelativePath(root, source.FullName).Replace(Path.DirectorySeparatorChar, '/'));

    /// <summary>Each project's code compiled from its files. One that has an error is the last given.</summary>
    public CompiledGame Compile()
    {
        if (Prepare() is { } failed) return CompiledGame.Of([failed]);
        // What stays of an older compile is not to be taken for this one's.
        File.Delete(CompiledFile);
        ClearAside();
        var game = BuiltJustNow() ?? CompileHere();
        if (!game.Succeeded) return game;
        File.WriteAllText(CompiledFile, JsonSerializer.Serialize(new CompiledFiles(CompiledId, game.Problems), WorkerJson.Default.CompiledFiles));
        KeepProgram();
        return game;
    }

    private CompiledGame CompileHere()
    {
        var built = new List<ProjectBuildResult>();
        foreach (var project in _projects)
        {
            built.Add(CompileAndTell(project, built));
            if (!built[^1].Succeeded) break;
        }
        tell?.Invoke(new(BuildStep.Done));
        return CompiledGame.Of(built);
    }

    /// <summary>The code as MSBuild compiled it a moment ago, so that nobody waits for the same once more; null where it left a project as it was, and so did
    /// not say its warnings, or where a file was written meanwhile. The next compile is still a cold one (<see cref="IsCold"/>).</summary>
    private CompiledGame? BuiltJustNow()
    {
        var said = _programSaid;
        _programSaid = null;
        if (said is null || !HaveOutput() || _projects.Any(project => File.GetLastWriteTimeUtc(project.Compiler!.OutputPath) < _programBegun) || !IsAsSeen()) return null;
        tell?.Invoke(new(BuildStep.Done));
        // The engine may have been built with it, whose warnings are not the game's.
        var folders = _projects.Select(project => project.Folder + Path.DirectorySeparatorChar).ToList();
        return Written([.. said.Where(each => folders.Exists(folder => each.File.StartsWith(folder, StringComparison.OrdinalIgnoreCase))).Select(CodeProblem.Of)]);
    }

    /// <summary>Whether every project's compiler is known and its assembly is there.</summary>
    private bool HaveOutput()
    {
        foreach (var project in _projects)
        {
            if ((project.Compiler ??= CompilerOf(project)) is not { } compiler || !File.Exists(compiler.OutputPath)) return false;
            // MSBuild may have been asked before a file came or went; what is declared where is read from them.
            TakeFiles(project, compiler);
            KeepTimes(compiler);
        }
        return true;
    }

    /// <summary>The code as its files are, whoever wrote them.</summary>
    private CompiledGame Written(IReadOnlyList<CodeProblem> problems) =>
        new([.. _projects.Select(project => new ProjectBuildResult(project.Path, [], File.ReadAllBytes(project.Compiler!.OutputPath), symbols: null))], problems);

    private ProjectBuildResult CompileAndTell(Project project, List<ProjectBuildResult> before)
    {
        var (last, begun) = (project.Built, Stopwatch.GetTimestamp());
        var progress = new BuildProgress(BuildStep.Compiling, Path.GetFileNameWithoutExtension(project.Path), project.Sources.Count, before.Count, _projects.Count, (float)before.Count / _projects.Count);
        tell?.Invoke(progress);
        var code = Compile(project, before);
        // Nothing is said of one whose files are the same.
        if (code.Succeeded && code != last)
            tell?.Invoke(progress with { Done = before.Count + 1, Part = (before.Count + 1f) / _projects.Count, Took = Stopwatch.GetElapsedTime(begun).TotalSeconds });
        return code;
    }

    /// <summary>Compiles what another process had compiled already, for nobody, so that the next save takes a fraction of the time. The
    /// files that process wrote stay.</summary>
    public void WarmUp()
    {
        var built = new List<ProjectBuildResult>();
        foreach (var project in _projects)
        {
            built.Add(Compile(project, built, isWritten: false));
            if (!built[^1].Succeeded) return;
        }
    }

    /// <summary>The code of these same files as another process compiled it, which takes a fraction of the time; null where
    /// none did.</summary>
    public CompiledGame? Left()
    {
        if (!File.Exists(CompiledFile) || !IsPrepared(out _) || !HaveOutput()) return null;
        return Kept() is { } files && files.Id == CompiledId ? Written(files.Problems) : null;
    }

    private CompiledFiles? Kept()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(CompiledFile), WorkerJson.Default.CompiledFiles);
        }
        catch (JsonException)
        {
            // The process that wrote it was ended meanwhile.
            return null;
        }
    }

    private string CompiledFile => Path.Combine(codeFolder, "compiled.json");

    private string CompiledId => $"{Id} {IdOf(_engine.Keys.Select(file => new FileInfo(file)))}";

    /// <summary>Remembers when each engine assembly was built that the project uses or is compiled by.</summary>
    private void KeepTimes(ProjectCompiler compiler)
    {
        foreach (var file in Uses.Where(used => used.Project.Length > 0).Select(used => used.File).Concat(compiler.Generators)) _engine.TryAdd(file, File.GetLastWriteTimeUtc(file));
    }

    /// <summary>Makes sure of what the compilers are given; what was wrong with a project file, or null.</summary>
    private ProjectBuildResult? Prepare()
    {
        if (IsPrepared(out var now) && !_isProgramWanted) return null;
        _isProgramWanted = false;
        Directory.CreateDirectory(codeFolder);
        File.Delete(PreparedFile);
        if (Build() is { } failed) return failed;
        File.WriteAllText(PreparedFile, now);
        foreach (var project in _projects)
        {
            project.Compiler?.Dispose();
            project.Compiler = null;
            project.Built = null;
        }
        return null;
    }

    private string PreparedFile => Path.Combine(codeFolder, "inputs.txt");

    /// <summary>Whether MSBuild was asked about the files as they are <paramref name="now"/>: the project files, and which
    /// sources there are where one picks among them. Another version of the engine may ask for another build.</summary>
    private bool IsPrepared(out string now)
    {
        var pickedFrom = _projects.Where(project => project.PicksSources).SelectMany(project => project.Sources).Select(file => file.FullName);
        now = $"{IdOf(ProjectFiles())} {HashOf(string.Join('\n', pickedFrom.Order(StringComparer.OrdinalIgnoreCase)))} {typeof(GameCode).Module.ModuleVersionId} {string.Join('|', EngineVariables.Select(Environment.GetEnvironmentVariable))}";
        return File.Exists(PreparedFile) && File.ReadAllText(PreparedFile) == now;
    }

    private ProjectBuildResult? WriteInputs()
    {
        var game = _projects[^1].Path;
        for (var attempt = 1; ; attempt++)
        {
            var (said, succeeded) = ProjectBuild.BuildInto(codeFolder, game, inputsAlone: true, tell);
            if (succeeded) return null;
            if (attempt == MostTries || !said.Any(IsHeldOpen)) return new ProjectBuildResult(game, null, said);
            Thread.Sleep(TryAgain);
        }
    }

    private static bool IsHeldOpen(Diagnostic said) => said.Severity == Severity.Error && said.Message.Contains("another process", StringComparison.OrdinalIgnoreCase);

    private ProjectBuildResult Compile(Project project, List<ProjectBuildResult> before, bool isWritten = true)
    {
        project.Compiler ??= CompilerOf(project);
        if (project.Compiler is not { } compiler) return new ProjectBuildResult(project.Path, null, [new Diagnostic(Severity.Error, Unsaid, project.Path, 0, 0, 0)]);
        TakeFiles(project, compiler);
        KeepTimes(compiler);
        var files = IdOf(project.Sources.Concat(_others));
        if (project.Built is { } last && project.BuiltOf == files && project.BuiltWith.SequenceEqual(before)) return last;
        foreach (var used in before) compiler.Reference(Path.GetFileNameWithoutExtension(_projects.First(other => other.Path == used.Project).Compiler!.OutputPath), used.Image!);
        var built = compiler.Compile();
        // No error of the code's: whoever asked for it waits until the file can be read.
        if (compiler.Unread is { } unread) throw new IOException(unread);
        (project.Built, project.BuiltOf, project.BuiltWith) = (built, files, [.. before]);
        if (built.Succeeded && isWritten)
        {
            // For the project that references it, for the next process, and to be played.
            Put(built, compiler.OutputPath);
            foreach (var used in before) Put(used, Path.Combine(Path.GetDirectoryName(compiler.OutputPath)!, Path.GetFileName(_projects.First(other => other.Path == used.Project).Compiler!.OutputPath)));
        }
        return built;
    }

    private void TakeFiles(Project project, ProjectCompiler compiler) =>
        compiler.TakeFiles(project.PicksSources ? null : [.. project.Sources.Select(file => file.FullName)], [.. _others.Select(file => file.FullName)]);

    /// <summary>Where the game declares a type, or a member that it or what it derives from has; null for what is not the
    /// game's.</summary>
    public CodePlace? PlaceOf(Type type, string? member)
    {
        for (var at = type; at is { IsCollectible: true }; at = member is null ? null : at.BaseType)
        {
            var name = (at.IsGenericType ? at.GetGenericTypeDefinition() : at).FullName!;
            foreach (var project in _projects)
                if (project.Compiler?.PlaceOf(name, member) is var (file, line)) return new(Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'), line);
        }
        return null;
    }

    private ProjectCompiler? CompilerOf(Project project)
    {
        var folder = Path.Combine(codeFolder, Path.GetFileNameWithoutExtension(project.Path), "obj");
        if (ProjectCompiler.For(project.Path, folder) is { } compiler) return compiler;
        // A file went since MSBuild was asked.
        return WriteInputs() is null ? ProjectCompiler.For(project.Path, folder) : null;
    }

    /// <summary>What says how the projects are built: they themselves, what MSBuild finds beside and above them, what they take from the engine, and the plugins that came compiled.</summary>
    private IEnumerable<FileInfo> ProjectFiles() =>
        _projects.Select(project => new FileInfo(project.Path)).Concat(_projects.SelectMany(project => UpFrom(project.Folder)).DistinctBy(folder => folder.FullName, StringComparer.OrdinalIgnoreCase)
            .SelectMany(folder => ProjectFilePatterns.SelectMany(pattern => folder.EnumerateFiles(pattern, AllThatMayBeSeen)))).Concat(EngineFiles()).Concat(PluginLibraries());

    private IEnumerable<FileInfo> EngineFiles()
    {
        try { return EngineFolders.BuildFilesOf(EngineFolders.EngineOf(root)); }
        // It has no engine, and its build will say so.
        catch (Exception unknown) when (unknown is IOException or UnauthorizedAccessException or InvalidDataException) { return []; }
    }

    private IEnumerable<FileInfo> PluginLibraries() => new DirectoryInfo(Path.Combine(root, ProjectTemplate.PluginsFolder)) is { Exists: true } plugins
        ? plugins.EnumerateDirectories().Select(plugin => new DirectoryInfo(Path.Combine(plugin.FullName, PluginParts.Engine))).Where(folder => folder.Exists)
            .SelectMany(folder => folder.EnumerateFiles(Libraries, SearchOption.AllDirectories))
        : [];

    private static IEnumerable<DirectoryInfo> UpFrom(string folder)
    {
        for (var at = new DirectoryInfo(folder); at is not null; at = at.Parent) yield return at;
    }

    /// <summary>The files below <paramref name="folder"/> with a <paramref name="wanted"/> ending, none a build made. The
    /// folders are read once and say when each file was written: thousands of files are looked at with each save.</summary>
    internal static List<FileInfo> FilesIn(string folder, Predicate<string> wanted)
    {
        var found = new List<FileInfo>();
        var folders = new Stack<DirectoryInfo>([new DirectoryInfo(folder)]);
        while (folders.TryPop(out var next))
            foreach (var entry in next.EnumerateFileSystemInfos())
                if (entry is DirectoryInfo inner)
                {
                    if (!ProjectCompiler.IsBuiltFolder(inner.Name)) folders.Push(inner);
                }
                else if (wanted(entry.Extension)) found.Add((FileInfo)entry);
        return found;
    }

    /// <summary>A text for the files as they were found: which there are and when each was written.</summary>
    private static string IdOf(IEnumerable<FileInfo> files)
    {
        var said = new StringBuilder();
        foreach (var file in files.OrderBy(file => file.FullName, StringComparer.OrdinalIgnoreCase))
            said.Append(file.FullName).Append('|').Append(file.LastWriteTimeUtc.Ticks).Append('\n');
        return HashOf(said.ToString());
    }

    private static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public void Dispose()
    {
        foreach (var project in _projects) project.Compiler?.Dispose();
    }
}
