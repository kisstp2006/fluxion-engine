// SPDX-License-Identifier: MIT OR Apache-2.0
// What single steps of a graph take, and ten thousand things moved by calls, by fields and by a C# script: printed by "bench".
using System.Diagnostics;
using System.Text.Json.Nodes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>Does what the moving graphs do.</summary>
public sealed class Slider : Script
{
    protected override void OnUpdate(float delta) => Entity.Get<Transform2D>().Value.X += GraphCosts.Speed * delta;
}

internal static class GraphCosts
{
    public const float Speed = 30;
    private const float FrameSeconds = 1f / 60;
    private const int Things = 100, Steps = 32, StepFrames = 2_000, Movers = 10_000, MoverFrames = 200, Runs = 7;
    private const double WarmUpSeconds = 1;
    private const string Bell = "Fluxion.GraphsPlugin.Tests.Bell";

    public static void Print()
    {
        using var scripting = new GraphHost();
        var set = PerStep(scripting, "own", static (update, index) => GraphGame.Node(update, "var.set", "x").Set("value", index));
        Console.WriteLine($"a variable of its own set:                {set,8:F2} ns");
        Console.WriteLine($"a component's field set:                  {PerStep(scripting, "field-set", static (update, index) => GraphGame.Node(update, "component.set", "Transform2D.X").Set("value", index)),8:F2} ns");
        Console.WriteLine($"a component's field read, and kept:       {PerStep(scripting, "field-get", static (update, _) => Kept(update, "component.get", "Transform2D.X")),8:F2} ns");
        Console.WriteLine($"fields of two components, in turns:       {PerStep(scripting, "fields", static (update, index) => GraphGame.Node(update, "component.set", index % 2 == 0 ? "Transform2D.X" : "Timer.WaitTime").Set("value", index)),8:F2} ns");
        Console.WriteLine($"a script's field set:                     {PerStep(scripting, "script-set", static (update, index) => GraphGame.Node(update, "script.set", Bell + ".Loudness").Set("value", index)),8:F2} ns");
        Console.WriteLine($"a script's field read, and kept:          {PerStep(scripting, "script-get", static (update, _) => Kept(update, "script.get", Bell + ".Loudness")),8:F2} ns");
        Console.WriteLine($"a script's method called:                 {PerStep(scripting, "script-call", static (update, _) => GraphGame.Node(update, "call", Bell + ".Ring").Set("times", 1)),8:F2} ns");
        Console.WriteLine($"an engine's function called on its thing: {PerStep(scripting, "engine-call", static (update, _) => GraphGame.Node(update, "call", "Moving2D.Turn").Set("degrees", 1)),8:F2} ns");

        var idle = Moved(scripting, GraphGame.Idler(), "idle");
        Console.WriteLine($"{Movers} things with a graph that does nothing: {idle / 1e6,8:F3} ms a frame");
        Console.WriteLine($"{Movers} moved by Moving2D.Move:                {Moved(scripting, ByCall(), "by-call") / 1e6,8:F3} ms");
        Console.WriteLine($"{Movers} moved by the field:                    {Moved(scripting, ByField(), "by-field") / 1e6,8:F3} ms");
        Console.WriteLine($"{Movers} moved by a C# script:                  {Moved(scripting, null, "by-script") / 1e6,8:F3} ms");
    }

    private static Node Kept(Function update, string kind, string member)
    {
        var kept = GraphGame.Node(update, "var.set", "x");
        update.Link(GraphGame.Node(update, kind, member), "value", kept, "value");
        return kept;
    }

    /// <summary>Nanoseconds that one of many equal steps adds to an update.</summary>
    private static double PerStep(GraphHost scripting, string name, Func<Function, int, Node> step)
    {
        var none = Frame(0);
        return (Frame(Steps) - none) / Things / Steps;

        double Frame(int count)
        {
            var graph = new GraphFile { Name = name };
            graph.Variables.Add(new Variable { Name = "x", Type = "float" });
            var update = GraphGame.Hook(graph, "OnUpdate", out var last);
            for (var index = 0; index < count; index++)
            {
                var node = step(update, index);
                update.Link(last, "then", node, "in");
                last = node;
            }
            using var world = World(scripting);
            var loaded = Loaded(scripting, $"res://{name}-{count}.fxgraph", graph.Write());
            for (var index = 0; index < Things; index++)
            {
                var thing = world.Spawn(new Transform2D(), new Fluxion.Core.Time.Timer());
                thing.AddScript(new Bell());
                thing.AddGraph(loaded);
            }
            return Best(world, StepFrames);
        }
    }

    private static double Moved(GraphHost scripting, string? graph, string name)
    {
        using var world = World(scripting);
        var loaded = graph is null ? null : Loaded(scripting, $"res://{name}.fxgraph", graph);
        for (var index = 0; index < Movers; index++)
        {
            var thing = world.Spawn(new Transform2D());
            if (loaded is null) thing.AddScript(new Slider());
            else thing.AddGraph(loaded);
        }
        return Best(world, MoverFrames);
    }

    private static string ByCall()
    {
        var graph = new GraphFile { Name = "by-call" };
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var by = GraphGame.Node(update, "make").Set("Y", 0);
        by.Type = "Vector2";
        update.Link(Way(update, frame), "value", by, "X");
        var move = GraphGame.Node(update, "call", "Moving2D.Move");
        update.Link(by, "value", move, "by");
        update.Link(frame, "then", move, "in");
        return graph.Write();
    }

    private static string ByField()
    {
        var graph = new GraphFile { Name = "by-field" };
        var update = GraphGame.Hook(graph, "OnUpdate", out var frame);
        var sum = GraphGame.Node(update, "math.add");
        update.Link(GraphGame.Node(update, "component.get", "Transform2D.X"), "value", sum, "a");
        update.Link(Way(update, frame), "value", sum, "b");
        var set = GraphGame.Node(update, "component.set", "Transform2D.X");
        update.Link(sum, "value", set, "value");
        update.Link(frame, "then", set, "in");
        return graph.Write();
    }

    /// <summary>How far it goes in the frame.</summary>
    private static Node Way(Function update, Node frame)
    {
        var way = GraphGame.Node(update, "math.mul").Set("b", Speed);
        update.Link(frame, "delta", way, "a");
        return way;
    }

    private static GameWorld World(GraphHost scripting)
    {
        var world = new GameWorld(new FrameTime(FrameSeconds));
        scripting.Graphs.Attach(world);
        return world;
    }

    private static Plugins.Scripting.Graph Loaded(GraphHost scripting, string path, string text)
    {
        var graph = scripting.Graphs.Load(path, text);
        return graph.HasCode ? graph : throw new Exception($"{path}: {string.Join("; ", scripting.Host.Diagnostics(graph.Module).Select(said => said.Message))}");
    }

    /// <summary>The nanoseconds of the fastest frame, of several runs of many.</summary>
    private static double Best(GameWorld world, int frames)
    {
        var warming = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(warming).TotalSeconds < WarmUpSeconds) world.Step();
        var best = double.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            var began = Stopwatch.GetTimestamp();
            for (var frame = 0; frame < frames; frame++) world.Step();
            best = Math.Min(best, Stopwatch.GetElapsedTime(began).TotalNanoseconds / frames);
        }
        return best;
    }
}
