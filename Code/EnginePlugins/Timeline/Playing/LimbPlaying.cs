// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Bends a limb for its end to be where a track says, once all else is where the other tracks have it.</summary>
internal sealed class LimbPlaying : LastPlaying
{
    private const string BoneTurn = TrackProperties.Rotation, EntityTurn = "Transform3D.rotation";

    /// <summary>A bone of the limb, or an entity that is one.</summary>
    /// <param name="Turn">How it is turned, as it says so itself.</param>
    private sealed record Joint(BoneAt At, LaidSlot Turn);

    private sealed record Said(LimbPart Part, TrackSource Source, TrackOver Over);

    private readonly TrackBinder _binder;
    private readonly AnimationRig _rig;
    private readonly AvatarWorld _places;
    private readonly SkeletonPoses _poses;
    /// <summary>In whose space the joint points somewhere.</summary>
    private readonly BoneAt _figure;
    /// <summary>To which side the limb bends where it is straight, in the same space.</summary>
    private readonly Vector3 _usualSide;
    /// <summary>Null for a limb of one bone, which is only turned.</summary>
    private readonly Joint? _top;
    private readonly Joint _middle, _end;
    /// <summary>What the place is told in; null for the scene.</summary>
    private readonly Anchor? _on;
    private readonly Said[] _said;

    private LimbPlaying(TrackBinder binder, BoneAt figure, Vector3 usualSide, Joint? top, Joint middle, Joint end, Anchor? on, Said[] said) : base(binder.World)
    {
        (_binder, _rig, _figure, _usualSide, _top, _middle, _end, _on, _said) = (binder, binder.Rig, figure, usualSide, top, middle, end, on, said);
        (_places, _poses) = (binder.World.ModuleOrAdd<AvatarWorld>(), binder.World.ModuleOrAdd<SkeletonPoses>());
    }

    // ---- Binding ---------------------------------------------------------------------------------

    public static TrackPlaying? Of(LimbTrack track, TrackBinder binder)
    {
        if (Anchor.Find(binder, binder.Entity, track.Bone, track.Humanoid) is not { } end) return null;
        var human = HumanBones.TryParse(track.Humanoid, out var bone) ? HumanLimbs.EndingIn(bone) : null;
        var above = track.Middle.Length > 0 ? Anchor.Find(binder, end.Entity, track.Middle, "") : Above(binder, end, human?.Lower);
        if (above is not { } middle) return binder.Why is null ? binder.Refuse("nothing is above the end that could be turned") : null;
        var top = track.Top.Length > 0 ? Anchor.Find(binder, end.Entity, track.Top, "") : Above(binder, middle, human?.Upper);
        if (binder.Why is not null) return null;
        if (middle.Entity != end.Entity && (middle.IsBone || end.IsBone) || top is { } first && first.Entity != middle.Entity && (first.IsBone || middle.IsBone)) return binder.Refuse("the limb's bones are not of one skeleton");
        var on = track.On.Length > 0 ? Anchor.Of(binder, track.On, track.OnBone, track.OnHumanoid, Vector3.Zero) : null;
        if (track.On.Length > 0 && on is null) return null;
        if (JointAt(binder, end) is not { } endJoint || JointAt(binder, middle) is not { } middleJoint) return null;
        var topJoint = top is { } its ? JointAt(binder, its) : null;
        if (binder.Why is not null || binder.WithKeys(track) is not { } played) return null;
        if (TrackSource.Of(played, LimbTrack.KindOf(LimbPart.Place), out var wrong) is not { } place) return binder.Refuse(wrong);
        var said = new List<Said> { new(LimbPart.Place, place, played.Over) };
        foreach (var part in track.PartsIn(binder.Timeline.Timeline).OfType<LimbTrack>())
            if (binder.WithKeys(part) is { } other && TrackSource.Of(other, LimbTrack.KindOf(part.Part), out _) is { } source) said.Add(new(part.Part, source, other.Over));
        // What is wrong with a part is told of that track.
        binder.Why = null;
        // An entity that is a limb's end by itself has no figure around it but what the limb hangs from.
        var figure = end == new BoneAt(binder.Entity) ? Above(binder, top ?? middle, null) ?? default : new BoneAt(binder.Entity);
        var forward = human is null ? Vector3.UnitZ : Vector3.Transform(Vector3.UnitZ, binder.World.ModuleOrAdd<AvatarWorld>().RigOf(binder.Entity)?.Facing ?? Quaternion.Identity);
        return new LimbPlaying(binder, figure, human?.BendsTo(forward) ?? forward, topJoint, middleJoint, endJoint, on, [.. said]);
    }

    /// <summary>What a bone or an entity hangs from: a person's by its name, as there may be others between.</summary>
    private static BoneAt? Above(TrackBinder binder, BoneAt at, HumanBone? human)
    {
        if (human is { } name) return binder.World.ModuleOrAdd<AvatarWorld>().HumanBoneOf(binder.Entity, name);
        if (at.IsBone) return binder.World.ModuleOrAdd<SkeletonPoses>().Of(at.Entity)?.Skeleton.Bones[at.Bone].Parent is >= 0 and var bone ? new BoneAt(at.Entity, bone) : null;
        var parent = binder.World.EntityOf(at.Entity).Parent;
        return parent.IsAlive && parent.Has<Transform3D>() ? new BoneAt(parent.Id) : null;
    }

