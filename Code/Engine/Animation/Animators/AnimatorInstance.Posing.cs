// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;

namespace Fluxion.Animation.Animators;

/// <summary>
/// How an animator is posed, on the job threads: each layer's states sampled, a transition's two faded across, each
/// layer over those under it as far as its weight, through its mask; the base layer's root motion taken out; the
/// difference from the last pose an inertialising transition left dying away; then put, and the IK goals reached.
/// </summary>
public sealed partial class AnimatorInstance
{
    private const string PositionProperty = "Transform3D.position";
    private const string RotationProperty = "Transform3D.rotation";

    private readonly Inertializer? _inertia;
    private readonly Pose _beforeLast = new();
    private float _inertiaAsked;
    private float _lastDelta;

    private int _rootPlaceSlot = -1;
    private int _rootTurnSlot = -1;
    private int _rootBoneBound = -1;
    /// <summary>Each clip's track of the root's place, and of its turn, among its binding's: a clip's own at twice
    /// its place, mirrored one after.</summary>
    private int[] _rootPlaceTracks = [];
    private int[] _rootTurnTracks = [];
    /// <summary>What the root bone hangs from, in the entity's space, at rest.</summary>
    private BoneTransform _rootParent = BoneTransform.Identity;

    /// <summary>What is done with the base layer's root motion: set from the animator before each step.</summary>
    internal RootMotionMode RootMode { get; set; }
    internal bool RootTurns { get; set; }
    internal int RootBone { get; set; }
    /// <summary>How far the root moved across the ground over the last step, in the entity's space.</summary>
    public Vector3 RootDelta { get; private set; }
    /// <summary>How far the root turned about the up axis over the last step, in radians.</summary>
    public float RootYaw { get; private set; }

    /// <summary>Every layer posed and put: see the type.</summary>
    internal void Pose(float delta)
    {
        var rig = Rig;
        var posed = rig.Posed;
        posed.Clear();
        var layers = Graph.Layers;
        for (var layer = 0; layer < _layers.Length; layer++)
        {
            var run = _layers[layer];
            if (run.Current < 0) continue;
            var weight = layer == 0 ? 1 : run.Weight;
            if (!(weight > 0))
            {
                run.SnapshotTaken = false;
                continue;
            }
            var into = layer == 0 ? posed : rig.Layer;
            if (layer > 0) into.Clear();
            PoseLayer(run, into);
            if (run.Next >= 0)
            {
                run.Snapshot.CopyFrom(into);
                run.SnapshotTaken = true;
            }
            if (layer > 0) posed.LayerOver(rig, into, weight, layers[layer].Blending, _masks[layer]);
        }
        if (RootMode != RootMotionMode.Off) PinRoot(posed);
        if (_inertia != null)
        {
            if (_inertiaAsked > 0) _inertia.Start(posed, rig.Worn, _beforeLast, _lastDelta, _inertiaAsked);
            _inertiaAsked = 0;
            _inertia.Apply(posed, delta);
        }
        posed.Put(rig);
        if (_ik != null) SolveIk();
        if (_inertia != null)
        {
            _beforeLast.CopyFrom(rig.Worn);
            _lastDelta = delta;
        }
        rig.PutBackWhatWasWorn();
    }

    /// <summary>A layer's pose: its state's, or faded from it, or from what it showed as its transition was cut into,
    /// to the state its transition goes to.</summary>
    private void PoseLayer(LayerRun run, Pose into)
    {
        if (run.Next < 0)
        {
            SampleLeaves(run.CurrentLeaves, run.CurrentCount, run.CurrentTime, into);
            return;
        }
        SampleLeaves(run.NextLeaves, run.NextCount, run.NextTime, into);
        var from = Rig.Faded;
        from.Clear();
        if (run.Frozen && run.SnapshotTaken) from.CopyFrom(run.Snapshot);
        else SampleLeaves(run.CurrentLeaves, run.CurrentCount, run.CurrentTime, from);
        into.FadeOver(Rig, from, run.Progress);
    }

    /// <summary>A state's clips, each as far as its trees weigh it and as far through as the state is, into
    /// <paramref name="into"/>: what only some of them move from its rest the rest of the way.</summary>
    private void SampleLeaves(Leaf[] leaves, int count, float time, Pose into)
    {
        var settle = count > 1;
        for (var at = 0; at < count; at++)
        {
            ref readonly var leaf = ref leaves[at];
            if (BindingOf(leaf) is not { } binding) continue;
            var clip = _clips[leaf.Clip]!;
            Rig.Sample(clip, binding, TimeIn(clip, time + leaf.CycleOffset), leaf.Weight, into);
            settle |= leaf.Weight < 1;
        }
        if (settle) into.Settle(Rig);
    }

