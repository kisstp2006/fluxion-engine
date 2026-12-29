// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>A file as it is, and as it is to be.</summary>
/// <param name="Path">Whole.</param>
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
    private const string Reference = "ProjectReference", EngineVariable = "$(FluxionEngine)";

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
        var named = new[] { project, Read(ProjectTemplate.GameProject) }.OfType<XmlFileText>().SelectMany(file => file.Root.Descendants(Reference)).ToArray();
        var lines = modules.Where(module => !named.Any(reference => IsOf(reference, module)))
            .Select(module => $"<{Reference} Include=\"$(FluxionEngine){SecurityElement.Escape(module.Project)}\" />").ToArray();
        if (project is not null && lines.Length > 0)
        {
            var groups = project.Root.Elements("ItemGroup").Where(group => group.Attribute("Condition") is null).ToArray();
            var group = groups.FirstOrDefault(group => group.Elements(Reference).Any()) ?? groups.FirstOrDefault(group => !group.HasElements);
            files.Add(new(project.Path, project.Bytes, group is not null ? project.With(group, lines)
                : project.With(project.Root, ["<ItemGroup>", .. lines.Select(line => XmlFileText.Indent + line), "</ItemGroup>"])));
        }
        foreach (var solution in Directory.GetFiles(folder, "*.slnx"))
            if (IdeFiles.WithProjects(folder, solution, catalog, modules) is { } change) files.Add(change);
        return new([.. modules.Select(module => module.Id)], files);
    }

    /// <summary>What a project is to be without one plugin of the engine; nothing is written, and what is left keeps every byte. The solution goes on listing
    /// what it lists, which does no harm.</summary>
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
            var gone = project.Root.Descendants(Reference).Where(reference => leaving.Any(module => IsOf(reference, module))).ToArray();
            if (gone.Length > 0) files.Add(new(path, project.Bytes, project.Without(gone)));
        }
        return new([.. leaving.Select(module => module.Id)], files);
    }

    /// <summary>Finds what a project builds into its game.</summary>
    /// <returns>Null where it has no C# projects: the engine plays it then, with all plugins.</returns>
    /// <exception cref="InvalidDataException">A file of the project cannot be read.</exception>
    public static BuiltInPlugins? BuiltInto(string folder, ProjectCatalog catalog)
    {
        folder = Path.GetFullPath(folder);
        string[] projects = [.. Directory.GetDirectories(folder).Prepend(folder).SelectMany(place => Directory.GetFiles(place, "*.csproj"))];
        if (projects.Length == 0) return null;
        var references = projects.SelectMany(path => new XmlFileText(path).Root.Descendants(Reference)).ToArray();
        var named = catalog.Modules.Where(module => references.Any(reference => IsOf(reference, module))).ToArray();
        var ofEngine = references.Select(IncludedBy).Where(path => path.StartsWith(EngineVariable, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetFullPath(path[EngineVariable.Length..].TrimStart('/'), catalog.EngineFolder));
        var brought = catalog.SolutionProjects(named, ofEngine).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(named.Select(module => module.Id).ToHashSet(),
            catalog.Modules.Where(module => !brought.Contains(Path.GetFullPath(module.Project, catalog.EngineFolder))).Select(module => module.Id).ToHashSet());
    }

    private static string IncludedBy(XElement reference) => ((string?)reference.Attribute("Include") ?? "").Replace('\\', '/');

    private static bool IsOf(XElement reference, ProjectModule module) => IncludedBy(reference).EndsWith(module.Project, StringComparison.OrdinalIgnoreCase);
}
