// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>The way that a thing goes through the world, worked out for many times while one of them is shown.</summary>
internal static class WayTests
{
    private const float Close = 0.001f;

    public static void Run()
    {
        GoesWithItsParent();
        IsVisited();
        GoesOnAPlane();
        GoesWithBones();
        GoesInsideAnother();
        GoesInAClip();
        LeavesAllElse();
        IsQuick();
    }

    private static void Same(Vector3 is_, Vector3 wanted, string what) => Check(Vector3.Distance(is_, wanted) < Close, $"{what}: {is_} is not {wanted}");

    internal static void Give(Timeline timeline, string role, Entity entity) => timeline.Roles.Add(new TimelineRole(role) { Entity = entity.World.Tree.UuidOrNew(entity.Id) });

    private static PropertyTrack Moves(string role, string field, params (float Time, object Value)[] keys)
    {
        var made = new PropertyTrack(field) { Id = $"{role} {field}", Role = role };
        made.Keys.AddRange(keys.Select(static key => key.Value is Vector3 place ? TimelineKey.Of(key.Time, place) : TimelineKey.Of(key.Time, (Quaternion)key.Value)));
        return made;
    }

    private static void GoesWithItsParent()
    {
        using var game = new Game();
        var (arm, hand) = (game.Spawn("arm", new Transform3D { Position = new Vector3(0, 1, 0) }), game.Spawn("hand", new Transform3D()));
        hand.SetParent(arm);
        var timeline = new Timeline
        {
            Length = 2,
            Tracks =
            {
                Moves("arm", "Transform3D.rotation", (0, Quaternion.Identity), (1, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2))),
                Moves("hand", "Transform3D.position", (0, Vector3.UnitX), (2, 3 * Vector3.UnitX)),
            },
        };
        Give(timeline, "arm", arm);
        Give(timeline, "hand", hand);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0.5f);
        var way = new WayPoint[3];
        Check(pose.TryWay(new BoneAt(hand.Id), [0, 1, 2], way), "a thing that a track moves has a way");
        Same(way[0].Place, new Vector3(1, 1, 0), "it begins where its first key has it");
        Same(way[1].Place, new Vector3(0, 1, -2), "goes along with what it hangs from");
        Same(way[2].Place, new Vector3(0, 1, -3), "and ends at the last");
        Same(Vector3.Transform(2 * Vector3.UnitX, way[1].Around), way[1].Place, "a place of its own is one of the world by what is around it then");
        Check(pose.TryWay(new BoneAt(arm.Id), [1], way), "what is only turned has one too");
        Same(way[0].Place, Vector3.UnitY, "that stays where it is");
        Check(arm.Get<Transform3D>().Value.Rotation.Y is > 0.38f and < 0.39f && hand.Get<Transform3D>().Value.Position.X == 1.5f, "the time that was shown is shown again");
        Check(!pose.TryWay(new BoneAt(game.Spawn("other", new Transform3D()).Id), [0], way), "what nothing moves has no way");
        pose.PutBack();
        Check(!pose.TryWay(new BoneAt(hand.Id), [0], way), "and nothing has while no time is shown");
    }

    /// <summary>All stands as at other times while somebody looks, also when that one fails, and afterwards as before.</summary>
    private static void IsVisited()
    {
        using var game = new Game();
        var (arm, hand) = (game.Spawn("arm", new Transform3D()), game.Spawn("hand", new Transform3D()));
        hand.SetParent(arm);
        var timeline = new Timeline { Length = 2, Tracks = { Moves("arm", "Transform3D.position", (0, Vector3.Zero), (2, 2 * Vector3.UnitY)), Moves("hand", "Transform3D.position", (0, Vector3.UnitX), (2, 3 * Vector3.UnitX)) } };
        Give(timeline, "arm", arm);
        Give(timeline, "hand", hand);
        using var pose = new TimelinePose(game.Application, game.World);
        Check(!pose.Visit([0], static _ => throw new InvalidOperationException()), "with nothing shown nobody is asked");
        pose.Show(timeline, default, 0.5f);
        var places = new Vector3[3];
        Check(pose.Visit([2, 0, 1], at => places[at] = Where()), "what is shown stands at other times");
        Same(places[0], new Vector3(3, 2, 0), "in the order that was asked for");
        Same(places[1], new Vector3(1, 0, 0), "also at an earlier one");
        Same(places[2], new Vector3(2, 1, 0), "each as if it had been shown");
        Same(Where(), new Vector3(1.5f, 0.5f, 0), "afterwards it is as before");
        var hasFailed = false;
        try { pose.Visit([2], static _ => throw new InvalidOperationException()); }
        catch (InvalidOperationException) { hasFailed = true; }
        Check(hasFailed, "a fault of who looks is told");
        Same(Where(), new Vector3(1.5f, 0.5f, 0), "and still all is as before");
        pose.PutBack();
        Same(hand.Get<Transform3D>().Value.Position, Vector3.Zero, "and what was there before the timeline comes back");

        Vector3 Where() => game.World.ModuleOrAdd<Transforms3D>().TryWorldTransform(hand.Id, out var placed) ? placed.Position : default;
    }

    private static void GoesOnAPlane()
    {
        using var game = new Game();
        var (ship, gun) = (game.Spawn("ship", new Transform2D { X = 100, Rotation = MathF.PI / 2, ScaleX = 2, ScaleY = 2 }), game.Spawn("gun", new Transform2D()));
        gun.SetParent(ship);
        var track = new PropertyTrack("Transform2D.x,y") { Id = "gun", Role = "gun", Keys = { TimelineKey.Of(0, new Vector2(0, 0)), TimelineKey.Of(1, new Vector2(10, 0)) } };
        var timeline = new Timeline { Length = 1, Tracks = { track } };
        Give(timeline, "gun", gun);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0);
        var way = new WayPoint[2];
        Check(pose.TryWay(new BoneAt(gun.Id), [0.5f, 1], way), "a thing on a plane has a way too");
        Same(way[0].Place, new Vector3(100, 10, 0), "turned and as large as what it hangs from");
        Same(Vector3.Transform(new Vector3(10, 0, 0), way[1].Around), way[1].Place, "by which its keys are placed");
    }

    private static void GoesWithBones()
    {
        using var game = new Game();
        var figure = game.Spawn("figure", new Transform3D { Position = new Vector3(0, 0, 2) });
        figure.Add(Skeleton3D.Of(game.Application.Resources.Add("bones", new Skeleton([new Bone("hip"), new Bone("hand", 0) { Rest = BoneTransform.At(new Vector3(0, 1, 0)) }]))));
        var held = game.Spawn("held", new Transform3D());
        held.SetParent(figure);
        held.Add(BoneAttachment3D.Of("hand"));
        var turns = new PropertyTrack("rotation") { Id = "turns", Role = "figure", Bone = "hip", Keys = { TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(1, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)) } };
        var timeline = new Timeline { Length = 1, Tracks = { turns } };
        Give(timeline, "figure", figure);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0);
        var way = new WayPoint[2];
        Check(pose.TryWay(new BoneAt(figure.Id, 1), [0, 1], way), "a bone has a way");
        Same(way[0].Place, new Vector3(0, 1, 2), "from where it is at rest");
        Same(way[1].Place, new Vector3(0, 0, 3), "with the bone above it");
        Check(pose.TryWay(new BoneAt(held.Id), [0, 1], way), "and what hangs from it");
        Same(way[1].Place, new Vector3(0, 0, 3), "goes the same way");
        Check(!pose.TryWay(new BoneAt(figure.Id), [0, 1], way), "while the figure itself stands");
    }

    private static void GoesInsideAnother()
    {
        using var game = new Game();
        var thing = game.Spawn("thing", new Transform3D());
        var id = game.Write("inner.timeline", """
            { "fluxion_timeline": 1, "length": 1, "roles": { "who": { "path": "" } }, "tracks": { "m": { "kind": "property", "role": "who", "field": "Transform3D.position.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 4 } ] } } }
            """);
        var inside = new SubTimelineTrack { Id = "inside" };
        inside.Blocks.Add(new SubTimelineBlock { At = 1, Timeline = id });
        using var pose = new TimelinePose(game.Application, game.World);
        var way = new WayPoint[2];
        for (var turn = 0; turn < 100 && !(pose.IsShown && pose.TryWay(new BoneAt(thing.Id), [1.5f, 2], way)); turn++)
        {
            game.Frames(1);
            pose.Show(new Timeline { Length = 3, Tracks = { inside } }, thing.Id, 0);
            Thread.Sleep(10);
        }
        Same(way[0].Place, 2 * Vector3.UnitX, "what a timeline inside it moves is where it is at the outer's time");
        Same(way[1].Place, 4 * Vector3.UnitX, "to its end");
    }

    private static void GoesInAClip()
    {
        using var game = new Game();
        var thing = game.Spawn("thing", new Transform3D());
        var clip = new AnimationClip("moves") { Length = 1, Tracks = { new AnimationTrack("", "Transform3D.position") { Keys = { new(0, TrackValue.Of(Vector3.Zero)), new(1, TrackValue.Of(Vector3.UnitZ)) } } } };
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(clip, thing.Id, 0.25f);
        var way = new WayPoint[1];
        Check(pose.TryWay(new BoneAt(thing.Id), [0.5f], way), "a clip's thing has a way too");
        Same(way[0].Place, 0.5f * Vector3.UnitZ, "by the clip's keys");
        Check(thing.Get<Transform3D>().Value.Position.Z == 0.25f, "with its own time shown again");
    }

    private static void LeavesAllElse()
    {
        using var game = new Game();
        var (thing, lamp) = (game.Spawn("thing", new Transform3D()), game.Spawn("lamp", new Lamp { Strength = 0.7f }));
        var before = PoseTests.StateOf(game.World);
        var timeline = new Timeline
        {
            Length = 1,
            Tracks =
            {
                Moves("thing", "Transform3D.position", (0, Vector3.Zero), (1, Vector3.One)),
                new PropertyTrack("Lamp.strength") { Id = "lamp", Role = "lamp", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 1f) } },
                new SwitchTrack { Id = "off", Role = "lamp", Keys = { TimelineKey.Of(0, true), TimelineKey.Of(0.5f, false) } },
            },
        };
        Give(timeline, "thing", thing);
        Give(timeline, "lamp", lamp);
        before = PoseTests.StateOf(game.World);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0.25f);
        var shown = PoseTests.StateOf(game.World);
        Check(pose.TryWay(new BoneAt(thing.Id), [0, 0.75f], new WayPoint[2]), "it has a way");
        Check(PoseTests.StateOf(game.World) == shown, "and all is as it was shown, to the byte");
        pose.PutBack();
        Check(PoseTests.StateOf(game.World) == before, "and as it was found, once it is put back");
    }

    /// <summary>A person drags a key of one of many things, and sees its way at once.</summary>
    private static void IsQuick()
    {
        const int Things = 200, Times = 600;
        const double MostMilliseconds = 8;
        using var game = new Game();
        var timeline = new Timeline { Length = 10 };
        Entity thing = default;
        for (var at = 0; at < Things; at++)
        {
            thing = game.Spawn($"thing {at}", new Transform3D());
            Give(timeline, $"r{at}", thing);
            timeline.Tracks.Add(Moves($"r{at}", "Transform3D.position", [.. Enumerable.Range(0, 50).Select(key => (key / 5f, (object)new Vector3(key % 3, at, 0)))]));
        }
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 1);
        var (times, way) = (Enumerable.Range(0, Times).Select(static at => at / 60f).ToArray(), new WayPoint[Times]);
        var took = Enumerable.Range(0, 20).Select(_ =>
        {
            var since = System.Diagnostics.Stopwatch.GetTimestamp();
            pose.TryWay(new BoneAt(thing.Id), times, way);
            return System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
        }).Min();
        Console.WriteLine($"  a way of {Times} points among {Things} things takes {took:F2} ms");
        Check(took < MostMilliseconds, "a way is there while a key is dragged");
    }
}
