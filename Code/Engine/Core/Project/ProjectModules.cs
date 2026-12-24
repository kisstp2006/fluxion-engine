// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>A file as it is, and as it is to be.</summary>
/// <param name="Path">Whole.</param>
public readonly record struct FileChange(string Path, byte[] Before, byte[] After);

/// <summary>What a project needs to use more of the engine's plugins.</summary>
/// <param name="Plugins">Their ids, for the project's own file: those that another needs come before it.</param>
/// <param name="Files">What its C# projects and its solution are to be, where they lack something.</param>
public sealed record ProjectModules(IReadOnlyList<string> Plugins, IReadOnlyList<FileChange> Files)
{
    private const string Reference = "ProjectReference";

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
        var catalog = new ProjectCatalog(engineFolder ?? IdeFiles.EngineOf(folder));
        var modules = catalog.Resolve(plugins);
        var files = new List<FileChange>();

        var project = new XmlFileText(Path.Combine(folder, ProjectTemplate.PluginsProject));
        // A game may name some of them itself.
        var game = Path.Combine(folder, ProjectTemplate.GameProject);
        var named = new[] { project.Root }.Concat(File.Exists(game) ? [new XmlFileText(game).Root] : []).Descendants(Reference)
            .Select(reference => ((string?)reference.Attribute("Include") ?? "").Replace('\\', '/')).ToArray();
        var lines = modules.Where(module => !named.Any(path => path.EndsWith(module.Project, StringComparison.OrdinalIgnoreCase)))
            .Select(module => $"<{Reference} Include=\"$(FluxionEngine){SecurityElement.Escape(module.Project)}\" />").ToArray();
        if (lines.Length > 0)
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
}
