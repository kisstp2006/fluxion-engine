// SPDX-License-Identifier: MIT OR Apache-2.0
// Graphs in worlds: whose time their waits count, when they stand still, what
// ends a loop that would not end, what they hear and what is said of them.
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.GraphsPlugin.Tests;

using Graph = Fluxion.Plugins.Scripting.Graph;

internal static unsafe class GraphWorldTests
{
    private const float FrameSeconds = 1f / 60;
    private const double WaitSeconds = 0.5;
    private const int WaitFrames = 30;

    /// <summary>Runs all of them, and says what failed together rather than the first alone.</summary>
    public static void Run(Action<bool, string> check)
    {
        var failed = new List<string>();
        void Collect(bool condition, string what)
        {
            if (condition) check(true, what);
            else failed.Add(what);
        }
        TwoWorlds(Collect);
        FramesOfAWait(Collect);
        StandsStill(Collect);
        PauseMenu(Collect);
        EveryFewSeconds(Collect);
        EndlessLoop(Collect);
        WaitsForAMessage(Collect);
        AsksWhatIsThere(Collect);
        KeepsToItself(Collect);
        AllocatesNothing(Collect);
        TimeOfItsOwn(Collect, somebodyWaits: false);
        TimeOfItsOwn(Collect, somebodyWaits: true);
        check(failed.Count == 0, string.Join("\n  ", failed));
    }

    private static GameWorld World(GraphHost scripting)
    {
        var world = new GameWorld(new FrameTime(FrameSeconds));
        world.AddSystem(new FrameTimers());
        scripting.Graphs.Attach(world);
        return world;
    }

    private static void Step(GameWorld world, int frames)
    {
        for (var frame = 0; frame < frames; frame++) world.Step();
    }

