// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Ecs;

namespace Fluxion.Animation.Avatars;

/// <summary>A collider where it is this frame, in the world: a ball at <see cref="Start"/>, or a capsule to
/// <see cref="End"/>.</summary>
public readonly record struct PlacedCollider(Vector3 Start, Vector3 End, float Radius);

/// <summary>What one step of a tail works from, all in the world: its joint, where it hangs at rest from its joint as
/// its parent is now, where it is and was the step before, its own radius as big as it is in the world, and the
/// wind.</summary>
public readonly record struct SpringStep(Vector3 Head, Vector3 RestTail, Vector3 Now, Vector3 Before, SpringJoint Joint, float HitRadius, Vector3 Wind, float Seconds);

/// <summary>
/// Spring bones: hair, a skirt, a tail swinging as the avatar moves and settling back the way it hangs at rest. Each
/// tail moves on in <see cref="AvatarWorld.SpringStepsPerSecond"/> steps, a sixtieth of a second each unless told otherwise: by what it carried on with less its
/// drag, by its stiffness back toward where it hangs, by gravity and the wind; then kept at its length from its joint
/// and out of the colliders. A spring's tails are kept in its center's space; while its time stands still they are
/// held, carried as the root moves. The first frame, after <see cref="ResetSprings"/>, after the root jumped further
/// than its reset distance, or once its skeleton changed, they are put back at rest.
/// </summary>
public sealed partial class AvatarWorld
{
    internal const float UsualSpringSteps = 60;
    private const float LeastSpringSteps = 1;
    /// <summary>How long the step is that a joint's stiffness, drag and gravity are given for, in seconds. A step of another length
    /// takes as much of them as brings it to the same place in the same time.</summary>
    public const float StepSeconds = 1 / UsualSpringSteps;
    /// <summary>The most of those steps one frame makes up for: what it falls behind by past them is let go of.</summary>
    public const int MostSteps = 4;
    /// <summary>Less drag than this holds nothing back over one step.</summary>
    private const float NoDrag = 1e-4f;

    private sealed class SpringState
    {
        public required HumanoidRig Rig;
        public required BoneAt?[] Joints;
        public required BoneAt?[] Colliders;
        public required BoneAt?[] Centers;
        public required Vector3[] Now;
        public required Vector3[] Before;
        public required PlacedCollider[] Placed;
        public required BoneTransform[] CenterAt;
        public float Left;
        /// <summary>How long the steps are that led from <see cref="Before"/> to <see cref="Now"/>.</summary>
        public float StepSeconds;
        public BoneTransform? RootWas;
        public bool Fresh = true;
        public int PosesSeen = -1;
    }

    private readonly Dictionary<EntityId, SpringState> _springs = [];
    private readonly List<EntityId> _stillSprings = [];
    /// <summary>The skeleton the bone asked for last is on, and where that is: kept while only bones are turned, as
    /// nearly all the joints of an avatar are on one.</summary>
    private (EntityId Entity, SkeletonPose? Pose, BoneTransform At) _skeleton;

    /// <summary>In how many steps a second the spring bones swing: more keeps short, stiff ones and thin colliders truer, and costs as
    /// much more.</summary>
    public float SpringStepsPerSecond
    {
        get;
        set => field = MathF.Max(value, LeastSpringSteps);
    } = UsualSpringSteps;

    /// <summary>The avatar's springs put back at rest the next time they swing: after it was put somewhere else.</summary>
    public void ResetSprings(EntityId root)
    {
        if (_springs.TryGetValue(root, out var state)) state.Fresh = true;
    }

    private void Swing(float delta)
    {
        _stillSprings.Clear();
        foreach (var root in _springs.Keys)
            if (!World.Entities.IsAlive(root) || Unsafe.IsNullRef(ref World.Entities.Find<SpringBones3D>(root))) _stillSprings.Add(root);
        foreach (var root in _stillSprings) _springs.Remove(root);
        foreach (var chunk in World.Entities.Query<Avatar3D, SpringBones3D>())
        {
            var avatars = chunk.Column<Avatar3D>(0);
            var bones = chunk.Column<SpringBones3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
                if (_running.Has(entities[row]) && ResourcesNow?.Get(avatars[row].Rig) is { Springs.Count: > 0 } rig) Swing(entities[row], rig, bones[row], delta);
        }
    }

