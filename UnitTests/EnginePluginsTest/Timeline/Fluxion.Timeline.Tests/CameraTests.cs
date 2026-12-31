// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Shots of several cameras, and lenses that stay sharp on what moves.</summary>
internal static class CameraTests
{
    private const float Quarter = 2 * Game.Eighth;

    public static void Run()
    {
        CutsBetweenRooms();
        CutsIn3D();
        CutsInsideAnother();
        CutsToWhomTheRoleIsGiven();
        PosesShots();
        StaysSharpOnWhatMoves();
        StaysSharpOnBones();
        IsSharpInAllShots();
        GivesItsOwnTargetBack();
        TellsWhatIsMissing();
    }

    private static CameraTrack Shots(params (float At, float Length, string Camera)[] shots)
    {
        var made = new CameraTrack { Id = "shots" };
        made.Blocks.AddRange(shots.Select(shot => new CameraBlock { At = shot.At, Length = shot.Length, Camera = shot.Camera }));
        return made;
    }

    private static FocusTrack Focus(params FocusBlock[] targets)
    {
        var made = new FocusTrack { Id = "focus", Role = "camera" };
        made.Blocks.AddRange(targets);
        return made;
    }

    private static Timeline Of(float length, TimelineEnd end, params TimelineTrack[] tracks)
    {
        var made = new Timeline { Length = length, AtEnd = end };
        made.Tracks.AddRange(tracks);
        return made;
    }

    private static Entity Seen2D(Game game) => game.World.ModuleOrAdd<Scene2D>().TryFindCamera(out var camera, out _, out _) ? camera : default;

    private static Entity Seen3D(Game game) => game.World.ModuleOrAdd<Scene3D>().TryFindCamera(out var camera, out _, out _) ? camera : default;

    private static void CutsBetweenRooms()
    {
        using var game = new Game();
        Entity Room(string name, float x, short priority)
        {
            var made = game.Spawn(name, new Camera2D { Priority = priority, Current = name != "right" });
            made.Add(new Transform2D { X = x });
            return made;
        }
        var (own, left, right) = (Room("own", 0, 9), Room("left", 100, 0), Room("right", 900, 0));
        var player = game.Play(Of(2, TimelineEnd.PutBack, Shots((0, 0, "left"), (Quarter, Quarter, "right"), (4 * Quarter, Quarter, "left"))));
        game.Timelines.Put(player.Id, "left", left.Id);
        game.Timelines.Put(player.Id, "right", right.Id);
        var cuts = game.World.ModuleOrAdd<CameraCuts>();
        game.Frames(1);
        Check(Seen2D(game) == left && cuts.Shot == 1, "the first shot is seen whatever the priorities say");
        game.Frames(1);
        Check(Seen2D(game) == right && cuts.Shot == 2, "and the next from its time on, though that camera is off");
        game.World.ModuleOrAdd<Scene2D>().TryFindCamera(out _, out _, out var placed);
        Near(placed.X, 900, "from where it stands");
        game.Frames(1);
        Check(Seen2D(game) == right && cuts.Shot == 2, "a shot that goes on is no cut");
        game.Frames(1);
        Check(Seen2D(game) == left && cuts.Shot == 3, "a shot without an end is seen again after one that lies over it");
        game.Frames(4);
        Check(Seen2D(game) == left && cuts.Shot == 4, "another shot of the same camera is a cut too");
        var eye = left.Get<Camera2D>();
        eye.Enabled = false;
        Check(Seen2D(game) == own, "a camera that is off sees nothing");
        eye.Enabled = true;
        game.Frames(20);
        Check(Seen2D(game) == own && cuts.Camera.IsNone, "and at the end the cameras say it themselves again");
    }

    private static void CutsIn3D()
    {
        using var game = new Game();
        Entity Camera(string name, short priority)
        {
            var made = game.Spawn(name, new Camera3D { Priority = priority });
            made.Add(new Transform3D());
            return made;
        }
        var (own, close) = (Camera("own", 9), Camera("close", 0));
        var player = game.Play(Of(4 * Quarter, TimelineEnd.Keep, Shots((Quarter, Quarter, "close"), (3 * Quarter, 0, "close"))));
        game.Timelines.Put(player.Id, "close", close.Id);
        game.Frames(1);
        Check(Seen3D(game) == own, "before the first shot the priorities say it");
        game.Frames(1);
        Check(Seen3D(game) == close, "then the shot does");
        game.Frames(2);
        Check(Seen3D(game) == own, "between two shots that do not meet the priorities again");
        game.Frames(12);
        Check(Seen3D(game) == close, "and what is kept at the end is the last shot");
        game.World.ModuleOrAdd<CameraCuts>().LetGo();
        game.Frames(1);
        Check(Seen3D(game) == own, "until the game says otherwise");
    }

