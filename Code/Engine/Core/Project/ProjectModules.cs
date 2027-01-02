// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>A file as it is, and as it is to be.</summary>
/// <param name="Path">Whole.</param>
/// <param name="Before">Empty for one that is not there yet.</param>
public readonly record struct FileChange(string Path, byte[] Before, byte[] After);

/// <summary>What the C# projects of a game build into it of the engine's plugins, whether its file turns them on or not.</summary>
/// <param name="Named">The ids of those that one of them names.</param>
/// <param name="Lacking">The ids of those that neither one of them names nor another plugin brings with it: a game cannot have them on.</param>
public sealed record BuiltInPlugins(IReadOnlySet<string> Named, IReadOnlySet<string> Lacking);

/// <summary>What a project needs to use more of the engine's plugins.</summary>
/// <param name="Plugins">Their ids, for the project's own file: those that another needs come before it.</param>
/// <param name="Files">What its C# projects and its solution are to be, where they lack something.</param>
public sealed record ProjectModules(IReadOnlyList<string> Plugins, IReadOnlyList<FileChange> Files)
{
    private const string ProjectReference = "ProjectReference", PackageReference = "PackageReference", Included = "Include", EngineVariable = "$(FluxionEngine)";

    /// <summary>Finds what a project lacks to use these plugins; nothing is written. What is there keeps every byte.
    /// <code>
    /// foreach (var file in ProjectModules.For(folder, ["Physics3D"]).Files) File.WriteAllBytes(file.Path, file.After);
    /// </code></summary>
    /// <param name="engineFolder">The engine the project is built with; null is the one its <c>Directory.Build.props</c> names.</param>
    /// <exception cref="ArgumentException">The engine has no such plugin.</exception>
    /// <exception cref="InvalidDataException">A file of the project cannot be read.</exception>
    public static ProjectModules For(string folder, IEnumerable<string> plugins, string? engineFolder = null)
    {
        folder = Path.GetFullPath(folder);
        var catalog = new ProjectCatalog(engineFolder ?? EngineFolders.EngineOf(folder));
        var modules = catalog.Resolve(plugins);
        var files = new List<FileChange>();

        // A game of scenes and scripts alone has no C# projects. One that has them may name some of the plugins itself.
        XmlFileText? Read(string name) => Path.Combine(folder, name) is var path && File.Exists(path) ? new(path) : null;
        var project = Read(ProjectTemplate.PluginsProject);
        var named = new[] { project, Read(ProjectTemplate.GameProject) }.OfType<XmlFileText>().SelectMany(ReferencesIn).ToArray();
        var byPackage = EngineFolders.VersionNamedBy(folder) is not null;
        var lines = modules.Where(module => !named.Any(reference => IsOf(reference, module)))
            .Select(module => (byPackage ? ReferenceTo(module.Package) : new(ProjectReference, new XAttribute(Included, EngineVariable + module.Project))).ToString()).ToArray();
        if (project is not null && lines.Length > 0) files.Add(new(project.Path, project.Bytes, project.WithItems(byPackage ? PackageReference : ProjectReference, lines)));
        if (File.Exists(Path.Combine(folder, ProjectTemplate.GameProject)) && IdeFiles.WithGenerated(folder, catalog) is { } given) files.Add(given);
        files.AddRange(IdeFiles.SolutionsWith(folder, catalog, modules));
        return new([.. modules.Select(module => module.Id)], files);
    }

    /// <summary>What a project is to be without one plugin of the engine; nothing is written, and what is left keeps every byte. A solution of the project's own goes on
    /// listing what it lists, which does no harm.</summary>
    /// <param name="enabled">The plugins that the game has.</param>
    /// <returns>As <see cref="Plugins"/>, those that go: it and all that do not work without it.</returns>
    /// <exception cref="ArgumentException">The engine has no such plugin.</exception>
    /// <exception cref="InvalidDataException">A file of the project cannot be read.</exception>
    public static ProjectModules Without(string folder, string plugin, IEnumerable<string> enabled, string? engineFolder = null)
    {
        folder = Path.GetFullPath(folder);
        var catalog = new ProjectCatalog(engineFolder ?? EngineFolders.EngineOf(folder));
        var leaving = catalog.NeededBy(plugin, enabled);
        var files = new List<FileChange>();
        foreach (var path in ((string[])[ProjectTemplate.PluginsProject, ProjectTemplate.GameProject]).Select(name => Path.Combine(folder, name)).Where(File.Exists))
        {
            var project = new XmlFileText(path);
            var gone = ReferencesIn(project).Where(reference => leaving.Any(module => IsOf(reference, module))).ToArray();
            if (gone.Length > 0) files.Add(new(path, project.Bytes, project.Without(gone)));
        }
        if (catalog.IsSource && EngineFolders.VersionNamedBy(folder) is not null) files.AddRange(SourceUse.Solutions(folder, catalog, [.. NamedIn(folder, catalog).Except(leaving)]));
        return new([.. leaving.Select(module => module.Id)], files);
    }

    /// <summary>Finds what a project builds into its game.</summary>
    /// <returns>Null where it has no C# projects: the engine plays it then, with all plugins.</returns>
    /// <exception cref="InvalidDataException">A file of the project cannot be read.</exception>
    public static BuiltInPlugins? BuiltInto(string folder, ProjectCatalog catalog)
    {
        folder = Path.GetFullPath(folder);
        if (ReferencesOf(folder) is not { } references) return null;
        var named = NamedBy(references, catalog);
        var ofEngine = references.Select(IncludedBy).Where(path => path.StartsWith(EngineVariable, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetFullPath(path[EngineVariable.Length..].TrimStart('/'), catalog.EngineFolder));
        var built = catalog.BuiltWith(named, ofEngine);
        return new(named.Select(module => module.Id).ToHashSet(), catalog.Modules.Select(module => module.Id).Where(id => !built.Contains(id)).ToHashSet());
    }

    /// <summary>The engine's plugins that the C# projects of a game name.</summary>
    internal static IReadOnlyList<ProjectModule> NamedIn(string folder, ProjectCatalog catalog) => ReferencesOf(folder) is { } references ? NamedBy(references, catalog) : [];

    private static ProjectModule[] NamedBy(XElement[] references, ProjectCatalog catalog) => [.. catalog.Modules.Where(module => references.Any(reference => IsOf(reference, module)))];

    /// <summary>What the C# projects of a game name; null where it has none.</summary>
    private static XElement[]? ReferencesOf(string folder)
    {
        string[] projects = [.. Directory.GetDirectories(folder).Prepend(folder).SelectMany(place => Directory.GetFiles(place, "*.csproj"))];
        return projects.Length == 0 ? null : [.. projects.SelectMany(path => ReferencesIn(new(path)))];
    }

    private static string IncludedBy(XElement reference) => ((string?)reference.Attribute(Included) ?? "").Replace('\\', '/');

    /// <summary>Whether a project names this plugin: its package, or the project in the folder of an engine's source that older ones are built with.</summary>
    private static bool IsOf(XElement reference, ProjectModule module) => reference.Name == PackageReference
        ? IncludedBy(reference).Equals(module.Package, StringComparison.OrdinalIgnoreCase)
        : IncludedBy(reference).EndsWith($"/{module.Package}.csproj", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<XElement> ReferencesIn(XmlFileText project) => project.Root.Descendants().Where(item => item.Name.LocalName is ProjectReference or PackageReference);

    /// <summary>What names a package of the engine in a project of a game.</summary>
    internal static XElement ReferenceTo(string package) => new(PackageReference, new XAttribute(Included, package), new XAttribute("Version", $"$({EngineFolders.VersionProperty})"));
}
