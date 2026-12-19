// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Animators;

/// <summary>Where an animator's bones are found, on the game's thread: a person's by the avatar's rig, any by its name,
/// and what each hangs from in the animator's entity's space.</summary>
internal sealed class AvatarBones(GameWorld world, AvatarWorld avatars, Transforms3D transforms, SkeletonPoses poses)
{
    public HumanoidRig? RigOf(EntityId root) => avatars.RigOf(root);

    public SkeletonPose? PoseOf(EntityId entity) => poses.Of(entity);

    public BoneAt? HumanBoneOf(EntityId root, HumanBone bone) => avatars.HumanBoneOf(root, bone);

    /// <summary>The bone called <paramref name="name"/> of the first skeleton found under <paramref name="root"/>, or
    /// the entity of the name.</summary>
    public BoneAt? Named(EntityId root, string name)
    {
        var entity = world.Tree.FindIn(root, name);
        if (!entity.IsNone) return new BoneAt(entity);
        return Named(root, name, 0);
    }

    private BoneAt? Named(EntityId at, string name, int depth)
    {
        if (depth > Transform3D.MaxDepth) return null;
        if (poses.Of(at) is { } pose && pose.Skeleton.Find(name) is var bone and >= 0) return new BoneAt(at, bone);
        foreach (var child in world.Tree.ChildrenOf(at))
            if (Named(child.Id, name, depth + 1) is { } found) return found;
        return null;
    }

    /// <summary>Where what a bone or an entity hangs from is in <paramref name="root"/>'s space, at rest: its parent
    /// bone in its skeleton's entity, or its entity's parent.</summary>
    public BoneTransform ParentInRoot(EntityId root, BoneAt at)
    {
        if (!at.IsBone) return InRoot(root, world.Tree.ParentOf(at.Entity));
        if (poses.Of(at.Entity) is not { } pose || at.Bone >= pose.Skeleton.Count) return BoneTransform.Identity;
        return RestInSkeleton(pose.Skeleton, pose.Skeleton.Bones[at.Bone].Parent).In(InRoot(root, at.Entity));
    }

    /// <summary>Where a bone or an entity is in <paramref name="root"/>'s space, at rest.</summary>
    public BoneTransform RestInRoot(EntityId root, BoneAt at)
    {
        if (!at.IsBone) return InRoot(root, at.Entity);
        if (poses.Of(at.Entity) is not { } pose || at.Bone >= pose.Skeleton.Count) return BoneTransform.Identity;
        return RestInSkeleton(pose.Skeleton, at.Bone).In(InRoot(root, at.Entity));
    }

    /// <summary>Where an entity is in the world now.</summary>
    public BoneTransform WorldOf(EntityId entity) =>
        transforms.TryWorldTransform(entity, out var placed) ? new BoneTransform(placed.Position, placed.Rotation, placed.Scale) : BoneTransform.Identity;

    private BoneTransform InRoot(EntityId root, EntityId entity)
    {
        if (entity.IsNone || entity == root) return BoneTransform.Identity;
        return WorldOf(entity).RelativeTo(WorldOf(root));
    }

    /// <summary>Where a bone is in its skeleton's space at rest; the identity for none.</summary>
    public static BoneTransform RestInSkeleton(Skeleton skeleton, int bone)
    {
        var placed = BoneTransform.Identity;
        var bones = skeleton.Bones;
        for (var steps = 0; bone >= 0 && bone < bones.Length && steps <= bones.Length; steps++, bone = bones[bone].Parent)
            placed = placed.In(bones[bone].Rest);
        return placed;
    }
}

/// <summary>Where an IK goal pulls a hand or a foot, in the world, and how far.</summary>
internal struct IkGoal
{
    public Vector3 Position;
    public Quaternion Rotation;
    public float PositionWeight;
    public float RotationWeight;
}

