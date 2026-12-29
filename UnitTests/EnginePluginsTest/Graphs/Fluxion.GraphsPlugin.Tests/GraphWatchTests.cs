// SPDX-License-Identifier: MIT OR Apache-2.0
// A running graph looked into as an editor's page of it does: what runs, what its values are, and the game standing still at its nodes.
using System.Buffers;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

internal static class GraphWatchTests
{
    private const string Channel = "fluxion.graphs";

    /// <summary>Each frame it swings, which is a function of its own, and counts it; and it waits a moment as it starts.</summary>
    public const string Door = """
        {
          "fluxion_graph": 2, "name": "door",
          "variables": [
            { "name": "swings", "type": "int" }, { "name": "is open", "type": "bool" }, { "name": "tint", "type": "Color", "default": { "R": 1, "G": 0.5, "B": 0, "A": 1 } },
            { "name": "seen", "type": "Color" }, { "name": "sign", "type": "ReflectStr" }, { "name": "who", "type": "fx_scripting_handle" },
            { "name": "On/off", "type": "bool", "default": true, "exported": true }, { "name": "how wide", "type": "float", "default": 1.5, "exported": true } ],
          "functions": [
            { "name": "OnStart", "kind": "hook",
              "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 31, "kind": "flow.wait", "values": { "seconds": 0.05 } },
                { "id": 32, "kind": "var.set", "member": "is open", "values": { "value": true } } ],
              "links": [
                { "from": { "node": 1, "pin": "then" }, "to": { "node": 31, "pin": "in" } },
                { "from": { "node": 31, "pin": "then" }, "to": { "node": 32, "pin": "in" } } ] },
            { "name": "OnUpdate", "kind": "hook",
              "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 10, "kind": "graph.call", "member": "Swing" },
                { "id": 11, "kind": "var.set", "member": "swings" },
                { "id": 12, "kind": "math.add", "values": { "b": 1 } },
                { "id": 13, "kind": "var.get", "member": "swings" } ],
              "links": [
                { "from": { "node": 1, "pin": "then" }, "to": { "node": 10, "pin": "in" } },
                { "from": { "node": 10, "pin": "then" }, "to": { "node": 11, "pin": "in" } },
                { "from": { "node": 12, "pin": "value" }, "to": { "node": 11, "pin": "value" } },
                { "from": { "node": 13, "pin": "value" }, "to": { "node": 12, "pin": "a" } } ] },
            { "name": "Swing",
              "nodes": [
                { "id": 1, "kind": "entry" },
                { "id": 21, "kind": "var.set", "member": "sign", "values": { "value": "Nyitva: egy nagyon hosszú felirat, amelynek a vége már nem fér ki a táblára" } },
                { "id": 22, "kind": "var.set", "member": "seen" },
                { "id": 23, "kind": "var.get", "member": "tint" },
                { "id": 24, "kind": "var.set", "member": "who" },
                { "id": 25, "kind": "self" } ],
              "links": [
                { "from": { "node": 1, "pin": "then" }, "to": { "node": 21, "pin": "in" } },
                { "from": { "node": 21, "pin": "then" }, "to": { "node": 22, "pin": "in" } },
                { "from": { "node": 23, "pin": "value" }, "to": { "node": 22, "pin": "value" } },
                { "from": { "node": 22, "pin": "then" }, "to": { "node": 24, "pin": "in" } },
                { "from": { "node": 25, "pin": "value" }, "to": { "node": 24, "pin": "value" } } ] }
          ]
        }
        """;

    public static void Run(Action<bool, string> check)
    {
        try
        {
            NotStartedByAnEditor(check);
            Watched(check);
            ListsAreShown(check);
            WaitsAreTold(check);
            WatchedInTheNextGame(check);
            StandsStill(check);
            TakesNoMemory(check);
        }
        finally
        {
            Live.IsExpected = false;
            Live.SendBy(null);
        }
    }

