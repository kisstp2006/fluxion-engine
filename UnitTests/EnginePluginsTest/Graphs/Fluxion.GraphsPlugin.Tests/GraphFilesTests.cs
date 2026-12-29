// SPDX-License-Identifier: MIT OR Apache-2.0
// A graph's file that becomes another while a game runs: it is read again between two frames as every other file is, saved or not.
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

internal static unsafe class GraphFilesTests
{
    private const string File = "graphs/Café door.fxgraph", Path = "res://" + File;
    private const int Patience = 2000;

    private sealed class Lines(LogLevel level) : LogWriter
    {
        public readonly List<string> Said = [];

        public override void Write(in LogEntry entry)
        {
            if (entry.Level <= level) lock (Said) Said.Add(entry.Text);
        }
    }

    public static void Run(Action<bool, string> check)
    {
        using var project = new GraphProject();
        var door = project.Put("door", project.Add(File, Counting(1)));
        project.Run(2);
        check(Turns(1) == 1, "it counts its frames");
        *(int*)door.Instance!.Variable("kept")!.Value.Address = 42;

        System.IO.File.WriteAllText(project.PathOf(File), Counting(10));
        var saved = ReadAgain();
        check(saved.Read.SequenceEqual([Path]) && Turns(3) == 30, $"a graph that was saved is what the running game goes on in: {Turns(1)} a frame");
        check(*(int*)door.Instance!.Variable("kept")!.Value.Address == 42, "with what its things had");

        project.Game.Files.Lay(Path, Encoding.UTF8.GetBytes(Counting(100)));
        check(ReadAgain().Read.Count == 1 && Turns(3) == 300, "and so is one that is not saved yet");

        var errors = new Lines(LogLevel.Error);
        Log.AddWriter(errors);
        try
        {
            foreach (var (text, says) in ((string, string)[])[(Counting(1000, "gone"), $"{Path}:"), ("{ no graph", $"{Path}: not a graph's file"),
                                                                       (OnStart("""{ "kind": "entry" }"""), Path), (OnStart("""{ "id": 1, "kind": "entry" }""", """{ "to": { "node": 1, "pin": "in" } }"""), Path)])
            {
                errors.Said.Clear();
                project.Game.Files.Lay(Path, Encoding.UTF8.GetBytes(text));
                var wrong = ReadAgain();
                check(wrong.Read.Count == 0 && wrong.Wrong.SequenceEqual([Path]) && Turns(3) == 300, $"one with a problem is not taken, and the older one runs on: {Turns(1)} a frame");
                check(errors.Said.Exists(said => said.StartsWith(says, StringComparison.Ordinal)), "which is said: " + string.Join('\n', errors.Said));
            }
        }
        finally
        {
            Log.RemoveWriter(errors);
        }

        project.Game.Files.Lay(Path, null);
        check(ReadAgain().Read.Count == 1 && Turns(3) == 30, "what was not saved is given up again");
        Waiting(check);

        Core.Resources.ReloadOutcome ReadAgain()
        {
            var outcome = project.Game.Resources.Reload([Path]);
            for (var frame = 0; !outcome.IsDone && frame < Patience; frame++)
            {
                project.Run(1);
                Thread.Sleep(1);
            }
            return outcome;
        }

        int Turns(int frames)
        {
            var before = Count();
            project.Run(frames);
            return Count() - before;
        }

        int Count() => *(int*)door.Instance!.Variable("turns")!.Value.Address;
    }

    /// <summary>What waits stands still with a game that is held, and is ended by a reload, which says so.</summary>
    private static void Waiting(Action<bool, string> check)
    {
        const string Waiter = "graphs/waiter.fxgraph";
        string Waits(float seconds) => OnStart($$"""{ "id": 1, "kind": "entry" }, { "id": 2, "kind": "flow.wait", "values": { "seconds": {{seconds}} } }, { "id": 3, "kind": "var.set", "member": "over", "values": { "value": true } }""",
            """{ "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "in" } }, { "from": { "node": 2, "pin": "then" }, "to": { "node": 3, "pin": "in" } }""");
        using var project = new GraphProject();
        var asset = project.Add(Waiter, Waits(0.5f));
        GraphScript[] waiters = [project.Put("first", asset), project.Put("second", asset)];
        bool Over(int waiter) => *(bool*)waiters[waiter].Instance!.Variable("over")!.Value.Address;
        project.Run(20);
        project.Game.IsHeld = true;
        project.Run(60);
        project.Game.IsHeld = false;
        project.Run(5);
        var early = Over(0);
        project.Run(10);
        check(!early && Over(0) && Over(1), $"in a game that is held a graph's wait stands still: {early}, {Over(0)}");

        waiters = [project.Put("third", asset), project.Put("fourth", asset), project.Put("fifth", asset)];
        project.Run(2);
        var said = new Lines(LogLevel.Info);
        Log.AddWriter(said);
        try
        {
            check(project.Graphs.Reload(waiters[0].Graph!, Waits(0.1f)), "a graph that waits is another now");
        }
        finally
        {
            Log.RemoveWriter(said);
        }
        check(said.Said.Contains($"res://{Waiter}: 3 waiting calls ended, as the graph is another now"), "and it is said how many waits that ended: " + string.Join('\n', said.Said));
    }

    private static string OnStart(string nodes, string links = "") => $$"""
        { "fluxion_graph": 2, "name": "waiter", "variables": [ { "name": "over", "type": "bool" } ],
          "functions": [ { "name": "OnStart", "kind": "hook", "nodes": [ {{nodes}} ], "links": [ {{links}} ] } ] }
        """;

    /// <summary>Counts so many each frame, in the variable of that name.</summary>
    public static string Counting(int by, string into = "turns")
    {
        var graph = new GraphFile { Name = "counting" };
        graph.Variables.Add(new Variable { Name = "turns", Type = "int" });
        graph.Variables.Add(new Variable { Name = "kept", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var entry);
        update.Link(entry, "then", GraphGame.Add(update, into, null, null, by), "in");
        return graph.Write();
    }
}