    private SpringState StateOf(EntityId root, HumanoidRig rig)
    {
        if (_springs.TryGetValue(root, out var held) && held.Rig == rig) return held;
        var joints = 0;
        foreach (var spring in rig.Springs) joints += spring.Joints.Length;
        var made = new SpringState
        {
            Rig = rig,
            Joints = new BoneAt?[joints],
            Colliders = new BoneAt?[rig.Colliders.Count],
            Centers = new BoneAt?[rig.Springs.Count],
            Now = new Vector3[joints],
            Before = new Vector3[joints],
            Placed = new PlacedCollider[rig.Colliders.Count],
            CenterAt = new BoneTransform[rig.Springs.Count],
        };
        _springs[root] = made;
        return made;
    }

    private void Swing(EntityId root, HumanoidRig rig, in SpringBones3D bones, float delta)
    {
        var state = StateOf(root, rig);
        _skeleton = default;
        if (WorldOf(new BoneAt(root)) is not { } placed) return;
        var scaled = delta * bones.TimeScale;
        var going = float.IsFinite(scaled) && scaled > 0;
        // Put somewhere else as its time goes on: from rest there.
        if (going && state.RootWas is { } was && bones.ResetDistance > 0 && Vector3.Distance(placed.Translation, was.Translation) > bones.ResetDistance)
            state.Fresh = true;
        if (state.Fresh || !StillThere(state)) FindSprings(root, state);
        // Its time standing still, carried as its root moved.
        if (!going && !state.Fresh && state.RootWas is { } before) Carry(state, before, placed);
        state.RootWas = placed;
        PlaceAll(state);
        if (state.Fresh)
        {
            AtRest(state);
            state.Fresh = false;
            state.Left = 0;
            state.StepSeconds = 1 / SpringStepsPerSecond;
            return;
        }
        if (going) state.Left += scaled;
        InStepsOf(state, 1 / SpringStepsPerSecond);
        var mostSteps = MathF.Ceiling(MostSteps * SpringStepsPerSecond / UsualSpringSteps);
        for (var steps = 0; state.Left >= state.StepSeconds && steps < mostSteps; steps++)
        {
            state.Left -= state.StepSeconds;
            StepAll(state, bones.Wind);
        }
        state.Left = MathF.Min(state.Left, state.StepSeconds);
        // Between the last two steps, as far as the time not stepped yet.
        AimAll(state, state.Left / state.StepSeconds);
    }

    /// <summary>Steps of <paramref name="seconds"/> from now on, the tails as fast as they were.</summary>
    private static void InStepsOf(SpringState state, float seconds)
    {
        if (state.StepSeconds == seconds) return;
        for (var joint = 0; joint < state.Now.Length; joint++)
            state.Before[joint] = state.Now[joint] - (state.Now[joint] - state.Before[joint]) * (seconds / state.StepSeconds);
        state.StepSeconds = seconds;
    }

    private bool StillThere(SpringState state)
    {
        if (state.PosesSeen != _poses.Generation) return false;
        foreach (var found in state.Joints)
            if (found is { } at && !World.Entities.IsAlive(at.Entity)) return false;
        foreach (var found in state.Colliders)
            if (found is { } at && !World.Entities.IsAlive(at.Entity)) return false;
        foreach (var found in state.Centers)
            if (found is { } at && !World.Entities.IsAlive(at.Entity)) return false;
        return true;
    }

    private void FindSprings(EntityId root, SpringState state)
    {
        state.PosesSeen = _poses.Generation;
        var at = 0;
        for (var spring = 0; spring < state.Rig.Springs.Count; spring++)
        {
            var held = state.Rig.Springs[spring];
            state.Centers[spring] = held.Center is { } center ? Find(root, center) : null;
            foreach (var joint in held.Joints) state.Joints[at++] = Find(root, joint.Place);
        }
        for (var collider = 0; collider < state.Colliders.Length; collider++) state.Colliders[collider] = Find(root, state.Rig.Colliders[collider].Place);
    }

    /// <summary>Each tail carried as the root moved from <paramref name="was"/> to <paramref name="now"/>, as if it hung
    /// from the root as it is. Before <see cref="PlaceAll"/>: each center where it was is the last frame's.</summary>
    private void Carry(SpringState state, BoneTransform was, BoneTransform now)
    {
        if (was == now) return;
        var at = 0;
        for (var spring = 0; spring < state.Rig.Springs.Count; spring++)
        {
            var center = state.Centers[spring] is { } found ? WorldOf(found) ?? BoneTransform.Identity : BoneTransform.Identity;
            var last = state.CenterAt[spring];
            for (var joint = 0; joint < state.Rig.Springs[spring].Joints.Length; joint++, at++)
            {
                state.Now[at] = center.ApplyInverse(now.Apply(was.ApplyInverse(last.Apply(state.Now[at]))));
                state.Before[at] = center.ApplyInverse(now.Apply(was.ApplyInverse(last.Apply(state.Before[at]))));
            }
        }
    }