/// <summary>
/// The IK an animator with a layer that has its IK pass on does after it is posed: each limb of a person with a goal
/// bent by two bones to reach it, the hand or foot turned toward its goal's turn, and the head turned toward where it
/// looks. Its bones are found on the game's thread, its goals brought into their skeleton's space there; solved on the
/// job threads, on the skeleton's bones. A person whose bones are entities rather than a skeleton's is not reached.
/// </summary>
internal sealed class AnimatorIk
{
    /// <summary>A limb two bones bend that reach no farther than this short of all the way, so it never locks.</summary>
    private const float Reach = 0.999f;
    private const float Nearness = 1e-6f;
    /// <summary>How far a head turns at most toward where it looks.</summary>
    private const float MostHeadTurn = MathF.PI * 4 / 9;

    /// <summary>The limbs from this one on are arms.</summary>
    private const int ArmsFrom = 2;

    private static readonly (HumanBone Upper, HumanBone Lower, HumanBone End)[] LimbBones =
    [
        (HumanBone.LeftUpperLeg, HumanBone.LeftLowerLeg, HumanBone.LeftFoot),
        (HumanBone.RightUpperLeg, HumanBone.RightLowerLeg, HumanBone.RightFoot),
        (HumanBone.LeftUpperArm, HumanBone.LeftLowerArm, HumanBone.LeftHand),
        (HumanBone.RightUpperArm, HumanBone.RightLowerArm, HumanBone.RightHand),
    ];

    private struct Limb
    {
        public SkeletonPose? Pose;
        public EntityId Entity;
        public int Upper, Lower, End;
        /// <summary>The rig's slots of each bone's turn, -1 for one no clip moves.</summary>
        public int UpperSlot, LowerSlot, EndSlot;
        /// <summary>Whether its last pass bent it, so what no clip moved goes back to rest first.</summary>
        public bool Touched;
        /// <summary>Which way a straight limb bends, in the skeleton's space: a knee forward, an elbow back.</summary>
        public Vector3 Pole;
        /// <summary>The goal in the skeleton's space.</summary>
        public IkGoal Goal;
    }

    private readonly Limb[] _limbs = new Limb[LimbBones.Length];
    private SkeletonPose? _headPose;
    private EntityId _headEntity;
    private int _head = -1;
    private int _headSlot = -1;
    private bool _headTouched;
    /// <summary>Which way the head faces at rest, in its own space.</summary>
    private Vector3 _headForward = Vector3.UnitZ;
    private Vector3 _lookAt;
    private float _lookWeight;

    public readonly IkGoal[] Goals = new IkGoal[LimbBones.Length];
    public Vector3 LookAt;
    public float LookWeight;

    /// <summary>The limbs' and the head's bones found from <paramref name="root"/>'s avatar.</summary>
    public void Bind(AvatarBones bones, EntityId root, AnimationRig rig)
    {
        var forward = bones.RigOf(root) is { } person ? Vector3.Transform(Vector3.UnitZ, person.Facing) : Vector3.UnitZ;
        for (var at = 0; at < _limbs.Length; at++)
        {
            var (upper, lower, end) = LimbBones[at];
            _limbs[at] = default;
            if (bones.HumanBoneOf(root, upper) is not { IsBone: true } upperAt || bones.HumanBoneOf(root, lower) is not { IsBone: true } lowerAt ||
                bones.HumanBoneOf(root, end) is not { IsBone: true } endAt) continue;
            if (upperAt.Entity != lowerAt.Entity || lowerAt.Entity != endAt.Entity) continue;
            var inSkeleton = Vector3.Transform(forward, Quaternion.Conjugate(bones.RestInRoot(root, new BoneAt(upperAt.Entity)).Rotation));
            var arm = at >= ArmsFrom;
            _limbs[at] = new Limb
            {
                Pose = bones.PoseOf(upperAt.Entity), Entity = upperAt.Entity, Upper = upperAt.Bone, Lower = lowerAt.Bone, End = endAt.Bone,
                Pole = arm ? -inSkeleton : inSkeleton,
                UpperSlot = rig.FindBoneSlot(upperAt.Entity, upperAt.Bone, BoneChannel.Rotation),
                LowerSlot = rig.FindBoneSlot(upperAt.Entity, lowerAt.Bone, BoneChannel.Rotation),
                EndSlot = rig.FindBoneSlot(upperAt.Entity, endAt.Bone, BoneChannel.Rotation),
            };
        }
        _headPose = null;
        _head = -1;
        if (bones.HumanBoneOf(root, HumanBone.Head) is { IsBone: true } head)
        {
            _headPose = bones.PoseOf(head.Entity);
            _headEntity = head.Entity;
            _head = head.Bone;
            _headSlot = rig.FindBoneSlot(head.Entity, head.Bone, BoneChannel.Rotation);
            _headForward = Vector3.Normalize(Vector3.Transform(forward, Quaternion.Conjugate(bones.RestInRoot(root, head).Rotation)));
        }
    }

