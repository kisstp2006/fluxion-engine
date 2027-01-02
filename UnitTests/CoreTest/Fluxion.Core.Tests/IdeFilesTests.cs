// SPDX-License-Identifier: MIT OR Apache-2.0
// An older project is given what C# IDEs need, and keeps every byte that is its own.
using System.Text;
using System.Xml.Linq;
using Fluxion.Core.Project;

internal static partial class Program
{
    private static void OlderProjectsForIdes()
    {
        const string Profiles = "Game/Properties/launchSettings.json", Editor = ".vscode/launch.json", PlayJoin = "Fluxion.PlayJoin.csproj";
        var folder = NewFolder("for-ides");
        ProjectTemplate.Create(folder, "Older", EngineFolder());
        MakeOlder(folder, new(EngineFolder()));
        string At(string path) => Path.Combine(folder, path);
        var solution = At("Older.slnx");
        Check(IdeFiles.Joins(folder) && File.Exists(At(Editor)) && File.ReadAllText(solution).Contains(PlayJoin), "a new project has it all");
        Check(IdeFiles.Add(folder).Count == 0, "and lacks nothing");

        var made = File.ReadAllText(solution).Split('\n');
        var line = made.Single(each => each.Contains(PlayJoin));
        var older = string.Join('\n', made.Where(each => each != line));

        // As it was, with a comment and a project of its author's, in both kinds of line and with a mark of UTF-8 before it.
        foreach (var (what, before) in ((string, string)[])[("a solution", older), ("one of Windows' lines", older.Replace("\n", "\r\n")),
                     ("one changed by hand", "\uFEFF" + older.Replace("<Solution>", "<!-- ő > / -->\n<Solution  Description='a > b'>").Replace("  <Folder Name=\"/Project/\">", "\t<Project   Path='Tools/Own.csproj'/>\n  <Folder Name=\"/Project/\">"))])
        {
            File.Delete(At(Profiles));
            Directory.Delete(At(".vscode"), recursive: true);
            File.WriteAllBytes(solution, Encoding.UTF8.GetBytes(before));
            Check(!IdeFiles.Joins(folder) && IdeFiles.Add(folder).Count == 3, what + " and both files are done");
            var after = Encoding.UTF8.GetString(File.ReadAllBytes(solution));
            var end = before.Contains('\r') ? "\r\n" : "\n";
            Check(after.Contains(line + end) && after.Replace(line + end, "") == before, $"{what} is given one line and keeps the rest: {after}");
            Check(IdeFiles.Joins(folder) && File.Exists(At(Editor)), "and the files are there");
            Check(IdeFiles.Add(folder).Count == 0 && Encoding.UTF8.GetString(File.ReadAllBytes(solution)) == after && !File.Exists(solution + ".new"), "a second time changes nothing");
        }

        OlderProjectsForGenerators(folder);

        // Solutions with no folder of the engine's projects, or an empty one.
        foreach (var bare in (string[])["<Solution>\n  <Project Path=\"Game/Game.csproj\" />\n</Solution>\n", "<Solution>\n  <Folder Name=\"/Fluxion/\" />\n</Solution>\n", "<Solution/>"])
        {
            File.WriteAllText(solution, bare);
            IdeFiles.Add(folder);
            var read = XDocument.Load(solution);
            var projects = read.Descendants("Project").Attributes("Path").Select(path => Path.GetFullPath(path.Value, folder)).ToArray();
            Check(projects.Count(File.Exists) == projects.Length && projects.Any(path => path.EndsWith(PlayJoin)) && read.Root!.Elements("Folder").Count() == 1, "a bare solution: " + File.ReadAllText(solution));
            Check(IdeFiles.Add(folder).Count == 0, "is whole then");
        }

        // What is broken, or the author's own, is left alone.
        File.WriteAllText(solution, "<Solution>");
        Check(Throws<InvalidDataException>(() => IdeFiles.Add(folder)) && File.ReadAllText(solution) == "<Solution>", "a solution that cannot be read");
        File.WriteAllText(solution, older);
        File.WriteAllText(At(Profiles), "{ \"profiles\": {} }");
        Check(IdeFiles.Add(folder)[^1].Contains("your own") && File.ReadAllText(At(Profiles)) == "{ \"profiles\": {} }", "an own launchSettings.json");
        Check(Throws<FileNotFoundException>(() => IdeFiles.Add(NewFolder("no-game"))), "a folder of no game");
        File.WriteAllText(At("Directory.Build.props"), "<Project><PropertyGroup><FluxionEngine>$(MSBuildThisFileDirectory)gone</FluxionEngine></PropertyGroup></Project>");
        Check(Throws<DirectoryNotFoundException>(() => EngineFolders.EngineOf(folder)) || Environment.GetEnvironmentVariable("FLUXION_ENGINE") is not null, "an engine that is not there is not guessed");
        FindsLibraries();
        FindsBuildFiles();
    }