    private void PlaceAll(SpringState state)
    {
        for (var at = 0; at < state.Placed.Length; at++)
        {
            var collider = state.Rig.Colliders[at];
            if (state.Colliders[at] is not { } found || WorldOf(found) is not { } placed)
            {
                state.Placed[at] = default;
                continue;
            }
            var start = placed.Apply(collider.Offset);
            state.Placed[at] = new PlacedCollider(start, collider.Tail is { } tail ? placed.Apply(tail) : start, collider.Radius * SizeOf(placed));
        }
        for (var spring = 0; spring < state.CenterAt.Length; spring++)
            state.CenterAt[spring] = state.Centers[spring] is { } found ? WorldOf(found) ?? BoneTransform.Identity : BoneTransform.Identity;
    }

    /// <summary>Each joint at rest, its tail where it hangs: a parent's first, so each child hangs from its parent at
    /// rest.</summary>
    private void AtRest(SpringState state)
    {
        var at = 0;
        for (var spring = 0; spring < state.Rig.Springs.Count; spring++)
        {
            var center = state.CenterAt[spring];
            foreach (var joint in state.Rig.Springs[spring].Joints)
            {
                var index = at++;
                if (state.Joints[index] is not { } found || HangOf(found, joint) is not { } hung) continue;
                Turn(found, hung.Local.Rotation);
                var tail = center.ApplyInverse(hung.World.Apply(joint.Tail));
                state.Now[index] = tail;
                state.Before[index] = tail;
            }
        }
    }

    private void StepAll(SpringState state, Vector3 wind)
    {
        var at = 0;
        for (var spring = 0; spring < state.Rig.Springs.Count; spring++)
        {
            var held = state.Rig.Springs[spring];
            var center = state.CenterAt[spring];
            foreach (var joint in held.Joints)
            {
                var index = at++;
                if (state.Joints[index] is not { } found || HangOf(found, joint) is not { } hung) continue;
                var head = hung.World.Translation;
                if (!(Vector3.Distance(hung.RestTail, head) > 0)) continue;
                var step = new SpringStep(head, hung.RestTail, center.Apply(state.Now[index]), center.Apply(state.Before[index]), joint,
                                          joint.HitRadius * SizeOf(hung.World), wind, state.StepSeconds);
                var next = Stepped(step, held.Colliders, state.Placed);
                state.Before[index] = state.Now[index];
                state.Now[index] = center.ApplyInverse(next);
                AimJoint(found, joint, hung, next);
            }
        }
    }

    private void AimAll(SpringState state, float amount)
    {
        var at = 0;
        for (var spring = 0; spring < state.Rig.Springs.Count; spring++)
        {
            var center = state.CenterAt[spring];
            foreach (var joint in state.Rig.Springs[spring].Joints)
            {
                var index = at++;
                if (state.Joints[index] is not { } found || HangOf(found, joint) is not { } hung) continue;
                AimJoint(found, joint, hung, center.Apply(Vector3.Lerp(state.Before[index], state.Now[index], Math.Clamp(amount, 0, 1))));
            }
        }
    }

    /// <summary>Where a tail is after one step: see the type. Kept as far from its joint as it hangs at rest, and out
    /// of each of the colliders it names.</summary>
    public static Vector3 Stepped(in SpringStep step, ReadOnlySpan<int> names, ReadOnlySpan<PlacedCollider> placed)
    {
        var length = Vector3.Distance(step.RestTail, step.Head);
        var joint = step.Joint;
        var kept = 1 - joint.Drag;
        // How long the stiffness, the gravity and the wind push.
        var pushed = step.Seconds;
        if (step.Seconds != StepSeconds)
        {
            // Another length of step: as much carried on after the same time, and pushed to the same speed.
            var share = step.Seconds / StepSeconds;
            var keptOver = MathF.Pow(MathF.Max(kept, 0), share);
            pushed = step.Seconds * (joint.Drag > NoDrag ? (1 - keptOver) / joint.Drag : share);
            kept = keptOver;
        }
        var carried = (step.Now - step.Before) * kept;
        var back = DirectionOr(step.RestTail - step.Head, Vector3.Zero) * (joint.Stiffness * pushed);
        var pulled = joint.GravityDirection * (joint.GravityPower * pushed) + step.Wind * pushed;
        var next = KeptAt(step.Head, step.Now + carried + back + pulled, length, step.RestTail);
        foreach (var name in names)
        {
            if ((uint)name >= (uint)placed.Length) continue;
            if (PushedOut(next, placed[name], step.HitRadius) is { } outside) next = KeptAt(step.Head, outside, length, step.RestTail);
        }
        return next;
    }