    private static void CutsInsideAnother()
    {
        using var game = new Game();
        var (outer, inner) = (game.Spawn("outer", new Camera2D()), game.Spawn("inner", new Camera2D()));
        foreach (var camera in (Entity[])[outer, inner]) camera.Add(new Transform2D());
        var id = game.Write("inner.timeline", """
            { "fluxion_timeline": 1, "length": 0.25, "at_end": "put_back", "tracks": { "s": { "kind": "camera", "blocks": [ { "at": 0, "camera": "near" } ] } } }
            """);
        var inside = new SubTimelineTrack { Id = "inside" };
        inside.Blocks.Add(new SubTimelineBlock { At = 0.5f, Timeline = id, Roles = { ["near"] = "inner" } });
        var player = game.Play(Of(2, TimelineEnd.PutBack, Shots((0, 0, "outer")), inside));
        game.Timelines.Put(player.Id, "outer", outer.Id);
        game.Timelines.Put(player.Id, "inner", inner.Id);
        game.Begin(player);
        Check(Seen2D(game) == outer, "the outer timeline's shot is seen");
        while (player.Get<TimelinePlayer>().Value.Time < 0.55f) game.Frames(1);
        Check(Seen2D(game) == inner, "then that of the one inside it, which was laid last");
        game.Frames(4);
        Check(Seen2D(game) == outer, "and after that the outer's again");
    }