    private ClipBinding? BindingOf(in Leaf leaf)
    {
        if ((uint)leaf.Clip >= (uint)_clips.Length || _clips[leaf.Clip] == null) return null;
        return leaf.Mirror && _mirroredBindings.Length > leaf.Clip ? _mirroredBindings[leaf.Clip] : _bindings[leaf.Clip];
    }

    /// <summary>Where in a clip a normalised time is, in seconds: held at its end for one that plays once, round
    /// again for one that repeats, there and back for one that goes back and forth.</summary>
    internal static float TimeIn(AnimationClip clip, float normalized)
    {
        var length = clip.Length;
        switch (clip.Loop)
        {
            case LoopMode.None:
                return Math.Clamp(normalized, 0, 1) * length;
            case LoopMode.Repeat:
                return (normalized - MathF.Floor(normalized)) * length;
            default:
                var leg = normalized - 2 * MathF.Floor(normalized / 2);
                return (leg > 1 ? 2 - leg : leg) * length;
        }
    }

    // Root motion.

    /// <summary>How far the base layer's clips moved and turned the root over the step, each as far as it is played:
    /// across the ground only, in the entity's space.</summary>
    private void TakeRootMotion()
    {
        var run = _layers[0];
        var place = Vector3.Zero;
        var yaw = 0f;
        if (run.Current >= 0 && (_rootPlaceSlot >= 0 || _rootTurnSlot >= 0))
        {
            var share = run.Next >= 0 ? 1 - run.Progress : 1;
            if (!run.Frozen) RootMotionOf(run.CurrentLeaves, run.CurrentCount, run.CurrentWas, run.CurrentTime, share, ref place, ref yaw);
            if (run.Next >= 0) RootMotionOf(run.NextLeaves, run.NextCount, run.NextWas, run.NextTime, run.Progress, ref place, ref yaw);
        }
        place.Y = 0;
        RootDelta = place;
        RootYaw = RootTurns ? yaw : 0;
    }