    /// <summary>What a frame costs in which a graph does ten thousand things: in a game that no editor started, in one whose graph nobody follows, and followed.</summary>
    public static void Bench()
    {
        const int Turns = 2000, Frames = 300;
        var marks = 0;
        try
        {
            foreach (var (what, isPlayed, isFollowed) in ((string, bool, bool)[])[("on its own", false, false), ("played by an editor", true, false), ("followed by it", true, true), ("only called back", false, true)])
            {
                Live.IsExpected = isPlayed;
                using var project = new GraphProject(""" "plugins": { "enabled": ["Graphs"] } """);
                var asset = project.Add("loop.fxgraph", Turning(Turns));
                var editor = new Editor();
                var loop = project.Put("Loop", asset);
                project.Run(2);
                if (!isPlayed && isFollowed)
                {
                    project.Graphs.Reload(loop.Graph!, GraphCompiler.Compile(GraphFile.Parse(Turning(Turns)), ApiDescription.Parse(project.Graphs.Api), watched: true).Image!);
                    loop.Instance!.Watched = true;
                    project.Graphs.Runtime.Marked += _ => marks++;
                }
                if (isPlayed && isFollowed)
                {
                    editor.Tell($$"""{ "watch": { "graph": "{{asset}}" } }""");
                    void Count(Fluxion.Graph.GraphMark mark) => marks++;
                    project.Run(1);
                    // For one frame each mark is told, only to count them.
                    (marks, loop.Instance!.Watched) = (0, true);
                    project.Graphs.Runtime.Marked += Count;
                    project.Run(1);
                    project.Graphs.Runtime.Marked -= Count;
                    loop.Instance!.Watched = false;
                }
                var took = new double[Frames];
                project.Run(Frames);
                for (var frame = 0; frame < Frames; frame++)
                {
                    var began = System.Diagnostics.Stopwatch.GetTimestamp();
                    project.Run(1);
                    took[frame] = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                }
                Array.Sort(took);
                Console.WriteLine($"a frame of {Turns} turns of a graph, {what}: {took[0]:F3} ms, median {took[Frames / 2]:F3}" + (isFollowed ? $"  ({marks} marks)" : ""));
            }
        }
        finally
        {
            Live.IsExpected = false;
            Live.SendBy(null);
        }
    }

