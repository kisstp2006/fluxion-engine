// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Plugins.Physics3D;

namespace Fluxion.Plugins.Ragdoll;

/// <summary>One of a ragdoll's bodies, in its bone's own space and the skeleton's scale: a capsule from the bone to
/// <see cref="End"/>, on a joint to the body <see cref="Parent"/>, or on none where that is -1.</summary>
internal readonly record struct RagdollPart(int Bone, int Parent, Vector3 End, float Radius, Joint3D Joint);

/// <summary>How the bones of a skeleton that isn't a person's become bodies: see <see cref="Ragdoll3D.Swing"/> and what
/// follows it.</summary>
internal readonly record struct PlainBones(float Swing, float Twist, float Thickness, float ShortestBone);

/// <summary>What a skeleton's bones are as bodies: worked out once from how they are at rest.</summary>
internal sealed class RagdollShape
{
    /// <summary>One body of a person. <see cref="Radius"/> is a share of the way from the hips to the head.
    /// <see cref="Towards"/> is the middle of what a ball's bone swings about, in the person's space with their left at
    /// +X and the front at +Z, nought for the way it points at rest; <see cref="Axis"/> is what a hinge turns about.</summary>
    private readonly record struct Limb(HumanBone Bone, HumanBone End, float Radius, float Swing = 0, float Twist = 0, Vector3 Towards = default,
                                        Vector3 Axis = default, float Bend = 0);

    /// <summary>A person's bodies, each after the one it hangs from; the left side's stand for the right's too. The turns
    /// are in degrees, about as far as people's joints go.</summary>
    private static readonly Limb[] Person =
    [
        new(HumanBone.Hips, HumanBone.Spine, 0.2f),
        new(HumanBone.Spine, HumanBone.Chest, 0.18f, Swing: 25, Twist: 20),
        new(HumanBone.Chest, HumanBone.Neck, 0.2f, Swing: 25, Twist: 20),
        new(HumanBone.Head, HumanBone.Head, 0.17f, Swing: 40, Twist: 50),
        new(HumanBone.LeftUpperArm, HumanBone.LeftLowerArm, 0.075f, Swing: 80, Twist: 45, Towards: new(1, -0.8f, 0.5f)),
        // From a T-pose the forearm folds to the front, about the upright.
        new(HumanBone.LeftLowerArm, HumanBone.LeftHand, 0.065f, Axis: -Vector3.UnitY, Bend: 140),
        new(HumanBone.LeftHand, HumanBone.LeftMiddleProximal, 0.06f, Swing: 50, Twist: 20),
        new(HumanBone.LeftUpperLeg, HumanBone.LeftLowerLeg, 0.12f, Swing: 55, Twist: 25, Towards: new(0.3f, -1, 0.7f)),
        // The shin folds to the back.
        new(HumanBone.LeftLowerLeg, HumanBone.LeftFoot, 0.085f, Axis: Vector3.UnitX, Bend: 140),
        new(HumanBone.LeftFoot, HumanBone.LeftToes, 0.06f, Swing: 30, Twist: 15),
    ];

    /// <summary>How far a hinge gives the wrong way, in degrees, so that a straight limb doesn't rest on its stop.</summary>
    private const float HingeGive = 3;
    /// <summary>A bone this short points nowhere.</summary>
    private const float NoLength = 1e-4f;

    private readonly List<RagdollPart> _parts = [];
    private readonly List<(int, int)> _apart = [];
    private readonly BoneTransform[] _rests;

    /// <summary>The bodies, each after the one it hangs from.</summary>
    public IReadOnlyList<RagdollPart> Parts => _parts;

    /// <summary>The pairs of bodies that overlap at rest, by their places in <see cref="Parts"/>: they never collide.</summary>
    public IReadOnlyList<(int One, int Other)> Overlapping => _apart;

