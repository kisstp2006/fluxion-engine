// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>A still world as a tool shows a time of a timeline in it: the same however the time was come to, and to the byte as it was once it is put back.</summary>
internal static class PoseTests
{
    public static void Run()
    {
        LooksTheSameHoweverCome();
        PosesClips();
        PlaysWhatIsOpenInPlaceOfFiles();
        PosesFiguresAndFaces();
        PosesSprites();
        SaysWhatFieldsAre();
        PosesAndPutsBack();
        TakesOneThatChanged();
        PutsBackLongNumbers();
    }

    /// <summary>All that the world's entities have, to the byte.</summary>
    public static string StateOf(GameWorld world)
    {
        var text = new System.Text.StringBuilder();
        foreach (var root in world.Roots) Add(root);
        return text.ToString();

        void Add(Entity entity)
        {
            text.Append(entity.Id).Append(' ').AppendLine();
            var entities = world.Entities;
            foreach (var id in entities.ComponentsOf(entities.ArchetypeOf(entity.Id)))
            {
                var info = entities.InfoOf(id);
                text.Append(info.Name).Append(':').AppendLine(info.Size == 0 ? "" : Convert.ToHexString(MemoryMarshal.CreateReadOnlySpan(ref entities.Find<byte>(entity.Id, id), info.Size)));
            }
            foreach (var child in entity.Children) Add(child);
        }
    }

    /// <summary>Checks that two states are the same, and says which lines are not.</summary>
    private static void Same(string before, string now, string what)
    {
        var (first, second) = (before.Split('\n'), now.Split('\n'));
        for (var at = 0; at < Math.Min(first.Length, second.Length); at++)
            if (first[at] != second[at]) Checks.Check(false, $"{what}\n was {first[at]}\n is  {second[at]}");
        Checks.Check(before == now, what);
    }

    private static float[] Numbers(string json) => [.. JsonNode.Parse(json)!.AsObject().Select(static number => number.Value!.GetValue<float>())];

    private static long CountOf(GameWorld world) => world.Entities.Count;

