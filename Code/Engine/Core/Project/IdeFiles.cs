// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>What a project needs to be started from a C# IDE so that the game joins the editor: launch profiles, and in its solution
/// every engine project the game is built with; and for names in code, in the game's project every sort of file that the generators
/// read. A new project has all of it; an older one is given what it lacks, and what is there stays as it is, byte for byte.
/// <code>
/// foreach (var done in IdeFiles.Add(folder)) Console.WriteLine(done);
/// </code></summary>
public static class IdeFiles
{
    private const string LaunchProfiles = ProjectTemplate.GameFolder + "/Properties/launchSettings.json";
    /// <summary>Taken from the files every new project gets.</summary>
    private static readonly string[] LaunchFiles = [LaunchProfiles, ".vscode/launch.json"];
    private const string Hook = "Fluxion.PlayJoin";
    internal const string Solutions = "*.slnx";
    private const string EngineFolderName = "/Fluxion/", ForEditor = "/Editor/";

    /// <summary>Whether a game of the project joins the editor when an IDE starts it, by its launch profiles.</summary>
    public static bool Joins(string folder) =>
        Path.Combine(folder, LaunchProfiles) is var profiles && File.Exists(profiles) && File.ReadAllText(profiles).Contains(Hook, StringComparison.Ordinal);

    /// <summary>Writes what is missing.</summary>
    /// <param name="engineFolder">The engine the project is built with; null is the one its <c>Directory.Build.props</c> names.</param>
    /// <returns>What was done, and what is left to do by hand, in words; empty where nothing was missing.</returns>
    public static IReadOnlyList<string> Add(string folder, string? engineFolder = null)
    {
        folder = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(folder, ProjectTemplate.GameProject))) throw new FileNotFoundException($"{folder} has no {ProjectTemplate.GameProject}: it is not a C# game's folder");
        var catalog = new ProjectCatalog(engineFolder ?? EngineFolders.EngineOf(folder));
        var done = new List<string>();
        // The solution first: a profile that joins needs the engine project the solution restores.
        foreach (var solution in SolutionsWith(folder, catalog, []))
        {
            XmlFileText.Replace(solution.Path, solution.After);
            done.Add($"{Path.GetFileName(solution.Path)} lists all projects of the engine that the game is built with.");
        }
        if (WithGenerated(folder, catalog, out var generated) is { } change)
        {
            XmlFileText.Replace(change.Path, change.After);
            done.Add($"{ProjectTemplate.GameProject} gives the generators {string.Join(", ", generated.Select(Path.GetFileName))} too: code has names for what is in them.");
        }
        if (catalog.IsSource && Directory.GetFiles(folder, Solutions).Length == 0)
            done.Add("There is no .slnx to look through: an IDE that restores only what a solution lists needs the engine's Code/Tools/PlayJoin/Fluxion.PlayJoin.csproj in it.");
        foreach (var file in LaunchFiles)
        {
            var path = Path.Combine(folder, file);
            if (File.Exists(path)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(catalog.Templates, "common", file), path);
            done.Add($"{file} is written.");
        }
        if (!Joins(folder)) done.Add($"{LaunchProfiles} is your own and stays as it is: a profile joins the editor when its environmentVariables have \"DOTNET_STARTUP_HOOKS\": \"{Hook}\".");
        return done;
    }

    /// <summary>The game's project with every sort of file that a new one gives the generators; null where it has them. One that gives them nothing is its author's, and stays.</summary>
    internal static FileChange? WithGenerated(string folder, ProjectCatalog catalog) => WithGenerated(folder, catalog, out _);

    private static FileChange? WithGenerated(string folder, ProjectCatalog catalog, out string[] missing)
    {
        const string Given = "AdditionalFiles", Files = "Include";
        static IEnumerable<string> Of(XmlFileText project) => project.Root.Descendants(Given).SelectMany(given => ((string?)given.Attribute(Files) ?? "").Split(';', StringSplitOptions.TrimEntries));
        XmlFileText project = new(Path.Combine(folder, ProjectTemplate.GameProject)), made = new(Path.Combine(catalog.Templates, "common", ProjectTemplate.GameProject + ".tpl"));
        var has = Of(project).Select(Path.GetExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        missing = has.Count == 0 ? [] : [.. Of(made).Where(files => !has.Contains(Path.GetExtension(files)))];
        if (missing.Length == 0) return null;
        var line = made.Root.Descendants(Given).First();
        line.SetAttributeValue(Files, string.Join(';', missing));
        return new(project.Path, project.Bytes, project.WithItems(Given, line.ToString()));
    }

    /// <summary>What a solution says of a project of the engine: it is built optimised whatever the game is built as, as Fluxion.props has a game take it.</summary>
    private static string LineOf(string folder, string project) =>
        $"<Project Path=\"{SecurityElement.Escape(Path.GetRelativePath(folder, project).Replace('\\', '/'))}\"><BuildType Project=\"Release\" /></Project>";

    /// <summary>A solution with more of a project's own C# projects; null where it lists them.</summary>
    /// <param name="projects">From the project's folder. A plugin's half for the editor is listed and not built with the game, as the editor does that.</param>
    internal static FileChange? WithOwn(XmlFileText solution, IEnumerable<string> projects)
    {
        var listed = solution.Root.Descendants("Project").Attributes("Path").Select(path => path.Value.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] lines = [.. projects.Where(project => !listed.Contains(project)).Order(StringComparer.Ordinal).Select(project =>
            $"<Project Path=\"{SecurityElement.Escape(project)}\"{(project.Contains(ForEditor, StringComparison.OrdinalIgnoreCase) ? "><Build Project=\"false\" /></Project>" : " />")}")];
        return lines.Length == 0 ? null : new(solution.Path, solution.Bytes, solution.With(solution.Root, lines));
    }

    /// <summary>What the solutions of a project are to be, so that they list every project of the engine that the game is built with: those of its own, or for one that names
    /// its engine by the number the ones beside them that go with the source.</summary>
    /// <param name="modules">Modules that the game is to have, beside those that it has.</param>
    internal static IEnumerable<FileChange> SolutionsWith(string folder, ProjectCatalog catalog, IReadOnlyList<ProjectModule> modules) =>
        !catalog.IsSource ? [] : EngineFolders.VersionNamedBy(folder) is not null ? SourceUse.Solutions(folder, catalog, [.. ProjectModules.NamedIn(folder, catalog).Union(modules)])
            : Directory.EnumerateFiles(folder, Solutions).Select(solution => WithProjects(folder, new(solution), catalog, modules)).OfType<FileChange>();

    /// <summary>A solution with every engine project that the game is built with; null where it lists them.</summary>
    internal static FileChange? WithProjects(string folder, XmlFileText solution, ProjectCatalog catalog, IReadOnlyList<ProjectModule> modules)
    {
        var listed = solution.Root.Descendants("Project").Attributes("Path").Select(path => Path.GetFullPath(path.Value.Replace('\\', '/'), folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = catalog.SolutionProjects(modules, listed).Where(project => !listed.Contains(project)).Select(project => LineOf(folder, project)).ToArray();
        if (lines.Length == 0) return null;
        var within = solution.Root.Elements("Folder").FirstOrDefault(each => (string?)each.Attribute("Name") == EngineFolderName);
        return new(solution.Path, solution.Bytes, within is not null ? solution.With(within, lines)
            : solution.With(solution.Root, [$"<Folder Name=\"{EngineFolderName}\">", .. lines.Select(line => XmlFileText.Indent + line), "</Folder>"]));
    }
}
