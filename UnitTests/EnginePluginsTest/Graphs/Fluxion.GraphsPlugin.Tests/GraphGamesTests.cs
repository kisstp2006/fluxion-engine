// SPDX-License-Identifier: MIT OR Apache-2.0
// What games do with graphs beyond one on a thing: many of one, things that end themselves, scenes that change, two games in one program,
// files that are broken before anything started, and none at all.
using System.Diagnostics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Platform;
using Fluxion.Plugins.Graphs;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>Ends its own thing, as a graph's call has it do.</summary>
public sealed class Fuse : Script
{
    [Connectable] public void Blow() => Entity.Despawn();
}

internal static unsafe class GraphGamesTests
{
    private const string Fuses = "Fluxion.GraphsPlugin.Tests.Fuse", Bells = "Fluxion.GraphsPlugin.Tests.Bell";
    private const int Many = 200;

    public static void Run(Action<bool, string> check)
    {
        var failed = new List<string>();
        void Collect(bool condition, string what)
        {
            if (condition) check(true, what);
            else failed.Add(what);
        }
        foreach (var test in (Action<Action<bool, string>>[])[PlacedManyTimes, EndsItsOwnThing, SceneChanges, TwoGames, BrokenAtTheStart, WithoutThePlugin, WithoutGraphs])
        {
            try
            {
                test(Collect);
            }
            catch (Exception failure)
            {
                failed.Add($"{test.Method.Name}: {failure.GetType().Name}: {failure.Message}{failure.StackTrace}");
            }
        }
        check(failed.Count == 0, string.Join("\n  ", failed));
    }

    private sealed class Errors : LogWriter, IDisposable
    {
        private readonly List<string> _said = [];

        public Errors() => Log.AddWriter(this);

        public override void Write(in LogEntry entry)
        {
            if (entry.Level <= LogLevel.Warning) lock (_said) _said.Add(entry.Text);
        }

        /// <summary>What was said since this was asked last.</summary>
        public string[] Take()
        {
            lock (_said)
            {
                string[] said = [.. _said];
                _said.Clear();
                return said;
            }
        }

        public void Dispose() => Log.RemoveWriter(this);
    }

    private static T Read<T>(GraphScript script, string name) where T : unmanaged => *(T*)script.Instance!.Variable(name)!.Value.Address;

    private static GameWorld WorldOf(GraphProject project) => project.Game.State!.World;

    /// <summary>A graph's hook of <paramref name="nodes"/>, one after the other.</summary>
    private static string InTurn(string hook, params (string Kind, string Member, (string Pin, double Value)[] Values)[] nodes)
    {
        var graph = new GraphFile { Name = "in turn" };
        graph.Variables.Add(new Variable { Name = "over", Type = "bool" });
        var function = GraphGame.Hook(graph, hook, out var last);
        foreach (var (kind, member, values) in nodes)
        {
            var node = GraphGame.Node(function, kind, member);
            foreach (var (pin, value) in values) node.Set(pin, value);
            if (kind == "call") function.Link(GraphGame.Node(function, "self"), "value", node, "self");
            if (kind == "var.set") node.Set("value", true);
            function.Link(last, "then", node, "in");
            last = node;
        }
        return graph.Write();
    }

    private static readonly (string, string, (string, double)[]) Over = ("var.set", "over", []);

    // ---- Many of one

