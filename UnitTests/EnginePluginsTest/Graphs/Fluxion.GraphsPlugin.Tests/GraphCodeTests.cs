// SPDX-License-Identifier: MIT OR Apache-2.0
// A graph beside a game's own C# scripts: it calls their methods, waits for those that take time, and reads and sets their fields.
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

using Graph = Fluxion.Plugins.Scripting.Graph;

/// <summary>A script of a game's, which graphs call.</summary>
public sealed class Bell : Script
{
    public float Loudness = 0.5f;
    public int Rung;

    [Connectable] public int Ring(int times) => Rung += times;

    /// <summary>Rings after a while, and says how often it has rung then.</summary>
    [Connectable] public async Task<int> RingLater(int times, float seconds)
    {
        await Wait(seconds);
        return Ring(times);
    }

    [Connectable] public async Task Crack(float seconds)
    {
        await Wait(seconds);
        throw new InvalidOperationException("it is cracked");
    }
}

internal static class GraphCodeTests
{
    private const string Name = "Fluxion.GraphsPlugin.Tests.Bell";
    private const float FrameSeconds = 1f / 60, WaitSeconds = 0.1f;
    private const int WaitFrames = 8;

    public static void Run(Action<bool, string> check)
    {
        CallsAScript(check);
        WaitsForATask(check);
    }

    private static GameWorld World(GraphHost scripting)
    {
        var world = new GameWorld(new FrameTime(FrameSeconds));
        world.AddSystem(new FrameTimers());
        scripting.Graphs.Attach(world);
        return world;
    }

    private static unsafe T Read<T>(GraphScript script, string name) where T : unmanaged => *(T*)script.Instance!.Variable(name)!.Value.Address;

    private static string Said(GraphHost scripting, Graph graph) => string.Join("; ", scripting.Host.Diagnostics(graph.Module).Select(said => $"{said.Line}: {said.Message}"));

    /// <summary>OnStart: <paramref name="method"/> called on the graph's own thing, and what it gives kept as <c>given</c>.</summary>
    private static string Caller(string method, out uint call, params (string Pin, double Value)[] values)
    {
        var graph = new GraphFile { Name = "caller" };
        graph.Variables.Add(new Variable { Name = "given", Type = "int" });
        graph.Variables.Add(new Variable { Name = "loudness", Type = "float" });
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var called = GraphGame.Node(start, "call", $"{Name}.{method}");
        foreach (var (pin, value) in values) called.Set(pin, value);
        start.Link(GraphGame.Node(start, "self"), "value", called, "self");
        start.Link(entry, "then", called, "in");
        if (method.StartsWith("Ring"))
        {
            var kept = GraphGame.Node(start, "var.set", "given");
            start.Link(called, "value", kept, "value");
            start.Link(called, "then", kept, "in");
        }
        if (method == "set_Loudness")
        {
            var read = GraphGame.Node(start, "call", $"{Name}.get_Loudness");
            start.Link(GraphGame.Node(start, "self"), "value", read, "self");
            var kept = GraphGame.Node(start, "var.set", "loudness");
            start.Link(read, "value", kept, "value");
            start.Link(called, "then", kept, "in");
        }
        call = called.Id;
        return graph.Write();
    }

    private static void CallsAScript(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var ringer = scripting.Graphs.Load("res://ringer.fxgraph", Caller("Ring", out var ring, ("times", 3)));
        check(ringer.HasCode, "a graph that calls a script's method compiles: " + Said(scripting, ringer));
        var thing = world.Spawn();
        var bell = thing.AddScript(new Bell());
        var script = thing.AddGraph(ringer);
        world.Step();
        check(bell.Rung == 3 && Read<int>(script, "given") == 3, $"a graph calls a method of its thing's script and takes what it gives: {bell.Rung}");

        world.Spawn().AddGraph(ringer);
        world.Step();
        check(scripting.Host.Diagnostics(ringer.Module).Any(said => said.Line == ring && said.Message.Contains($"has no {Name}")), "a thing without the script is told of at the node: " + Said(scripting, ringer));

        var setter = scripting.Graphs.Load("res://setter.fxgraph", Caller("set_Loudness", out _, ("value", 0.75)));
        var louder = thing.AddGraph(setter);
        world.Step();
        check(bell.Loudness == 0.75f && Read<float>(louder, "loudness") == 0.75f, "a graph sets a field of its thing's script and reads it: " + Said(scripting, setter));
    }

    private static void WaitsForATask(Action<bool, string> check)
    {
        using var scripting = new GraphHost();
        using var world = World(scripting);
        var later = scripting.Graphs.Load("res://later.fxgraph", Caller("RingLater", out _, ("times", 2), ("seconds", WaitSeconds)));
        var (thing, gone) = (world.Spawn(), world.Spawn());
        var bell = thing.AddScript(new Bell());
        gone.AddScript(new Bell());
        var script = thing.AddGraph(later);
        gone.AddGraph(later);
        world.Step();
        check(scripting.Graphs.Runtime.Waiting == 2 && Read<int>(script, "given") == 0, $"a graph waits for a method that takes time: {scripting.Graphs.Runtime.Waiting}; {Said(scripting, later)}");
        gone.Despawn();
        for (var frame = 0; frame < WaitFrames; frame++) world.Step();
        check(bell.Rung == 2 && Read<int>(script, "given") == 2, $"and goes on with what it gave once it is done: {Read<int>(script, "given")}");
        check(scripting.Graphs.Runtime.Waiting == 0 && Said(scripting, later).Length == 0, "one whose thing is gone meanwhile is no fault: " + Said(scripting, later));

        var cracked = scripting.Graphs.Load("res://cracked.fxgraph", Caller("Crack", out var crack, ("seconds", WaitSeconds)));
        thing.AddGraph(cracked);
        for (var frame = 0; frame < WaitFrames; frame++) world.Step();
        check(scripting.Host.Diagnostics(cracked.Module).Any(said => said.Line == crack && said.Message.Contains("it is cracked")), "one that fails later is told of at the node: " + Said(scripting, cracked));
    }
}