    /// <summary>By these the editor knows that a game is to be built otherwise than it was.</summary>
    private static void FindsBuildFiles()
    {
        var engine = NewFolder("engine-of-files");
        Check(EngineFolders.BuildFilesOf(engine).Count == 0, "no source of an engine");
        var shared = Directory.CreateDirectory(Path.Combine(engine, "Code", "Engine", "Core", "Package", "buildTransitive")).FullName;
        foreach (var file in (string[])["Fluxion.props", "Fluxion.targets", "Fluxion.slnx", "README.md", Path.Combine(shared, "Game.props")]) File.WriteAllText(Path.Combine(engine, file), "<Project />");
        var found = string.Join(' ', EngineFolders.BuildFilesOf(engine).Select(static file => file.Name).Order(StringComparer.Ordinal));
        Check(found == "Fluxion.props Fluxion.targets Game.props", "what every game is built by: " + found);
    }

    /// <summary>A sort of file that the generators of an older engine did not read has no names in code until the game's project gives it them.</summary>
    private static void OlderProjectsForGenerators(string folder)
    {
        const string Graphs = ";$(FluxionProjectRoot)**/*.fxgraph", Line = """    <AdditionalFiles Include="$(FluxionProjectRoot)**/*.fxgraph" Exclude="$(FluxionProjectRoot)**/bin/**;$(FluxionProjectRoot)**/obj/**;$(FluxionProjectRoot).fluxion/**" />""";
        var project = Path.Combine(folder, ProjectTemplate.GameProject);
        var made = File.ReadAllText(project);
        Check(made.Contains(Graphs), "a new project gives them the graphs");
        foreach (var before in (string[])[made.Replace(Graphs, ""), "\uFEFF" + made.Replace(Graphs, "").Replace("\n", "\r\n")])
        {
            var end = before.Contains('\r') ? "\r\n" : "\n";
            File.WriteAllBytes(project, Encoding.UTF8.GetBytes(before));
            Check(ProjectModules.For(folder, ["Graphs"]).Files.Any(file => file.Path == project), "a plugin more is a reason to look too");
            Check(IdeFiles.Add(folder) is [var done] && done.Contains(ProjectTemplate.GameProject) && done.Contains("*.fxgraph"), "an older one is given them, which is said");
            var after = Encoding.UTF8.GetString(File.ReadAllBytes(project));
            Check(after.Contains(Line + end) && after.Replace(Line + end, "") == before, "by one line, and keeps the rest: " + after);
            Check(IdeFiles.Add(folder).Count == 0 && ProjectModules.For(folder, ["Graphs"]).Files.All(file => file.Path != project), "a second time nothing is missing");
        }
        // Its author has taken the generators' files out.
        File.WriteAllText(project, "<Project><ItemGroup /></Project>");
        Check(IdeFiles.Add(folder).Count == 0, "one that gives them nothing is left alone");
        File.WriteAllText(project, made);
    }

    /// <summary>The libraries that an engine is built on are found as its build finds them.</summary>
    private static void FindsLibraries()
    {
        const string Variable = "FluxionDeps";
        var said = Environment.GetEnvironmentVariable(Variable);
        try
        {
            var (engine, libraries) = (NewFolder("noted-engine/engine"), NewFolder("noted-libraries") + Path.DirectorySeparatorChar);
            var beside = Path.GetDirectoryName(engine) + Path.DirectorySeparatorChar;
            Environment.SetEnvironmentVariable(Variable, null);
            Check(ProjectCatalog.LibrariesOf(engine) == beside, "beside the engine");
            void Note(string folder) => File.WriteAllText(Path.Combine(engine, "Fluxion.local.props"), $"<Project><PropertyGroup><FluxionDeps Condition=\"true\">{folder.Replace('\\', '/')}</FluxionDeps></PropertyGroup></Project>");
            Note(libraries);
            Check(ProjectCatalog.LibrariesOf(engine) == libraries, "where the engine's tool noted them");
            Note(libraries + "gone/");
            Check(ProjectCatalog.LibrariesOf(engine) == beside, "a noted folder that is not there any more");
            Environment.SetEnvironmentVariable(Variable, libraries);
            Check(ProjectCatalog.LibrariesOf(engine) == libraries, "what the computer says goes before it");
        }
        finally { Environment.SetEnvironmentVariable(Variable, said); }
    }
}