    private static void PlacedManyTimes(Action<bool, string> check)
    {
        using var project = new GraphProject();
        using var errors = new Errors();
        var graph = new GraphFile { Name = "lamp" };
        graph.Variables.Add(new Variable { Name = "by", Type = "int", Default = 1, Exported = true });
        graph.Variables.Add(new Variable { Name = "turns", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var entry);
        update.Link(entry, "then", GraphGame.Add(update, "turns", GraphGame.Node(update, "var.get", "by"), "value", null), "in");
        var asset = project.Add("lamps/lamp.fxgraph", graph.Write());
        File.WriteAllText(project.PathOf("lamps/lamp.json"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Lamp", "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{asset}}" } ] } ] }
            """);
        var placed = Enumerable.Range(0, Many).Select(at => $$"""{ "uuid": "{{Guid.NewGuid()}}", "name": "Lamp {{at}}", "instance": "res://lamps/lamp.json"{{(at % 2 == 0 ? "" : """, "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "by": 3 } ]""")}} }""");
        File.WriteAllText(project.PathOf("street.json"), $$"""{ "fluxion_scene": 3, "entities": [ {{string.Join(", ", placed)}} ] }""");

        project.Game.State!.LoadScene("res://street.json");
        var started = Stopwatch.GetTimestamp();
        project.Run(1);
        var took = Stopwatch.GetElapsedTime(started);
        project.Run(9);
        var lamps = new List<GraphScript>();
        foreach (var root in WorldOf(project).Roots) lamps.AddRange(root.Scripts.OfType<GraphScript>());
        check(lamps.Count == Many && lamps.All(lamp => lamp.Graph == lamps[0].Graph), $"a graph of a thing that is placed {Many} times is read once: {lamps.Count}");
        var turns = lamps.Select(lamp => Read<int>(lamp, "turns")).ToArray();
        check(turns.Count(count => count == 10) == Many / 2 && turns.Count(count => count == 30) == Many / 2, $"each with values of its own: {string.Join(' ', turns.Distinct())}");
        check(took.TotalMilliseconds < 500, $"their first frame takes {took.TotalMilliseconds:0} ms");

        lamps[0].Entity.Despawn();
        project.Run(1);
        check(project.Graphs.Reload(lamps[1].Graph!, graph.Write().Replace("math.add", "math.sub", StringComparison.Ordinal)), "all of them take the newer code at once: " + string.Join('\n', errors.Take()));
        var before = lamps.Skip(1).Select(lamp => Read<int>(lamp, "turns")).ToArray();
        project.Run(1);
        check(lamps.Skip(1).Select((lamp, at) => before[at] - Read<int>(lamp, "turns") == ((at + 1) % 2 == 0 ? 1 : 3)).All(goes => goes), "and go on with what they had");
        check(errors.Take() is { Length: 0 }, "with nothing to say");
    }

    // ---- Gone in the middle

    private static void EndsItsOwnThing(Action<bool, string> check)
    {
        using var project = new GraphProject();
        using var errors = new Errors();
        var whole = project.Add("next.fxgraph", GraphFilesTests.Counting(1));
        var fuses = ((string When, string Graph)[])[
            ("as it starts", InTurn("OnStart", ("call", $"{Fuses}.Blow", []), Over)),
            ("as it starts, and it would wait", InTurn("OnStart", ("call", $"{Fuses}.Blow", []), ("flow.wait", "", [("seconds", 0.01)]), Over)),
            ("in a frame", InTurn("OnUpdate", ("call", $"{Fuses}.Blow", []), Over)),
            ("in a fixed step", InTurn("OnFixedUpdate", ("call", $"{Fuses}.Blow", []), Over)),
            ("after a wait", InTurn("OnStart", ("flow.wait", "", [("seconds", 0.03)]), ("call", $"{Fuses}.Blow", []), Over)),
            ("after a wait, and it would wait again", InTurn("OnStart", ("flow.next_frame", "", []), ("call", $"{Fuses}.Blow", []), ("flow.next_frame", "", []), Over))];
        foreach (var (when, asset) in fuses.Select(fuse => (fuse.When, project.Add($"fuses/{fuse.When}.fxgraph", fuse.Graph))).ToArray())
        {
            var script = project.Put("fuse", asset);
            script.Entity.AddScript(new Fuse());
            var next = project.Put("the next", whole);
            var entity = script.Entity;
            project.Run(20);
            var said = errors.Take();
            check(!WorldOf(project).Entities.IsAlive(entity.Id) && script.Instance is null && said.Length == 0, $"a graph may end its own thing {when}: {string.Join('\n', said)}");
            check(project.Graphs.Runtime.Waiting == 0 && Read<int>(next, "turns") >= 19, $"and nothing of it is left, {when}: {project.Graphs.Runtime.Waiting} wait, the next one ran {Read<int>(next, "turns")} times");
            next.Entity.Despawn();
        }
    }

    // ---- Another scene

    private static void SceneChanges(Action<bool, string> check)
    {
        using var project = new GraphProject();
        using var errors = new Errors();
        AssetId[] waiting = [
            project.Add("seconds.fxgraph", InTurn("OnStart", ("flow.wait", "", [("seconds", 0.2)]), Over)),
            project.Add("task.fxgraph", InTurn("OnStart", ("call", $"{Bells}.RingLater", [("times", 1), ("seconds", 0.2)]), Over)),
            project.Add("fails.fxgraph", InTurn("OnStart", ("call", $"{Bells}.Crack", [("seconds", 0.2)]), Over))];
        var old = new List<GraphScript>();
        foreach (var asset in waiting)
        {
            old.Add(project.Put("waits", asset));
            old[^1].Entity.AddScript(new Bell());
        }
        project.Run(3);
        check(project.Graphs.Runtime.Waiting == 3, $"three wait: {project.Graphs.Runtime.Waiting}, {string.Join('\n', errors.Take())}");
        project.Game.SetState(new Another());
        check(project.Graphs.Runtime.Waiting == 0 && old.All(script => script.Instance is null), $"what waited in a scene that is left is over: {project.Graphs.Runtime.Waiting}");
        var anew = project.Put("waits", waiting[0]);
        project.Run(5);
        var early = Read<bool>(anew, "over");
        project.Run(20);
        check(!early && Read<bool>(anew, "over") && errors.Take() is { Length: 0 }, "and its graphs begin anew in the next");
    }

    private sealed class Another : GameState;

    // ---- Two in one program, as an editor's preview beside another

    private static void TwoGames(Action<bool, string> check)
    {
        using GraphProject one = new(), other = new();
        using var errors = new Errors();
        GraphProject[] both = [one, other];
        var scripts = new List<GraphScript>();
        foreach (var project in both)
        {
            var rings = project.Add("rings.fxgraph", InTurn("OnStart", ("call", $"{Bells}.RingLater", [("times", 1), ("seconds", 0.1)]), Over));
            var waits = project.Add("waits.fxgraph", InTurn("OnStart", ("flow.wait", "", [("seconds", 0.1)]), Over));
            scripts.AddRange(project.Put("rings", rings), project.Put("waits", waits));
            scripts[^2].Entity.AddScript(new Bell());
        }
        for (var frame = 0; frame < 4; frame++)
            foreach (var project in both) project.Run(1);
        check(one.Graphs != other.Graphs && one.Graphs.Runtime.Waiting == 2 && other.Graphs.Runtime.Waiting == 2, $"two games in one program have graphs of their own: {one.Graphs.Runtime.Waiting}, {other.Graphs.Runtime.Waiting}, {string.Join('\n', errors.Take())}");
        one.Run(10);
        check(Read<bool>(scripts[0], "over") && Read<bool>(scripts[1], "over") && !Read<bool>(scripts[2], "over") && !Read<bool>(scripts[3], "over"), "and each goes on by itself");
        one.Dispose();
        other.Run(10);
        check(Read<bool>(scripts[2], "over") && Read<bool>(scripts[3], "over") && errors.Take() is { Length: 0 }, "also once the other one has ended");
    }

    // ---- Broken before it began

    private static void BrokenAtTheStart(Action<bool, string> check)
    {
        var whole = GraphFilesTests.Counting(1);
        using var project = new GraphProject();
        using var errors = new Errors();
        var good = project.Add("next.fxgraph", whole);
        var files = ((string What, string Text)[])[("no graph's text", "{ half a file"), ("an empty file", ""), ("a graph with a problem", GraphFilesTests.Counting(1, "gone")), ("one of a copy for players, cut short", "FXGB\u0001\u0002"), ("no file", "")];
        foreach (var (what, file, asset) in files.Select(file => (file.What, $"graphs/{file.What}.fxgraph", project.Add($"graphs/{file.What}.fxgraph", file.Text))).ToArray())
        {
            // Known as the game began, and gone since.
            if (what == "no file") File.Delete(project.PathOf(file));
            var broken = project.Put("broken", asset);
            var next = project.Put("the next", good);
            project.Run(3);
            var said = errors.Take();
            check(said.Length == 1 && said[0].Contains(file, StringComparison.Ordinal), $"{what} is said once, with its path:\n    {string.Join("\n    ", said)}");
            check(Read<int>(next, "turns") == 3, $"and all else goes on beside {what}: {Read<int>(next, "turns")}");

            File.WriteAllText(project.PathOf(file), whole);
            var outcome = project.Game.Resources.Reload(["res://" + file]);
            for (var frame = 0; !outcome.IsDone && frame < 2000; frame++)
            {
                project.Run(1);
                Thread.Sleep(1);
            }
            project.Run(2);
            check(broken.Instance is not null && Read<int>(broken, "turns") >= 2, $"{what} runs once it is mended: {string.Join('\n', errors.Take())}");
            broken.Entity.Despawn();
            next.Entity.Despawn();
        }
    }

    private static void WithoutThePlugin(Action<bool, string> check)
    {
        using var project = new GraphProject(""" "plugins": { "enabled": [] } """);
        using var errors = new Errors();
        project.Put("alone", project.Add("alone.fxgraph", GraphFilesTests.Counting(1)));
        project.Run(3);
        var said = errors.Take();
        check(said.Length == 1 && said[0].Contains("Graphs", StringComparison.Ordinal) && said[0].Contains("plugin", StringComparison.Ordinal), "a graph in a game that has the plugin off says what is lacking: " + string.Join('\n', said));
    }

    // ---- None at all

    public const string PlayArgument = "play-with";

    private static void WithoutGraphs(Action<bool, string> check)
    {
        static string TakenIn(int graphs)
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!, [PlayArgument, graphs.ToString()]) { RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            using var game = Process.Start(start)!;
            var said = game.StandardOutput.ReadToEnd().Trim().Split('\n')[^1];
            game.WaitForExit();
            return said;
        }
        var none = TakenIn(0);
        check(none == "nothing", "a game without a graph takes in nothing of what runs them: " + none);
        var one = TakenIn(1);
        check(one.Contains("fluxion_graph"), "one that has a graph is ready before that begins: " + one);
    }

    /// <summary>A game with the plugin on and so many graphs in its folder, none of which begins, in a program of its own: says what of the graphs' it has taken
    /// in by its tenth frame.</summary>
    public static void PlayWith(int graphs)
    {
        using var project = new GraphProject();
        for (var graph = 0; graph < graphs; graph++) project.Add($"graphs/{graph}.fxgraph", GraphGame.Idler());
        project.Run(10);
        string[] natives = [.. from ProcessModule module in Process.GetCurrentProcess().Modules where module.ModuleName.StartsWith("fluxion_graph", StringComparison.OrdinalIgnoreCase) || module.ModuleName.StartsWith("fluxion_scripting", StringComparison.OrdinalIgnoreCase) select module.ModuleName];
        string[] managed = [.. from assembly in AppDomain.CurrentDomain.GetAssemblies() let name = assembly.GetName().Name where name is "Fluxion.Graph" or "Fluxion.Scripting" or "Fluxion.Graph.Compiler" select name + ".dll"];
        // By its name, as its type would bring in what is asked after.
        string[] systems = [.. from system in WorldOf(project).Schedule.SystemsIn(Phase.Update) let name = system.GetType().Name where name.StartsWith("Graph", StringComparison.Ordinal) select name];
        string[] all = [.. natives, .. managed, .. systems];
        Console.WriteLine(all.Length == 0 ? "nothing" : string.Join(", ", all));
    }
}