    /// <summary>Each goal brought into its skeleton's space, where its skeleton is now.</summary>
    public void ReadGoals(AvatarBones bones)
    {
        for (var at = 0; at < _limbs.Length; at++)
        {
            ref var limb = ref _limbs[at];
            if (limb.Pose == null) continue;
            var goal = Goals[at];
            if (goal.PositionWeight > 0 || goal.RotationWeight > 0)
            {
                var skeleton = bones.WorldOf(limb.Entity);
                goal.Position = skeleton.ApplyInverse(goal.Position);
                goal.Rotation = Quaternion.Normalize(Quaternion.Conjugate(skeleton.Rotation) * goal.Rotation);
            }
            limb.Goal = goal;
        }
        _lookWeight = _headPose != null ? LookWeight : 0;
        if (_lookWeight > 0) _lookAt = bones.WorldOf(_headEntity).ApplyInverse(LookAt);
    }

    /// <summary>Each goal reached, and the head turned, on what <paramref name="posed"/> put: see the type. A bone
    /// the last pass bent that no clip moved now goes back to rest first.</summary>
    public void Solve(Pose posed)
    {
        foreach (ref var limb in _limbs.AsSpan())
        {
            if (limb.Pose is not { } pose) continue;
            var active = limb.Goal.PositionWeight > 0 || limb.Goal.RotationWeight > 0;
            if (active || limb.Touched)
            {
                Rested(pose, limb.Upper, limb.UpperSlot, posed);
                Rested(pose, limb.Lower, limb.LowerSlot, posed);
                Rested(pose, limb.End, limb.EndSlot, posed);
                pose.Moved();
            }
            limb.Touched = active;
            if (!active) continue;
            if (limb.Goal.PositionWeight > 0) TwoBones(pose, limb.Upper, limb.Lower, limb.End, limb.Pole, limb.Goal.Position, Math.Clamp(limb.Goal.PositionWeight, 0, 1));
            if (limb.Goal.RotationWeight > 0) TurnEnd(pose, limb.End, limb.Goal.Rotation, Math.Clamp(limb.Goal.RotationWeight, 0, 1));
        }
        if (_headPose is not { } headPose) return;
        var looking = _lookWeight > 0;
        if (looking || _headTouched)
        {
            Rested(headPose, _head, _headSlot, posed);
            headPose.Moved();
        }
        _headTouched = looking;
        if (looking) Look(headPose, _head, _lookAt, Math.Clamp(_lookWeight, 0, 1));
    }

    /// <summary>A bone no clip turned this pass turned as at rest.</summary>
    private static void Rested(SkeletonPose pose, int bone, int slot, Pose posed)
    {
        if (slot >= 0 && posed.Has(slot)) return;
        pose.Locals[bone].Rotation = pose.Skeleton.Bones[bone].Rest.Rotation;
    }

