// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>What a new project starts from: a folder of <c>Templates</c>, described by the <c>template.xml</c> in it.</summary>
/// <param name="Title">The project's name until its author gives one.</param>
/// <param name="Application">A windowed tool without a scene, rather than a game.</param>
public sealed record ProjectStarter(string Id, string Name, string Description, string[] Requires, string Controls,
    string Group, string Title, bool Application, string Folder)
{
    /// <summary>The picture shown for it, which need not be there.</summary>
    public string Preview => Path.Combine(Folder, ProjectCatalog.PreviewFile);
    /// <summary>Folders beside its own, or of the engine's templates, whose files and settings it has as well, as several templates of one kind do. Its own go before them.</summary>
    public IReadOnlyList<string> Shares { get; init; } = [];
    /// <summary>The ways it can be made, of which one is chosen; none where there is but one.</summary>
    public IReadOnlyList<StarterOption> Options { get; init; } = [];

    /// <summary>The folders whose files it is made of; what a later one has goes before the same of an earlier one.</summary>
    /// <param name="option">The id of one of <see cref="Options"/>; the first where it is null.</param>
    internal IEnumerable<string> FoldersWith(string? option)
    {
        var chosen = option is null ? Options.FirstOrDefault() : Options.FirstOrDefault(each => each.Id.Equals(option, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException(Options.Count == 0 ? $"The template '{Id}' has no options." : $"Unknown option '{option}'. Choose {string.Join(", ", Options.Select(each => each.Id))}.");
        return [.. Shares, Folder, .. chosen?.Shares ?? []];
    }
}

/// <summary>One way to make a <see cref="ProjectStarter"/>, as a plugin for the game alone.</summary>
/// <param name="Shares">Folders whose files it has besides; they go before the template's own.</param>
public sealed record StarterOption(string Id, string Name, IReadOnlyList<string> Shares);

/// <summary>A plugin a project can turn on: an engine project whose <c>.csproj</c> names itself one.</summary>
/// <param name="Project">Its <c>.csproj</c>, from the engine's folder; empty in an engine that is installed, which has packages alone.</param>
/// <param name="Settings">The file of what a new project says of it, which need not be there: see <see cref="ProjectCatalog.ModuleSettingsFile"/>.</param>
public sealed record ProjectModule(string Id, string Name, string Summary, string Group, string Project, string[] Requires, string Settings)
{
    /// <summary>The package that it is in, which is called as its project is.</summary>
    public string Package { get; init; } = Path.GetFileNameWithoutExtension(Project);
    /// <summary>In an engine that is installed, the ids of the modules whose code its own is built with: a game that has it has those too.</summary>
    internal IReadOnlyList<string> Brings { get; init; } = [];
}

/// <summary>What the selected engine offers a new project. Nothing is listed in one place: a template is found by its
/// <c>template.xml</c> and a module by the <c>FluxionModule</c> properties of its <c>.csproj</c>. An engine that is installed
/// has its modules in its <c>engine.json</c>.</summary>
public sealed class ProjectCatalog
{
    internal const string DescriptionFile = "template.xml", PreviewFile = "template.png";
    /// <summary>What a project's README says first: what there is to see in it, and what to change. It need not be there.</summary>
    internal const string GuideFile = "guide.md";
    /// <summary>Sections a template adds to its project's file, such as the size of its window. It need not be there.</summary>
    internal const string SettingsFile = "template.settings.json";
    /// <summary>Beside a module's <c>.csproj</c>, the same for a new project that turns it on: what is better than a field's default, where a
    /// project that is there already has to stay as it is. What the template says of a section goes before it.</summary>
    internal const string ModuleSettingsFile = "module.settings.json";
    private const string ToolFile = "fluxion.dll";
    private static readonly string[] ModuleFolders = ["Code/Engine", "Code/EnginePlugins"];

    public string EngineFolder { get; }
    /// <summary>The engine's number, which a new project names.</summary>
    public string Version { get; }
    /// <summary>Whether it is the engine's source, which games are built with as projects, and not one that is installed.</summary>
    public bool IsSource { get; }
    internal string Templates { get; }
    /// <summary>The templates in the order they are shown; the first is the default.</summary>
    public IReadOnlyList<ProjectStarter> Starters { get; }
    public IReadOnlyList<ProjectModule> Modules { get; }

    public static bool IsEngine(string folder) => EngineFolders.IsEngine(folder);
    /// <summary>Whether a folder has an engine's source, and not one that is installed.</summary>
    public static bool IsEngineSource(string folder) => EngineFolders.IsSource(folder);

    /// <summary>Where an engine has its templates, and its tool <c>fluxion</c> once that is built.</summary>
    public static (string Templates, string Tool) PlacesIn(string engine) => EngineFolders.IsSource(engine) || !EngineFolders.IsEngine(engine)
        ? (Path.Combine(engine, "Code", "Tools", "ProjectTool", "Templates"), Path.Combine(engine, "Code", "Tools", "ProjectTool", "bin", "Release", "net10.0", ToolFile))
        : (Path.Combine(engine, InstalledEngine.TemplatesFolder), Path.Combine(engine, InstalledEngine.EditorFolder, ToolFile));

    /// <summary>Where the libraries of an engine are, as its build finds them: where the computer says, else where the engine's tool noted it
    /// as it was built, else beside the engine.</summary>
    /// <returns>The folder, whole, with a slash at its end.</returns>
    public static string LibrariesOf(string engineFolder) => EngineFolders.LibrariesOf(engineFolder);

    public static string FindEngine()
    {
        if (Environment.GetEnvironmentVariable("FLUXION_ENGINE") is { Length: > 0 } configured) return configured;
        // A copied tool can run from a checkout without knowing the build machine's paths.
        foreach (var start in (string[])[AppContext.BaseDirectory, Environment.CurrentDirectory])
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (IsEngine(dir.FullName)) return dir.FullName;
        return Environment.CurrentDirectory;
    }

    /// <summary>What the engine that a project is built with offers.</summary>
    /// <param name="folder">The project's.</param>
    public static ProjectCatalog Of(string folder) => new(EngineFolders.EngineOf(Path.GetFullPath(folder)));

    public ProjectCatalog(string engineFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engineFolder);
        EngineFolder = Path.GetFullPath(engineFolder);
        if (!IsEngine(EngineFolder))
            throw new DirectoryNotFoundException($"Choose the engine folder containing {EngineFolders.EngineProps} or {InstalledEngine.FileName}, or set FLUXION_ENGINE. Checked {EngineFolder}");
        IsSource = EngineFolders.IsSource(EngineFolder);
        Templates = PlacesIn(EngineFolder).Templates;
        if (!Directory.Exists(Templates)) throw new DirectoryNotFoundException($"This engine has no templates: {Templates}");
        Starters = Directory.EnumerateDirectories(Templates).Select(folder => Path.Combine(folder, DescriptionFile)).Where(File.Exists)
            .Select(ReadStarter).OrderBy(found => found.Order).ThenBy(found => found.Starter.Id, StringComparer.Ordinal)
            .Select(found => found.Starter).ToArray();
        if (Starters.Count == 0) throw new InvalidDataException($"{Templates}: no folder has a {DescriptionFile}.");
        if (!IsSource)
        {
            (Version, Modules) = InstalledEngine.Read(EngineFolder);
            return;
        }
        Version = EngineFolders.NumberOf(EngineFolder);
        Modules = ModuleFolders.SelectMany(folder => EngineProjects(Path.Combine(EngineFolder, folder))).Select(ReadModule).OfType<ProjectModule>()
            .OrderBy(module => module.Group, StringComparer.Ordinal).ThenBy(module => module.Name, StringComparer.Ordinal).ToArray();
        if (Modules.GroupBy(module => module.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() > 1) is { } twice)
            throw new InvalidDataException($"Two modules are called '{twice.Key}': {string.Join(", ", twice.Select(module => module.Project))}.");
    }

    /// <summary>Writes what an engine that is installed has of this one's source beside its packages: its templates and its <c>engine.json</c>.</summary>
    internal void WriteInstalled(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(Templates, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(folder, InstalledEngine.TemplatesFolder, Path.GetRelativePath(Templates, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        new InstalledEngine(Version, [.. Modules.Select(module => module with { Brings = [.. BuiltWith([module]).Except([module.Id])] })]).Write(folder);
    }

    /// <summary>The ids of all modules that a game has which is built with these: they themselves, and those that their code is made with.</summary>
    /// <param name="projects">Projects of the engine's source that the game names besides.</param>
    internal IReadOnlySet<string> BuiltWith(IReadOnlyList<ProjectModule> modules, IEnumerable<string>? projects = null)
    {
        if (!IsSource) return modules.SelectMany(module => module.Brings.Prepend(module.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var built = SolutionProjects(modules, projects).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Modules.Where(module => built.Contains(Path.GetFullPath(module.Project, EngineFolder))).Select(module => module.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private (int Order, ProjectStarter Starter) ReadStarter(string path)
    {
        var entry = EngineFolders.Load(path);
        string Field(string field) => (string?)entry.Attribute(field) is { Length: > 0 } value
            ? value : throw new InvalidDataException($"{path}: missing {field}.");
        var folder = Path.GetDirectoryName(path)!;
        var order = int.TryParse(Field("Order"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number : throw new InvalidDataException($"{path}: Order must be a whole number.");
        var application = (string?)entry.Attribute("Application") switch
        {
            null or "false" => false,
            "true" => true,
            _ => throw new InvalidDataException($"{path}: Application must be true or false."),
        };
        // A starter of a plugin takes from one beside it, or from one of the engine's, which may have its own name.
        string[] Shared(XElement of) => [.. Names((string?)of.Attribute("Shares")).Select(name => Path.Combine(Path.GetDirectoryName(folder)!, CheckId(name, path)) is var beside
            && beside != folder && Directory.Exists(beside) ? beside : Path.Combine(Templates, name))];
        string OptionField(XElement option, string field) => (string?)option.Attribute(field) ?? throw new InvalidDataException($"{path}: an Option is missing {field}.");
        return (order, new ProjectStarter(CheckId(Path.GetFileName(folder), path), Field("Name"), Field("Description"),
            Names((string?)entry.Attribute("Requires")), Field("Controls"), Field("Group"), Field("Title"), application, folder)
        {
            Shares = Shared(entry),
            Options = [.. entry.Elements("Option").Select(option => new StarterOption(CheckId(OptionField(option, "Id"), path), OptionField(option, "Name"), Shared(option)))],
        });
    }

    private ProjectModule? ReadModule(string path)
    {
        var properties = EngineFolders.Load(path).Elements("PropertyGroup").Elements().Where(property => property.Name.LocalName.StartsWith("FluxionModule", StringComparison.Ordinal))
            .ToDictionary(property => property.Name.LocalName, property => property.Value.Trim());
        if (!properties.TryGetValue("FluxionModule", out var id)) return null;
        string Field(string field) => properties.GetValueOrDefault("FluxionModule" + field) is { Length: > 0 } value
            ? value : throw new InvalidDataException($"{path}: missing FluxionModule{field}.");
        return new ProjectModule(CheckId(id, path), Field("Name"), Field("Summary"), Field("Group"),
            Path.GetRelativePath(EngineFolder, path).Replace('\\', '/'), Names(properties.GetValueOrDefault("FluxionModuleRequires")),
            Path.Combine(Path.GetDirectoryName(path)!, ModuleSettingsFile));
    }

    private static string CheckId(string id, string path) => id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
        ? id : throw new InvalidDataException($"{path}: '{id}' is not an ID of letters, digits, - and _.");

    private static string[] Names(string? list) =>
        (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The projects below a folder, without looking inside one's own folder, where the build's output is.</summary>
    private static IEnumerable<string> EngineProjects(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var here = Directory.GetFiles(folder, "*.csproj");
        return here.Length > 0 ? here : Directory.EnumerateDirectories(folder).SelectMany(EngineProjects);
    }

    /// <param name="id">Of one of the engine's, or the folder of another one, as a plugin of the editor brings it: with a <c>template.xml</c> like theirs.</param>
    public ProjectStarter Starter(string id) =>
        File.Exists(Path.Combine(id, DescriptionFile)) && Path.IsPathFullyQualified(id) ? ReadStarter(Path.Combine(id, DescriptionFile)).Starter :
        Starters.FirstOrDefault(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown template '{id}'. Choose {string.Join(", ", Starters.Select(s => s.Id))}.");

    // Visual Studio's NuGet restore needs every referenced project to be in the solution.
    // Cache the direct references per engine so typing a title does not re-read the graph.
    private readonly Dictionary<string, string[]> _references = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The projects of the engine's source that a game with these modules is built with, and all that they are made of; none for an engine that is installed.</summary>
    /// <param name="listed">Projects a solution has already: those of this engine bring what they need too.</param>
    internal IEnumerable<string> SolutionProjects(IReadOnlyList<ProjectModule> modules, IEnumerable<string>? listed = null)
    {
        if (!IsSource) return [];
        var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string path)
        {
            if (!projects.Add(path)) return;
            foreach (var child in References(path)) Include(child);
        }
        foreach (var path in References(Path.Combine(EngineFolder, EngineFolders.EngineProps))) Include(path);
        foreach (var module in modules) Include(Path.GetFullPath(module.Project, EngineFolder));
        foreach (var project in listed ?? [])
            if (project.StartsWith(EngineFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(project)) Include(project);
        return projects.Order(StringComparer.Ordinal);
    }

    private string? _libraries;

    // Read the engine's relative references and path properties without running project targets.
    private string[] References(string path)
    {
        if (_references.TryGetValue(path, out var cached)) return cached;
        if (!File.Exists(path)) throw new FileNotFoundException($"Missing engine project: {path}");
        var project = EngineFolders.Load(path);
        var directory = Path.GetDirectoryName(path)!;
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["MSBuildThisFileDirectory"] = directory + Path.DirectorySeparatorChar,
            ["FluxionEngine"] = Path.TrimEndingDirectorySeparator(EngineFolder) + Path.DirectorySeparatorChar,
            [EngineFolders.Libraries] = _libraries ??= LibrariesOf(EngineFolder),
        };
        foreach (var property in project.Elements("PropertyGroup").Elements())
            properties.TryAdd(property.Name.LocalName, Environment.GetEnvironmentVariable(property.Name.LocalName) ?? property.Value);

        string Expand(string text, int depth = 0)
        {
            if (depth > properties.Count) throw new InvalidDataException($"Circular path property in {path}.");
            return Regex.Replace(text, @"\$\((\w+)\)", match =>
                properties.TryGetValue(match.Groups[1].Value, out var value) ? Expand(value, depth + 1)
                    : throw new InvalidDataException($"Cannot resolve {match.Value} in {path}."));
        }
        return _references[path] = project.Descendants("ProjectReference").Attributes("Include")
            .Select(item => Path.GetFullPath(Expand(item.Value).Replace('\\', '/'), directory)).ToArray();
    }

    /// <summary>Required modules come first, even if a user selects them more than once or indirectly.</summary>
    public IReadOnlyList<ProjectModule> Resolve(ProjectStarter starter, IEnumerable<string> selected) => Resolve([.. starter.Requires, .. selected]);

    /// <summary>These modules and all that they need, each behind what it needs.</summary>
    public IReadOnlyList<ProjectModule> Resolve(IEnumerable<string> selected)
    {
        var order = new List<ProjectModule>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string id)
        {
            var module = Modules.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Unknown module '{id}'. See the module list for this engine.");
            if (order.Contains(module)) return;
            if (!visiting.Add(id)) throw new InvalidDataException($"Circular module dependency at '{id}'.");
            foreach (var need in module.Requires) Add(need);
            visiting.Remove(id);
            order.Add(module);
        }
        foreach (var id in selected) Add(id);
        return order;
    }

    /// <summary>One of the modules that a project has, and those of them that need it, by themselves or through another.</summary>
    public IReadOnlyList<ProjectModule> NeededBy(string id, IEnumerable<string> enabled)
    {
        var gone = Resolve([id])[^1];
        return [gone, .. Resolve(enabled.Where(each => Modules.Any(module => module.Id.Equals(each, StringComparison.OrdinalIgnoreCase)))).Where(module => module != gone && Resolve([module.Id]).Contains(gone))];
    }
}