    /// <summary>A door with a lamp under it, and a timeline that moves, turns, colours and switches them.</summary>
    private static (Entity Door, Entity Lamp, Timeline Timeline) DoorOf(Game game)
    {
        var door = game.Spawn("Door", new Transform3D { Position = new Vector3(0.1f, 0.2f, 0.3f), Rotation = new Quaternion(0.1f, 0.7f, 0.3f, 0.6f) });
        var lamp = game.Spawn("Lamp", new Lamp { Strength = 0.7f, Exact = 0.1, Charge = long.MaxValue - 1, Tint = new(0.3f, 0.6f, 0.9f, 0.5f), Mode = LampMode.SlowFlicker });
        lamp.SetParent(door);
        lamp.Add(new Transform3D());
        var timeline = new Timeline
        {
            Length = 2, Roles = { new TimelineRole("lamp") { Path = "Lamp" } },
            Tracks =
            {
                new PropertyTrack("Transform3D.position") { Id = "a", Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1.7f, new Vector3(1, 8, 3)) } },
                new PropertyTrack("Transform3D.rotation") { Id = "b", Keys = { TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(2, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1)) } },
                new PropertyTrack("Transform3D.position.y") { Id = "c", Keys = { TimelineKey.Of(0.5f, 0f), TimelineKey.Of(1, 5f, Ease.QuadOut) } },
                new PropertyTrack("Lamp.tint") { Id = "d", Role = "lamp", Keys = { TimelineKey.Of(0, "#000000"), TimelineKey.Of(1, "#ffcc66") } },
                new SwitchTrack { Id = "g", Role = "lamp", Keys = { TimelineKey.Of(1, false), TimelineKey.Of(1.5f, true) } },
                new PropertyTrack("Lamp.is_lit") { Id = "h", Role = "lamp", Keys = { TimelineKey.Of(1, true) } },
                new EventTrack { Id = "i", Marks = { new TimelineMark(0, "opens") } },
                new PropertyTrack("Lamp.colour") { Id = "x", Role = "lamp", Keys = { TimelineKey.Of(1, true) } },
            },
        };
        return (door, lamp, timeline);
    }

    private static void PosesAndPutsBack()
    {
        using var game = new Game();
        var (door, lamp, timeline) = DoorOf(game);
        var hears = game.World.Spawn();
        var before = StateOf(game.World);
        using (var pose = new TimelinePose(game.Application, game.World))
        {
            foreach (var time in (float[])[0, 0.5f, 1.2f, 1.9f, 2, 0.3f])
            {
                pose.Show(timeline, door.Id, time);
                game.World.Look();
                Check(StateOf(game.World) != before, "a time is shown");
                Check(lamp.Enabled == time is not (1.2f), "with what is on and off then");
                pose.PutBack();
                Same(before, StateOf(game.World), $"and all is as it was, to the byte, after {time}");
            }
            Check(pose.Problems.Count == 1 && pose.Problems["x"].Contains("the field does not exist"), "what moves nothing says why");
            pose.Show(timeline, door.Id, 5);
            Check(pose.Time == 2 && pose.IsShown && door.Get<Transform3D>().Value.Position == new Vector3(1, 5, 3), "no further than its end");
        }
        Check(StateOf(game.World) == before, "and put back as the tool goes");
        Check(hears.IsAlive && CountOf(game.World) == 3, "nothing was made");
    }

    private static void PutsBackLongNumbers()
    {
        using var game = new Game();
        var (door, _, timeline) = DoorOf(game);
        timeline.Tracks.AddRange([
                new PropertyTrack("Lamp.exact") { Id = "e", Role = "lamp", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 1f) } },
                new PropertyTrack("Lamp.charge") { Id = "f", Role = "lamp", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 100f) } },
        ]);
        var before = StateOf(game.World);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, door.Id, 1);
        pose.PutBack();
        Same(before, StateOf(game.World), "numbers longer than a track's come back whole");
    }

    private static void LooksTheSameHoweverCome()
    {
        using var game = new Game();
        var (door, _, timeline) = DoorOf(game);
        using var pose = new TimelinePose(game.Application, game.World);
        float[] times = [0, 0.1f, 0.25f, 0.5f, 0.75f, 1, 1.25f, 1.5f, 1.7f, 2];
        string At(float time)
        {
            pose.Show(timeline, door.Id, time);
            game.World.Look();
            return StateOf(game.World);
        }

        var forward = times.Select(At).ToArray();
        var backward = times.Reverse().Select(At).Reverse().ToArray();
        int[] leaps = [3, 9, 0, 7, 1, 8, 2, 6, 4, 5];
        Check(forward.SequenceEqual(backward), "come to from before or from behind, a time is the same to the byte");
        Check(leaps.All(at => At(times[at]) == forward[at]), "and by leaps");

        // And as the game has it when it plays there.
        var player = PlayerFor(door, timeline, game);
        pose.PutBack();
        foreach (var frame in Enumerable.Range(1, 16))
        {
            game.Frames(1);
            var played = (door.Get<Transform3D>().Value, SceneParts.All(door.World.EntityOf(door.World.Tree.FindPath(door.Id, "Lamp"))));
            var time = player().Time;
            Check(time == frame * Game.Eighth, "the game plays on");
            using var other = new Game();
            var (otherDoor, otherLamp, _) = DoorOf(other);
            using var still = new TimelinePose(other.Application, other.World);
            still.Show(timeline, otherDoor.Id, time);
            Check(played.Item1.Equals(otherDoor.Get<Transform3D>().Value) && played.Item2 == SceneParts.All(otherLamp), $"shown still at {time}, it is as the game plays it");
        }
    }

    private static Func<TimelinePlayer> PlayerFor(Entity entity, Timeline timeline, Game game)
    {
        entity.Add(TimelinePlayer.Of(game.Add(timeline), autoplay: true));
        return () => entity.Get<TimelinePlayer>().Value;
    }

    private static void TakesOneThatChanged()
    {
        using var game = new Game();
        var (door, _, timeline) = DoorOf(game);
        var before = StateOf(game.World);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, door.Id, 1);
        var other = new Timeline { Length = 2 };
        other.Roles.AddRange(timeline.Roles);
        other.Tracks.AddRange(timeline.Tracks.Skip(3));
        other.Tracks.Insert(0, new PropertyTrack("Transform3D.position") { Id = "a", Keys = { TimelineKey.Of(0, new Vector3(7, 7, 7)) } });
        pose.Show(other, door.Id, 1);
        Check(door.Get<Transform3D>().Value.Position == new Vector3(7, 7, 7) && door.Get<Transform3D>().Value.Rotation.Y == 0.7f, "one that was changed is shown, and what it moves no more is back");
        pose.PutBack();
        Check(StateOf(game.World) == before, "and put back to the byte");

        // The player itself gives a role to another.
        var second = game.Spawn("Second", new Lamp { Strength = 3 });
        var player = TimelinePlayer.Of(default);
        player.Roles[0] = new RoleGiven { Role = "lamp", Entity = second.Id };
        door.Add(player);
        pose.Show(other, door.Id, 2);
        Check(second.Get<Lamp>().Value.Tint.R == 1, "with the roles that the player gives");
        pose.Show(other, default, 2);
        Check(second.Get<Lamp>().Value.Tint.R == 1 && pose.Problems.Count == other.Tracks.Count - 1 && pose.Problems["a"].Contains("no role is set"), "one that nobody plays says so of the tracks that want its player");
    }

    private static void PlaysWhatIsOpenInPlaceOfFiles()
    {
        using var game = new Game();
        var (door, lamp, _) = DoorOf(game);
        const string Opens = """{ "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 1, "value": [8, 0, 0] } ] }""";
        var library = game.Write("opens.anim", $$"""{ "fluxion_animation": 1, "animations": [ { "name": "open", "length": 1, "tracks": [ {{Opens}} ] }, { "name": "shut", "length": 1, "tracks": [ {{Opens}} ] } ] }""");
        var inner = game.Write("lamp.timeline", """
            { "fluxion_timeline": 1, "length": 1, "roles": { "lamp": {} }, "tracks": { "a": { "kind": "property", "role": "lamp", "field": "Lamp.strength", "keys": [ { "time": 0, "value": 1 } ] } } }
            """);
        var outer = new Timeline
        {
            Length = 4, Roles = { new TimelineRole("lamp") { Path = "Lamp" } },
            Tracks =
            {
                new ClipTrack { Id = "a", Blocks = { new ClipBlock { Library = library, Clip = "open" }, new ClipBlock { At = 2, Library = library, Clip = "shut" } } },
                new SubTimelineTrack { Id = "b", Blocks = { new SubTimelineBlock { At = 1, Speed = 0.5f, Timeline = inner } } },
            },
        };
        var before = StateOf(game.World);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(outer, door.Id, 2);
        Check(lamp.Get<Lamp>().Value.Strength == 1 && door.Get<Transform3D>().Value.Position.X == 0, "blocks play their files");

        var open = new Timeline { Length = 1, Roles = { new TimelineRole("lamp") }, Tracks = { new PropertyTrack("Lamp.strength") { Id = "a", Role = "lamp", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 8f) } }, new PropertyTrack("Lamp.strength") { Id = "z", Role = "nobody", Keys = { TimelineKey.Of(0, 0f) } } } };
        pose.PlayInstead(inner, open);
        var clip = new AnimationClip("open") { Length = 1, Tracks = { new AnimationTrack("", "Transform3D.position") { Keys = { new(0, TrackValue.Of(new Vector3(0, 3, 0))) } }, new AnimationTrack("Nobody", "Transform3D.position") { Keys = { new(0, TrackValue.Of(Vector3.Zero)) } } } };
        pose.PlayInstead(library, clip);
        pose.Show(outer, door.Id, 2);
        Check(lamp.Get<Lamp>().Value.Strength == 4, $"or what is given in place of one, by the block's time: {lamp.Get<Lamp>().Value.Strength}");
        pose.Show(outer, door.Id, 0.5f);
        Check(door.Get<Transform3D>().Value.Position == new Vector3(0, 3, 0), "of a library the one clip alone");
        Check(pose.ProblemsIn(open).Keys.Single() == "z" && pose.ProblemsIn(clip).Keys.Single() == "1" && pose.Problems.Count == 0, "and what is wrong in each is told of it");
        pose.Show(outer, door.Id, 2.5f);
        Check(door.Get<Transform3D>().Value.Position.X == 4 && pose.Problems.Count == 0, $"and its others are as in the file: {string.Join(", ", pose.Problems)}");
        pose.PlayFiles();
        pose.Show(outer, door.Id, 0.5f);
        Check(door.Get<Transform3D>().Value.Position.X == 4, "until the files are to be played again");
        pose.PutBack();
        Check(StateOf(game.World) == before, "and all is put back to the byte");
    }

    private static void PosesClips()
    {
        using var game = new Game();
        var (door, lamp, _) = DoorOf(game);
        var before = StateOf(game.World);
        var clip = AnimationFile.Read("""
            { "fluxion_animation": 1, "animations": [ { "name": "open", "length": 1, "loop": "repeat", "tracks": [
              { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 1, "value": [8, 0, 0] } ] },
              { "target": "Lamp", "property": "Lamp.strength", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 4 } ] },
              { "target": "Knob", "property": "Lamp.strength", "keys": [ { "time": 0, "value": 0 } ] } ] } ] }
            """, "door.anim").Find("open")!;
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(clip, door.Id, 0.5f);
        Check(door.Get<Transform3D>().Value.Position.X == 4 && lamp.Get<Lamp>().Value.Strength == 2, "a clip is shown under its root, with no player");
        Check(pose.Problems.Count == 1 && pose.Problems["2"].Contains("the entity does not exist"), "and says which of its tracks move nothing");
        Check(pose.ValueOf(lamp.Id, "Lamp/strength") == "2" && pose.ValueOf(lamp.Id, "Lamp/tint") is null, "a field is told as it is shown");
        pose.Show(clip, door.Id, 1);
        Check(door.Get<Transform3D>().Value.Position.X == 8, "at its end it is at its end, though it goes round");
        pose.PutBack();
        Check(StateOf(game.World) == before, "and put back to the byte");
    }

    private static void PosesFiguresAndFaces()
    {
        using var game = new Game();
        var world = game.World;
        var root = game.Spawn("Figure", new Transform3D());
        root.Add(Skeleton3D.Of(game.Application.Resources.Add("bones", new Skeleton([new Bone("hip"), new Bone("hand", 0)]))));
        var pose3D = world.ModuleOrAdd<SkeletonPoses>().Of(root.Id)!;
        pose3D.Locals[1].Translation = new Vector3(0.1f, 0.2f, 0.3f);
        var face = game.Spawn("Face", MorphWeights3D.Of(game.Application.Resources.Add("face", new MorphSet(["shut", "open"]))));
        face.SetParent(root);
        face.Get<MorphWeights3D>().Value.Weights[1] = 0.3f;
        var set = new ExpressionSet([new Expression("blink") { Preset = ExpressionPreset.Blink, Morphs = [new MorphBind("Face", 0, 1)] }]);
        root.Add(Expressions3D.Of(game.Application.Resources.Add("set", set)));
        var before = StateOf(world);
        var bone = pose3D.Locals[1];
        var timeline = new Timeline
        {
            Length = 1, Roles = { new TimelineRole("face") { Path = "Face" } },
            Tracks =
            {
                new PropertyTrack("position") { Id = "a", Bone = "hand", Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1, Vector3.One) } },
                new PropertyTrack("rotation") { Id = "b", Bone = "hip", Keys = { TimelineKey.Of(0, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1)) } },
                new PropertyTrack("weight") { Id = "c", Expression = "blink", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 1f) } },
                new PropertyTrack("weight") { Id = "d", Role = "face", Morph = "open", Keys = { TimelineKey.Of(0, 1f) } },
                new PropertyTrack("position") { Id = "e", Bone = "tail", Keys = { TimelineKey.Of(0, Vector3.Zero) } },
            },
        };
        using var pose = new TimelinePose(game.Application, world);
        pose.Show(timeline, root.Id, 0.5f);
        Check(pose3D.Locals[1].Translation == new Vector3(0.5f), $"a bone is moved: {pose3D.Locals[1].Translation} {string.Join(", ", pose.Problems)}");
        Check(root.Get<Expressions3D>().Value.Blink == 0.5f && face.Get<MorphWeights3D>().Value.Weights is var weights && weights[0] == 0.5f && weights[1] == 1,
            "and an expression, drawn into the morphs that make it, beside a morph of its own track");
        Check(pose.Problems.Count == 1 && pose.Problems["e"].Contains("the bone does not exist"), "a bone that is not there is told of");
        Check(pose.ValueOf(root.Id, "Expressions3D/blink") == "0.5" && pose.ValueOf(root.Id, "Expressions3D/happy") is null, "an expression's weight is told, and no other");
        pose.PutBack();
        Check(StateOf(world) == before && pose3D.Locals[1] == bone && pose3D.Locals[0] == BoneTransform.Identity, "all of a figure is put back to the byte");
    }

    private static void PosesSprites()
    {
        using var game = new Game();
        var frames = new SpriteFrames("test")
        {
            Animations =
            {
                new SpriteAnimation("stand", 1) { Frames = { new SpriteFrame(default, 0, 0, 8, 8) } },
                new SpriteAnimation("run", 4) { Frames = { new SpriteFrame(default, 0, 0, 8, 8), new SpriteFrame(default, 8, 0, 4, 8), new SpriteFrame(default, 16, 0, 8, 8) } },
            },
        };
        var id = game.Application.Plugins.Service<Graphics2D>().SpriteFrames.Add(frames);
        var hero = game.Spawn("Hero", new Transform2D());
        hero.Add(new Sprite2D());
        hero.Add(AnimatedSprite2D.Autoplaying(id, 0));
        var timeline = new Timeline
        {
            Length = 2,
            Tracks = { new SpriteTrack { Id = "a", Blocks = { new SpriteBlock { At = 0.5f, Length = 1, Animation = "run" }, new SpriteBlock { At = 1.75f, Animation = "jump" } } } },
        };
        game.World.Look();
        var own = hero.Get<Sprite2D>().Value;
        var before = StateOf(game.World);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, hero.Id, 0.875f);
        game.World.Look();
        Check(hero.Get<AnimatedSprite2D>().Value is { Animation: 1, Frame: 1, FrameProgress: 0.5f } && !hero.Get<Sprite2D>().Value.Equals(own), "a sprite shows the frame of the time");
        Check(pose.ValueOf(hero.Id, "AnimatedSprite2D/frame") == "1", "and says so");
        Check(pose.Problems["a"].Contains("jump"), "an animation that its frames have not is told of");
        pose.PutBack();
        Check(StateOf(game.World) == before, "and it has its own again, its picture too");
        pose.Show(timeline, hero.Id, 0.25f);
        Check(StateOf(game.World) == before, "before its block it shows its own");
        pose.PutBack();

        hero.Add(TimelinePlayer.Of(game.Add(timeline), autoplay: true));
        game.Frames(7);
        Check(hero.Get<AnimatedSprite2D>().Value is { Animation: 1, Frame: 1, FrameProgress: 0.5f }, "in the game the same");
        game.Frames(6);
        Check(hero.Get<AnimatedSprite2D>().Value is { Animation: 0, Playing: true }, "and after it its own goes on");
    }

    private static void SaysWhatFieldsAre()
    {
        using var game = new Game();
        var (door, lamp, timeline) = DoorOf(game);
        using var pose = new TimelinePose(game.Application, game.World);
        Check(pose.ValueOf(door.Id, "Transform3D/position") is null, "nothing is told while nothing is shown");
        pose.Show(timeline, door.Id, 1);
        Check(pose.ValueOf(door.Id, "Transform3D/position") is { } position && Numbers(position) is [_, 5, _], "a field that is moved, as a scene has it, with all that lies over it: " + pose.ValueOf(door.Id, "Transform3D/position"));
        Check(pose.ValueOf(door.Id, "Transform3D/position/y") == "5" && pose.ValueOf(door.Id, "Transform3D/rotation/w") is not null, "and a part of one");
        Check(pose.ValueOf(door.Id, "Transform3D/scale") is null && pose.ValueOf(lamp.Id, "Lamp/strength") is null && pose.ValueOf(lamp.Id, "Transform3D/position") is null, "none for what is left alone");
        Check(pose.ValueOf(lamp.Id, "enabled") == "false" && pose.ValueOf(door.Id, "enabled") is null, "and whether it is on");
        pose.Show(timeline, door.Id, 0);
        Check(pose.ValueOf(lamp.Id, "Lamp/tint") is { } tint && !tint.Contains("0.3"), "a value at a field's default is told too");
        Check(Numbers(pose.ValueOf(door.Id, "Transform3D/position")!) is [0, 0, 0], "in full: " + pose.ValueOf(door.Id, "Transform3D/position"));
    }
}