    private static Joint? JointAt(TrackBinder binder, BoneAt at)
    {
        var turn = new AnimationTrack("", at.IsBone ? BoneTurn : EntityTurn) { Bone = at.IsBone ? binder.World.ModuleOrAdd<SkeletonPoses>().Of(at.Entity)!.Skeleton.Bones[at.Bone].Name : "" };
        if (binder.Rig.Bind(turn, at.Entity, out var problem) is { } bound) return new(at, new LaidSlot(binder.World, binder.Rig, turn, bound));
        binder.Refuse($"{turn.Bone}{turn.Property}: {problem.Reason()}");
        return null;
    }

    public override bool StillFits => _binder.Rig == _rig && _on?.IsThere != false;

    public override bool CanMove(MovedThings things) => _end.Turn.IsPlaceOf(things) || _middle.Turn.IsPlaceOf(things) || _top?.Turn.IsPlaceOf(things) == true;

    public override void AddGuides(MovedThings things) => _on?.AddTo(things);

    public LimbShown Limb => new(_top?.At, _middle.At, _end.At, _on?.At, _figure);

    // ---- Playing ---------------------------------------------------------------------------------

    public override bool IsLimb => true;

    /// <summary>All is worked out in the space of the skeleton, where bones are as long as they are however the figure is scaled; in the world for entities.</summary>
    public override void LayLast(in TimelineMoment moment)
    {
        var weight = Math.Clamp(Say(LimbPart.Weight, TrackValue.Of(1f), moment.Time).Number, 0, 1);
        if (weight <= 0 || SpaceOf(_end.At) is not { } space || PlaceOf(_middle.At) is not { } middle || PlaceOf(_end.At) is not { } end) return;
        if ((_on is null ? BoneTransform.Identity : _on.Placed) is not { } on) return;
        var now = TrackValue.Of(on.ApplyInverse(space.Apply(end.Translation)));
        var goal = space.ApplyInverse(on.Apply(Say(LimbPart.Place, now, moment.Time).Vector3));
        var turns = Turns(middle, end, Vector3.Lerp(end.Translation, goal, weight), space, weight, moment.Time);
        var turned = Quaternion.Normalize(turns.Whole * turns.Middle * end.Rotation);
        if (_top is not null && PlaceOf(_top.At) is { } top) Turn(_top, top.Rotation, turns.Whole);
        Turn(_middle, middle.Rotation, turns.Middle);
        if (!Array.Exists(_said, static said => said.Part == LimbPart.Turn)) return;
        var inSpace = Quaternion.Conjugate(space.Rotation) * on.Rotation;
        var held = Quaternion.Normalize(inSpace * Say(LimbPart.Turn, TrackValue.Of(Quaternion.Conjugate(inSpace) * turned), moment.Time).Rotation);
        _end.Turn.Lay(TrackValue.Of(Quaternion.Normalize(_end.Turn.Now.Rotation * Quaternion.Conjugate(turned) * Rotations.Slerp(turned, held, weight))));
    }

    private LimbTurns Turns(in BoneTransform middle, in BoneTransform end, Vector3 goal, in BoneTransform space, float weight, float time)
    {
        if (_top is null || PlaceOf(_top.At) is not { } top) return LimbTurns.None with { Middle = LimbSolver.Aim(middle.Translation, end.Translation, goal) };
        var figure = Quaternion.Conjugate(space.Rotation) * (_places.WorldOf(_figure)?.Rotation ?? Quaternion.Identity);
        var turns = LimbSolver.Bend(top.Translation, middle.Translation, end.Translation, goal, Vector3.Transform(_usualSide, figure));
        if (!Array.Exists(_said, static said => said.Part == LimbPart.Joint)) return turns;
        var now = middle.Translation - (top.Translation + end.Translation) / 2;
        var side = Say(LimbPart.Joint, TrackValue.Of(Vector3.Transform(now, Quaternion.Conjugate(figure))), time).Vector3;
        return LimbSolver.Pointed(turns, top.Translation, middle.Translation, end.Translation, Vector3.Transform(side, figure), weight);
    }

    private static void Turn(Joint joint, Quaternion placed, Quaternion turn) => joint.Turn.Lay(TrackValue.Of(LimbTurns.Turned(joint.Turn.Now.Rotation, placed, turn)));

    /// <summary>What the tracks of a part make of what is there.</summary>
    private TrackValue Say(LimbPart part, TrackValue under, float time)
    {
        foreach (var said in _said)
            if (said.Part == part) under = ValueOver.Of(under, said.Source.At(time), said.Over);
        return under;
    }

    private BoneTransform? SpaceOf(BoneAt at) => at.IsBone ? _places.WorldOf(new BoneAt(at.Entity)) : BoneTransform.Identity;

    private BoneTransform? PlaceOf(BoneAt at) => at.IsBone ? _poses.Of(at.Entity)?.PlaceOf(at.Bone) : _places.WorldOf(at);

    public override void LiftFirst()
    {
        _end.Turn.Lift();
        _middle.Turn.Lift();
        _top?.Turn.Lift();
    }

    public override void LeaveLast()
    {
        _end.Turn.Leave();
        _middle.Turn.Leave();
        _top?.Turn.Leave();
    }

    public override string? ValueOf(EntityId entity, string part, string field) =>
        _end.Turn.Moves(entity, part, field) || _middle.Turn.Moves(entity, part, field) || _top?.Turn.Moves(entity, part, field) == true ? "" : null;
}
