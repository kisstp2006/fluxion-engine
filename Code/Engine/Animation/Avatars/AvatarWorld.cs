// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Avatars;

/// <summary>Where one of an avatar's bones was found: a bone of the skeleton on <see cref="Entity"/>, or the entity
/// itself where <see cref="Bone"/> is below nought.</summary>
public readonly record struct BoneAt(EntityId Entity, int Bone = -1)
{
    public bool IsBone => Bone >= 0;
}

/// <summary>
/// What a world's avatars do after the game's systems, each frame: each looks where its <see cref="LookAt3D"/> says,
/// its node constraints turn what they turn, its spring bones swing, and its expressions are drawn into the morphs they
/// move. An avatar is the root an <see cref="Avatar3D"/> is on, its bones found from there as its rig says.
/// </summary>
public sealed partial class AvatarWorld : WorldModule
{
    private const float Degrees = 180 / MathF.PI;
    private const float Radians = MathF.PI / 180;

    private SkeletonPoses _poses = null!;
    private Transforms3D _transforms = null!;
    private RunningEntities _running;

    /// <summary>What a rig's, an expression set's and a morph set's handles are found through.</summary>
    public ResourceManager? Resources { get; set; }

    private ResourceManager? ResourcesNow => Resources ?? _poses.Resources;

    protected override void Initialize()
    {
        _poses = World.ModuleOrAdd<SkeletonPoses>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
    }

    /// <summary>Everything an avatar does each frame, <paramref name="delta"/> seconds on: see the type.</summary>
    public void Update(float delta)
    {
        _running = new RunningEntities(World);
        Look();
        Constrain();
        Swing(delta);
        Express();
    }

    /// <summary>The rig of the avatar whose root is <paramref name="root"/>, or null.</summary>
    public HumanoidRig? RigOf(EntityId root)
    {
        ref var avatar = ref World.Entities.Find<Avatar3D>(root);
        return Unsafe.IsNullRef(ref avatar) ? null : ResourcesNow?.Get(avatar.Rig);
    }

    /// <summary>Where the avatar whose root is <paramref name="root"/> has <paramref name="bone"/>: null for one it
    /// has not, or that is not where its model put it.</summary>
    public BoneAt? HumanBoneOf(EntityId root, HumanBone bone) => RigOf(root)?.PlaceOf(bone) is { } place ? Find(root, place) : null;

    /// <summary>The bone or entity <paramref name="place"/> names from <paramref name="root"/>, or null.</summary>
    public BoneAt? Find(EntityId root, BonePlace place)
    {
        var entity = World.Tree.FindPath(root, place.Path);
        if (entity.IsNone) return null;
        if (place.Bone.Length == 0) return new BoneAt(entity);
        var bone = _poses.FindBone(entity, place.Bone);
        return bone >= 0 ? new BoneAt(entity, bone) : null;
    }

    /// <summary>Where a bone found under <paramref name="root"/> is now, in the root's space.</summary>
    public BoneTransform? PlaceIn(EntityId root, BoneAt at)
    {
        if (WorldOf(new BoneAt(root)) is not { } rootPlaced || WorldOf(at) is not { } placed) return null;
        return placed.RelativeTo(rootPlaced);
    }

    /// <summary>Where a bone or entity is in the world now.</summary>
    public BoneTransform? WorldOf(BoneAt at)
    {
        if (at.Entity.IsNone || !_transforms.TryWorldTransform(at.Entity, out var placed)) return null;
        var entity = new BoneTransform(placed.Position, placed.Rotation, placed.Scale);
        if (!at.IsBone) return entity;
        if (_poses.Of(at.Entity) is not { } pose || at.Bone >= pose.Skeleton.Count) return null;
        return InSkeleton(pose, at.Bone).In(entity);
    }

    /// <summary>Where a bone is in its skeleton's space, from the bones' places as they are now; the identity for
    /// none.</summary>
    private static BoneTransform InSkeleton(SkeletonPose pose, int bone)
    {
        var placed = BoneTransform.Identity;
        var bones = pose.Skeleton.Bones;
        var locals = pose.Locals;
        // No higher than the bones are many, should a broken skeleton go round.
        for (var steps = 0; bone >= 0 && steps <= bones.Length && bone < locals.Length; steps++, bone = bones[bone].Parent)
            placed = placed.In(locals[bone]);
        return placed;
    }

