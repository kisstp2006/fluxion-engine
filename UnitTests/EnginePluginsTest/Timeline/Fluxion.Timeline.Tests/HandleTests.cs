// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Keys whose curve is drawn by handles.</summary>
internal static class HandleTests
{
    /// <summary>Where a curve of two seconds from 0 to 1 is after half a second, when it leaves and comes level with handles a third of the way long: 3t² - 2t³ at a quarter.</summary>
    private const float LevelAtAQuarter = 0.15625f;
    private const float Third = 2f / 3;

    public static void Run()
    {
        EachKindOfFieldBends();
        AFileSaysThem();
        AWrongOneIsRefused();
        NoneMakesGarbage();
    }

    private static TimelineKey[] Level(TimelineKey first, TimelineKey last, string nought) =>
        [first with { Out = new TimelineHandle(Third, nought) }, last with { In = new TimelineHandle(-Third, nought) }];

    private static T With<T>(T track, params ReadOnlySpan<TimelineKey> keys) where T : KeyedTrack
    {
        foreach (var key in keys) track.Keys.Add(key);
        return track;
    }

    private static void EachKindOfFieldBends()
    {
        using var game = new Game();
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1);
        var timeline = new Timeline
        {
            Length = 2, AtEnd = TimelineEnd.PutBack,
            Tracks =
            {
                With(new PropertyTrack("Transform2D.x") { Id = "a" }, Level(TimelineKey.Of(0, 0f), TimelineKey.Of(2, 8f), "0")),
                With(new PropertyTrack("Transform3D.position") { Id = "b" }, Level(new(0, """{ "x": 0, "y": 0, "z": 0 }"""), new(2, """{ "x": 8, "y": 16, "z": 0 }"""), """{ "x": 0, "y": 0, "z": 0 }""")),
                // A rotation's is a share of the way to the other key.
                With(new PropertyTrack("Transform3D.rotation") { Id = "c" }, Level(TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(2, turned), "0")),
                With(new PropertyTrack("Lamp.tint") { Id = "d" }, Level(TimelineKey.Of(0, "#000000"), TimelineKey.Of(2, "#ffffff"), "[0, 0, 0]")),
                With(new ScriptTrack(typeof(Clock).FullName!, "Speed") { Id = "e" }, Level(TimelineKey.Of(0, 0f), TimelineKey.Of(2, 8f), "0")),
                // One handle alone: the other is a third of the straight way.
                With(new PropertyTrack("Lamp.strength") { Id = "f" }, TimelineKey.Of(0, 0f) with { Out = TimelineHandle.Of(Third, 0) }, TimelineKey.Of(2, 8f)),
            },
        };
        var player = game.Spawn("Player", new Transform2D());
        player.Add(new Transform3D());
        player.Add(new Lamp());
        player.AddScript<Clock>();
        using (var pose = new TimelinePose(game.Application, game.World))
        {
            pose.Show(timeline, player.Id, 0.5f);
            Check(pose.Problems.Count == 0, "every track moves something: " + string.Join("; ", pose.Problems.Values));
            Look("shown still");
        }
        player.Add(TimelinePlayer.Of(game.Add(timeline), autoplay: true));
        game.Frames(4);
        Near(0.5f, player.Get<TimelinePlayer>().Value.Time, "half a second in", 0);
        Look("played");

        void Look(string how)
        {
            ref readonly var place = ref player.Get<Transform3D>().Value;
            Near(8 * LevelAtAQuarter, player.Get<Transform2D>().Value.X, how + ", a number is on its curve", 1e-4f);
            Near(16 * LevelAtAQuarter, place.Position.Y, how + ", a vector too, each part by its own", 1e-4f);
            Near(LevelAtAQuarter, 2 * MathF.Asin(place.Rotation.Z), how + ", a rotation is that share of the way", 1e-4f);
            Near(LevelAtAQuarter, player.Get<Lamp>().Value.Tint.R, how + ", a colour", 1e-4f);
            Near(1, player.Get<Lamp>().Value.Tint.A, how + ", whose handles of three numbers leave it as solid as it is", 1e-4f);
            Near(8 * LevelAtAQuarter, player.GetScript<Clock>()!.Speed, how + ", a field of a script", 1e-4f);
            // 3(1-t)t² of two thirds and t³, with t a quarter.
            Near(8 * (3 * 0.75f * 0.0625f * (2f / 3) + 0.015625f), player.Get<Lamp>().Value.Strength, how + ", and one with a handle at one end", 1e-4f);
        }
    }

    private static void AFileSaysThem()
    {
        using var game = new Game();
        var file = game.Write("bent.timeline", """
            { "fluxion_timeline": 1, "length": 2, "tracks": { "a": { "kind": "property", "field": "Transform2D.x", "keys": [
              { "time": 0, "value": 0, "out": [0.6666667, 0] }, { "time": 2, "value": 8, "in": [-0.6666667, 0], "ease": "bounce_in" } ] } } }
            """);
        var player = game.Spawn("Player", new Transform2D());
        player.Add(TimelinePlayer.Of(game.Application.Resources.Load<Timeline>(file), autoplay: true));
        game.Begin(player);
        for (var frame = 0; player.Get<TimelinePlayer>().Value.Time < 0.5f && frame < 100; frame++) game.Frames(1);
        Near(8 * LevelAtAQuarter, player.Get<Transform2D>().Value.X, "a file's handles bend the way, and the ease counts no more", 1e-4f);
    }

    private static void AWrongOneIsRefused()
    {
        using var game = new Game();
        var player = game.Spawn("Player", new Transform3D());
        using var pose = new TimelinePose(game.Application, game.World);
        var keys = Level(TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(2, Vector3.One), "0");
        pose.Show(new Timeline { Length = 2, Tracks = { With(new PropertyTrack("Transform3D.position") { Id = "a" }, keys) } }, player.Id, 1);
        Check(pose.Problems.TryGetValue("a", out var why) && why.Contains("handle") && why.Contains("0 s"), $"a handle that is no value of the field is told of: {why}");
        Check(player.Get<Transform3D>().Value.Position == Vector3.Zero, "and moves nothing");
    }

    private static void NoneMakesGarbage()
    {
        using var game = new Game();
        var timeline = new Timeline { Length = 2, Tracks = { With(new PropertyTrack("Transform2D.x") { Id = "a" }, Level(TimelineKey.Of(0, 0f), TimelineKey.Of(2, 8f), "0")) } };
        var player = game.Play(timeline);
        player.Add(new Transform2D());
        player.Get<TimelinePlayer>().Value.Loop = Fluxion.Animation.Clips.LoopMode.Repeat;
        game.Frames(40);
        var before = GC.GetAllocatedBytesForCurrentThread();
        game.Frames(20);
        var garbage = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(garbage == 0, $"a curve makes no garbage: {garbage} bytes");
    }
}