    /// <param name="skeleton">The bones.</param>
    /// <param name="rig">Which of them are a person's; null for another creature.</param>
    /// <param name="inModel">How the skeleton is turned in its model, whose space the rig's facing is in.</param>
    /// <param name="plain">How another creature's bones become bodies.</param>
    public RagdollShape(Skeleton skeleton, HumanoidRig? rig, Quaternion inModel, in PlainBones plain)
    {
        var globals = new Matrix4x4[skeleton.Count];
        skeleton.RestGlobals(globals);
        _rests = Array.ConvertAll(globals, matrix => BoneTransform.FromMatrix(matrix));
        if (rig is not null) AddPerson(skeleton, rig, Quaternion.Normalize(Quaternion.Conjugate(inModel) * rig.Facing));
        if (_parts.Count == 0) AddBones(skeleton, plain);
        FindOverlaps();
    }

    private void AddPerson(Skeleton skeleton, HumanoidRig rig, Quaternion toSkeleton)
    {
        int Find(HumanBone bone) => rig.PlaceOf(bone) is { } place ? skeleton.Find(place.Bone) : -1;
        var (hips, head) = (Find(HumanBone.Hips), Find(HumanBone.Head));
        if (hips < 0 || head < 0) return;
        var torso = Vector3.Distance(PlaceOf(hips), PlaceOf(head));
        foreach (var limb in Person)
        {
            Add(limb, mirrored: false);
            if (HumanBones.MirrorOf(limb.Bone) != limb.Bone) Add(limb, mirrored: true);
        }

        void Add(in Limb limb, bool mirrored)
        {
            var bone = Find(mirrored ? HumanBones.MirrorOf(limb.Bone) : limb.Bone);
            if (bone < 0) return;
            var end = Find(mirrored ? HumanBones.MirrorOf(limb.End) : limb.End);
            var radius = limb.Radius * torso;
            // The head goes up from its bone, and a hand or a foot with no bones of its own goes on as the limb does.
            var along = limb.End == limb.Bone ? Vector3.Transform(Vector3.UnitY, toSkeleton) * radius
                : end >= 0 ? PlaceOf(end) - PlaceOf(bone)
                : Direction(PlaceOf(bone) - PlaceOf(skeleton.Bones[bone].Parent), Vector3.Transform(Vector3.UnitY, toSkeleton)) * radius;
            // What has a side is seen in a mirror for the right: a place turns its X round, an axis its Y and Z.
            var towards = mirrored ? HumanBones.Mirrored(limb.Towards) : limb.Towards;
            var axis = mirrored ? -HumanBones.Mirrored(limb.Axis) : limb.Axis;
            Hang(skeleton, bone, along, radius, limb, Vector3.Transform(towards, toSkeleton), Vector3.Transform(axis, toSkeleton));
        }
    }

    /// <summary>Every bone long enough, from its place to its farthest child's.</summary>
    private void AddBones(Skeleton skeleton, in PlainBones plain)
    {
        var ends = new Vector3[skeleton.Count];
        for (var bone = 0; bone < skeleton.Count; bone++)
        {
            var parent = skeleton.Bones[bone].Parent;
            if (parent < 0) continue;
            var along = PlaceOf(bone) - PlaceOf(parent);
            if (along.LengthSquared() > ends[parent].LengthSquared()) ends[parent] = along;
        }
        var longest = ends.Max(end => end.Length());
        if (longest < NoLength) return;
        var limb = new Limb(default, default, default, Swing: float.RadiansToDegrees(plain.Swing), Twist: float.RadiansToDegrees(plain.Twist));
        foreach (var bone in skeleton.Order)
            if (ends[bone].Length() >= longest * plain.ShortestBone) Hang(skeleton, bone, ends[bone], ends[bone].Length() * plain.Thickness, limb, default, default);
    }

    /// <summary>A body for <paramref name="bone"/>, on a joint to that of the nearest bone above it that has one.</summary>
    private void Hang(Skeleton skeleton, int bone, Vector3 along, float radius, in Limb limb, Vector3 towards, Vector3 axis)
    {
        var parent = -1;
        for (var above = skeleton.Bones[bone].Parent; above >= 0 && parent < 0; above = skeleton.Bones[above].Parent)
            parent = _parts.FindIndex(part => part.Bone == above);
        var rest = _rests[bone];
        var end = Vector3.Transform(along, Quaternion.Conjugate(rest.Rotation));
        _parts.Add(new RagdollPart(bone, parent, end, radius, parent < 0 ? default : JointOf(rest, _rests[_parts[parent].Bone], along, limb, towards, axis)));
    }

