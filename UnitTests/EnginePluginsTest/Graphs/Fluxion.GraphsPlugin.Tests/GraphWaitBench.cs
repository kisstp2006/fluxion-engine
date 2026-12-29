// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>What a wait costs in a frame whose condition asks the engine: doors that each look whether the player is near.</summary>
internal static class GraphWaitBench
{
    private const int Doors = 200, Frames = 20, Runs = 250;
    private const float FrameSeconds = 1f / 60;
    private const double WarmUpSeconds = 1.5;

    private enum Asks { Nothing, Group, Distance, Both }

    public static void Run()
    {
        using var scripting = new GraphHost();
        foreach (var hangs in (bool[])[false, true])
        {
            double nothing = 0, nothingMedian = 0;
            foreach (var asks in Enum.GetValues<Asks>())
            {
                using var world = Corridor(scripting, asks, hangs);
                var (best, median) = Took(world.Step);
                if (asks == Asks.Nothing) (nothing, nothingMedian) = (best, median);
                Console.WriteLine($"a door that waits{(hangs ? ", within its room" : "")}, asking {asks}: {best:F1} ns, median {median:F1}, of it for what it asks {best - nothing:F1}, {median - nothingMedian:F1}");
            }
        }
        // The same questions of C#'s own.
        using var own = Corridor(scripting, Asks.Nothing, hangs: false);
        var things = own.Groups["door"];
        var sum = 0f;
        using (own.Enter())
        {
            Say("the group", () => { foreach (var _ in things) sum += Things.FirstInGroup("player").IsNone ? 0 : 1; });
            Say("the distance", () => { foreach (var door in things) sum += door.DistanceIn3D(door); });
            Say("both", () => { foreach (var door in things) sum += door.DistanceIn3D(Things.FirstInGroup("player")); });
            Say("a name, as a graph gives it", () => { for (var door = 0; door < Doors; door++) sum += LettersOf("player"u8); });
        }
        Console.WriteLine($"({sum})");

        static void Say(string what, Action all)
        {
            var (best, median) = Took(all);
            Console.WriteLine($"  C# asks for {what}: {best:F1} ns, median {median:F1}");
        }
    }

    /// <summary>A text made ready for a call that takes one.</summary>
    private static unsafe int LettersOf(ReadOnlySpan<byte> name)
    {
        fixed (byte* bytes = name)
        {
            var text = new ApiText(bytes, (nuint)name.Length);
            var args = stackalloc void*[] { &text };
            return new ApiArgs(args).Chars(0).Length;
        }
    }

    private static GameWorld Corridor(GraphHost scripting, Asks asks, bool hangs)
    {
        var world = new GameWorld(new FrameTime(FrameSeconds));
        scripting.Graphs.Attach(world);
        var player = world.Spawn(new Transform3D { Position = new(0, 0, -100) });
        player.Groups.Add("player");
        var room = world.Spawn(new Transform3D { Position = new(0, 0, 5) });
        var graph = scripting.Graphs.Load($"res://waits for {asks}.fxgraph", Door(asks));
        for (var index = 0; index < Doors; index++)
        {
            var door = world.Spawn(new Transform3D { Position = new(index, 0, 0) });
            if (hangs) door.SetParent(room);
            door.Groups.Add("door");
            door.AddGraph(graph);
        }
        return world;
    }

    /// <summary>Waits for good, as the player is nowhere near.</summary>
    private static string Door(Asks asks)
    {
        var graph = new GraphFile { Name = "door" };
        graph.Variables.Add(new Variable { Name = "far", Type = "float", Default = 9 });
        var start = GraphGame.Hook(graph, "OnStart", out var entry);
        var wait = GraphGame.Node(start, "flow.wait_until");
        start.Link(entry, "then", wait, "in");
        var player = GraphGame.Node(start, "call", "Things.FirstInGroup");
        player.Set("group", "player");
        if (asks == Asks.Group)
        {
            var there = GraphGame.Node(start, "thing.there");
            start.Link(player, "value", there, "of");
            var none = GraphGame.Node(start, "logic.not");
            start.Link(there, "value", none, "a");
            start.Link(none, "value", wait, "condition");
            return graph.Write();
        }
        var (far, itself, near) = (GraphGame.Node(start, "var.get", "far"), GraphGame.Node(start, "self"), GraphGame.Node(start, "compare.lt"));
        var distance = GraphGame.Node(start, "call", "Moving3D.DistanceIn3D");
        start.Link(itself, "value", distance, "thing");
        start.Link(asks == Asks.Both ? player : itself, "value", distance, "other");
        start.Link(asks == Asks.Nothing ? far : distance, "value", near, "a");
        near.Set("b", asks == Asks.Distance ? -1 : 2);
        start.Link(near, "value", wait, "condition");
        return graph.Write();
    }

    /// <summary>What one door takes, in nanoseconds.</summary>
    private static (double Best, double Median) Took(Action all)
    {
        var warming = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(warming).TotalSeconds < WarmUpSeconds) all();
        var took = new double[Runs];
        for (var run = 0; run < Runs; run++)
        {
            var began = Stopwatch.GetTimestamp();
            for (var frame = 0; frame < Frames; frame++) all();
            took[run] = Stopwatch.GetElapsedTime(began).TotalNanoseconds / (Frames * Doors);
        }
        Array.Sort(took);
        return (took[0], took[Runs / 2]);
    }
}