    private static string Turning(int turns)
    {
        var graph = new GraphFile { Name = "loop" };
        graph.Variables.Add(new Variable { Name = "turns", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var entry);
        var loop = GraphGame.Node(update, "flow.for").Set("from", 0).Set("to", turns);
        update.Link(entry, "then", loop, "in");
        update.Link(loop, "body", GraphGame.Add(update, "turns", null, null, 1), "in");
        return graph.Write();
    }

    private static void NotStartedByAnEditor(Action<bool, string> check)
    {
        using var project = new GraphProject();
        project.Put("Door", project.Add("door.fxgraph", Door));
        project.Run(3);
        check(!Live.Tell(Channel, JsonElement.Parse("{}")), "a game that no editor started has nobody who would follow a graph");
    }

    /// <summary>Two games one after another on one host, as a developer's run has them: the second one's things are told too.</summary>
    private static void WatchedInTheNextGame(Action<bool, string> check)
    {
        Live.IsExpected = true;
        using var host = GraphHost.Development = new GraphHost();
        using var project = new GraphProject();
        var asset = project.Add("doors/café.fxgraph", Door);
        for (var game = 1; game <= 2; game++)
        {
            var editor = new Editor();
            var door = project.Put("Café door", asset);
            project.Run(2);
            editor.Tell($$"""{ "watch": { "graph": "{{asset}}" } }""");
            editor.Wait(project);
            check(editor.Last("things") is { } things && things.GetProperty("count").GetInt32() == 1 && editor.AllRan().Any(ran => ran.GetProperty("id").GetUInt64() == door.Entity.Id.Value),
                  $"what is watched is told of in game {game}: {editor}");
            project.End();
        }
    }

    private static void Watched(Action<bool, string> check)
    {
        Live.IsExpected = true;
        using var project = new GraphProject();
        var (asset, other) = (project.Add("doors/café.fxgraph", Door), project.Add("other.fxgraph", GraphGame.Idler()));
        var editor = new Editor();
        var (first, second) = (project.Put("Café door 1", asset), project.Put("Café door 2", asset));
        project.Put("Idler", other);
        project.Run(3);
        check(editor.Heard.Count == 0, "nothing is told before it is asked for: " + editor);

        editor.Tell($$"""{ "watch": { "graph": "{{asset}}", "world": {{second.World.Number}}, "id": {{second.Entity.Id.Value}} } }""");
        editor.Wait(project);
        var things = editor.Last("things")!.Value;
        check(things.GetProperty("graph").GetString() == asset.ToString() && things.GetProperty("count").GetInt32() == 2
              && things.GetProperty("things").EnumerateArray().Select(thing => (thing.GetProperty("name").GetString(), thing.GetProperty("id").GetUInt64())).SequenceEqual([("Café door 1", first.Entity.Id.Value), ("Café door 2", second.Entity.Id.Value)]),
              "the things that have the graph are named: " + things);
        check(editor.AllRan().All(ran => ran.GetProperty("id").GetUInt64() == second.Entity.Id.Value), "only the one that is asked for is told of");
        var swing = editor.Ran("Swing");
        var values = Values(swing);
        check(values[(21, "value", true)] is { Length: 64 } sign && sign.StartsWith("Nyitva: egy nagyon hosszú") && sign.EndsWith('…'), "a long text is cut: " + values[(21, "value", true)]);
        check(values[(22, "value", true)] == "#ff8000" && values[(24, "value", true)] == $"Café door 2 #{second.Entity.Id.Value}", "a colour as one is written, a thing by its name and number: " + swing);

        editor.Heard.Clear();
        project.Run(1);
        editor.Wait(project, frames: 5);
        var update = editor.Ran("OnUpdate");
        var (nodes, took) = (Pairs(update, "nodes"), Pairs(update, "took"));
        check(nodes[10] == nodes[11] && nodes[10] >= 5 && !nodes.ContainsKey(12) && took[0] == nodes[10] && took[1] == nodes[10] && !took.ContainsKey(2), "how often each node ran, and the wires of the run by their places: " + update);
        check(Values(update)[(11, "value", true)] == (ReadInt(second, "swings") - 1).ToString() && Values(update)[(12, "value", false)] == Values(update)[(11, "value", true)], "the last values: " + update);
        check(Values(editor.Ran("Swing")).Count == 0, "what is as it was told is not told again: " + editor.Ran("Swing"));

        editor.Heard.Clear();
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var frame = 0; frame < 30; frame++)
        {
            project.Run(1);
            Thread.Sleep(10);
        }
        // Asked with the time that went by, which is any on a computer that has much else to do.
        var (told, passed) = (editor.AllRan().Count(ran => ran.GetProperty("function").GetString() == "OnUpdate"), System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds);
        check(told >= 2 && told <= passed * 10 + 1, $"at most ten times a second: {told} in {passed:F2} s");

        editor.Tell($$"""{ "watch": { "graph": "{{asset}}" } }""");
        editor.Heard.Clear();
        editor.Wait(project);
        check(Values(editor.Ran("Swing")).Count > 0 && editor.Ran("Swing").GetProperty("world").GetInt32() == second.World.Number, "any thing with it, and all is told again to who asks again");
        editor.Heard.Clear();
        first.Entity.Despawn();
        editor.Wait(project);
        check(editor.Last("things")!.Value.GetProperty("count").GetInt32() == 1, "one that is gone is gone from the list");
        project.Graphs.Reload(project.Graphs.Load(asset), Door.Replace("\"b\": 1", "\"b\": 2"));
        editor.Heard.Clear();
        editor.Wait(project);
        var again = Values(editor.Ran("OnUpdate"));
        check(int.Parse(again[(12, "value", false)]) == int.Parse(again[(13, "value", false)]) + 2, "a graph that is read again is followed on: " + editor.Ran("OnUpdate"));

        editor.Tell("""{ "watch": {} }""");
        editor.Heard.Clear();
        editor.Wait(project);
        check(editor.Heard.Count == 0, "nobody is followed any more: " + editor);
    }

