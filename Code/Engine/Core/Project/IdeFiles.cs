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
    private const string EngineFolderName = "/Fluxion/";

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
        var solutions = Directory.GetFiles(folder, "*.slnx");
        foreach (var solution in solutions) AddProjects(folder, solution, catalog, done);
        if (WithGenerated(folder, catalog, out var generated) is { } change)
        {
            XmlFileText.Replace(change.Path, change.After);
            done.Add($"{ProjectTemplate.GameProject} gives the generators {string.Join(", ", generated.Select(Path.GetFileName))} too: code has names for what is in them.");
        }
        if (solutions.Length == 0) done.Add("There is no .slnx to look through: an IDE that restores only what a solution lists needs the engine's Code/Tools/PlayJoin/Fluxion.PlayJoin.csproj in it.");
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

    private static void AddProjects(string folder, string solution, ProjectCatalog catalog, List<string> done)
    {
        if (WithProjects(folder, solution, catalog, [], out var missing) is not { } change) return;
        XmlFileText.Replace(solution, change.After);
        done.Add($"{Path.GetFileName(solution)} lists {string.Join(", ", missing.Select(Path.GetFileNameWithoutExtension))} too.");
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
    internal static string LineOf(string folder, string project) =>
        $"<Project Path=\"{SecurityElement.Escape(Path.GetRelativePath(folder, project).Replace('\\', '/'))}\"><BuildType Project=\"Release\" /></Project>";

    /// <summary>A solution with every engine project that the game is built with; null where it lists them.</summary>
    internal static FileChange? WithProjects(string folder, string solution, ProjectCatalog catalog, IReadOnlyList<ProjectModule> modules) => WithProjects(folder, solution, catalog, modules, out _);

    private static FileChange? WithProjects(string folder, string solution, ProjectCatalog catalog, IReadOnlyList<ProjectModule> modules, out string[] missing)
    {
        var file = new XmlFileText(solution);
        var listed = file.Root.Descendants("Project").Attributes("Path").Select(path => Path.GetFullPath(path.Value.Replace('\\', '/'), folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        missing = [.. catalog.SolutionProjects(modules, listed).Where(project => !listed.Contains(project))];
        if (missing.Length == 0) return null;
        var lines = missing.Select(project => LineOf(folder, project));
        var within = file.Root.Elements("Folder").FirstOrDefault(each => (string?)each.Attribute("Name") == EngineFolderName);
        return new(solution, file.Bytes, within is not null ? file.With(within, lines)
            : file.With(file.Root, [$"<Folder Name=\"{EngineFolderName}\">", .. lines.Select(line => XmlFileText.Indent + line), "</Folder>"]));
    }
}