    /// <summary>A bone or entity turned <paramref name="rotation"/> from its parent.</summary>
    private void SetRotation(BoneAt at, Quaternion rotation)
    {
        if (at.IsBone)
        {
            if (_poses.Of(at.Entity) is not { } pose || at.Bone >= pose.Locals.Length) return;
            pose.Locals[at.Bone].Rotation = rotation;
            pose.Moved();
            return;
        }
        ref var placed = ref World.Entities.Find<Transform3D>(at.Entity);
        if (!Unsafe.IsNullRef(ref placed)) placed.Rotation = rotation;
    }

    /// <summary>How a bone or entity is turned from its parent now.</summary>
    private Quaternion? RotationOf(BoneAt at)
    {
        if (at.IsBone) return _poses.Of(at.Entity) is { } pose && at.Bone < pose.Locals.Length ? pose.Locals[at.Bone].Rotation : null;
        ref var placed = ref World.Entities.Find<Transform3D>(at.Entity);
        return Unsafe.IsNullRef(ref placed) ? null : placed.Rotation;
    }

    /// <summary>How a bone is turned from its parent at rest, its skeleton's; <paramref name="given"/> for an
    /// entity.</summary>
    private Quaternion? RestOf(BoneAt at, Quaternion given)
    {
        if (!at.IsBone) return given;
        return _poses.Of(at.Entity) is { } pose && at.Bone < pose.Skeleton.Count ? pose.Skeleton.Bones[at.Bone].Rest.Rotation : null;
    }

    /// <summary>Where what a bone or entity hangs from is in the world now: its parent bone, its skeleton's entity, or
    /// its entity's parent.</summary>
    private BoneTransform? ParentWorldOf(BoneAt at)
    {
        if (at.IsBone)
        {
            if (_poses.Of(at.Entity) is not { } pose || at.Bone >= pose.Skeleton.Count) return null;
            var parent = pose.Skeleton.Bones[at.Bone].Parent;
            return WorldOf(parent >= 0 ? at with { Bone = parent } : new BoneAt(at.Entity));
        }
        var above = World.Tree.ParentOf(at.Entity);
        return above.IsNone ? BoneTransform.Identity : WorldOf(new BoneAt(above));
    }

    // ---- Looking ---------------------------------------------------------------------------------

