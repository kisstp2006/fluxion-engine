// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Clips on a timeline: over nothing and over a player, coming in, going out and over into the next; and other timelines inside one.</summary>
internal static class ClipTests
{
    public static void Run()
    {
        PlaysOverNothing();
        FadesOverAPlayer();
        GoesOverIntoTheNext();
        ReadsAhead();
        PlaysOthersInside();
        ReadsAgainWhatChanged();
        EndsWhereItsLastRoundEnds();
        PassesOverWhatBeginsPastTheEnd();
        TriesWhatIsMissingAgain();
        MovesOnlyWhatItsMaskHas();
        MovesOnlyTheBonesOfItsMask();
    }

    /// <summary>Clips that hold a place: one x and y, one only x.</summary>
    private const string Clips = """
        { "fluxion_animation": 1, "animations": [
          { "name": "ten", "length": 1, "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 10 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 10 } ] } ] },
          { "name": "twenty", "length": 1, "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 20 } ] } ] },
          { "name": "along", "length": 0.5, "loop": "repeat", "tracks": [
            { "target": "Hand", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 4 } ] } ] } ] }
        """;

    private static Handle<AnimationLibrary> LibraryOf(Game game, out string id)
    {
        id = game.Write("moves.anim", Clips);
        return game.Application.Resources.Load<AnimationLibrary>(id);
    }

    private static Timeline Of(TimelineEnd end, float length, params ClipBlock[] blocks)
    {
        var track = new ClipTrack { Id = "a" };
        track.Blocks.AddRange(blocks);
        return new Timeline { Length = length, AtEnd = end, Tracks = { track } };
    }

    private static Vector2 PlaceOf(Entity entity) => new(entity.Get<Transform2D>().Value.X, entity.Get<Transform2D>().Value.Y);

    private static void PlaysOverNothing()
    {
        using var game = new Game();
        LibraryOf(game, out var library);
        var figure = game.Play(Of(TimelineEnd.PutBack, 2, new ClipBlock { At = 0.25f, Length = 1.5f, Library = library, Clip = "along", From = 0.125f, Speed = 2 }));
        figure.Add(Transform2D.At(3, 3));
        var hand = game.Spawn("Hand", Transform2D.At(100, 100));
        hand.SetParent(figure);
        game.Frames(1);
        Check(PlaceOf(hand).X == 100, "before its block nothing moves");
        game.Frames(1);
        Check(PlaceOf(hand).X == 1, "it begins as far in as it says");
        game.Frames(1);
        Check(PlaceOf(hand).X == 3, "at its own speed");
        game.Frames(1);
        Check(PlaceOf(hand).X == 1, "and round again, as the clip does");
        game.Frames(12);
        Check(PlaceOf(hand) == new Vector2(100, 100) && PlaceOf(figure) == new Vector2(3, 3), "and all is back");
    }

    private static void FadesOverAPlayer()
    {
        using var game = new Game();
        var handle = LibraryOf(game, out var library);
        var clips = game.Application.Resources.Get(handle)!;
        var figure = game.Play(Of(TimelineEnd.Keep, 2, new ClipBlock { At = 0.5f, Length = 1, Library = library, Clip = "twenty", Fade = 0.5f, FadeOut = 0.25f }));
        figure.Add(new Transform2D());
        var own = AnimationPlayer.Of(handle);
        own.Play((short)clips.IndexOf("ten"));
        figure.Add(own);
        game.Frames(4);
        Check(PlaceOf(figure) == new Vector2(10, 10), "its own player moves it");
        game.Frames(1);
        Check(PlaceOf(figure) == new Vector2(12.5f, 10), "the clip comes in over that: " + PlaceOf(figure));
        game.Frames(2);
        Check(PlaceOf(figure) == new Vector2(17.5f, 10), "further each frame, and what it does not move goes on");
        game.Frames(3);
        Check(PlaceOf(figure).X == 20, "all the way");
        game.Frames(1);
        Check(PlaceOf(figure).X == 15, "and out again");
        game.Frames(5);
        Check(PlaceOf(figure) == new Vector2(10, 10), "to where its player, which stands still by now, has it");
    }