    private void RootMotionOf(Leaf[] leaves, int count, float was, float now, float share, ref Vector3 place, ref float yaw)
    {
        if (!(share > 0)) return;
        for (var at = 0; at < count; at++)
        {
            ref readonly var leaf = ref leaves[at];
            if (BindingOf(leaf) is not { } binding) continue;
            var clip = _clips[leaf.Clip]!;
            var key = leaf.Clip * 2 + (leaf.Mirror ? 1 : 0);
            var weight = share * leaf.Weight;
            var from = was + leaf.CycleOffset;
            var to = now + leaf.CycleOffset;
            var laps = clip.Loop == LoopMode.Repeat ? MathF.Floor(to) - MathF.Floor(from) : 0;
            var turnTrack = key < _rootTurnTracks.Length ? _rootTurnTracks[key] : -1;
            var heading = 0f;
            if (turnTrack >= 0)
            {
                ref readonly var bound = ref binding.Tracks[turnTrack];
                heading = YawAt(clip, bound, TimeIn(clip, from));
                var turned = Wrapped(YawAt(clip, bound, TimeIn(clip, to)) - heading);
                if (laps != 0) turned += laps * Wrapped(YawAt(clip, bound, clip.Length) - YawAt(clip, bound, 0));
                yaw += weight * turned;
            }
            var placeTrack = key < _rootPlaceTracks.Length ? _rootPlaceTracks[key] : -1;
            if (placeTrack < 0) continue;
            ref readonly var placed = ref binding.Tracks[placeTrack];
            var moved = PlaceAt(clip, placed, TimeIn(clip, to)) - PlaceAt(clip, placed, TimeIn(clip, from));
            if (laps != 0) moved += laps * (PlaceAt(clip, placed, clip.Length) - PlaceAt(clip, placed, 0));
            var inEntity = Vector3.Transform(moved * _rootParent.Scale, _rootParent.Rotation);
            // Turned with the root, the entity takes the way it went as seen from where the root faced.
            if (RootTurns && heading != 0) inEntity = Vector3.Transform(inEntity, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -heading));
            place += weight * inEntity;
        }
    }

    private static Vector3 PlaceAt(AnimationClip clip, in BoundTrack bound, float seconds)
    {
        var cursor = 0;
        var value = AnimationRig.SampleTrack(clip, bound, seconds, ref cursor);
        return value.Kind == ValueKind.Vector3 ? value.Vector3 : Vector3.Zero;
    }

    /// <summary>How far the root is turned about the entity's up axis from its rest, at <paramref name="seconds"/>.</summary>
    private float YawAt(AnimationClip clip, in BoundTrack bound, float seconds)
    {
        var cursor = 0;
        var value = AnimationRig.SampleTrack(clip, bound, seconds, ref cursor);
        if (value.Kind != ValueKind.Rotation) return 0;
        var turn = HeadingOf(value.Rotation);
        return 2 * MathF.Atan2(turn.Y, turn.W);
    }

    /// <summary>The root's turn, from its parent, as the entity sees it, from its rest.</summary>
    private Quaternion HeadingOf(Quaternion turn)
    {
        var rest = _rootTurnSlot >= 0 ? Rig.SlotAt(_rootTurnSlot).Rest.Rotation : Quaternion.Identity;
        return Quaternion.Normalize(_rootParent.Rotation * turn * Quaternion.Conjugate(_rootParent.Rotation * rest));
    }

    private static float Wrapped(float radians)
    {
        var turns = MathF.Round(radians / (2 * MathF.PI));
        return radians - turns * 2 * MathF.PI;
    }

    /// <summary>The root kept where it rests across the ground, and facing as at rest about the up axis where the
    /// entity takes its turn: the entity moves for it.</summary>
    private void PinRoot(Pose posed)
    {
        if (_rootPlaceSlot >= 0 && posed.Has(_rootPlaceSlot))
        {
            ref var value = ref posed.ValueOf(_rootPlaceSlot);
            ref readonly var target = ref Rig.SlotAt(_rootPlaceSlot);
            if (value.Kind == ValueKind.Vector3 && target.HasRest)
            {
                var placed = _rootParent.Apply(value.Vector3);
                var rest = _rootParent.Apply(target.Rest.Vector3);
                value = TrackValue.Of(_rootParent.ApplyInverse(new Vector3(rest.X, placed.Y, rest.Z)));
            }
        }
        if (!RootTurns || _rootTurnSlot < 0 || !posed.Has(_rootTurnSlot)) return;
        ref var turn = ref posed.ValueOf(_rootTurnSlot);
        if (turn.Kind != ValueKind.Rotation) return;
        var heading = HeadingOf(turn.Rotation);
        var yaw = Quaternion.Normalize(new Quaternion(0, heading.Y, 0, heading.W));
        var inEntity = Quaternion.Conjugate(yaw) * _rootParent.Rotation * turn.Rotation;
        turn = TrackValue.Of(Quaternion.Normalize(Quaternion.Conjugate(_rootParent.Rotation) * inEntity));
    }

    /// <summary>The root's slots found: the bone the animator names, or a person's hips; and each clip's tracks of
    /// them.</summary>
    private void BindRoot(AvatarBones bones)
    {
        _rootBoneBound = RootBone;
        _rootPlaceSlot = _rootTurnSlot = -1;
        _rootParent = BoneTransform.Identity;
        BoneAt? root = null;
        if (RootBone != 0) root = bones.Named(Entity, AnimationNames.TextOf(RootBone));
        else root = bones.HumanBoneOf(Entity, HumanBone.Hips);
        if (root is { } at)
        {
            if (at.IsBone)
            {
                _rootPlaceSlot = Rig.FindBoneSlot(at.Entity, at.Bone, BoneChannel.Position);
                _rootTurnSlot = Rig.FindBoneSlot(at.Entity, at.Bone, BoneChannel.Rotation);
            }
            else
            {
                _rootPlaceSlot = Rig.FindPropertySlot(at.Entity, PositionProperty);
                _rootTurnSlot = Rig.FindPropertySlot(at.Entity, RotationProperty);
            }
            _rootParent = bones.ParentInRoot(Entity, at);
        }
        var count = _clips.Length * 2;
        if (_rootPlaceTracks.Length != count)
        {
            _rootPlaceTracks = new int[count];
            _rootTurnTracks = new int[count];
        }
        for (var key = 0; key < count; key++)
        {
            var bindings = (key & 1) == 0 ? _bindings : _mirroredBindings;
            var binding = key / 2 < bindings.Length ? bindings[key / 2] : null;
            _rootPlaceTracks[key] = TrackOf(binding, _rootPlaceSlot);
            _rootTurnTracks[key] = TrackOf(binding, _rootTurnSlot);
        }
    }

    private static int TrackOf(ClipBinding? binding, int slot)
    {
        if (binding == null || slot < 0) return -1;
        for (var at = 0; at < binding.Count; at++)
            if (binding.Tracks[at].Slot == slot) return at;
        return -1;
    }
}
