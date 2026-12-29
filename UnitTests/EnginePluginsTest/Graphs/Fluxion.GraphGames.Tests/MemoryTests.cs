// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;

namespace Fluxion.GraphGames.Tests;

using static Steps;

/// <summary>What graphs do in each frame of a game takes no memory: one flies by the keys, and others turn and wait for it to come near.</summary>
internal static class MemoryTests
{
    private const int Things = 5, Frames = 200, Rounds = 3;

    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("memory");
        var actions = game.Application.Input.Actions;
        foreach (var action in (string[])["left", "right", "up", "down", "again"]) actions.Add(new InputActionDefinition(action, []));
        var (flying, waiting) = (game.Graph("flying.fxgraph", Flying()), game.Graph("waiting.fxgraph", Waiting()));
        var flier = game.World.Spawn(Transform2D.At(0, 0));
        flier.Groups.Add("player");
        flier.AddGraph(flying);
        var others = new Entity[Things];
        for (var index = 0; index < Things; index++)
        {
            others[index] = game.World.Spawn(Transform2D.At(2000 + index * 20, 0));
            others[index].Groups.Add("star");
            others[index].AddGraph(waiting);
        }
        string Wrong() => game.Said(flying) + game.Said(waiting);
        float X() => flier.Get<Transform2D>().Value.X;

        var rest = Taken();
        check(rest == 0 && X() == 0, $"{Things} graphs that wait and one that nothing is asked of take no memory in {Frames} frames: {rest} bytes; {Wrong()}");
        actions["right"].Press();
        var flown = Taken();
        check(flown == 0 && X() > 100, $"nor do they while it flies: {flown} bytes, at {X()}; {Wrong()}");
        actions["right"].Release();
        check(others.All(static other => other.Groups.Contains("star") && other.Get<Transform2D>().Value.Rotation != 0), $"which it did not reach, and which turn; {Wrong()}");
        flier.PutAt(new(2000, 0));
        game.Frames(3);
        check(!others[0].Groups.Contains("star") && others[^1].Groups.Contains("star"), $"the one it comes near to has waited for it, and the farthest waits on; {Wrong()}");

        // The least of a few rounds: code that is made faster meanwhile, or a list that has to grow once, is not a frame's.
        long Taken()
        {
            var least = long.MaxValue;
            for (var round = 0; round < Rounds; round++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var frame = 0; frame < Frames; frame++) game.Application.RunFrame();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }
    }

    private static string Flying()
    {
        var graph = new GraphFile { Name = "flying" };
        var steps = Hook(graph, "OnUpdate");
        var way = steps.Call("InputActions.Vector", Is("left", "left"), Is("right", "right"), Is("up", "up"), Is("down", "down"));
        var speed = steps.Value("math.mul", "", Of("a", steps.Entry, "delta"), Is("b", 100));
        steps.DoCall("Moving2D.Move", Of("thing", steps.This()), Of("by", steps.Value("math.scale", "", Of("a", way), Of("b", speed))));
        steps.If(steps.Call("InputActions.JustPressed", Is("action", "again")));
        steps.DoCall("Moving2D.PutAt", Of("thing", steps.This()), Is("place", Two(0, 0)));
        return graph.Write();
    }

    private static string Waiting()
    {
        var graph = new GraphFile { Name = "waiting" };
        var steps = Hook(graph, "OnStart");
        var away = steps.Call("Moving2D.DistanceIn2D", Of("thing", steps.This()), Of("other", steps.Call("Things.FirstInGroup", Is("group", "player"))));
        steps.Do("flow.wait_until", "", Of("condition", steps.Value("compare.lt", "", Of("a", away), Is("b", 10))));
        steps.DoCall("Things.TakeFromGroup", Of("thing", steps.This()), Is("group", "star"));
        var turns = Hook(graph, "OnUpdate");
        turns.DoCall("Moving2D.SetAngle", Of("thing", turns.This()), Of("degrees", turns.Value("math.mul", "", Of("a", turns.Call("FrameTime.Elapsed")), Is("b", 90))));
        return graph.Write();
    }
}
