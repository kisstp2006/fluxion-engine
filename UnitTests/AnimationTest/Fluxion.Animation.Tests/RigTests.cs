// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>A rig in the hands of something else than a player: tracks bound to entities and clips under any of them, why one moves nothing, what is there read back,
/// and a player that is told to pose again.</summary>
internal static class RigTests
{
    public static void Run()
    {
        TracksGoToTheEntityTheyAreGiven();
        OneClipUnderTwoRoots();
        TracksSayWhyTheyMoveNothing();
        WhatIsThereIsReadBack();
        ARigKnowsThatItsSkeletonIsAnother();
        SamplingLeavesNoGarbage();
        APlayerThatStandsPosesAgain();
        AClipSaysWhereItIsAfterATime();
        AnAttachmentSaysWhyItFollowsNothing();
    }

    /// <summary>Under a model's root rather than under the part with the skeleton, or by the name of a bone that is not there: each says so once.</summary>
    private static void AnAttachmentSaysWhyItFollowsNothing()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var model = world.Spawn(new Transform3D());
        model.Name = "Model";
        var rig = world.Spawn(new Transform3D(), Skeleton3D.Of(application.Resources.Add("arm.skeleton", new Skeleton([new Bone("Hand", -1) { Rest = BoneTransform.Identity with { Translation = Vector3.UnitY } }]))));
        rig.SetParent(model);
        rig.Name = "Rig";
        var lamp = Hung("Lamp", model, "Hand");
        var ring = Hung("Ring", rig, "Finger");
        var glove = Hung("Glove", rig, "Hand");
        var unset = Hung("Unset", rig, "");
        var said = ReadAgainTests.WarningsOf(() => Apps.Steps(world, 3));
        Check(said.Count == 2, $"one word for each that follows nothing: {string.Join(" | ", said)}");
        Check(said.Any(static line => line.Contains("Lamp") && line.Contains("no Skeleton3D") && line.Contains("Rig")), $"where the lamp should hang: {string.Join(" | ", said)}");
        Check(said.Any(static line => line.Contains("Ring") && line.Contains("no bone \"Finger\"")), $"which bone is missing: {string.Join(" | ", said)}");
        Check(glove.Get<Transform3D>().Value.Position == Vector3.UnitY && lamp.Get<Transform3D>().Value.Position == Vector3.Zero, "and the one in the right place follows its bone");
        lamp.SetParent(rig);
        Apps.Steps(world, 1);
        Check(lamp.Get<Transform3D>().Value.Position == Vector3.UnitY, "as the lamp does once it hangs there");
        Check(ring.IsAlive && unset.IsAlive, "nothing else is done to them");

