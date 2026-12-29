// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Puts its entity somewhere each frame, as a script of a game does.</summary>
public sealed class Pusher : Script
{
    /// <summary>What it found there before.</summary>
    [NonSerialized] public float Found;

    protected override void OnUpdate(float delta)
    {
        ref var place = ref Entity.Get<Transform2D>().Value;
        (Found, place.X) = (place.X, 77);
    }
}

/// <summary>Timelines in scenes and their instances, beside scripts and fixed steps, and what a frame of them costs.</summary>
internal static class SceneTests
{
    private const string DoorRoot = "10000000-0000-4000-8000-000000000001", Leaf = "10000000-0000-4000-8000-000000000002";

    public static void Run()
    {
        InstancesMoveApart();
        IsSavedAndLoaded();
        KeepsItsTextWithoutThePlugin();
        IsReadyAsItsSceneOpens();
        ScriptsWin();
        IsDrawnWhereItIs();
        MakesNoGarbage();
    }

    private static string WriteDoor(Game game)
    {
        var timeline = game.Write("open.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "roles": { "leaf": { "entity": "{{Leaf}}", "known_as": "Leaf" } }, "tracks": {
              "a": { "kind": "property", "role": "leaf", "field": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 8 } ] } } }
            """);
        return game.Write("door.scene", $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{DoorRoot}}", "name": "Door", "TimelinePlayer": { "timeline": "{{timeline}}" } },
              { "uuid": "{{Leaf}}", "parent": "{{DoorRoot}}", "name": "Leaf", "Transform2D": { "x": 100 } } ] }
            """);
    }

    private static SceneLoadOptions OptionsOf(Game game) => new() { Files = game.Application.Files, Resources = game.Application.Resources };

    private static Entity LeafOf(Entity door) => door.World.EntityOf(door.World.Tree.FindPath(door.Id, "Leaf"));

    private static float XOf(Entity entity) => entity.Get<Transform2D>().Value.X;

    private static void InstancesMoveApart()
    {
        using var game = new Game();
        var door = WriteDoor(game);
        Scene.Load(game.World, Bytes($$"""{ "fluxion_scene": 3, "entities": [ { "name": "Left", "instance": "{{door}}" }, { "name": "Right", "instance": "{{door}}" } ] }"""), OptionsOf(game));
        game.Application.Resources.FinishAll();
        var (left, right) = (game.World.FindByName("Left"), game.World.FindByName("Right"));
        left.Get<TimelinePlayer>().Value.Play();
        game.Frames(2);
        right.Get<TimelinePlayer>().Value.Play();
        game.Frames(2);
        Check(XOf(LeafOf(left)) == 4 && XOf(LeafOf(right)) == 2, $"two doors of one scene open each by itself: {XOf(LeafOf(left))} {XOf(LeafOf(right))}");
        using var pose = new TimelinePose(game.Application, game.World);
        left.Get<TimelinePlayer>().Value.Stop();
        right.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
        var timeline = game.Timelines.Of(left.Id)!;
        pose.Show(timeline, right.Id, 0.75f);
        Check(XOf(LeafOf(right)) == 6 && XOf(LeafOf(left)) == 4, "and one is shown still by itself");
    }

    private static void IsSavedAndLoaded()
    {
        using var game = new Game();
        var door = WriteDoor(game);
        Scene.Load(game.World, Bytes($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{Leaf}}", "name": "Other", "Transform2D": {} } ] }"""), OptionsOf(game));
        var other = game.World.FindByName("Other");
        var player = new TimelinePlayer { Timeline = game.Application.Resources.Load<Timeline>("res://open.timeline"), Loop = LoopMode.PingPong, Speed = 0.5f, IgnoresTimeScale = true, Autoplay = true };
        player.Roles[0] = new RoleGiven { Role = "leaf", Entity = other.Id };
        game.Spawn("Player", player);
        game.Frames(3);
        Check(XOf(other) == 0.75f * 2, "a role that the player gives is moved: " + XOf(other));
        var text = Text(Scene.Save(game.World, new SceneSaveOptions { Resources = game.Application.Resources }));
        var saved = JsonDocument.Parse(text).RootElement.GetProperty("entities").EnumerateArray().Single(entity => entity.TryGetProperty("TimelinePlayer", out _)).GetProperty("TimelinePlayer");
        Check(saved.GetProperty("roles").GetArrayLength() == 1 && saved.GetProperty("loop").GetString() == "ping_pong" && saved.GetProperty("timeline").GetString()!.StartsWith("uid://"), "saved with what it is set to: " + saved);

        using var again = new Game();
        Scene.Load(again.World, Bytes(text), OptionsOf(again));
        again.Application.Resources.FinishAll();
        var loaded = again.World.FindByName("Player").Get<TimelinePlayer>().Value;
        Check(loaded.Roles[0].Entity == again.World.FindByName("Other").Id && loaded.Roles[0].Role.ToString() == "leaf" && loaded is { Speed: 0.5f, IgnoresTimeScale: true, Autoplay: true }, "and read again as it was");
    }

    private static void KeepsItsTextWithoutThePlugin()
    {
        using var game = new Game(Game.Eighth, "Renderer2D");
        var door = WriteDoor(game);
        var text = File.ReadAllText(Game.PathOf("door.scene"));
        Scene.Load(game.World, Bytes(text), OptionsOf(game));
        game.Frames(3);
        var saved = Text(Scene.Save(game.World, new SceneSaveOptions { Resources = game.Application.Resources }));
        Check(XOf(LeafOf(game.World.FindByName("Door"))) == 100, "with the plugin off a game goes on");
        static string PlayerOf(string scene) => JsonDocument.Parse(scene).RootElement.GetProperty("entities")[0].GetProperty("TimelinePlayer").GetProperty("timeline").GetString()!;
        Check(PlayerOf(saved) == PlayerOf(text), "and its scenes keep what they say of timelines");
    }

    private static void IsReadyAsItsSceneOpens()
    {
        using var game = new Game();
        game.Write("walk.anim", """
            { "fluxion_animation": 1, "animations": [ { "name": "walk", "length": 1, "tracks": [ { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 8 } ] } ] } ] }
            """);
        var inner = game.Write("deep.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": { "a": { "kind": "clip", "blocks": [ { "at": 0, "library": "{{game.Application.Files.Assets.EnsureId("res://walk.anim")}}", "clip": "walk" } ] } } }
            """);
        var timeline = game.Write("opening.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": { "a": { "kind": "timeline", "blocks": [ { "at": 0, "timeline": "{{inner}}" } ] } } }
            """);
        game.Write("opening.scene", $$"""{ "fluxion_scene": 3, "entities": [ { "name": "Hero", "Transform2D": { "x": 100 }, "TimelinePlayer": { "timeline": "{{timeline}}", "autoplay": true } } ] }""");
        game.Application.State!.LoadSceneAsync("res://opening.scene");
        Entity hero = default;
        for (var frame = 0; frame < 5000 && hero.IsNone; frame++)
        {
            game.Frames(1);
            Thread.Sleep(1);
            hero = game.World.FindByName("Hero");
        }
        if (XOf(hero) == 100) game.Frames(1);
        Check(XOf(hero) == 8, "a scene opens once all that its timelines name is read, and the first frame has them play");
        game.Frames(20);
        Check(game.Application.Resources.Held<Fluxion.Animation.Clips.AnimationLibrary>().Any(), "which their player holds then");
        hero.Despawn();
        game.Frames(2);
        Check(!game.Application.Resources.Held<Fluxion.Animation.Clips.AnimationLibrary>().Any(), "and nobody else");
    }

    private static void ScriptsWin()
    {
        using var game = new Game();
        var entity = game.Play(new Timeline { Length = 2, AtEnd = TimelineEnd.PutBack, Tracks = { new PropertyTrack("Transform2D.x") { Id = "a", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 16f) } } } });
        entity.Add(Transform2D.At(100, 0));
        var script = entity.AddScript(new Pusher());
        game.Frames(4);
        Check(XOf(entity) == 77 && script.Found == 4, $"a script finds what the timeline laid, and has the last word: {script.Found}");
        game.Frames(14);
        Check(XOf(entity) == 77, "and what it wrote stays when the timeline is over");
    }

    private static void IsDrawnWhereItIs()
    {
        // Eight steps in a second and sixty frames: nearly every frame is between two steps.
        using var game = new Game(1f / 60);
        game.World.Time.FixedDelta = 0.125f;
        var timeline = new Timeline
        {
            Length = 2, Tracks =
            {
                new PropertyTrack("Transform2D.x") { Id = "a", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 120f) } },
                new PropertyTrack("Transform3D.position.x") { Id = "b", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 120f) } },
            },
        };
        var entity = game.Play(timeline);
        entity.Add(Transform2D.At(0, 0).Interpolated());
        entity.Add(new Transform3D { Interpolate = true });
        var (in2D, in3D) = (game.World.ModuleOrAdd<Transforms2D>(), game.World.ModuleOrAdd<Transforms3D>());
        for (var frame = 0; frame < 60; frame++)
        {
            game.Frames(1);
            var (flat, solid, alpha) = (entity.Get<Transform2D>().Value, entity.Get<Transform3D>().Value, game.World.Time.Alpha);
            Check(in2D.TryResolve(entity.Id, flat, alpha, out var drawn2D) && drawn2D.X == flat.X && in3D.TryResolve(entity.Id, solid, alpha, out var drawn3D) && drawn3D.Position == solid.Position,
                $"an interpolated thing that a timeline moves is drawn where the timeline has it, in frame {frame}");
        }
        Check(entity.Get<Transform2D>().Value.X > 50, "as it goes");
    }

    private static void MakesNoGarbage()
    {
        using var game = new Game();
        var library = game.Write("busy.anim", """
            { "fluxion_animation": 1, "animations": [ { "name": "sway", "length": 1, "loop": "repeat", "tracks": [ { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 8 } ] } ] } ] }
            """);
        var inner = game.Write("busy.timeline", """
            { "fluxion_timeline": 1, "length": 0.5, "tracks": { "a": { "kind": "property", "field": "Transform2D.rotation", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 8 } ] } } }
            """);
        var lamp = game.Spawn("Lamp", new Lamp());
        var timeline = new Timeline
        {
            Length = 2, Roles = { new TimelineRole("lamp") { Entity = game.World.Tree.UuidOrNew(lamp.Id) } },
            Tracks =
            {
                new PropertyTrack("Transform2D.x") { Id = "a", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 5f, Ease.QuadOut), TimelineKey.Of(2, 16f) } },
                new PropertyTrack("Lamp.tint") { Id = "b", Role = "lamp", Keys = { TimelineKey.Of(0, "#000000"), TimelineKey.Of(2, "#ffcc66") } },
                new PropertyTrack("Lamp.is_lit") { Id = "c", Role = "lamp", Keys = { TimelineKey.Of(0, false), TimelineKey.Of(1, true) } },
                new SwitchTrack { Id = "d", Role = "lamp", Keys = { TimelineKey.Of(0, true), TimelineKey.Of(1, true) } },
                new ClipTrack { Id = "e", Blocks = { new ClipBlock { Length = 1.5f, Library = library, Clip = "sway", Fade = 0.5f, FadeOut = 0.5f } } },
                new SubTimelineTrack { Id = "f", Blocks = { new SubTimelineBlock { Length = 0.5f, Timeline = inner }, new SubTimelineBlock { At = 1, Length = 0.5f, Timeline = inner } } },
                new EventTrack { Id = "g", Marks = { new TimelineMark(0.5f, "half"), new TimelineMark(1, "whole") { Number = 2 } } },
            },
        };
        var entity = game.Play(timeline, static setup => setup.Player.Loop = LoopMode.Repeat);
        entity.Add(new Transform2D());
        game.Application.Resources.FinishAll();
        game.Frames(40);
        Check(!game.Timelines.ProblemsOf(entity.Id).Any(), "all of it plays");
        foreach (var track in timeline.Tracks)
        {
            var alone = new Timeline { Length = 2, Tracks = { track } };
            alone.Roles.AddRange(timeline.Roles);
            var one = game.Play(alone, static setup => setup.Player.Loop = LoopMode.Repeat);
            one.Add(new Transform2D());
            entity.Get<TimelinePlayer>().Value.Paused = true;
            game.Begin(one);
            game.Frames(20);
            var made = MadeIn(game, frames: 20);
            Check(made == 0, $"a {track.Kind} track makes no garbage as it plays: {made} bytes in 20 frames");
            one.Despawn();
            game.Frames(1);
        }
        entity.Get<TimelinePlayer>().Value.Paused = false;
        game.Frames(1);
        Check(MadeIn(game, frames: 20) == 0, "nor do all of them together");
    }

    private static long MadeIn(Game game, int frames)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < frames; frame++) game.Timelines.Update(1f / 60, 1f / 60);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
