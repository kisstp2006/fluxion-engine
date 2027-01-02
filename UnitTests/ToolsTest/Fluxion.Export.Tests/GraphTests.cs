// SPDX-License-Identifier: MIT OR Apache-2.0
// Files that players get otherwise than the project has them, graphs above all: those go compiled, under the path and id they have. A game with one is
// published and run only with FLUXION_TEST_EXPORT=1, as the smallest starter is.
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Export;
using Fluxion.Plugins.Scripting;

internal static class GraphTests
{
    private const string Notes = "Assets/notes.md", Lost = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e222", Door = "uid://6f1c7b52-9a3e-4d51-8c0f-2b7d6a90e444";
    private const string DoorFile = "doors/Café door.fxgraph";

    /// <summary>Makes a file's letters large.</summary>
    private sealed class Large(string? fault = null) : IPlayersFileMaker
    {
        public bool Takes(string path) => path == Notes;

        public byte[] Make(string path, byte[] file, GameDescription game, ICollection<string> faults)
        {
            if (fault is not null) faults.Add($"res://{path}: {fault}");
            return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(file).ToUpperInvariant());
        }
    }

    public static void MakesFilesForPlayers(string project, string program, string copy, Action<bool, string> check)
    {
        ExportResult Export(IPlayersFileMaker maker) =>
            new GameExport(new ExportOptions { ProjectFolder = project, Folder = copy, ProgramFolder = program, WithMadeAhead = false, TestFrames = 0, Makers = [maker] }).Run();

        var (own, players) = (Path.Combine(project, Notes), Path.Combine(copy, Notes));
        File.WriteAllText(own, $$"""{ "of": "{{Lost}}" }""");
        var made = Export(new Large());
        check(made.Outcome == ExportOutcome.Done && File.ReadAllText(players) == $$"""{ "OF": "{{Lost.ToUpperInvariant()}}" }""" && File.ReadAllText(own).Contains("\"of\""),
              "what is made of a file stands in its place in the copy: " + string.Join('\n', made.Faults));
        check(made.Missing.Contains(new NamedPlace(Notes, Lost)), "and what the project's own file names is looked for");
        var written = File.GetLastWriteTimeUtc(players);
        check(Export(new Large()).Copied == 0 && File.GetLastWriteTimeUtc(players) == written, "made the same again, it is not copied again");
        var failed = Export(new Large("it is wrong"));
        check(failed.Outcome == ExportOutcome.Failed && failed.Faults.SequenceEqual([$"res://{Notes}: it is wrong"]), "one with a problem ends the export, which says why");
    }

    public static void CompilesGraphs(string folder, Action<bool, string> check)
    {
        var described = Directory.CreateDirectory(Path.Combine(folder, "described")).FullName;
        File.WriteAllText(Path.Combine(described, GraphText.ApiFile), """
            { "types": [ { "name": "int", "kind": "int", "size": 4, "alignment": 4, "bits": 32, "signed": true } ], "hooks": [ { "name": "OnStart" } ] }
            """);
        var (graphs, game, faults) = (new CompiledGraphs(), new GameDescription(described), new List<string>());
        check(graphs.Takes(DoorFile) && !graphs.Takes("doors/door.json"), "graphs are compiled, and nothing else");
        byte[] Made(string text, GameDescription? of = null)
        {
            faults.Clear();
            return graphs.Make(DoorFile, Encoding.UTF8.GetBytes(text), of ?? game, faults);
        }
        var image = Made(Graph("turns"));
        check(faults.Count == 0 && image.AsSpan().StartsWith("FXGB"u8), "a graph goes compiled: " + string.Join('\n', faults));
        check(graphs.Make(DoorFile, image, game, faults) == image, "one that is compiled already goes as it is");
        Made(Graph("gone"));
        check(faults.Count > 0 && faults[0].StartsWith($"res://{DoorFile}:7, node 2: OnStart: ", StringComparison.Ordinal), "a problem is said at its line and node: " + string.Join('\n', faults));
        Made("{ no graph");
        check(faults.Count == 1 && faults[0].StartsWith($"res://{DoorFile}: not a graph's file: ", StringComparison.Ordinal), "and a text that is none: " + string.Join('\n', faults));
        var other = Directory.CreateDirectory(Path.Combine(folder, "without")).FullName;
        check(Made("{ no graph", new GameDescription(other)).AsSpan().StartsWith("{"u8) && faults.Count == 0, "a game without the plugin has no use for them, and they go as they are");
    }

    /// <summary>The real thing: a game whose graph calls the engine and the game's own code. It is played from its copy, which has neither the graphs' compiler nor
    /// that of C#.</summary>
    public static void RunsWithoutTheCompiler(string folder, Action<bool, string> check)
    {
        var engine = typeof(GraphTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(data => data.Key == "EngineRoot").Value!;
        var (game, copy) = (Path.Combine(folder, "Turning"), Path.Combine(folder, "Turning, for players"));
        ProjectTemplate.Plan(new ProjectCatalog(engine), game, "Turning", "empty", ["Graphs"]).Create();
        void Put(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(game, path))!);
            File.WriteAllText(Path.Combine(game, path), text);
        }
        Put("Game/Report.cs", """
            namespace Turning;

            public static class Report
            {
                [Fluxion.Core.Scripting.ScriptApi] public static void Turned(int times) => System.Console.WriteLine($"the graph turned {times} times");
            }
            """);
        Put(ProjectTemplate.MainScenePath, $$"""
            { "fluxion_scene": 3, "entities": [ { "name": "Café door", "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{Door}}", "turns": 4 } ] } ] }
            """);
        Put(DoorFile + ".uid", Door);
        // The scene gives the thing 4 turns, and the graph's frames add to them.
        string Turning(string called) => $$"""
            {
              "fluxion_graph": 2, "name": "door", "variables": [ { "name": "turns", "type": "int", "exported": true } ],
              "functions": [
                { "name": "OnUpdate", "kind": "hook",
                  "nodes": [
                    { "id": 1, "kind": "entry" },
                    { "id": 2, "kind": "var.set", "member": "turns" },
                    { "id": 3, "kind": "math.add", "values": { "b": 1 } },
                    { "id": 4, "kind": "var.get", "member": "turns" },
                    { "id": 5, "kind": "call", "member": "{{called}}" } ],
                  "links": [
                    { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "in" } },
                    { "from": { "node": 4, "pin": "value" }, "to": { "node": 3, "pin": "a" } },
                    { "from": { "node": 3, "pin": "value" }, "to": { "node": 2, "pin": "value" } },
                    { "from": { "node": 2, "pin": "then" }, "to": { "node": 5, "pin": "in" } },
                    { "from": { "node": 4, "pin": "value" }, "to": { "node": 5, "pin": "times" } } ] } ]
            }
            """;
        Put(DoorFile, Turning("Report.Turns"));
        ExportResult Export() => new GameExport(new ExportOptions { ProjectFolder = game, Folder = copy, BuildArguments = ["-m:2"] }).Run();
        var refused = Export();
        check(refused.Outcome == ExportOutcome.Failed && refused.Faults is [var fault] && fault.StartsWith($"res://{DoorFile}:10, node 5: OnUpdate: ", StringComparison.Ordinal) && !Directory.Exists(copy),
              "a graph with a problem stops the export at its node: " + string.Join('\n', refused.Faults));
        Put(DoorFile, Turning("Report.Turned"));
        var made = Export();
        check(made.Outcome == ExportOutcome.Done && made.Missing.Count == 0 && made.NotMadeAhead.Count == 0, "a game with a graph is exported: " + string.Join('\n', [.. made.Faults, .. made.NotMadeAhead]));
        string[] files = [.. Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(copy, file).Replace('\\', '/'))];
        check(files.Contains("Fluxion.GraphsPlugin.dll") && files.Contains("fluxion_graph.dll"), "the copy runs graphs");
        check(!files.Any(file => file.Contains("Graph.Compiler") || file.Contains("CodeAnalysis")), "and has no compiler: " + string.Join(", ", files.Where(file => file.Contains("ompil") || file.Contains("CodeAn"))));
        check(File.ReadAllBytes(Path.Combine(copy, DoorFile)).AsSpan().StartsWith("FXGB"u8), "its graph is compiled, under the path it has");
        var again = Export();
        check(again.Outcome == ExportOutcome.Done, "it is exported again: " + string.Join('\n', again.Faults));
        check(again is { Copied: 0, Removed: 0 }, $"and nothing is copied: {again.Copied} copied, {again.Removed} removed");

        Directory.Delete(game, recursive: true);
        var start = new ProcessStartInfo(Path.Combine(copy, "Turning.exe"), ["--headless", "--frames", "3", "--user", Path.Combine(folder, "user of turning")])
            { UseShellExecute = false, WorkingDirectory = folder, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var name in (string[])["FluxionDeps", "FluxionEngine", "FLUXION_ENGINE", "FluxionSource"]) start.Environment.Remove(name);
        using var run = Process.Start(start)!;
        var errors = run.StandardError.ReadToEndAsync();
        var output = run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        check(run.ExitCode == 0 && output.Contains("the graph turned 5 times") && output.Contains("the graph turned 7 times"), $"its graph runs with what the scene gives it: {output}\n{errors.Result}");
    }

    private static string Graph(string variable, string more = "") => $$"""
        {
          "fluxion_graph": 2, "name": "door", "variables": [ { "name": "turns", "type": "int" } ],
          "functions": [
            { "name": "OnStart", "kind": "hook",
              "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 2, "kind": "var.set", "member": "{{variable}}", "values": { "value": 3 } }{{more}} ],
              "links": [ { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "in" } } ] } ]
        }
        """;
}