    /// <summary>Where the calls of whom is followed wait is told each time that it is elsewhere, and at once to who begins to follow in the middle of it.</summary>
    private static void WaitsAreTold(Action<bool, string> check)
    {
        const double Seconds = 1;
        Live.IsExpected = true;
        using var project = new GraphProject();
        var graph = new GraphFile { Name = "sleeps" };
        var rest = new Function { Name = "Rest" };
        graph.Functions.Add(rest);
        var began = rest.Add("entry");
        var wait = GraphGame.Node(rest, "flow.wait").Set("seconds", Seconds);
        rest.Link(began, "then", wait, "in");
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var call = GraphGame.Node(start, "graph.call", "Rest");
        start.Link(entry, "then", call, "in");
        var asset = project.Add("sleeps.fxgraph", graph.Write());
        var editor = new Editor();
        project.Put("Sleeper", asset);
        project.Run(3);
        editor.Tell($$"""{ "watch": { "graph": "{{asset}}" } }""");
        editor.Wait(project);
        check(WaitsIn(editor) == $"OnStart {call.Id}, Rest {wait.Id}", "where it waits, and what called that: " + editor);
        editor.Heard.Clear();
        editor.Wait(project);
        check(WaitsIn(editor) is null, "it is not told again: " + editor);
        editor.Wait(project, frames: (int)(Seconds / GraphProject.FrameSeconds));
        check(WaitsIn(editor) == "", "it went on: " + editor);

        var second = project.Put("Second sleeper", asset);
        editor.Wait(project);
        check(WaitsIn(editor) == $"OnStart {call.Id}, Rest {wait.Id}", "another that waits: " + editor);
        second.Entity.Despawn();
        editor.Wait(project);
        check(WaitsIn(editor) == "", "one that is gone waits no longer: " + editor);

        static string? WaitsIn(Editor editor) => editor.Last("waits") is { } told
            ? string.Join(", ", told.GetProperty("waits").GetProperty("at").EnumerateArray().Select(at => $"{at[0].GetString()} {at[1].GetUInt32()}").Order(StringComparer.Ordinal)) : null;
    }

    /// <summary>A list is told of by how many there are and the first of them, again each time it holds something else.</summary>
    private static void ListsAreShown(Action<bool, string> check)
    {
        Live.IsExpected = true;
        using var project = new GraphProject();
        var graph = new GraphFile { Name = "keeps" };
        var update = GraphGame.Hook(graph, "OnUpdate", out var last);
        foreach (var (name, type) in ((string, string)[])[("numbers", "NumberList"), ("things", "ThingList"), ("texts", "TextList")])
        {
            graph.Variables.Add(new Variable { Name = name, Type = type });
            var add = GraphGame.Node(update, "call", type + ".add");
            add.Id = (uint)graph.Variables.Count;
            update.Link(GraphGame.Node(update, "var.get", name), "value", add, "list");
            if (name == "things") update.Link(GraphGame.Node(update, "self"), "value", add, "item");
            else add.Set("item", name == "numbers" ? 2.5 : "egy szó");
            update.Link(last, "then", add, "in");
            last = add;
        }
        var asset = project.Add("keeps.fxgraph", graph.Write());
        var editor = new Editor();
        var keeps = project.Put("Keeper", asset);
        project.Run(3);
        editor.Tell($$"""{ "watch": { "graph": "{{asset}}" } }""");
        editor.Wait(project);
        check(editor.AllRan().Any(), "a graph with lists runs: " + string.Join("; ", project.Graphs.Host.Diagnostics(keeps.Graph!.Module).Select(said => said.Message)));
        var values = Values(editor.Ran("OnUpdate"));
        check(values[(1, "list", true)] == "3: 2.5, 2.5, 2.5" && values[(3, "list", true)] == "3: egy szó, egy szó, egy szó"
              && values[(2, "list", true)].StartsWith($"3: Keeper #{keeps.Entity.Id.Value}, Keeper"), "a list is told of by how many there are, and the first: " + editor.Ran("OnUpdate"));
        editor.Wait(project, frames: 40);
        values = Values(editor.Ran("OnUpdate"));
        check(values[(1, "list", true)] is { Length: 64 } many && many.StartsWith("44: 2.5, ") && many.EndsWith('…'), "and again as it holds more: " + values[(1, "list", true)]);
        editor.Tell("""{ "watch": {} }""");
    }