    /// <summary>A joint at a bone's place: its frame's x runs along the bone and is what a ball swings and twists about; its
    /// z is what a hinge turns about.</summary>
    private static Joint3D JointOf(in BoneTransform bone, in BoneTransform parent, Vector3 along, in Limb limb, Vector3 towards, Vector3 axis)
    {
        var way = Direction(along, Vector3.UnitY);
        var hinge = limb.Bend > 0;
        var side = hinge ? axis : MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ;
        var z = Vector3.Normalize(side - way * Vector3.Dot(side, way));
        var frame = FromAxes(way, Vector3.Cross(z, way), z);
        var middle = towards == default ? frame : Quaternion.Normalize(Arc(way, Vector3.Normalize(towards)) * frame);
        return new Joint3D
        {
            Kind = hinge ? JointKind3D.Hinge : JointKind3D.Ball,
            Rotation = Quaternion.Normalize(Quaternion.Conjugate(bone.Rotation) * frame),
            ConnectedPosition = Vector3.Transform(bone.Translation - parent.Translation, Quaternion.Conjugate(parent.Rotation)),
            ConnectedRotation = Quaternion.Normalize(Quaternion.Conjugate(parent.Rotation) * middle),
            LimitSwing = !hinge,
            Swing = float.DegreesToRadians(limb.Swing),
            LimitTwist = true,
            TwistLower = -float.DegreesToRadians(hinge ? HingeGive : limb.Twist),
            TwistUpper = float.DegreesToRadians(hinge ? limb.Bend : limb.Twist),
        };
    }

    private void FindOverlaps()
    {
        for (var one = 0; one < _parts.Count; one++)
            for (var other = one + 1; other < _parts.Count; other++)
            {
                if (_parts[other].Parent == one) continue;
                var (from, to) = LineOf(_parts[one]);
                var (otherFrom, otherTo) = LineOf(_parts[other]);
                if (Apart(from, to, otherFrom, otherTo) < _parts[one].Radius + _parts[other].Radius) _apart.Add((one, other));
            }
    }

    private (Vector3 From, Vector3 To) LineOf(in RagdollPart part) =>
        (PlaceOf(part.Bone), PlaceOf(part.Bone) + Vector3.Transform(part.End, _rests[part.Bone].Rotation));

    /// <summary>How far two lines are from each other at their nearest: found by going from one to the nearest point of the
    /// other and back, which closes in fast.</summary>
    private static float Apart(Vector3 from, Vector3 to, Vector3 otherFrom, Vector3 otherTo)
    {
        const int Rounds = 8;
        var at = (from + to) / 2;
        var other = at;
        for (var round = 0; round < Rounds; round++)
        {
            other = Nearest(otherFrom, otherTo, at);
            at = Nearest(from, to, other);
        }
        return Vector3.Distance(at, other);
    }

    private static Vector3 Nearest(Vector3 from, Vector3 to, Vector3 point)
    {
        var along = to - from;
        return from + along * Math.Clamp(Vector3.Dot(point - from, along) / MathF.Max(along.LengthSquared(), NoLength * NoLength), 0, 1);
    }

    private Vector3 PlaceOf(int bone) => bone < 0 ? Vector3.Zero : _rests[bone].Translation;

    private static Vector3 Direction(Vector3 along, Vector3 otherwise) => along.Length() > NoLength ? Vector3.Normalize(along) : otherwise;

    private static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z) =>
        Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));

    /// <summary>The shortest turn from one direction to another.</summary>
    internal static Quaternion Arc(Vector3 from, Vector3 to)
    {
        var cosine = Vector3.Dot(from, to);
        if (cosine < -1 + NoLength)
        {
            // Half a turn, about anything across.
            var across = Vector3.Cross(from, MathF.Abs(from.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(across), MathF.PI);
        }
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1 + cosine));
    }
}
