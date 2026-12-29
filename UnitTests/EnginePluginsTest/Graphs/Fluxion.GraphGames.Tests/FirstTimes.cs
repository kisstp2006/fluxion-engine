// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphGames.Tests;

/// <summary>What the first door that opens in a game costs its frame, and how much of that is the runtime making code ready; with the argument <c>first</c>,
/// and <c>first remembered</c> for a game that has ready what the one before it called.</summary>
internal static class FirstTimes
{
    public static void Print()
    {
        using var game = new Game("first", "Physics3D", "Animation");
        var door = game.Graph("door.fxgraph", PlayedGraphs.Door());
        game.World.Spawn(Transform3D.At(0, 1, 0)).Name = "Leaf";
        game.World.Spawn(Transform3D.At(0, 1, 0), new Area3D(), Collider3D.Box(new(1, 1, 1))).AddGraph(door);
        var player = game.World.Spawn(Transform3D.At(5, 1, 0), new RigidBody3D { Kind = BodyKind3D.Kinematic }, Collider3D.Sphere(0.3f));
        player.Groups.Add("player");
        Say("a game that stands still, for two seconds", 120);
        foreach (var time in (string[])["first", "second"])
        {
            player.PutAt(new(0, 1, 0));
            Say($"the door opens the {time} time", 60);
            player.PutAt(new(5, 1, 0));
            Say("and closes", 60);
        }

        void Say(string what, int frames)
        {
            var (slowest, at, methods, ready, all) = (0.0, 0, 0L, 0.0, 0.0);
            for (var frame = 0; frame < frames; frame++)
            {
                var (began, count, time) = (Stopwatch.GetTimestamp(), JitInfo.GetCompiledMethodCount(currentThread: true), JitInfo.GetCompilationTime(currentThread: true));
                game.Application.RunFrame();
                var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                var made = (JitInfo.GetCompilationTime(currentThread: true) - time).TotalMilliseconds;
                all += made;
                if (took > slowest) (slowest, at, methods, ready) = (took, frame, JitInfo.GetCompiledMethodCount(currentThread: true) - count, made);
                // As a game has it: what is made faster in the background needs its time.
                Thread.Sleep(4);
            }
            Console.WriteLine($"{what}: the slowest frame, the {at + 1}th, {slowest:F2} ms, of it {ready:F2} for making {methods} methods ready; {all:F2} in all {frames} frames");
        }
    }
}