    private static void PosesShots()
    {
        using var game = new Game();
        var (left, right) = (game.Spawn("left", new Camera2D { Priority = 1 }), game.Spawn("right", new Camera2D()));
        foreach (var camera in (Entity[])[left, right]) camera.Add(new Transform2D());
        var timeline = Of(2, TimelineEnd.Keep, Shots((0, 0, "left"), (1, 0, "right")));
        timeline.Roles.Add(new TimelineRole("left") { Entity = left.World.Tree.UuidOrNew(left.Id) });
        timeline.Roles.Add(new TimelineRole("right") { Entity = right.World.Tree.UuidOrNew(right.Id) });
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 1.5f);
        Check(Seen2D(game) == right && pose.Problems.Count == 0, "a tool that looks at a time sees the shot of that time");
        pose.Show(timeline, default, 0.5f);
        Check(Seen2D(game) == left, "and at another that one's");
        pose.PutBack();
        Check(game.World.ModuleOrAdd<CameraCuts>().Camera.IsNone, "and leaves none behind");
    }

    /// <summary>A camera at ten on z that looks along -z, with a lens that is sharp at three metres.</summary>
    private static Entity Camera(Game game)
    {
        var camera = game.Spawn("camera", new Camera3D());
        camera.Add(new Transform3D { Position = new Vector3(0, 0, 10) });
        camera.Add(new DepthOfField3D { FocusDistance = 3 });
        return camera;
    }

    private static float SharpAt(Entity camera) => camera.Get<DepthOfField3D>().Value.FocusDistance;

    private static void StaysSharpOnWhatMoves()
    {
        using var game = new Game();
        var (camera, near, far) = (Camera(game), game.Spawn("near", new Transform3D { Position = new Vector3(1, 2, 5) }), game.Spawn("far", new Transform3D { Position = new Vector3(0, 0, -10) }));
        // Below in the file, and it is seen all the same where it is then.
        var moves = new PropertyTrack("Transform3D.position.z") { Id = "moves", Role = "near", Keys = { TimelineKey.Of(0, 5f), TimelineKey.Of(1, 1f) } };
        var player = game.Play(Of(3, TimelineEnd.PutBack, Focus(new FocusBlock { Length = 1.5f, Target = "near" }, new FocusBlock { At = 1, Length = 1, Target = "far", Point = new Vector3(0, 0, 2) }), moves));
        foreach (var (role, entity) in new Dictionary<string, Entity> { ["camera"] = camera, ["near"] = near, ["far"] = far }) game.Timelines.Put(player.Id, role, entity.Id);
        game.Frames(4);
        Near(SharpAt(camera), 7, "as far along the view as the target is in this very frame");
        game.Frames(4);
        Near(SharpAt(camera), 9, "wherever that goes");
        game.Frames(2);
        Near(SharpAt(camera), 2 / (1 / 9f + 1 / 18f), "half way to the next, both are as much blurred");
        game.Frames(2);
        Near(SharpAt(camera), 18, "then at a place beside that one");
        game.Frames(5);
        Near(SharpAt(camera), 3, "and after the last target as far as the camera says");
    }

    private static void StaysSharpOnBones()
    {
        using var game = new Game();
        var (camera, figure) = (Camera(game), game.Spawn("figure", new Transform3D { Position = new Vector3(0, 0, 2) }));
        figure.Add(Skeleton3D.Of(game.Application.Resources.Add("bones", new Skeleton([new Bone("hip"), new Bone("hand", 0) { Rest = BoneTransform.At(new Vector3(0, 1, 0)) }]))));
        var held = game.Spawn("held", new Transform3D());
        held.SetParent(figure);
        held.Add(BoneAttachment3D.Of("hand"));
        // A quarter turn about x lays the hand toward the camera.
        var turns = new PropertyTrack("rotation") { Id = "turns", Role = "figure", Bone = "hip", Keys = { TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(0.5f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)) } };
        var player = game.Play(Of(2, TimelineEnd.PutBack, turns, Focus(new FocusBlock { Target = "figure", Bone = "hand" }, new FocusBlock { At = 1, Target = "held" })));
        foreach (var (role, entity) in new Dictionary<string, Entity> { ["camera"] = camera, ["figure"] = figure, ["held"] = held }) game.Timelines.Put(player.Id, role, entity.Id);
        game.Frames(1);
        Near(SharpAt(camera), 8 - MathF.Sin(MathF.PI / 8), "a bone is where the tracks have it in this very frame");
        game.Frames(4);
        Near(SharpAt(camera), 7, "however it turns");
        game.Frames(4);
        Near(SharpAt(camera), 7, "and so is what hangs from it");
    }

    private static void CutsToWhomTheRoleIsGiven()
    {
        using var game = new Game();
        var (first, second) = (Camera(game), Camera(game));
        var player = game.Play(Of(4, TimelineEnd.PutBack, Shots((0, 0, "camera"))));
        game.Timelines.Put(player.Id, "camera", first.Id);
        game.Frames(2);
        var cuts = game.World.ModuleOrAdd<CameraCuts>();
        var shot = cuts.Shot;
        game.Timelines.Put(player.Id, "another", second.Id);
        game.Frames(1);
        Check(Seen3D(game) == first && cuts.Shot == shot, "a role that no shot names cuts nothing");
        game.Timelines.Put(player.Id, "camera", second.Id);
        game.Frames(1);
        Check(Seen3D(game) == second && cuts.Shot != shot, "the shot is seen by the camera that has its role now");
    }

    private static void IsSharpInAllShots()
    {
        using var game = new Game();
        var (near, far, thing, plain) = (Camera(game), Camera(game), game.Spawn("thing", new Transform3D()), game.Spawn("plain", new Camera3D()));
        far.Get<Transform3D>().Value.Position = new Vector3(0, 0, 15);
        plain.Add(new Transform3D());
        var focus = new FocusTrack { Id = "focus", Blocks = { new FocusBlock { Target = "thing" } } };
        var timeline = Of(4, TimelineEnd.PutBack, Shots((0, 0, "near"), (1, 0, "plain")), focus);
        var more = Of(4, TimelineEnd.PutBack, Shots((0, 0, "near"), (1, 0, "far")), focus);
        foreach (var (role, entity) in new Dictionary<string, Entity> { ["near"] = near, ["far"] = far, ["plain"] = plain, ["thing"] = thing })
            foreach (var one in (Timeline[])[timeline, more]) one.Roles.Add(new TimelineRole(role) { Entity = game.World.Tree.UuidOrNew(entity.Id) });
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0.5f);
        Near(SharpAt(near), 10, "a focus of nobody is that of the shots' cameras");
        Near(SharpAt(far), 3, "and of no other");
        Check(pose.Problems.Count == 0, "one among them that blurs nothing is no fault");
        pose.Show(more, default, 0.5f);
        Near(SharpAt(near), 10, "with another shot the first is as sharp");
        Near(SharpAt(far), 15, "and the camera that came with it is too");
        pose.PutBack();
        Near(SharpAt(near) + SharpAt(far), 6, "which have their own again afterwards");
    }

    private static void GivesItsOwnTargetBack()
    {
        using var game = new Game();
        var (camera, own, other) = (Camera(game), game.Spawn("own", new Transform3D()), game.Spawn("other", new Transform3D { Position = new Vector3(0, 0, 6) }));
        camera.Get<DepthOfField3D>().Value.Target = own.Id;
        var timeline = Of(1, TimelineEnd.PutBack, Focus(new FocusBlock { Length = 0.5f, Target = "other" }));
        foreach (var (role, entity) in new Dictionary<string, Entity> { ["camera"] = camera, ["other"] = other }) timeline.Roles.Add(new TimelineRole(role) { Entity = entity.World.Tree.UuidOrNew(entity.Id) });
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0.25f);
        Check(camera.Get<DepthOfField3D>().Value is { Target.IsNone: true, FocusDistance: 4 }, "the track's target is in place of the camera's own");
        Check(pose.ValueOf(camera.Id, "DepthOfField3D/focus_distance") == "4", "which a tool can show");
        pose.PutBack();
        Check(camera.Get<DepthOfField3D>().Value is { FocusDistance: 3 } lens && lens.Target == own.Id, "that is there again afterwards");
    }

    private static void TellsWhatIsMissing()
    {
        using var game = new Game();
        var camera = game.Spawn("camera", new Camera3D());
        camera.Add(new Transform3D());
        var player = game.Play(Of(1, TimelineEnd.PutBack, new CameraTrack { Id = "empty" }, Shots((0, 0, "nobody")), Focus(new FocusBlock { Target = "nobody" })));
        game.Timelines.Put(player.Id, "camera", camera.Id);
        game.Frames(2);
        var problems = game.Timelines.ProblemsOf(player.Id).ToDictionary();
        Check(problems["empty"] == "the track has no shots", "a track of no shots says so");
        Check(problems["shots"].Contains("'nobody'"), "one whose camera is not there names its role");
        Check(problems["focus"].StartsWith("DepthOfField3D.focus_distance", StringComparison.Ordinal), $"a camera that blurs nothing is told of by what it lacks: {problems["focus"]}");
    }
}
