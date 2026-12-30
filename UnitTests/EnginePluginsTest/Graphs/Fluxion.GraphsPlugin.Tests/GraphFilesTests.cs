// SPDX-License-Identifier: MIT OR Apache-2.0
// A graph's file that becomes another while a game runs: it is read again between two frames as every other file is, saved or not.
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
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
        ErrorsOfWhatRuns(check);
        LaterReadingWins(check);
        AnotherInItsPlace(check);
        SaidOnce(check);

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

    /// <summary>What is wrong with a graph is said once as long as it is so, however often the graph changes meanwhile.</summary>
    private static void SaidOnce(Action<bool, string> check)
    {
        const string Path = "graphs/hasty.fxgraph";
        // That nothing leads to a node is only a warning, and that there is none of its kind a mistake.
        static string Hasty(int seconds, bool isLed, string wrong = "") => $$"""
            { "fluxion_graph": 2, "name": "hasty", "variables": [ { "name": "seconds", "type": "int", "default": {{seconds}} } ],
              "functions": [ { "name": "OnStart", "kind": "hook", "nodes": [ { "id": 1, "kind": "entry" }, { "id": 2, "kind": "var.set", "member": "seconds" }{{wrong}} ],
              "links": [{{(isLed ? """ { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "in" } }""" : "")}} ] } ] }
            """;
        const string Wrong = """, { "id": 9, "kind": "no.such" }""";
        using var project = new GraphProject();
        var said = new Lines(LogLevel.Warning);
        Log.AddWriter(said);
        try
        {
            var hasty = project.Put("hasty", project.Add(Path, Hasty(1, isLed: false)));
            project.Run(1);
            var graph = hasty.Graph!;
            void Reads(string text, int lines, string when)
            {
                said.Said.Clear();
                project.Graphs.Reload(graph, text);
                check(said.Said.Count == lines, $"{when}: {string.Join('\n', said.Said)}");
            }
            check(said.Said.Count == 1, "a warning is said as the graph is read first: " + string.Join('\n', said.Said));
            Reads(Hasty(2, isLed: false), 0, "not again as the graph is another in what it is not about");
            Reads("\n\n" + Hasty(3, isLed: false), 0, "nor as it stands on another line");
            Reads(Hasty(3, isLed: true), 0, "it is gone");
            Reads(Hasty(4, isLed: false), 1, "and is said again as it is there again");
            Reads(Hasty(4, isLed: false, Wrong), 1, "a mistake is said beside it");
            Reads(Hasty(5, isLed: false, Wrong), 0, "once as well");
            project.Graphs.Relink();
            check(said.Said.Count == 0, "also as the graph is linked again to the engine: " + string.Join('\n', said.Said));
            Reads(Hasty(5, isLed: false), 0, "the mistake is gone, and the warning known");
            Reads(Hasty(5, isLed: false, Wrong), 1, "the mistake is there again");
        }
        finally
        {
            Log.RemoveWriter(said);
        }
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
        check(said.Said.Contains($"res://{Waiter}: 3 waiting calls were cancelled because the graph was reloaded."), "and it is said how many waits that ended: " + string.Join('\n', said.Said));
    }

    /// <summary>What goes wrong in the code that runs is told where it stands in the text of that code, while the file has a mistake and stands otherwise.</summary>
    private static void ErrorsOfWhatRuns(Action<bool, string> check)
    {
        const string Divider = "graphs/divider.fxgraph";
        static string Divides(string result, string before = "") => before + $$"""
            { "fluxion_graph": 2, "name": "divider", "variables": [ { "name": "part", "type": "int" }, { "name": "none", "type": "int" } ],
              "functions": [ { "name": "OnUpdate", "kind": "hook", "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 2, "kind": "var.get", "member": "none" },
                { "id": 3, "kind": "math.div", "values": { "a": 1 } },
                { "id": 4, "kind": "var.set", "member": "{{result}}" } ],
              "links": [ { "from": { "node": 1, "pin": "then" }, "to": { "node": 4, "pin": "in" } }, { "from": { "node": 2, "pin": "value" }, "to": { "node": 3, "pin": "b" } },
                { "from": { "node": 3, "pin": "value" }, "to": { "node": 4, "pin": "value" } } ] } ] }
            """;
        using var project = new GraphProject();
        var divider = project.Put("divider", project.Add(Divider, Divides("part")));
        var said = new Lines(LogLevel.Error);
        Log.AddWriter(said);
        try
        {
            project.Run(2);
            check(IsSaid("res://graphs/divider.fxgraph:5, node 3: "), "a mistake of the code that runs is told at its line: " + string.Join('\n', said.Said));
            check(!project.Graphs.Reload(divider.Graph!, Divides("gone", "\n\n\n")) && IsSaid("res://graphs/divider.fxgraph:9, node 4: "), "and one of a newer text at its own: " + string.Join('\n', said.Said));
            said.Said.Clear();
            project.Run(1);
            check(IsSaid("res://graphs/divider.fxgraph:5, node 3: "), "after which the older code is told of as before: " + string.Join('\n', said.Said));
            said.Said.Clear();
            check(project.Graphs.Reload(divider.Graph!, Divides("part", "\n\n")), "one without a mistake is taken");
            project.Run(1);
            check(IsSaid("res://graphs/divider.fxgraph:7, node 3: "), "and told of by its own lines: " + string.Join('\n', said.Said));

            // Two functions with a node of the same number: the one that is meant, also as it is read for the first time.
            project.Graphs.Load("res://two.fxgraph", """
                { "fluxion_graph": 2, "name": "two", "functions": [
                  { "name": "OnStart", "kind": "hook", "nodes": [ { "id": 1, "kind": "entry" }, { "id": 2, "kind": "flow.next_frame" } ] },
                  { "name": "OnUpdate", "kind": "hook",
                    "nodes": [ { "id": 1, "kind": "entry" },
                      { "id": 2, "kind": "var.set", "member": "gone" } ],
                    "links": [ { "from": { "node": 1, "pin": "then" }, "to": { "node": 2, "pin": "in" } } ] } ] }
                """);
            check(IsSaid("res://two.fxgraph:5, node 2: "), "a mistake in a graph that is read for the first time is told at its line too: " + string.Join('\n', said.Said));
        }
        finally
        {
            Log.RemoveWriter(said);
        }

        bool IsSaid(string begins) => said.Said.Exists(line => line.StartsWith(begins, StringComparison.Ordinal));
    }

    /// <summary>Of two readings of a file on their way at once the later one stays, whichever is done first; and none stays that was compiled for calls that are
    /// others by now.</summary>
    private static void LaterReadingWins(Action<bool, string> check)
    {
        using var project = new GraphProject();
        var door = project.Put("door", project.Add(File, Counting(1)));
        project.Run(1);
        int Turns()
        {
            var before = *(int*)door.Instance!.Variable("turns")!.Value.Address;
            project.Run(1);
            return *(int*)door.Instance!.Variable("turns")!.Value.Address - before;
        }
        ReloadWork Reading(string text)
        {
            project.Game.Files.Lay(Path, Encoding.UTF8.GetBytes(text));
            var work = ((IReloader)project.Graphs).Reload(Path)!;
            work.Read();
            return work;
        }

        var (older, newer) = (Reading(Counting(10)), Reading(Counting(100)));
        check(newer.Take(0) && Turns() == 100, "the newer of two texts is there first");
        check(older.Take(0) && Turns() == 100, $"and stays as the older one comes: {Turns()} a frame");
        (older, newer) = (Reading(Counting(1000)), Reading(Counting(10_000)));
        check(older.Take(0) && Turns() == 1000 && newer.Take(0) && Turns() == 10_000, "one after the other they are taken in turn");
        older = Reading(Counting(7));
        check(project.Graphs.Reload(door.Graph!, Counting(8)) && older.Take(0) && Turns() == 8, "nor does one win over a text that was given since");

        // A function of the game's that came while the graph was read: it was compiled as if there were none.
        var graph = new GraphFile { Name = "calls" };
        graph.Variables.Add(new Variable { Name = "turns", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var entry);
        update.Link(entry, "then", GraphGame.Add(update, "turns", GraphGame.Node(update, "call", "Dings.Ding"), "value", null), "in");
        var calls = Reading(graph.Write());
        ScriptApiParts.Add(new ScriptApiPart("a game's dings", 0) { Functions = [new ApiFunction("Dings.Ding", null, [], "int", static (_, result) => result.Set(5), pure: true)] });
        check(calls.Take(0) && Turns() == 5, $"one that was read before the game's code came is compiled for that code: {Turns()}");
    }

    /// <summary>A graph's file is moved while the game runs, and another is put where it was: each thing runs its own.</summary>
    private static void AnotherInItsPlace(Action<bool, string> check)
    {
        using var project = new GraphProject();
        var first = project.Add("walk.fxgraph", Counting(1));
        var door = project.Put("door", first);
        project.Run(1);
        foreach (var end in (string[])["", ".uid"]) System.IO.File.Move(project.PathOf("walk.fxgraph" + end), project.PathOf("run.fxgraph" + end));
        var second = project.Add("walk.fxgraph", Counting(10));
        project.Game.Files.Assets.Follow([(first, "run.fxgraph"), (second, "walk.fxgraph")]);
        var gate = project.Put("gate", second);
        int Turns(GraphScript script) => *(int*)script.Instance!.Variable("turns")!.Value.Address;
        project.Run(1);
        check(second != first && Turns(door) == 2 && Turns(gate) == 10, $"a new graph in the place of one that was moved: {Turns(door)} and {Turns(gate)}");

        System.IO.File.WriteAllText(project.PathOf("run.fxgraph"), Counting(100));
        System.IO.File.WriteAllText(project.PathOf("walk.fxgraph"), Counting(1000));
        var again = project.Game.Resources.Reload(["res://run.fxgraph", "res://walk.fxgraph"]);
        for (var frame = 0; !again.IsDone && frame < Patience; frame++)
        {
            project.Run(1);
            Thread.Sleep(1);
        }
        var (was, wasGate) = (Turns(door), Turns(gate));
        project.Run(1);
        check(again.Read.Count == 2 && Turns(door) == was + 100 && Turns(gate) == wasGate + 1000, $"and each is read again from its own file: {Turns(door) - was} and {Turns(gate) - wasGate}");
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