    private static void GoesOverIntoTheNext()
    {
        using var game = new Game();
        LibraryOf(game, out var library);
        var figure = game.Play(Of(TimelineEnd.PutBack, 2,
            new ClipBlock { At = 0, Length = 1, Library = library, Clip = "ten", FadeOut = 0.5f },
            new ClipBlock { At = 0.5f, Length = 1, Library = library, Clip = "twenty" }));
        figure.Add(Transform2D.At(100, 100));
        game.Frames(4);
        Check(PlaceOf(figure) == new Vector2(10, 10), "the first alone");
        game.Frames(1);
        Check(PlaceOf(figure) == new Vector2(12.5f, 32.5f), "a quarter over: what both move goes from one to the other, and what only the first moves goes back: " + PlaceOf(figure));
        game.Frames(2);
        Check(PlaceOf(figure) == new Vector2(17.5f, 77.5f), "three quarters");
        game.Frames(1);
        Check(PlaceOf(figure) == new Vector2(20, 100), "all the way");
        game.Frames(6);
        Check(PlaceOf(figure) == new Vector2(100, 100), "and nothing of either after both");
    }

    private static void MovesOnlyWhatItsMaskHas()
    {
        using var game = new Game();
        var library = game.Write("whole.anim", """
            { "fluxion_animation": 1, "animations": [ { "name": "all", "length": 1, "tracks": [
              { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 10 } ] },
              { "target": "Arm", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 20 } ] },
              { "target": "Arm/Hand", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 30 } ] } ] } ] }
            """);
        Check(Moved(null) == (10, 20, 30, null), "without a mask it moves all");
        Check(Moved(new AnimationMask("") { Targets = { "Arm" } }) == (0, 20, 30, null), "with one what that has, and all below it");
        Check(Moved(new AnimationMask("") { Targets = { "Arm" }, Below = false }) == (0, 20, 0, null), "or that alone");
        Check(Moved(new AnimationMask("") { Targets = { "Arm", "Leg" } }) == (0, 20, 30, "'Leg' of the mask does not exist"), "what is not there is told, and the rest is moved");
        Check(Moved(new AnimationMask("") { Targets = { "Hat" } }) is (0, 0, 0, var why) && why!.Contains("the mask leaves out all that it moves", StringComparison.Ordinal), "one that has nothing of it is told too");

        (float Figure, float Arm, float Hand, string? Problem) Moved(AnimationMask? mask)
        {
            var figure = game.Spawn("Figure", new Transform2D());
            var (arm, hand, hat) = (game.Spawn("Arm", new Transform2D()), game.Spawn("Hand", new Transform2D()), game.Spawn("Hat", new Transform2D()));
            arm.SetParent(figure);
            hand.SetParent(arm);
            hat.SetParent(figure);
            using var pose = new TimelinePose(game.Application, game.World);
            pose.Show(new Timeline { Length = 1, Tracks = { new ClipTrack { Id = "a", Mask = mask, Blocks = { new ClipBlock { Library = library, Clip = "all" } } } } }, figure.Id, 0.5f);
            var (moved, problem) = ((PlaceOf(figure).X, PlaceOf(arm).X, PlaceOf(hand).X), pose.Problems.GetValueOrDefault("a"));
            pose.PutBack();
            Check((PlaceOf(figure).X, PlaceOf(arm).X, PlaceOf(hand).X) == (0, 0, 0), "and all is back");
            figure.Despawn();
            return (moved.Item1, moved.Item2, moved.Item3, problem);
        }
    }

    /// <summary>A wave of an arm over a walk: the bones of the arm by the one track, and the others by the other.</summary>
    private static void MovesOnlyTheBonesOfItsMask()
    {
        using var game = new Game();
        var library = game.Write("bones.anim", """
            { "fluxion_animation": 1, "animations": [
              { "name": "walk", "length": 1, "tracks": [
                { "target": "", "property": "position", "bone": "hip", "keys": [ { "time": 0, "value": [0, 2, 0] } ] },
                { "target": "", "property": "position", "bone": "upper", "keys": [ { "time": 0, "value": [2, 0, 0] } ] },
                { "target": "", "property": "position", "bone": "hand", "keys": [ { "time": 0, "value": [2, 0, 0] } ] } ] },
              { "name": "wave", "length": 1, "tracks": [
                { "target": "", "property": "position", "bone": "hip", "keys": [ { "time": 0, "value": [0, 5, 0] } ] },
                { "target": "", "property": "position", "bone": "upper", "keys": [ { "time": 0, "value": [5, 0, 0] } ] },
                { "target": "", "property": "position", "bone": "hand", "keys": [ { "time": 0, "value": [5, 0, 0] } ] } ] } ] }
            """);
        var figure = LimbTests.Figure(game, "Figure", Vector3.Zero);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(new Timeline
        {
            Length = 1,
            Tracks =
            {
                new ClipTrack { Id = "walk", Blocks = { new ClipBlock { Library = library, Clip = "walk" } } },
                new ClipTrack { Id = "wave", Mask = new AnimationMask("") { Bones = { new MaskBone("", "upper") } }, Blocks = { new ClipBlock { Library = library, Clip = "wave" } } },
            },
        }, figure.Id, 0.5f);
        Check(pose.Problems.Count == 0, "a mask of bones is whole: " + string.Join("; ", pose.Problems.Values));
        var bones = game.World.ModuleOrAdd<Fluxion.Animation.Skeletons.SkeletonPoses>().Of(figure.Id)!;
        Check((bones.Locals[0].Translation, bones.Locals[1].Translation, bones.Locals[3].Translation) == (new Vector3(0, 2, 0), new Vector3(5, 0, 0), new Vector3(5, 0, 0)), "the arm waves, and the hip goes on walking: "
            + bones.Locals[0].Translation + bones.Locals[1].Translation + bones.Locals[3].Translation);
    }

