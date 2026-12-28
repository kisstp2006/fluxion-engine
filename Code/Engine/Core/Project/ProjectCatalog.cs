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
    /// <summary>Folders beside its own whose files it has as well, as several templates of one kind do. Its own go before them.</summary>
    public IReadOnlyList<string> Shares { get; init; } = [];
}

/// <summary>A plugin a project can turn on: an engine project whose <c>.csproj</c> names itself one.</summary>
/// <param name="Settings">The file of what a new project says of it, which need not be there: see <see cref="ProjectCatalog.ModuleSettingsFile"/>.</param>
public sealed record ProjectModule(string Id, string Name, string Summary, string Group, string Project, string[] Requires, string Settings);

/// <summary>What the selected engine offers a new project. Nothing is listed in one place: a template is found by its
/// <c>template.xml</c> and a module by the <c>FluxionModule</c> properties of its <c>.csproj</c>.</summary>
public sealed class ProjectCatalog
{
    private const string EngineProps = "Fluxion.props", LocalProps = "Fluxion.local.props", Libraries = "FluxionDeps";
    internal const string DescriptionFile = "template.xml", PreviewFile = "template.png";
    /// <summary>What a project's README says first: what there is to see in it, and what to change. It need not be there.</summary>
    internal const string GuideFile = "guide.md";
    /// <summary>Sections a template adds to its project's file, such as the size of its window. It need not be there.</summary>
    internal const string SettingsFile = "template.settings.json";
    /// <summary>Beside a module's <c>.csproj</c>, the same for a new project that turns it on: what is better than a field's default, where a
    /// project that is there already has to stay as it is. What the template says of a section goes before it.</summary>
    internal const string ModuleSettingsFile = "module.settings.json";
    private static readonly string[] ModuleFolders = ["Code/Engine", "Code/EnginePlugins"];

    public string EngineFolder { get; }
    internal string Templates { get; }
    /// <summary>The templates in the order they are shown; the first is the default.</summary>
    public IReadOnlyList<ProjectStarter> Starters { get; }
    public IReadOnlyList<ProjectModule> Modules { get; }

    public static bool IsEngine(string folder) => File.Exists(Path.Combine(folder, EngineProps));

    /// <summary>Where the libraries of an engine are, as its build finds them: where the computer says, else where the engine's tool noted it
    /// as it was built, else beside the engine.</summary>
    /// <returns>The folder, whole, with a slash at its end.</returns>
    public static string LibrariesOf(string engineFolder)
    {
        var noted = Path.Combine(engineFolder, LocalProps);
        var folder = Environment.GetEnvironmentVariable(Libraries) is { Length: > 0 } said ? said
            : File.Exists(noted) && Load(noted).Descendants(Libraries).FirstOrDefault()?.Value is { } given && Directory.Exists(given) ? given
            : Path.Combine(engineFolder, "..");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
    }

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
    public static ProjectCatalog Of(string folder) => new(IdeFiles.EngineOf(Path.GetFullPath(folder)));

    public ProjectCatalog(string engineFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engineFolder);
        EngineFolder = Path.GetFullPath(engineFolder);
        if (!IsEngine(EngineFolder))
            throw new DirectoryNotFoundException($"Choose the engine folder containing {EngineProps} or set FLUXION_ENGINE. Checked {EngineFolder}");
        Templates = Path.Combine(EngineFolder, "Code", "Tools", "ProjectTool", "Templates");
        if (!Directory.Exists(Templates)) throw new DirectoryNotFoundException($"This engine has no templates: {Templates}");
        Starters = Directory.EnumerateDirectories(Templates).Select(folder => Path.Combine(folder, DescriptionFile)).Where(File.Exists)
            .Select(ReadStarter).OrderBy(found => found.Order).ThenBy(found => found.Starter.Id, StringComparer.Ordinal)
            .Select(found => found.Starter).ToArray();
        if (Starters.Count == 0) throw new InvalidDataException($"{Templates}: no folder has a {DescriptionFile}.");
        Modules = ModuleFolders.SelectMany(folder => EngineProjects(Path.Combine(EngineFolder, folder))).Select(ReadModule).OfType<ProjectModule>()
            .OrderBy(module => module.Group, StringComparer.Ordinal).ThenBy(module => module.Name, StringComparer.Ordinal).ToArray();
        if (Modules.GroupBy(module => module.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() > 1) is { } twice)
            throw new InvalidDataException($"Two modules are called '{twice.Key}': {string.Join(", ", twice.Select(module => module.Project))}.");
    }

    private static (int Order, ProjectStarter Starter) ReadStarter(string path)
    {
        var entry = Load(path);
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
        return (order, new ProjectStarter(CheckId(Path.GetFileName(folder), path), Field("Name"), Field("Description"),
            Names((string?)entry.Attribute("Requires")), Field("Controls"), Field("Group"), Field("Title"), application, folder)
        {
            Shares = [.. Names((string?)entry.Attribute("Shares")).Select(name => Path.Combine(Path.GetDirectoryName(folder)!, CheckId(name, path)))],
        });
    }

    private ProjectModule? ReadModule(string path)
    {
        var properties = Load(path).Elements("PropertyGroup").Elements().Where(property => property.Name.LocalName.StartsWith("FluxionModule", StringComparison.Ordinal))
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

    private static XElement Load(string path)
    {
        try { return XElement.Load(path); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"{path}: {error.Message}", error); }
    }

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

    /// <param name="listed">Projects a solution has already: those of this engine bring what they need too.</param>
    internal IEnumerable<string> SolutionProjects(IReadOnlyList<ProjectModule> modules, IEnumerable<string>? listed = null)
    {
        var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string path)
        {
            if (!projects.Add(path)) return;
            foreach (var child in References(path)) Include(child);
        }
        foreach (var path in References(Path.Combine(EngineFolder, EngineProps))) Include(path);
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
        var project = Load(path);
        var directory = Path.GetDirectoryName(path)!;
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["MSBuildThisFileDirectory"] = directory + Path.DirectorySeparatorChar,
            ["FluxionEngine"] = Path.TrimEndingDirectorySeparator(EngineFolder) + Path.DirectorySeparatorChar,
            [Libraries] = _libraries ??= LibrariesOf(EngineFolder),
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