    /// <summary>A limb bent, by turning its upper bone and its lower, so its end comes toward <paramref name="goal"/>
    /// as far as <paramref name="weight"/>: within the plane they bend in, then that plane turned toward the goal.</summary>
    private static void TwoBones(SkeletonPose pose, int upper, int lower, int end, Vector3 pole, Vector3 goal, float weight)
    {
        var locals = pose.Locals;
        var upperPlaced = GlobalOf(pose, upper);
        var lowerPlaced = GlobalOf(pose, lower);
        var endPlaced = GlobalOf(pose, end);
        var top = upperPlaced.Translation;
        var middle = lowerPlaced.Translation;
        var bottom = endPlaced.Translation;
        var target = Vector3.Lerp(bottom, goal, weight);
        var upperLength = Vector3.Distance(top, middle);
        var lowerLength = Vector3.Distance(middle, bottom);
        if (upperLength < Nearness || lowerLength < Nearness) return;
        var reach = Math.Clamp(Vector3.Distance(top, target), Nearness, (upperLength + lowerLength) * Reach);
        var bend = Vector3.Cross(bottom - top, middle - top);
        if (bend.LengthSquared() < Nearness) bend = Vector3.Cross(bottom - top, pole);
        if (bend.LengthSquared() < Nearness) return;
        var bendAxis = Vector3.Normalize(bend);
        var upperAngleWas = Angle(bottom - top, middle - top);
        var middleAngleWas = Angle(top - middle, bottom - middle);
        var upperAngle = MathF.Acos(Math.Clamp((lowerLength * lowerLength - upperLength * upperLength - reach * reach) / (-2 * upperLength * reach), -1, 1));
        var middleAngle = MathF.Acos(Math.Clamp((reach * reach - upperLength * upperLength - lowerLength * lowerLength) / (-2 * upperLength * lowerLength), -1, 1));
        var swing = Vector3.Cross(bottom - top, target - top);
        var swingAngle = Angle(bottom - top, target - top);
        var upperInverse = Quaternion.Conjugate(upperPlaced.Rotation);
        var lowerInverse = Quaternion.Conjugate(lowerPlaced.Rotation);
        var upperTurn = locals[upper].Rotation * AxisAngle(Vector3.Transform(bendAxis, upperInverse), upperAngle - upperAngleWas);
        if (swing.LengthSquared() > Nearness) upperTurn *= AxisAngle(Vector3.Transform(Vector3.Normalize(swing), upperInverse), swingAngle);
        locals[upper].Rotation = Quaternion.Normalize(upperTurn);
        locals[lower].Rotation = Quaternion.Normalize(locals[lower].Rotation * AxisAngle(Vector3.Transform(bendAxis, lowerInverse), middleAngle - middleAngleWas));
    }

    /// <summary>A hand or a foot turned toward <paramref name="goal"/> in its skeleton's space, as far as
    /// <paramref name="weight"/>.</summary>
    private static void TurnEnd(SkeletonPose pose, int end, Quaternion goal, float weight)
    {
        var parent = GlobalOf(pose, pose.Skeleton.Bones[end].Parent).Rotation;
        var now = parent * pose.Locals[end].Rotation;
        pose.Locals[end].Rotation = Quaternion.Normalize(Quaternion.Conjugate(parent) * Rotations.Slerp(now, goal, weight));
    }

    /// <summary>The head turned toward <paramref name="target"/>, no more than so far, as far as
    /// <paramref name="weight"/>.</summary>
    private void Look(SkeletonPose pose, int head, Vector3 target, float weight)
    {
        var placed = GlobalOf(pose, head);
        var toward = target - placed.Translation;
        if (toward.LengthSquared() < Nearness) return;
        var facing = Vector3.Normalize(Vector3.Transform(_headForward, placed.Rotation));
        var turn = Rotations.FromTo(facing, Vector3.Normalize(toward));
        var angle = 2 * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0, 1));
        if (angle > MostHeadTurn) turn = Rotations.Slerp(Quaternion.Identity, turn, MostHeadTurn / angle);
        turn = Rotations.Slerp(Quaternion.Identity, turn, weight);
        var parent = GlobalOf(pose, pose.Skeleton.Bones[head].Parent).Rotation;
        pose.Locals[head].Rotation = Quaternion.Normalize(Quaternion.Conjugate(parent) * turn * placed.Rotation);
    }

    /// <summary>Where a bone is in its skeleton's space as the pose has its bones now; the identity for none.</summary>
    private static BoneTransform GlobalOf(SkeletonPose pose, int bone)
    {
        var placed = BoneTransform.Identity;
        var bones = pose.Skeleton.Bones;
        var locals = pose.Locals;
        for (var steps = 0; bone >= 0 && bone < locals.Length && steps <= bones.Length; steps++, bone = bones[bone].Parent)
            placed = placed.In(locals[bone]);
        return placed;
    }

    private static float Angle(Vector3 first, Vector3 second)
    {
        var lengths = first.Length() * second.Length();
        return lengths < Nearness ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(first, second) / lengths, -1, 1));
    }

    private static Quaternion AxisAngle(Vector3 axis, float angle) =>
        axis.LengthSquared() < Nearness ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
}