    private static void ReadsAhead()
    {
        using var game = new Game();
        game.Write("later.anim", Clips);
        var inner = game.Write("inner.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": { "a": { "kind": "clip", "blocks": [
              { "at": 0, "library": "{{game.Application.Files.Assets.EnsureId("res://later.anim")}}", "clip": "ten" } ] } } }
            """);
        var outer = game.Write("outer.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": { "a": { "kind": "timeline", "blocks": [ { "at": 0, "timeline": "{{inner}}" } ] } } }
            """);
        var figure = game.World.Spawn(TimelinePlayer.Of(game.Application.Resources.LoadAsync<Timeline>(outer), autoplay: false), new Transform2D());
        for (var frame = 0; frame < 500 && !game.Application.Resources.Held<AnimationLibrary>().Any(); frame++)
        {
            game.Frames(1);
            Thread.Sleep(1);
        }
        Check(game.Application.Resources.Held<AnimationLibrary>().Any(), "what a timeline and those inside it name is read before anyone plays it");
        game.Frames(2);
        figure.Get<TimelinePlayer>().Value.Play();
        game.Frames(1);
        Check(PlaceOf(figure).X == 10, "and is there with the first frame");
        figure.Despawn();
        game.Frames(2);
        Check(!game.Application.Resources.Held<AnimationLibrary>().Any(), "and let go of with the player");

        var missing = game.Play(Of(TimelineEnd.Keep, 1, new ClipBlock { Library = "uid://11111111-2222-4333-8444-555555555555", Clip = "ten" }, new ClipBlock { At = 0.5f, Library = game.Application.Files.Assets.EnsureId("res://later.anim").ToString(), Clip = "none" }));
        for (var frame = 0; frame < 500 && missing.Get<TimelinePlayer>().Value.Time == 0; frame++)
        {
            game.Frames(1);
            Thread.Sleep(1);
        }
        Check(missing.Get<TimelinePlayer>().Value.Time > 0 && game.Timelines.ProblemsOf(missing.Id).Count() == 1, "a file that cannot be had holds nothing up, and is told of");
    }

    private static void PlaysOthersInside()
    {
        using var game = new Game();
        var hero = game.Spawn("Hero", Transform2D.At(100, 100));
        var other = game.Spawn("Other", Transform2D.At(100, 100));
        string Inner(string end) => game.Write($"{end}.timeline", $$"""
            { "fluxion_timeline": 1, "length": 0.5, "at_end": "{{end}}", "roles": { "actor": {}, "hero": { "entity": "8f0c7a4e-1b2d-4c3e-9f50-a1b2c3d4e5f6" } }, "tracks": {
              "a": { "kind": "property", "role": "actor", "field": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 8 } ] },
              "b": { "kind": "property", "role": "hero", "field": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 8 } ] },
              "c": { "kind": "event", "marks": [ { "at": 0, "name": "begins" }, { "at": 0.25, "name": "middle" }, { "at": 0.5, "name": "ends" } ] } } }
            """);
        var (kept, back) = (Inner("keep"), Inner("put_back"));
        Timeline Outer(string inner, TimelineEnd end) => new()
        {
            Length = 2, AtEnd = end, Roles = { new TimelineRole("hero") { Entity = hero.World.Tree.UuidOrNew(hero.Id) }, new("someone") { Entity = other.World.Tree.UuidOrNew(other.Id) } },
            Tracks = { new SubTimelineTrack { Id = "a", Blocks = { new SubTimelineBlock { At = 0.5f, Speed = 0.5f, Timeline = inner, Roles = { ["actor"] = "someone" } } } } },
        };
        game.Application.Resources.Load<Timeline>(kept);
        game.Application.Resources.Load<Timeline>(back);

        var player = game.Play(Outer(back, TimelineEnd.PutBack));
        var door = new Door();
        Fluxion.Core.Scripting.EntityScripts.AddScript(player, door);
        game.Frames(3);
        Check(PlaceOf(other).X == 100, "not before its time");
        game.Frames(3);
        Check(PlaceOf(other) == new Vector2(2, 100) && PlaceOf(hero) == new Vector2(100, 2), "inside, at the block's speed; roles by the block's words, or by their name");
        Check(door.Heard is ["begins"], "and its marks at its times: " + string.Join(", ", door.Heard));
        game.Frames(6);
        Check(PlaceOf(other).X == 8 && string.Join(", ", door.Heard) == "begins, middle, ends", "to its end: " + string.Join(", ", door.Heard));
        game.Frames(1);
        Check(PlaceOf(other).X == 100 && PlaceOf(hero).Y == 100, "after which, as its file says, it is gone");
        player.Despawn();

        player = game.Play(Outer(kept, TimelineEnd.PutBack));
        game.Frames(14);
        Check(PlaceOf(other).X == 8, "or stays until the outer one is over");
        player.Get<TimelinePlayer>().Value.Seek(0.25f);
        game.Frames(1);
        Check(PlaceOf(other).X == 100, "gone again before its time");
        player.Get<TimelinePlayer>().Value.Seek(1.75f);
        game.Frames(1);
        Check(PlaceOf(other).X == 8, "and there after it, though nobody saw it play");
        game.Frames(2);
        Check(PlaceOf(other).X == 100, "and all back at the end");

        var self = game.Write("self.timeline", "{ \"fluxion_timeline\": 1, \"length\": 1, \"tracks\": {} }");
        game.Write("self.timeline", $$"""{ "fluxion_timeline": 1, "length": 1, "tracks": { "a": { "kind": "timeline", "blocks": [ { "at": 0, "timeline": "{{self}}" } ] } } }""");
        var circle = game.World.Spawn(TimelinePlayer.Of(game.Application.Resources.Load<Timeline>(self), autoplay: true));
        game.Frames(3);
        Check(game.Timelines.ProblemsOf(circle.Id).Single().Value.Contains("contains itself"), "one that would play itself does not, and says so");
    }

    private static void ReadsAgainWhatChanged()
    {
        using var game = new Game();
        string Text(int to) => $$"""
            { "fluxion_timeline": 1, "length": 1, "at_end": "put_back", "tracks": { "a": { "kind": "property", "field": "Transform2D.x", "keys": [ { "time": 0, "value": {{to}} } ] } } }
            """;
        var id = game.Write("again.timeline", Text(5));
        var entity = game.World.Spawn(TimelinePlayer.Of(game.Application.Resources.Load<Timeline>(id), autoplay: true), Transform2D.At(100, 0));
        entity.Get<TimelinePlayer>().Value.Loop = LoopMode.Repeat;
        game.Frames(2);
        Check(PlaceOf(entity).X == 5, "as its file says");
        game.Write("again.timeline", Text(6));
        game.Application.Resources.Reload(["res://again.timeline"]);
        for (var frame = 0; frame < 500 && PlaceOf(entity).X == 5; frame++)
        {
            game.Frames(1);
            Thread.Sleep(1);
        }
        Check(PlaceOf(entity).X == 6, "and as it says once it was written anew, while it plays");
        entity.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
        Check(PlaceOf(entity).X == 100, "with what was there before");
    }

    private static void EndsWhereItsLastRoundEnds()
    {
        using var game = new Game();
        LibraryOf(game, out var library);
        Entity Hand(TimelineEnd end, float length, float speed = 1)
        {
            var hand = game.Spawn("Hand", Transform2D.At(100, 100));
            hand.SetParent(game.Play(Of(end, 1, new ClipBlock { Length = length, Speed = speed, Library = library, Clip = "along" })));
            return hand;
        }
        var (kept, held, inTheMiddle, part) = (Hand(TimelineEnd.Keep, 1), Hand(TimelineEnd.Hold, 1), Hand(TimelineEnd.Hold, 0.5f), Hand(TimelineEnd.Keep, 1, 0.75f));
        game.Frames(4);
        Check(PlaceOf(inTheMiddle).X == 4, "a clip that goes round is at its end where its block ends with a round: " + PlaceOf(inTheMiddle).X);
        Check(PlaceOf(kept).X == 0, "while one that goes on begins its next");
        game.Frames(6);
        Check(PlaceOf(kept).X == 4 && PlaceOf(held).X == 4, $"left or held at the end of the timeline too: {PlaceOf(kept).X} {PlaceOf(held).X}");
        Check(PlaceOf(part).X == 2, "and one that ends within a round is where it is there: " + PlaceOf(part).X);
    }

    private static void PassesOverWhatBeginsPastTheEnd()
    {
        using var game = new Game();
        var inner = game.Write("short.timeline", """
            { "fluxion_timeline": 1, "length": 0.5, "tracks": { "a": { "kind": "event", "marks": [ { "at": 0.5, "name": "inside" } ] } } }
            """);
        game.Application.Resources.Load<Timeline>(inner);
        var player = game.Play(new Timeline
        {
            Length = 2,
            Tracks =
            {
                new SubTimelineTrack { Id = "a", Blocks = { new SubTimelineBlock { At = 0.5f, From = 0.75f, Timeline = inner }, new SubTimelineBlock { At = 1, From = 0.75f, Length = 0.5f, Timeline = inner } } },
                new EventTrack { Id = "b", Marks = { new TimelineMark(1.5f, "outside") } },
            },
        });
        var door = new Door();
        Fluxion.Core.Scripting.EntityScripts.AddScript(player, door);
        game.Frames(17);
        Check(string.Join(", ", door.Heard) == "outside, finished", "a timeline that is begun past its end has nothing to say, and the one around it goes on: " + string.Join(", ", door.Heard));
        player.Get<TimelinePlayer>().Value.Play();
        game.Frames(1);
        player.Get<TimelinePlayer>().Value.Skip();
        game.Frames(1);
        Check(door.Heard.Count(static heard => heard == "finished") == 2, "also when it is skipped");
    }

    private static void TriesWhatIsMissingAgain()
    {
        using var game = new Game();
        var library = game.Write("figure.anim", """
            { "fluxion_animation": 1, "animations": [ { "name": "wave", "length": 1, "loop": "repeat", "tracks": [
              { "target": "Hand", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 7 } ] },
              { "target": "Finger", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 8 } ] } ] } ] }
            """);
        game.Application.Resources.Load<AnimationLibrary>(library);
        var figure = game.Play(new Timeline
        {
            Length = 1, Roles = { new TimelineRole("lamp") { Path = "Lamp" } },
            Tracks = { new ClipTrack { Id = "a", Blocks = { new ClipBlock { Library = library, Clip = "wave" } } }, new PropertyTrack("Transform2D.x") { Id = "b", Role = "lamp", Keys = { TimelineKey.Of(0, 9f) } } },
        }, static setup => setup.Player.Loop = LoopMode.Repeat);
        Entity Under(string name)
        {
            var made = game.Spawn(name, new Transform2D());
            made.SetParent(figure);
            return made;
        }
        var hand = Under("Hand");
        game.Frames(20);
        Check(PlaceOf(hand).X == 7, "a clip moves what is there of the things it names");
        var lamp = Under("Lamp");
        game.Frames(1);
        Check(PlaceOf(lamp).X == 9, "what comes after a while is found at once");
        // As in a game that spawns something each frame.
        const int Spawned = 200;
        long made = 0;
        for (var frame = 0; frame < Spawned; frame++)
        {
            var spawned = game.World.Spawn(new Transform2D());
            game.Frames(1);
            spawned.Despawn();
            var before = GC.GetAllocatedBytesForCurrentThread();
            game.Timelines.Update(1f / 60, 1f / 60);
            made += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Check(made == 0, $"a clip that misses a thing makes no garbage as others come and go: {made} bytes in {Spawned} frames");
        lamp.Despawn();
        game.Frames(1);
        var finger = Under("Finger");
        lamp = Under("Lamp");
        for (var frame = 0; frame < 5; frame++)
        {
            game.World.Spawn(new Transform2D());
            game.Frames(1);
        }
        Check(PlaceOf(finger).X == 8 && PlaceOf(lamp).X == 9, "and all that comes is found within half a second");
    }
}