    private static Vector3 DirectionOr(Vector3 way, Vector3 none)
    {
        var length = way.Length();
        return length > 0 ? way / length : none;
    }

    /// <summary>A point as far from <paramref name="head"/> as <paramref name="length"/>, the way it is from it: where
    /// it hangs at rest, for one on it.</summary>
    private static Vector3 KeptAt(Vector3 head, Vector3 point, float length, Vector3 restTail)
    {
        var way = point - head;
        var far = way.Length();
        return far > 0 ? head + way * (length / far) : restTail;
    }

    /// <summary>A point pushed to the edge of a collider grown by <paramref name="radius"/>, if it is inside it.</summary>
    private static Vector3? PushedOut(Vector3 point, PlacedCollider collider, float radius)
    {
        var along = collider.End - collider.Start;
        var lengthSquared = along.LengthSquared();
        var amount = lengthSquared > 0 ? Math.Clamp(Vector3.Dot(point - collider.Start, along) / lengthSquared, 0, 1) : 0;
        var nearest = collider.Start + along * amount;
        var reach = collider.Radius + radius;
        var away = point - nearest;
        var far = away.Length();
        if (!(far < reach) || !(far > 0)) return null;
        return nearest + away * (reach / far);
    }

    private readonly record struct Hung(BoneTransform World, Vector3 RestTail, BoneTransform Local);

    /// <summary>The pose of the skeleton a bone is on, that and where the skeleton is looked for only if the bone before
    /// was on another; null for one that is nowhere, or has no such bone.</summary>
    private SkeletonPose? PoseOf(BoneAt bone)
    {
        if (_skeleton.Entity != bone.Entity) _skeleton = WorldOf(new BoneAt(bone.Entity)) is { } at ? (bone.Entity, _poses.Of(bone.Entity), at) : (bone.Entity, null, default);
        return _skeleton.Pose is { } pose && bone.Bone < pose.Skeleton.Count ? pose : null;
    }

    /// <summary>How a joint hangs now: where it is with its own turn at rest under its parent as it is now, and where
    /// its tail is then.</summary>
    private Hung? HangOf(BoneAt found, SpringJoint joint)
    {
        BoneTransform local, parent;
        if (found.IsBone)
        {
            if (PoseOf(found) is not { } pose) return null;
            ref readonly var bone = ref pose.Skeleton.Bones[found.Bone];
            (local, parent) = (pose.Locals[found.Bone] with { Rotation = bone.Rest.Rotation }, bone.Parent >= 0 ? pose.PlaceOf(bone.Parent).In(_skeleton.At) : _skeleton.At);
        }
        else
        {
            ref var placed = ref World.Entities.Find<Core.Spatial.Transform3D>(found.Entity);
            if (Unsafe.IsNullRef(ref placed) || ParentWorldOf(found) is not { } above) return null;
            (local, parent) = (new BoneTransform(placed.Position, joint.Rest, placed.Scale), above);
        }
        var world = local.In(parent);
        return new Hung(world, world.Apply(joint.Tail), local);
    }

    /// <summary>A joint turned from its parent.</summary>
    private void Turn(BoneAt joint, Quaternion rotation)
    {
        if (joint.IsBone && PoseOf(joint) is { } pose)
        {
            pose.Locals[joint.Bone].Rotation = rotation;
            pose.Moved();
            return;
        }
        SetRotation(joint, rotation);
        // A skeleton may hang from an entity.
        _skeleton = default;
    }

    /// <summary>The joint turned from rest to point at <paramref name="target"/>.</summary>
    private void AimJoint(BoneAt found, SpringJoint joint, Hung hung, Vector3 target)
    {
        var from = DirectionOr(joint.Tail, Vector3.Zero);
        var to = DirectionOr(hung.World.ApplyInverse(target), Vector3.Zero);
        if (from == Vector3.Zero || to == Vector3.Zero) return;
        Turn(found, Quaternion.Normalize(hung.Local.Rotation * Rotations.FromTo(from, to)));
    }

    /// <summary>How many times its own size a transform is: its largest scale.</summary>
    private static float SizeOf(BoneTransform placed)
    {
        var scale = Vector3.Abs(placed.Scale);
        return MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z));
    }
}