    private static void StandsStill(Action<bool, string> check)
    {
        Live.IsExpected = true;
        using var project = new GraphProject();
        var asset = project.Add("door.fxgraph", Door);
        var editor = new Editor();
        string Stop(string function, uint node) => $$"""{ "stops": [ { "graph": "{{asset}}", "function": "{{function}}", "node": {{node}} } ] }""";
        _ = project.Game;
        // Before there is a thing that has it.
        editor.Tell(Stop("OnStart", 31));
        editor.Goes = _ => "next";
        var door = project.Put("Door", asset);
        project.Game.StandingStill += editor.LetGo;
        project.Run(1);
        check(editor.Held.Count == 1, "the game stands still at a node: " + editor);
        var atWait = editor.Held[0];
        check(At(atWait) == ("OnStart", 31) && atWait.GetProperty("name").GetString() == "Door" && atWait.GetProperty("graph").GetString() == asset.ToString(), "which is the one that was named: " + atWait);
        check(atWait.GetProperty("variables").GetProperty("tint").GetString() == "#ff8000" && atWait.GetProperty("variables").GetProperty("swings").GetString() == "0"
              && atWait.GetProperty("variables").GetProperty("is open").GetString() == "false" && Values(atWait)[(31, "seconds", true)] == "0.05", "its variables and values are told: " + atWait);
        check(editor.Heard[^1].TryGetProperty("goes", out _), "and that it goes on");
        project.Run(2);
        check(editor.Held.Count == 1, "what it is not in does not have it stand");
        project.Run(3);
        check(editor.Held is [_, { } after] && At(after) == ("OnStart", 32) && after.GetProperty("variables").GetProperty("swings").GetString() == "3", "the next node is the one after the wait: " + editor);

        editor.Held.Clear();
        editor.Tell(Stop("OnUpdate", 10));
        string[] ways = ["into", "next", "next", "out", "next"];
        editor.Goes = _ => ways[Math.Min(editor.Held.Count, ways.Length) - 1];
        project.Run(1);
        check(editor.Held.Select(At).SequenceEqual([("OnUpdate", 10u), ("Swing", 1u), ("Swing", 21u), ("Swing", 22u), ("OnUpdate", 11u)]), "into a function, along it and out of it: " + string.Join(", ", editor.Held.Select(At)));
        var inSwing = editor.Held[3];
        check(string.Join(" ", inSwing.GetProperty("calls").EnumerateArray()) == """["Swing",22] ["OnUpdate",10]""", "who called whom: " + inSwing.GetProperty("calls"));
        check(Values(inSwing).ContainsKey((21, "value", true)) && Values(inSwing)[(22, "value", true)] == "#ff8000", "all values of the function so far: " + inSwing.GetProperty("values"));

        // Its stop is taken away while it stands there, and it goes on to the next node.
        editor.Held.Clear();
        editor.Tell(Stop("Swing", 21));
        editor.Goes = _ =>
        {
            if (editor.Held.Count > 1) return "on";
            editor.Tell("""{ "stops": [] }""");
            return "next";
        };
        project.Run(2);
        check(editor.Held.Count == 2 && At(editor.Held[1]) == ("Swing", 22) && Values(editor.Held[1]).ContainsKey((21, "value", true)), "a call from whose node the stop was taken goes on from it, and its values are there: " + editor);

        editor.Held.Clear();
        editor.Tell("""{ "stops": [] }""");
        project.Run(2);
        check(editor.Held.Count == 0, "without a stop it runs on, and the next node of a call that is over is none of the next call's");

        // Held by nobody: the editor is gone while it stands.
        editor.Tell(Stop("Swing", 24));
        var swings = ReadInt(door, "swings");
        editor.Goes = _ =>
        {
            Live.SendBy(null);
            return null;
        };
        project.Run(3);
        check(editor.Held.Count == 1 && ReadInt(door, "swings") == swings + 3, "an editor that is gone lets it go on, and its stops go with it");

        editor.Hear();
        editor.Tell(Stop("Swing", 24));
        editor.Goes = _ =>
        {
            project.Game.RequestQuit();
            return null;
        };
        project.Run(1);
        check(editor.Held.Count == 2 && project.Game.QuitRequested, "one that is to end does so");
    }