    private void Look()
    {
        foreach (var chunk in World.Entities.Query<Avatar3D, LookAt3D>())
        {
            var avatars = chunk.Column<Avatar3D>(0);
            var looks = chunk.Column<LookAt3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (!_running.Has(entities[row]) || ResourcesNow?.Get(avatars[row].Rig) is not { } rig) continue;
                ref var look = ref looks[row];
                if (look.Mode == LookMode.None)
                {
                    // Its eyes back at rest, once: its look's no more.
                    if (look.Turned) LookWith(entities[row], rig, rig.LookAt, 0, 0);
                    look.Turned = false;
                    continue;
                }
                if (!Aim(entities[row], rig, ref look)) continue;
                LookWith(entities[row], rig, look.MapsOf(rig), look.Yaw, look.Pitch);
                look.Turned = true;
            }
        }
    }

    private bool Aim(EntityId root, HumanoidRig rig, ref LookAt3D look)
    {
        Vector3 target;
        switch (look.Mode)
        {
            case LookMode.Angles:
                return true;
            case LookMode.Entity:
                if (!_transforms.TryWorldTransform(look.Target, out var placed)) return false;
                target = placed.Position;
                break;
            default:
                target = look.Point;
                break;
        }
        if (WorldOf(new BoneAt(root)) is not { } rootPlaced || HumanBoneOf(root, HumanBone.Head) is not { } head || PlaceIn(root, head) is not { } headPlaced)
            return false;
        (look.Yaw, look.Pitch) = AnglesTo(rig, headPlaced, rootPlaced.ApplyInverse(target));
        return true;
    }

    /// <summary>How far to its left and up a point is, in degrees, from the eyes a little above the head, against the
    /// way the avatar faces with its head turned as it is now: all in the root's space.</summary>
    public static (float Yaw, float Pitch) AnglesTo(HumanoidRig rig, BoneTransform head, Vector3 point)
    {
        // The head's turn since it was at rest, which its eyes turn with.
        var turned = Quaternion.Normalize(head.Rotation * Quaternion.Conjugate(rig.HeadRest));
        var eyes = head.Translation + Vector3.Transform(rig.LookAt.Offset, turned);
        // The way to it as the avatar faced at rest, turned to face +Z.
        var way = Vector3.Transform(Vector3.Transform(point - eyes, Quaternion.Conjugate(turned)), Quaternion.Conjugate(rig.Facing));
        return (MathF.Atan2(way.X, way.Z) * Degrees, MathF.Atan2(way.Y, MathF.Sqrt(way.X * way.X + way.Z * way.Z)) * Degrees);
    }

    /// <summary>An eye's turn to look <paramref name="yaw"/> degrees round to its left and <paramref name="pitch"/>
    /// up: up first, then round.</summary>
    public static Quaternion EyeTurn(float yaw, float pitch) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Radians) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch * Radians);

    /// <summary>An eye turned <paramref name="turn"/> from rest in the person's space, as a turn from its parent.</summary>
    public static Quaternion RestTurned(Quaternion facing, EyeBone eye, Quaternion turn) =>
        HumanoidFit.Turn(eye.Rest, eye.ParentRest, facing).Onto(turn);

    private void LookWith(EntityId root, HumanoidRig rig, LookAtMaps maps, float yaw, float pitch)
    {
        if (maps.Kind == LookAtKind.Expression)
        {
            ref var weights = ref World.Entities.Find<Expressions3D>(root);
            if (!Unsafe.IsNullRef(ref weights)) LookBy(maps, ref weights, yaw, pitch);
            return;
        }
        var up = pitch >= 0 ? maps.VerticalUp.Map(pitch) : -maps.VerticalDown.Map(-pitch);
        if (rig.LeftEye is { } left) TurnEye(root, rig, left, EyeTurn(yaw >= 0 ? maps.HorizontalOuter.Map(yaw) : -maps.HorizontalInner.Map(-yaw), up));
        if (rig.RightEye is { } right) TurnEye(root, rig, right, EyeTurn(yaw >= 0 ? maps.HorizontalInner.Map(yaw) : -maps.HorizontalOuter.Map(-yaw), up));
    }

    private void TurnEye(EntityId root, HumanoidRig rig, EyeBone eye, Quaternion turn)
    {
        if (Find(root, eye.Place) is { } at) SetRotation(at, RestTurned(rig.Facing, eye, turn));
    }

    /// <summary>A look made by expressions: one of each pair, as far as its maps say, no further than all the way.</summary>
    public static void LookBy(LookAtMaps maps, ref Expressions3D weights, float yaw, float pitch)
    {
        weights.LookUp = pitch > 0 ? Math.Clamp(maps.VerticalUp.Map(pitch), 0, 1) : 0;
        weights.LookDown = pitch < 0 ? Math.Clamp(maps.VerticalDown.Map(-pitch), 0, 1) : 0;
        weights.LookLeft = yaw > 0 ? Math.Clamp(maps.HorizontalOuter.Map(yaw), 0, 1) : 0;
        weights.LookRight = yaw < 0 ? Math.Clamp(maps.HorizontalOuter.Map(-yaw), 0, 1) : 0;
    }

    // ---- Constraints -----------------------------------------------------------------------------

    private void Constrain()
    {
        foreach (var chunk in World.Entities.Query<Avatar3D>())
        {
            var avatars = chunk.Column<Avatar3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (!_running.Has(entities[row]) || ResourcesNow?.Get(avatars[row].Rig) is not { Constraints.Count: > 0 } rig) continue;
                foreach (var constraint in rig.Constraints) Constrain(entities[row], constraint);
            }
        }
    }

    /// <summary>A node turned by its source as VRMC_node_constraint says: a roll about one axis, an aim of one at the
    /// source, or the source's whole turn, as far as its weight.</summary>
    private void Constrain(EntityId root, NodeConstraint constraint)
    {
        if (Find(root, constraint.Destination) is not { } destination || Find(root, constraint.Source) is not { } source) return;
        if (RestOf(destination, constraint.DestinationRest) is not { } destinationRest) return;
        var weight = Math.Clamp(constraint.Weight, 0, 1);
        Quaternion target;
        if (constraint.Kind == ConstraintKind.Aim)
        {
            if (ParentWorldOf(destination) is not { } parent || WorldOf(destination) is not { } placed || WorldOf(source) is not { } aimed) return;
            var from = Vector3.Transform(AxisOf(constraint.Axis), parent.Rotation * destinationRest);
            var way = aimed.Translation - placed.Translation;
            if (way.LengthSquared() == 0) return;
            var turn = Rotations.FromTo(Vector3.Normalize(from), Vector3.Normalize(way));
            target = Rotations.Slerp(destinationRest, Quaternion.Conjugate(parent.Rotation) * turn * parent.Rotation * destinationRest, weight);
        }
        else
        {
            if (RestOf(source, constraint.SourceRest) is not { } sourceRest || RotationOf(source) is not { } sourceTurn) return;
            var delta = Quaternion.Conjugate(sourceRest) * sourceTurn;
            if (constraint.Kind == ConstraintKind.Rotation) target = Rotations.Slerp(destinationRest, destinationRest * delta, weight);
            else
            {
                var inParent = sourceRest * delta * Quaternion.Conjugate(sourceRest);
                var inDestination = Quaternion.Conjugate(destinationRest) * inParent * destinationRest;
                var axis = AxisOf(constraint.Axis);
                var swing = Rotations.FromTo(axis, Vector3.Normalize(Vector3.Transform(axis, inDestination)));
                target = destinationRest * Rotations.Slerp(Quaternion.Identity, Quaternion.Conjugate(swing) * inDestination, weight);
            }
        }
        SetRotation(destination, Quaternion.Normalize(target));
    }

    private static Vector3 AxisOf(ConstraintAxis axis) => axis switch
    {
        ConstraintAxis.PositiveX => Vector3.UnitX,
        ConstraintAxis.NegativeX => -Vector3.UnitX,
        ConstraintAxis.PositiveY => Vector3.UnitY,
        ConstraintAxis.NegativeY => -Vector3.UnitY,
        ConstraintAxis.PositiveZ => Vector3.UnitZ,
        _ => -Vector3.UnitZ,
    };

    // ---- Expressions -----------------------------------------------------------------------------

    private void Express()
    {
        Span<float> made = stackalloc float[ExpressionSet.PresetCount + Expressions3D.MaxCustom];
        foreach (var chunk in World.Entities.Query<Expressions3D>())
        {
            var weights = chunk.Column<Expressions3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
                if (_running.Has(entities[row]) && ResourcesNow?.Get(weights[row].Set) is { } set) Apply(entities[row], set, weights[row], made);
        }
    }

    /// <summary>A set's expressions, as <paramref name="weights"/> makes them, drawn into the morphs of the entities
    /// under <paramref name="root"/> they move: each from nought, then moved by each as far as it is made, no further
    /// than all the way.</summary>
    public void Apply(EntityId root, ExpressionSet set, in Expressions3D weights, Span<float> room)
    {
        var made = room[..Math.Min(set.Count, room.Length)];
        set.MadeOf(weights, made);
        // Nearly every bind of a face is of one mesh: looked for again only where the path is another.
        string? path = null;
        ref var morphs = ref Unsafe.NullRef<MorphWeights3D>();
        for (var at = 0; at < made.Length; at++)
            foreach (var bind in set.Expressions[at].Morphs)
            {
                if (bind.Path != path) morphs = ref MorphsAt(root, path = bind.Path);
                if (!Unsafe.IsNullRef(ref morphs) && (uint)bind.Index < MorphWeights3D.MaxMorphs) morphs.Weights[bind.Index] = 0;
            }
        for (var at = 0; at < made.Length; at++)
        {
            if (made[at] == 0) continue;
            foreach (var bind in set.Expressions[at].Morphs)
            {
                if (bind.Path != path) morphs = ref MorphsAt(root, path = bind.Path);
                if (Unsafe.IsNullRef(ref morphs) || (uint)bind.Index >= MorphWeights3D.MaxMorphs) continue;
                morphs.Weights[bind.Index] = MathF.Min(morphs.Weights[bind.Index] + made[at] * bind.Weight, 1);
            }
        }
    }

    private ref MorphWeights3D MorphsAt(EntityId root, string path)
    {
        var entity = World.Tree.FindPath(root, path);
        if (entity.IsNone) return ref Unsafe.NullRef<MorphWeights3D>();
        return ref World.Entities.Find<MorphWeights3D>(entity);
    }
}

/// <summary>Every avatar looks, is constrained, swings and makes its faces, after the game's systems and before the
/// skeletons are worked out for the frame.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunBefore(typeof(PoseSkeletonsLate))]
public sealed class AnimateAvatars : GameSystem
{
    private AvatarWorld _avatars = null!;

    protected override void OnAdded() => _avatars = World.ModuleOrAdd<AvatarWorld>();

    protected override void Update() => _avatars.Update(Time.Delta);
}