        Entity Hung(string name, Entity under, string bone)
        {
            var thing = world.Spawn(new Transform3D(), BoneAttachment3D.Of(bone));
            thing.SetParent(under);
            thing.Name = name;
            return thing;
        }
    }

    private static AnimationPlayers PlayersOf(GameWorld world) => world.ModuleOrAdd<AnimationPlayers>();

    private static AnimationTrack Line(string property, float from, float to) =>
        new("", property) { Keys = { new(0, TrackValue.Of(from)), new(1, TrackValue.Of(to)) } };

    /// <summary>Puts what the bound tracks say <paramref name="time"/> seconds in.</summary>
    private static void Show(AnimationRig rig, float time, params ReadOnlySpan<(AnimationTrack Track, BoundTrack Bound)> tracks)
    {
        rig.Posed.Clear();
        foreach (var (track, bound) in tracks)
        {
            var cursor = 0;
            rig.Posed.Add(bound.Slot, AnimationRig.SampleTrack(track, bound, time, ref cursor), 1);
        }
        rig.Posed.Put(rig);
    }

    private static void TracksGoToTheEntityTheyAreGiven()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var (first, second) = (world.Spawn(Transform2D.At(0, 0)), world.Spawn(Transform2D.At(0, 0)));
        var rig = PlayersOf(world).NewRig(default);
        var (right, left) = (Line("Transform2D.x", 0, 10), Line("Transform2D.x", 0, -10));
        // More of them than a rig has room for from the start.
        var others = Enumerable.Range(0, 40).Select(_ => world.Spawn(Transform2D.At(0, 0))).ToArray();
        foreach (var other in others) Check(rig.Bind(right, other.Id, out _) is not null, "one of many is bound");
        var (toFirst, toSecond) = (rig.Bind(right, first.Id, out var none)!.Value, rig.Bind(left, second.Id, out _)!.Value);
        Check(none == TrackProblem.None, "a track is bound to an entity by itself, with no path");
        Show(rig, 0.5f, (right, toFirst), (left, toSecond));
        Check(first.Get<Transform2D>().Value.X == 5 && second.Get<Transform2D>().Value.X == -5, "each moves its own");
        Check(rig.SlotAt(toFirst.Slot).Entity == first.Id && rig.Bind(left, first.Id, out _)!.Value.Slot == toFirst.Slot, "one thing moved by two tracks is one slot");
        Check(others.All(static other => other.Get<Transform2D>().Value.X == 0), "and nothing else moves");
    }

    private const string OpenText = """
        { "fluxion_animation": 1, "animations": [ { "name": "open", "length": 1, "tracks": [
          { "target": "Leaf", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 8 } ] },
          { "target": "Knob", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 } ] },
          { "target": "", "property": "Transform2D.colour", "keys": [ { "time": 0, "value": 0 } ] } ] } ] }
        """;

    private static void OneClipUnderTwoRoots()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var clip = AnimationFile.Read(OpenText, "door.anim").Find("open")!;
        (Entity Root, Entity Leaf) Door()
        {
            var (root, leaf) = (world.Spawn(Transform2D.At(0, 0)), world.Spawn(Transform2D.At(0, 0)));
            leaf.SetParent(root);
            leaf.Name = "Leaf";
            return (root, leaf);
        }
        var (first, second) = (Door(), Door());
        var rig = PlayersOf(world).NewRig(default);
        var (atFirst, atSecond) = (rig.Bind(clip, first.Root.Id), rig.Bind(clip, second.Root.Id));
        rig.Posed.Clear();
        rig.Sample(clip, atFirst, 0.25f, 1, rig.Posed);
        rig.Sample(clip, atSecond, 0.75f, 1, rig.Posed);
        rig.Posed.Put(rig);
        Check(first.Leaf.Get<Transform2D>().Value.X == 2 && second.Leaf.Get<Transform2D>().Value.X == 6, "one clip under two roots of one rig is at another time in each");
        Check(atFirst.Problems is [{ Track: 1, Problem: TrackProblem.NoEntity }, { Track: 2, Problem: TrackProblem.NoField }], "what moves nothing is listed with why");
        Check(rig.AllAlive(atFirst) && rig.AllAlive(atSecond), "all there");
        first.Leaf.Despawn();
        world.Step();
        Check(!rig.AllAlive(atFirst) && rig.AllAlive(atSecond), "one whose entity is gone is bound again");
        Check(rig.Bind(clip, first.Root.Id).Problems[0] is { Track: 0, Problem: TrackProblem.NoEntity }, "and then says that it is gone");
    }

    private static void TracksSayWhyTheyMoveNothing()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var skeleton = application.Resources.Add("bones", new Skeleton([new Bone("Hips")]));
        var morphs = application.Resources.Add("morphs", new MorphSet(["Smile"]));
        var set = application.Resources.Add("face", new ExpressionSet([new Expression("wink")]));
        var plain = world.Spawn(Transform2D.At(0, 0));
        var rigged = world.Spawn(Transform3D.At(0, 0, 0), Skeleton3D.Of(skeleton), MorphWeights3D.Of(morphs), Expressions3D.Of(set));
        var rig = PlayersOf(world).NewRig(default);
        TrackProblem WhyNot(Entity entity, AnimationTrack track)
        {
            var bound = rig.Bind(track, entity.Id, out var problem);
            Check(bound is null == problem is not (TrackProblem.None or TrackProblem.NoComponent), $"bound or not as it says: {problem}");
            return problem;
        }
        Check(WhyNot(default, Line("Transform2D.x", 0, 1)) == TrackProblem.NoEntity, "no entity");
        Check(WhyNot(plain, Line("Transform9D.x", 0, 1)) == TrackProblem.UnknownComponent, "a component nobody knows");
        Check(WhyNot(plain, Line("x", 0, 1)) == TrackProblem.UnknownComponent, "no component named");
        Check(WhyNot(plain, Line("Transform2D.z", 0, 1)) == TrackProblem.NoField, "a field it has not");
        Check(WhyNot(rigged, Line("Skeleton3D.skeleton", 0, 1)) == TrackProblem.CannotMove, "a field that is no number");
        Check(WhyNot(rigged, Line("Transform2D.x", 0, 1)) == TrackProblem.NoComponent, "a component the entity has not");
        Check(WhyNot(plain, Line("position", 0, 1).With(track => track.Bone = "Hips")) == TrackProblem.NoSkeleton, "no skeleton");
        Check(WhyNot(rigged, Line("position", 0, 1).With(track => track.Bone = "Tail")) == TrackProblem.NoBone, "no such bone");
        Check(WhyNot(rigged, Line("colour", 0, 1).With(track => track.Bone = "Hips")) == TrackProblem.NoField, "a bone has no colour");
        Check(WhyNot(rigged, Line("position", 0, 1).With(track => track.Bone = "Hips")) == TrackProblem.None, "a bone");
        Check(WhyNot(plain, Line("weight", 0, 1).With(track => track.Morph = "Smile")) == TrackProblem.NoMorphs, "no morphs");
        Check(WhyNot(rigged, Line("weight", 0, 1).With(track => track.Morph = "Frown")) == TrackProblem.NoMorph, "no such morph");
        Check(WhyNot(rigged, Line("weight", 0, 1).With(track => track.Morph = "Smile")) == TrackProblem.None, "a morph");
        Check(WhyNot(plain, Line("weight", 0, 1).With(track => track.Expression = "wink")) == TrackProblem.NoExpressions, "no face");
        Check(WhyNot(rigged, Line("weight", 0, 1).With(track => track.Expression = "blink")) == TrackProblem.NoExpression, "no such expression");
        Check(WhyNot(rigged, Line("weight", 0, 1).With(track => track.Expression = "wink")) == TrackProblem.None, "an expression");
        Check(WhyNot(rigged, Line("rotation", 0, 1).With(track => track.Humanoid = "leftUpperArm")) == TrackProblem.NoAvatar, "no person");
        Check(WhyNot(rigged, Line("rotation", 0, 1).With(track => track.Humanoid = "wing")) == TrackProblem.NoBone, "a bone no person has");
        Check(Enum.GetValues<TrackProblem>().All(static problem => problem == TrackProblem.None == (problem.Reason().Length == 0)), "each is said in words");

        // Bound all the same, as it may be given the component later.
        var track = Line("Appearance.modulate.a", 0, 1);
        var bound = rig.Bind(track, plain.Id, out _)!.Value;
        Show(rig, 0.5f, (track, bound));
        Check(!rig.TryRead(bound.Slot, out _), "nothing is there to be read");
        plain.Add(new Appearance());
        Show(rig, 0.5f, (track, bound));
        Check(plain.Get<Appearance>().Value.Modulate.A == 0.5f, "a component that comes later moves with no new binding");
    }

    private static AnimationTrack With(this AnimationTrack track, Action<AnimationTrack> change)
    {
        change(track);
        return track;
    }

    private static void WhatIsThereIsReadBack()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var turned = Quaternion.Normalize(new Quaternion(0.1f, 0.2f, 0.3f, 0.9f));
        var skeleton = application.Resources.Add("bones", new Skeleton([new Bone("Hips"), new Bone("Arm", 0) { Rest = new BoneTransform(new Vector3(1, 2, 3), turned, new Vector3(2)) }]));
        var morphs = application.Resources.Add("morphs", new MorphSet(["Smile"]));
        var set = application.Resources.Add("face", new ExpressionSet([new Expression("wink")]));
        var it = world.Spawn(Transform3D.At(4, 5, 6), Skeleton3D.Of(skeleton), MorphWeights3D.Of(morphs), Expressions3D.Of(set));
        it.Get<MorphWeights3D>().Value.Weights[0] = 0.25f;
        it.Get<Expressions3D>().Value.Custom[0] = 0.75f;
        var rig = PlayersOf(world).NewRig(it.Id);
        TrackValue Now(AnimationTrack track)
        {
            var bound = rig.Bind(track, it.Id, out _)!.Value;
            Check(rig.TryRead(bound.Slot, out var value), "something is there");
            // What is read is what is put: the same again changes nothing.
            rig.Put(bound.Slot, value);
            Check(rig.TryRead(bound.Slot, out var again) && again == value, "read back as it was put");
            return value;
        }
        Check(Now(Line("Transform3D.position", 0, 1)).Vector3 == new Vector3(4, 5, 6), "a property");
        Check(Now(Line("position", 0, 1).With(track => track.Bone = "Arm")).Vector3 == new Vector3(1, 2, 3), "a bone's place");
        Check(Now(Line("rotation", 0, 1).With(track => track.Bone = "Arm")).Rotation == turned, "a bone's turn");
        Check(Now(Line("scale", 0, 1).With(track => track.Bone = "Arm")).Vector3 == new Vector3(2), "a bone's size");
        Check(Now(Line("weight", 0, 1).With(track => track.Morph = "Smile")).Number == 0.25f, "a morph");
        Check(Now(Line("weight", 0, 1).With(track => track.Expression = "wink")).Number == 0.75f, "an expression");
    }

    private static void ARigKnowsThatItsSkeletonIsAnother()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var (one, other) = (application.Resources.Add("one", new Skeleton([new Bone("Hips")])), application.Resources.Add("other", new Skeleton([new Bone("Hips")])));
        var it = world.Spawn(Transform3D.At(0, 0, 0), Skeleton3D.Of(one));
        var players = PlayersOf(world);
        var rig = players.NewRig(default);
        var track = new AnimationTrack("", "position") { Bone = "Hips", Keys = { new(0, TrackValue.Of(Vector3.One)) } };
        rig.Bind(track, it.Id, out _);
        Check(rig.StillFits(), "bound to the bones that are there");
        it.Get<Skeleton3D>().Value.Skeleton = other;
        world.ModuleOrAdd<SkeletonPoses>().Of(it.Id);
        Check(!rig.StillFits() && !rig.StillFits(), "bound to bones that are there no more, whenever it is asked");
        rig = players.NewRig(default);
        Show(rig, 0, (track, rig.Bind(track, it.Id, out _)!.Value));
        Check(rig.StillFits() && world.ModuleOrAdd<SkeletonPoses>().Of(it.Id)!.Locals[0].Translation == Vector3.One, "a new one fits");
    }

    private static void SamplingLeavesNoGarbage()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var it = world.Spawn(Transform2D.At(0, 0));
        var rig = PlayersOf(world).NewRig(default);
        var track = Line("Transform2D.x", 0, 10);
        (AnimationTrack, BoundTrack)[] bound = [(track, rig.Bind(track, it.Id, out _)!.Value)];
        Show(rig, 0, bound);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 1000; step++)
        {
            Show(rig, step * 0.001f, bound);
            rig.TryRead(0, out _);
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == before, $"a thousand poses take {GC.GetAllocatedBytesForCurrentThread() - before} bytes");
    }

    private const string StandText = """
        { "fluxion_animation": 1, "animations": [ { "name": "stand", "length": 0.25, "tracks": [ { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 7 } ] } ] },
          { "name": "lean", "length": 1, "tracks": [ { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 3 } ] } ] } ] }
        """;

    /// <summary>A player that has come to its end writes no more: what wrote over it has it pose again.</summary>
    private static void APlayerThatStandsPosesAgain()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var library = application.Resources.Add("stand.anim", AnimationFile.Read(StandText, "stand.anim"));
        var it = world.Spawn(Transform2D.At(0, 0), AnimationPlayer.Of(library));
        var layer = world.Spawn(AnimationPlayer.LayerOf(it.Id, library));
        var players = PlayersOf(world);
        players.PoseAgain(it.Id);
        world.Step();
        Check(it.Get<Transform2D>().Value.X == 0, "one that never played has nothing to pose");
        it.Get<AnimationPlayer>().Play("stand");
        layer.Get<AnimationPlayer>().Play("lean");
        Apps.Steps(world, 5);
        Check(!it.Get<AnimationPlayer>().Value.Playing && it.Get<Transform2D>().Value is { X: 7 }, "played to its end");
        void Overwrite()
        {
            it.Get<Transform2D>().Value.X = 100;
            Apps.Steps(world, 2);
        }
        Overwrite();
        Check(it.Get<Transform2D>().Value.X == 100, "what is written over a player that stands stays");
        players.PoseAgain(it.Id);
        world.Step();
        Check(it.Get<Transform2D>().Value.X == 7, "until it is to pose again");
        Overwrite();
        Check(it.Get<Transform2D>().Value.X == 100, "which it does once");
        players.PoseAgain(layer.Id);
        world.Step();
        Check(it.Get<Transform2D>().Value.X == 7, "a layer has the player under it pose");
        it.Get<Transform2D>().Value.X = 100;
        it.Get<AnimationPlayer>().Value.Paused = true;
        players.PoseAgain(it.Id);
        world.Step();
        Check(it.Get<Transform2D>().Value.X == 7, "one that is paused too");
        players.PoseAgain(default);
        players.PoseAgain(world.Spawn().Id);
    }

    /// <summary>Where a clip is after a time is where a player is that has played it for as long.</summary>
    private static void AClipSaysWhereItIsAfterATime()
    {
        var (application, world) = Apps.QuarterSecondApp();
        foreach (var loop in Enum.GetValues<LoopMode>())
        {
            var clip = new AnimationClip("clip") { Length = 1.5f, Loop = loop, Tracks = { new AnimationTrack("", "Transform2D.x") { Keys = { new(0, TrackValue.Of(0f)), new(1.5f, TrackValue.Of(1.5f)) } } } };
            var library = new AnimationLibrary($"{loop}.anim") { Clips = { clip } };
            var it = world.Spawn(Transform2D.At(0, 0), AnimationPlayer.Of(application.Resources.Add(library.Source, library)));
            it.Get<AnimationPlayer>().Play("clip");
            for (var step = 1; step <= 30; step++)
            {
                world.Step();
                Check(it.Get<Transform2D>().Value.X == clip.TimeAt(step * Apps.QuarterSecond), $"{loop} after {step * Apps.QuarterSecond} s: {clip.TimeAt(step * Apps.QuarterSecond)}, and a player is at {it.Get<Transform2D>().Value.X}");
            }
            Check(clip.TimeAt(0) == 0 && clip.TimeAt(0.5f) == 0.5f, "from its start");
            Check(clip.TimeAt(-0.5f) == loop switch { LoopMode.None => 0, LoopMode.Repeat => 1, _ => 0.5f }, $"{loop} before its start");
            clip.Length = 0;
            Check(clip.TimeAt(3) == 0, "one of no length is at its start");
        }
    }
}