    /// <summary>What is done every three seconds, in a game with a pause: the time that a graph counts by passes as it does for its waits, for a door that stands still in the pause and for a
    /// menu that does not, whether or not anything waits meanwhile.</summary>
    private static void TimeOfItsOwn(Action<bool, string> check, bool somebodyWaits)
    {
        const int Second = 60;
        using var scripting = new GraphHost();
        using var world = World(scripting);
        if (somebodyWaits) world.Spawn().AddGraph(scripting.Graphs.Load("res://waiter.fxgraph", Waiter(1000)));
        var graph = new GraphFile { Name = "ringer" };
        graph.Variables.Add(new Variable { Name = "rings", Type = "int" });
        graph.Variables.Add(new Variable { Name = "waited", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var every = GraphGame.Node(update, "flow.every").Set("seconds", 3.0);
        update.Link(frame, "then", every, "in");
        update.Link(every, "then", GraphGame.Add(update, "rings", null, null, 1), "in");
        var ringer = scripting.Graphs.Load("res://ringer.fxgraph", graph.Write());
        GraphScript Ringer(PauseBehavior pause)
        {
            var script = world.Spawn().AddGraph(ringer);
            script.Pause = pause;
            return script;
        }
        var (door, clock, menu, lamp) = (Ringer(PauseBehavior.Pausable), Ringer(PauseBehavior.Always), Ringer(PauseBehavior.WhenPaused), Ringer(PauseBehavior.Pausable));
        string Rings() => $"{Read<int>(door, "rings")}, {Read<int>(clock, "rings")}, {(menu.Instance is null ? 0 : Read<int>(menu, "rings"))}, {Read<int>(lamp, "rings")}";
        void After(int seconds, string rings, string what)
        {
            Step(world, seconds * Second);
            check(Rings() == rings, $"{what}{(somebodyWaits ? ", as somebody waits" : "")}: {Rings()} and not {rings}");
        }

        // A few frames past the full second, so that no rounding of a frame's time is seen.
        Step(world, 5);
        After(1, "1, 1, 0, 1", "each rings as it begins");
        world.Paused = true;
        After(10, "1, 4, 4, 1", "in ten seconds of a pause what goes on rings each third, and a door does not");
        world.Paused = false;
        After(1, "1, 5, 4, 1", "the door has not come nearer to its next");
        After(1, "2, 5, 4, 2", "which comes when its rest has passed");
        // One that is switched off, itself or with its thing, stands still too.
        lamp.Enabled = false;
        var leaf = door.Entity;
        leaf.Enabled = false;
        After(20, "2, 12, 4, 2", "nothing rings that is switched off");
        (lamp.Enabled, leaf.Enabled) = (true, true);
        After(2, "2, 12, 4, 2", "nor is it nearer when it is on again");
        After(1, "3, 13, 4, 3", "until its rest has passed");
        // Another way to stand in a pause, and time goes on from where it was.
        menu.Pause = PauseBehavior.Always;
        door.Pause = PauseBehavior.WhenPaused;
        After(1, "3, 13, 4, 3", "one that runs outside of a pause from now on goes on with what was left of its second");
        After(2, "3, 14, 5, 4", "and rings then, and one that does no more stands");
        world.Time.Scale = 0.5f;
        After(3, "3, 14, 5, 4", "and each is slower where the game is");
    }

    private static T Read<T>(GraphScript script, string name) where T : unmanaged => *(T*)script.Instance!.Variable(name)!.Value.Address;

    private static string Said(GraphHost scripting, Graph graph) =>
        string.Join("; ", scripting.Host.Diagnostics(graph.Module).Select(said => $"{said.Severity} at {said.Line}: {said.Message}"));

    /// <summary>Counts <c>steps</c> after each of two waits its <c>OnStart</c> begins one after the other.</summary>
    private static string Waiter(double seconds)
    {
        var graph = new GraphFile { Name = "waiter" };
        graph.Variables.Add(new Variable { Name = "steps", Type = "int" });
        var start = GraphGame.Hook(graph, "OnStart", out var last);
        for (var wait = 0; wait < 2; wait++)
        {
            var waiting = GraphGame.Node(start, "flow.wait").Set("seconds", seconds);
            start.Link(last, "then", waiting, "in");
            last = GraphGame.Add(start, "steps", null, null, 1);
            start.Link(waiting, "then", last, "in");
        }
        return graph.Write();
    }

    private static void TwoWorlds(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var one = World(scripting);
        using var other = World(scripting);
        var waiter = scripting.Graphs.Load("res://waiter.fxgraph", Waiter(WaitSeconds));
        GraphScript first = one.Spawn().AddGraph(waiter), second = other.Spawn().AddGraph(waiter);
        for (var frame = 0; frame < WaitFrames - 5; frame++) { one.Step(); other.Step(); }
        check(Read<int>(first, "steps") == 0 && Read<int>(second, "steps") == 0, $"of two worlds each counts its graphs' waits by its own time: {Read<int>(first, "steps")}, {Read<int>(second, "steps")}");
        Step(one, 10);
        check(Read<int>(first, "steps") == 1 && Read<int>(second, "steps") == 0, "and the one that goes on brings back its own alone");

        var entityOf = scripting.Graphs.Load("res://named.fxgraph", NamedAfterAWait(ApiDescription.Parse(scripting.Graphs.Api)));
        var lamp = one.Spawn();
        lamp.Name = "Lamp";
        for (var many = 0; many < 5; many++) other.Spawn().Name = "Another";
        var naming = lamp.AddGraph(entityOf);
        for (var frame = 0; frame < 5; frame++) { other.Step(); one.Step(); }
        check(((Fluxion.Reflect.ReflectStr*)naming.Instance!.Variable("called")!.Value.Address)->ToString() == "Lamp", "what follows a wait finds its entity in its own world: " + Said(scripting, entityOf));
    }

    private static string NamedAfterAWait(ApiDescription api)
    {
        var graph = new GraphFile { Name = "named" };
        graph.Variables.Add(new Variable { Name = "called", Type = api.Types.Values.First(type => type.Kind == TypeKind.String).Name });
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var wait = GraphGame.Node(start, "flow.next_frame");
        start.Link(entry, "then", wait, "in");
        var name = GraphGame.Node(start, "call", "Entity.Name");
        start.Link(GraphGame.Node(start, "self"), "value", name, "self");
        var called = GraphGame.Node(start, "var.set", "called");
        start.Link(name, "value", called, "value");
        start.Link(wait, "then", called, "in");
        return graph.Write();
    }

    private static void FramesOfAWait(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var waiter = scripting.Graphs.Load("res://waiter.fxgraph", Waiter(0));
        var script = world.Spawn().AddGraph(waiter);
        world.Step();
        var began = Read<int>(script, "steps");
        world.Step();
        var next = Read<int>(script, "steps");
        world.Step();
        check((began, next, Read<int>(script, "steps")) == (0, 1, 2), $"a wait of nought comes back in the next frame, as a C# script's does: {began}, {next}, {Read<int>(script, "steps")}");
    }

    private static void StandsStill(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        var waiter = scripting.Graphs.Load("res://waiter.fxgraph", Waiter(WaitSeconds));
        foreach (var (what, set) in new (string, Action<GraphScript, bool>)[]
                 {
                     ("switched off", (script, still) => script.Enabled = !still),
                     ("whose entity is not active", (script, still) => { var entity = script.Entity; entity.Enabled = !still; }),
                     ("in a world that is paused", (script, still) => script.World.Paused = still),
                 })
        {
            using var world = World(scripting);
            var script = world.Spawn().AddGraph(waiter);
            Step(world, WaitFrames / 2);
            set(script, true);
            Step(world, 2 * WaitFrames);
            var still = Read<int>(script, "steps");
            set(script, false);
            Step(world, WaitFrames / 2 - 2);
            var early = Read<int>(script, "steps");
            Step(world, 5);
            check((still, early, Read<int>(script, "steps")) == (0, 0, 1), $"the waits of a graph {what} stand still, and then go on where they were: {still}, {early}, {Read<int>(script, "steps")}");
        }
    }

    private static void PauseMenu(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var waiter = scripting.Graphs.Load("res://waiter.fxgraph", Waiter(WaitSeconds));
        var menu = world.Spawn().AddGraph(waiter);
        menu.Pause = PauseBehavior.WhenPaused;
        world.Paused = true;
        Step(world, WaitFrames + 5);
        check(Read<int>(menu, "steps") == 1, $"a pause menu's graph waits while the world is paused: {Read<int>(menu, "steps")}");
        world.Paused = false;

        // "Every few seconds" counts the time its thing was played.
        var graph = new GraphFile { Name = "shooter" };
        graph.Variables.Add(new Variable { Name = "shots", Type = "int" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var every = GraphGame.Node(update, "flow.every").Set("seconds", 1.0);
        update.Link(frame, "then", every, "in");
        update.Link(every, "then", GraphGame.Add(update, "shots", null, null, 1), "in");
        var shooter = world.Spawn().AddGraph(scripting.Graphs.Load("res://shooter.fxgraph", graph.Write()));
        Step(world, 5);
        world.Paused = true;
        Step(world, 100);
        world.Paused = false;
        Step(world, 5);
        check(Read<int>(shooter, "shots") == 1, $"what a thing does every few seconds is not nearer after a pause: {Read<int>(shooter, "shots")}");
        Step(world, 60);
        check(Read<int>(shooter, "shots") == 2, $"and comes when its time is up, though nothing waits: {Read<int>(shooter, "shots")}");
    }

    private static void EveryFewSeconds(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        // A door that opens and shuts by turns, and is moved in all the frames between.
        var graph = new GraphFile { Name = "door" };
        foreach (var name in new[] { "opened", "shut", "moved" }) graph.Variables.Add(new Variable { Name = name, Type = "int" });
        graph.Variables.Add(new Variable { Name = "is open", Type = "bool" });
        foreach (var (name, count, isOpen) in new[] { ("Open", "opened", (bool?)true), ("Close", "shut", false), ("Swing", "moved", null) })
        {
            var function = new Function { Name = name };
            graph.Functions.Add(function);
            var entry = GraphGame.Node(function, "entry");
            var counted = GraphGame.Add(function, count, null, null, 1);
            function.Link(entry, "then", counted, "in");
            if (isOpen is { } value) function.Link(counted, "then", GraphGame.Node(function, "var.set", "is open").Set("value", value), "in");
        }
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var every = GraphGame.Node(update, "flow.every").Set("seconds", 1.0);
        var isOpenNow = GraphGame.Node(update, "flow.branch");
        update.Link(frame, "then", every, "in");
        update.Link(every, "then", isOpenNow, "in");
        update.Link(GraphGame.Node(update, "var.get", "is open"), "value", isOpenNow, "condition");
        update.Link(isOpenNow, "true", GraphGame.Node(update, "graph.call", "Close"), "in");
        update.Link(isOpenNow, "false", GraphGame.Node(update, "graph.call", "Open"), "in");
        update.Link(every, "otherwise", GraphGame.Node(update, "graph.call", "Swing"), "in");
        var loaded = scripting.Graphs.Load("res://door.fxgraph", graph.Write());
        check(loaded.HasCode, "the door runs: " + Said(scripting, loaded));
        var door = world.Spawn().AddGraph(loaded);
        const int Seconds = 5, FramesOfASecond = 60;
        Step(world, Seconds * FramesOfASecond - FramesOfASecond / 2);
        var did = (Read<int>(door, "opened"), Read<int>(door, "shut"), Read<int>(door, "moved"));
        check(did == (3, 2, Seconds * FramesOfASecond - FramesOfASecond / 2 - 5), $"each second it opens or shuts: {did}");
    }

    private static void EndlessLoop(
Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var graph = new GraphFile { Name = "endless" };
        var update = GraphGame.Hook(graph, "OnUpdate", out var entry);
        var loop = GraphGame.Node(update, "flow.while").Set("condition", true);
        update.Link(entry, "then", loop, "in");
        var endless = scripting.Graphs.Load("res://endless.fxgraph", graph.Write());
        world.Spawn().AddGraph(endless);
        var stepped = Task.Run(world.Step);
        var ended = stepped.Wait(TimeSpan.FromSeconds(5));
        check(ended && scripting.Host.Diagnostics(endless.Module).Any(said => said.Line == loop.Id && said.Severity == Severity.Error),
              "a loop that never ends is ended, with an error at its node" + (ended ? ": " + Said(scripting, endless) : ""));
        // The world is still in the loop's hands: nothing of this program can be let go any more.
        if (!ended) throw new Exception("check failed: a loop that never ends hangs the game");
    }

    private static void WaitsForAMessage(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var graph = new GraphFile { Name = "listener" };
        graph.Variables.Add(new Variable { Name = "heard", Type = "int" });
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var wait = GraphGame.Node(start, "event.wait", "Timer.Timeout");
        start.Link(entry, "then", wait, "in");
        var heard = GraphGame.Add(start, "heard", null, null, 1);
        start.Link(wait, "came", heard, "in");
        var listener = scripting.Graphs.Load("res://listener.fxgraph", graph.Write());
        var script = world.Spawn(new Timer { WaitTime = 0.1f, Autostart = true }).AddGraph(listener);
        world.Spawn(new Timer { WaitTime = 0.02f, Autostart = true });
        Step(world, 4);
        var before = Read<int>(script, "heard");
        Step(world, 30);
        check(before == 0 && Read<int>(script, "heard") == 1, $"a graph waits for a message of its own entity, once: {before}, {Read<int>(script, "heard")}; {Said(scripting, listener)}");
    }

    private static void AsksWhatIsThere(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var api = ApiDescription.Parse(scripting.Graphs.Api);
        var graph = new GraphFile { Name = "asks" };
        graph.Variables.Add(new Variable { Name = "target", Type = api.Handle });
        graph.Variables.Add(new Variable { Name = "there", Type = "bool" });
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var asked = GraphGame.Node(update, "thing.there");
        update.Link(GraphGame.Node(update, "var.get", "target"), "value", asked, "of");
        var set = GraphGame.Node(update, "var.set", "there");
        update.Link(asked, "value", set, "value");
        update.Link(frame, "then", set, "in");
        var asks = scripting.Graphs.Load("res://asks.fxgraph", graph.Write());
        var script = world.Spawn().AddGraph(asks);
        var target = world.Spawn();
        world.Step();
        var none = Read<bool>(script, "there");
        *(ulong*)script.Instance!.Variable("target")!.Value.Address = target.Id.Value;
        world.Step();
        var alive = Read<bool>(script, "there");
        target.Despawn();
        Step(world, 2);
        var gone = Read<bool>(script, "there");
        *(ulong*)script.Instance!.Variable("target")!.Value.Address = world.Input.Actions.Find("ui_accept")!.Handle;
        world.Step();
        check((none, alive, gone, Read<bool>(script, "there")) == (false, true, false, true),
              $"a graph is told whether an entity still is, and that another of the engine's things is: {none}, {alive}, {gone}, {Read<bool>(script, "there")}; {Said(scripting, asks)}");
    }

    /// <summary>What the compiler keeps for itself is no variable, and a name a scene has another meaning for is said.</summary>
    private static void KeepsToItself(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        var graph = new GraphFile { Name = "keeps" };
        graph.Variables.Add(new Variable { Name = "enabled", Type = "bool", Exported = true });
        graph.Variables.Add(new Variable { Name = "speed", Type = "float", Exported = true });
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        update.Link(frame, "then", GraphGame.Node(update, "flow.once"), "in");
        var keeps = scripting.Graphs.Load("res://keeps.fxgraph", graph.Write());
        check(keeps.HasCode && keeps.Variables.Select(variable => variable.Name).SequenceEqual(["enabled", "speed"]),
              "what a node keeps between calls is none of the graph's variables: " + string.Join(", ", keeps.Variables));
        var said = scripting.Host.Diagnostics(keeps.Module);
        check(said.Length == 1 && said[0].Severity == Severity.Warning && said[0].Message.Contains("\"enabled\""), "a shown variable named as what a scene has for every script is warned of: " + Said(scripting, keeps));
    }

    private static void AllocatesNothing(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var waiter = scripting.Graphs.Load("res://waiter.fxgraph", Waiter(1000));
        for (var many = 0; many < 100; many++) world.Spawn().AddGraph(waiter);
        Step(world, 200);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Step(world, 200);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"a hundred graphs that wait allocate nothing in a frame: {allocated} bytes in 200");
    }
}