    private static void TakesNoMemory(Action<bool, string> check)
    {
        Live.IsExpected = true;
        using var project = new GraphProject();
        var asset = project.Add("door.fxgraph", Door);
        for (var door = 0; door < 20; door++) project.Put("Door " + door, asset);
        var (written, times) = (new ArrayBufferWriter<byte>(1 << 16), 0);
        using var json = new Utf8JsonWriter(written);
        Live.SendBy((_, members) =>
        {
            written.ResetWrittenCount();
            json.Reset();
            json.WriteStartObject();
            members?.Invoke(json);
            json.WriteEndObject();
            json.Flush();
            times++;
        });
        Live.Tell(Channel, JsonElement.Parse($$"""{ "watch": { "graph": "{{asset}}" } }"""));
        long Taken()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 40; frame++)
            {
                project.Run(1);
                Thread.Sleep(5);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Taken();
        // What each frame takes is taken every time; what comes once, as of a path that a slow frame is the first to go, is not asked for.
        var taken = long.MaxValue;
        for (var round = 0; round < 3 && taken > 0; round++)
        {
            times = 0;
            taken = Math.Min(taken, Taken());
        }
        check(times >= 4 && taken == 0, $"what is told of running graphs takes no memory: {taken} bytes in 40 frames, told {times} times");
    }

    private static (string?, uint) At(JsonElement held) => (held.GetProperty("function").GetString(), held.GetProperty("node").GetUInt32());

    private static unsafe int ReadInt(GraphScript on, string name) => *(int*)on.Instance!.Variable(name)!.Value.Address;

    private static Dictionary<(uint, string, bool), string> Values(JsonElement from) =>
        from.GetProperty("values").EnumerateArray().ToDictionary(value => (value[0].GetUInt32(), value[1].GetString()!, value[2].GetBoolean()), value => value[3].GetString()!);

    private static Dictionary<uint, int> Pairs(JsonElement from, string name) => from.GetProperty(name).EnumerateArray().ToDictionary(pair => pair[0].GetUInt32(), pair => pair[1].GetInt32());

    /// <summary>What an editor does, without the wire between: it hears the game, and lets it go on where it stands.</summary>
    private sealed class Editor
    {
        public Editor() => Hear();

        public List<JsonElement> Heard { get; } = [];
        /// <summary>Each time the game stood still.</summary>
        public List<JsonElement> Held { get; } = [];
        /// <summary>How it is to go on; null where nothing is said.</summary>
        public Func<JsonElement, string?> Goes { get; set; } = _ => "on";

        public void Hear() => Live.SendBy((name, members) =>
        {
            var written = new ArrayBufferWriter<byte>();
            using var json = new Utf8JsonWriter(written);
            json.WriteStartObject();
            members?.Invoke(json);
            json.WriteEndObject();
            json.Flush();
            var message = JsonElement.Parse(written.WrittenSpan);
            Heard.Add(message);
            if (message.TryGetProperty("held", out var held)) Held.Add(held);
        });

        public void Tell(string message)
        {
            if (!Live.Tell(Channel, JsonElement.Parse(message))) throw new InvalidOperationException("nobody hears " + message);
        }

        public void LetGo()
        {
            if (Goes(Held[^1]) is { } how) Tell($$"""{ "go": "{{how}}" }""");
        }

        /// <summary>Until what is new was told.</summary>
        public void Wait(GraphProject project, int frames = 1)
        {
            project.Run(frames);
            Thread.Sleep(110);
            project.Run(1);
        }

        public JsonElement? Last(string kind) => Heard.FindLast(message => message.TryGetProperty(kind, out _)) is { ValueKind: JsonValueKind.Object } found ? found : null;
        public IEnumerable<JsonElement> AllRan() => Heard.Where(message => message.TryGetProperty("ran", out _)).Select(message => message.GetProperty("ran"));
        public JsonElement Ran(string function) => AllRan().Last(ran => ran.GetProperty("function").GetString() == function);
        public override string ToString() => string.Join('\n', Heard);
    }
}

/// <summary>Has the graphs of this program know what a colour is.</summary>
public static class Paints
{
    [Fluxion.Core.Scripting.ScriptApi] public static Color Orange(float light) => new(light, light / 2, 0);
}
