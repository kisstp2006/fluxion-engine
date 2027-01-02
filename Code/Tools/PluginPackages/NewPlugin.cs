// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.PluginPackages;

/// <summary>A plugin of one's own, begun in a project that is there: what the template of plugins makes, without the room around it.</summary>
public static class NewPlugin
{
    private const string Template = "plugin";

    /// <summary>The ways one can be made, as for the game alone; the first is meant where none is chosen.</summary>
    public static IReadOnlyList<StarterOption> Options(ProjectCatalog catalog) => catalog.Starter(Template).Options;

    /// <summary>Makes it in a folder of the project's <c>Plugins</c> and switches it on.</summary>
    /// <param name="title">What people call it; its folder and its namespace are made of that.</param>
    /// <param name="option">The id of one of <see cref="Options"/>.</param>
    /// <returns>The plugin's folder.</returns>
    /// <exception cref="PackageException">The name is taken, or a file could not be written; the project is as it was.</exception>
    public static string Make(string project, string title, string? option = null)
    {
        project = InstalledPlugins.CheckedProject(project);
        title = ProjectTemplate.CheckedTitle(title);
        var (name, catalog) = (ProjectTemplate.SuggestName(title), ProjectCatalog.Of(project));
        var folder = Path.Combine(project, InstallPlan.PluginsFolder, name);
        if (Directory.Exists(folder) || InstalledPlugins.FolderOf(project, ProjectTemplate.PluginIdFor(name)) is not null)
            throw new PackageException($"The project has a plugin {name} already: choose another name.");

        var made = new TemplateFiles(name, ProjectTemplate.WordsFor(title, name, catalog));
        var own = $"{InstallPlan.PluginsFolder}/{name}/";
        foreach (var root in catalog.Starter(Template).FoldersWith(option)) made.Add(root, path => !path.StartsWith(own, StringComparison.Ordinal));
        if (made.AddIds() is { } missing) throw new InvalidDataException($"The template of plugins names an asset it does not have: {missing}.");

        var change = new WholeChange(project);
        foreach (var path in made.Writers.Keys) change.Write(Path.Combine(project, path), made.Read(path));
        if (made.Writers.ContainsKey(ProjectTemplate.PluginCodeOf(name)))
            InstalledPlugins.SwitchOn(change, project, PackageDescription.Of(made.Read(own + PackageDescription.FileName)) with { Plugins = [name] });
        string[] projects = [.. made.Writers.Keys.Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))];
        foreach (var solution in Directory.EnumerateFiles(project, IdeFiles.Solutions))
            if (IdeFiles.WithOwn(new(solution, change.Holds(solution)), projects) is { } listing) change.Write(solution, listing.After);
        change.Do();
        return folder;
    }
}
