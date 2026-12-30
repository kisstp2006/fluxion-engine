// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics3D;

namespace Fluxion.Plugins.Ragdoll;

/// <summary>A world's limp characters: a body for each bone that matters while a <see cref="Ragdoll3D"/> is active, their
/// bones where the bodies are, and the way back to the animation after.</summary>
public sealed class Ragdolls3D : WorldModule
{
    private sealed class Limp
    {
        public required SkeletonPose Pose;
        public required RagdollShape Shape;
        public EntityId Skeleton;
        public Entity[] Bodies = [];
        /// <summary>The bones as it went limp, and as they were last put here.</summary>
        public required BoneTransform[] Before, Put;
        /// <summary>The bones as it lay when it was let go.</summary>
        public BoneTransform[] Lying = [];
        public float Recovered;
        public bool Falling;
    }

    private readonly Dictionary<EntityId, Limp> _limp = [];
    private readonly List<EntityId> _gone = [], _starting = [];
    /// <summary>A skeleton's bodies are worked out once for all the characters that share it and how its bones become
    /// bodies.</summary>
    private readonly Dictionary<(Skeleton, HumanoidRig?, PlainBones), RagdollShape> _shapes = [];
    private SkeletonPoses _poses = null!;
    private Transforms3D _transforms = null!;
    private PhysicsWorld3D _physics = null!;

    protected override void Initialize()
    {
        _poses = World.ModuleOrAdd<SkeletonPoses>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _physics = World.ModuleOrAdd<PhysicsWorld3D>();
    }

    /// <summary>The body of a limp character's bone called <paramref name="bone"/>, to push or to follow; none while it is
    /// not limp, or for a bone that has none of its own.</summary>
    public Entity BodyOf(EntityId character, string bone)
    {
        if (!_limp.TryGetValue(character, out var limp) || !limp.Falling) return Entity.None;
        var wanted = limp.Pose.Skeleton.Find(bone);
        for (var at = 0; at < limp.Bodies.Length; at++)
            if (limp.Shape.Parts[at].Bone == wanted) return limp.Bodies[at];
        return Entity.None;
    }

    /// <summary>The bodies of a limp character, the first its hips or its root.</summary>
    public ReadOnlySpan<Entity> BodiesOf(EntityId character) => _limp.TryGetValue(character, out var limp) && limp.Falling ? limp.Bodies : [];

    internal void Update(float seconds, float alpha)
    {
        foreach (var chunk in World.Entities.Query<Ragdoll3D>())
        {
            var ragdolls = chunk.Column<Ragdoll3D>(0);
            for (var row = 0; row < ragdolls.Length; row++)
                if (ragdolls[row].Active && !(_limp.TryGetValue(chunk.Entities[row], out var limp) && limp.Falling)) _starting.Add(chunk.Entities[row]);
        }
        foreach (var character in _starting) Start(character);
        _starting.Clear();
        foreach (var (character, limp) in _limp)
        {
            ref var ragdoll = ref World.Entities.Find<Ragdoll3D>(character);
            if (Unsafe.IsNullRef(ref ragdoll) || _poses.Of(limp.Skeleton) != limp.Pose || (limp.Falling && !limp.Bodies[0].IsAlive))
            {
                _gone.Add(character);
                continue;
            }
            if (limp.Falling && !ragdoll.Active) LetGo(limp);
            if (limp.Falling) Follow(limp, alpha);
            else if (!Recover(limp, ragdoll.Recovery, seconds)) _gone.Add(character);
        }
        foreach (var character in _gone)
        {
            LetGo(_limp[character]);
            _limp.Remove(character);
        }
        _gone.Clear();
    }

    private void Start(EntityId character)
    {
        var entity = World.EntityOf(character);
        var (skeleton, rig) = SkeletonOf(entity);
        if (_poses.Of(skeleton.Id) is not { } pose || !_transforms.TryWorldTransform(skeleton.Id, out var placed)) return;
        ref var ragdoll = ref entity.Get<Ragdoll3D>().Value;
        var shape = ShapeOf(pose.Skeleton, rig, skeleton, new PlainBones(ragdoll.Swing, ragdoll.Twist, ragdoll.Thickness, ragdoll.ShortestBone));
        if (shape.Parts.Count == 0)
        {
            ragdoll.Active = false;
            Log.Warning($"{entity}: The ragdoll could not be created. The skeleton has no bone long enough for a body.", entity);
            return;
        }
        TakeOldBodies(character);
        // One that goes limp again before it is back starts from where it is, and still goes back to its animation.
        var before = _limp.TryGetValue(character, out var recovering) ? recovering.Before : pose.Locals.ToArray();
        var limp = new Limp { Pose = pose, Shape = shape, Skeleton = skeleton.Id, Before = before, Put = pose.Locals.ToArray(), Falling = true };
        limp.Bodies = MakeBodies(character, entity.Get<Ragdoll3D>().Value, limp, placed);
        _limp[character] = limp;
    }

    /// <summary>Takes away the bodies a character came with, from a scene saved by an older version while it was limp.</summary>
    private void TakeOldBodies(EntityId character)
    {
        foreach (var chunk in World.Entities.Query<PhysicalBone3D>())
        {
            var bones = chunk.Column<PhysicalBone3D>(0);
            for (var row = 0; row < bones.Length; row++)
                if (bones[row].Character == character) _gone.Add(chunk.Entities[row]);
        }
        foreach (var body in _gone) World.Tree.Destroy(body);
        _gone.Clear();
    }

    /// <summary>The skeleton beside the ragdoll, or an avatar's own with its rig.</summary>
    private (Entity Skeleton, HumanoidRig? Rig) SkeletonOf(Entity character)
    {
        for (var above = character; !above.IsNone; above = above.Parent)
        {
            if (!above.TryGet<Avatar3D>(out var avatar) || _poses.Resources?.Get(avatar.Value.Rig) is not { } rig || rig.PlaceOf(HumanBone.Hips) is not { } hips) continue;
            var skeleton = hips.Path.Length == 0 ? above : above.FindPath(hips.Path);
            if (above == character || skeleton == character) return (skeleton, rig);
        }
        return (character, null);
    }

    private RagdollShape ShapeOf(Skeleton skeleton, HumanoidRig? rig, Entity on, in PlainBones plain)
    {
        if (_shapes.TryGetValue((skeleton, rig, plain), out var made)) return made;
        // The rig's facing is in its model's space, and the skeleton may be turned in that.
        var inModel = Quaternion.Identity;
        for (var above = on; rig is not null && !above.IsNone && !above.Has<Avatar3D>(); above = above.Parent)
            if (above.TryGet<Transform3D>(out var local)) inModel = Quaternion.Normalize(local.Value.Rotation * inModel);
        return _shapes[(skeleton, rig, plain)] = new RagdollShape(skeleton, rig, inModel, plain);
    }

    private Entity[] MakeBodies(EntityId character, in Ragdoll3D ragdoll, Limp limp, in Transform3D placed)
    {
        var parts = limp.Shape.Parts;
        var scale = ScaleOf(placed);
        var bodies = new Entity[parts.Count];
        for (var at = 0; at < bodies.Length; at++)
        {
            var part = parts[at];
            var bone = BoneTransform.FromMatrix(limp.Pose.Globals[part.Bone]);
            var place = Transform3D.At(placed.Position + Vector3.Transform(bone.Translation * placed.Scale, placed.Rotation));
            place.Rotation = Quaternion.Normalize(placed.Rotation * bone.Rotation);
            var body = new RigidBody3D
            {
                LinearVelocity = ragdoll.Velocity, LinearDamp = ragdoll.LinearDamp, AngularDamp = ragdoll.AngularDamp,
            };
            bodies[at] = World.Spawn(place.Interpolated(), body, ColliderOf(part, scale, ragdoll), new PhysicalBone3D { Character = character, Bone = part.Bone });
            bodies[at].IsSaved = false;
            if (part.Parent < 0) continue;
            bodies[at].Add(part.Joint with { Connected = bodies[part.Parent].Id, ConnectedPosition = part.Joint.ConnectedPosition * scale });
        }
        foreach (var (one, other) in limp.Shape.Overlapping) _physics.AddException(bodies[one].Id, bodies[other].Id);
        return bodies;
    }

    private static Collider3D ColliderOf(in RagdollPart part, float scale, in Ragdoll3D ragdoll)
    {
        var length = part.End.Length() * scale;
        var radius = part.Radius * scale;
        // A capsule's height takes in its round ends; one no longer than they are is a ball.
        var collider = length > 0 ? Collider3D.Capsule(radius, length + 2 * radius) : Collider3D.Sphere(radius);
        collider.Offset = part.End * scale / 2;
        if (length > 0) collider.Rotation = RagdollShape.Arc(Vector3.UnitY, Vector3.Normalize(part.End));
        (collider.Density, collider.Friction) = (ragdoll.Density, ragdoll.Friction);
        (collider.CollisionLayer, collider.CollisionMask) = (ragdoll.CollisionLayer, ragdoll.CollisionMask);
        return collider;
    }

    /// <summary>A round body has one scale: the mean of the three.</summary>
    private static float ScaleOf(in Transform3D placed) => (MathF.Abs(placed.Scale.X) + MathF.Abs(placed.Scale.Y) + MathF.Abs(placed.Scale.Z)) / 3;

    /// <summary>The bones put where their bodies are between the last two steps: the first at its place, and each turned
    /// as its body is, so that no bone is pulled longer. The rest stay as they were when it went limp.</summary>
    private void Follow(Limp limp, float alpha)
    {
        if (!_transforms.TryWorldTransform(limp.Skeleton, out var placed)) return;
        var pose = limp.Pose;
        limp.Before.CopyTo(pose.Locals);
        for (var at = 0; at < limp.Bodies.Length; at++)
        {
            if (!limp.Bodies[at].TryGet<Transform3D>(out var body)) continue;
            var now = _transforms.Stepped(limp.Bodies[at].Id, body.Value, alpha);
            var part = limp.Shape.Parts[at];
            if (part.Parent < 0) pose.MoveTo(part.Bone, new BoneTransform(placed.Position, placed.Rotation, placed.Scale).ApplyInverse(now.Position));
            pose.TurnTo(part.Bone, Quaternion.Normalize(Quaternion.Conjugate(placed.Rotation) * now.Rotation));
        }
        pose.Locals.CopyTo(limp.Put);
        pose.Moved();
    }

    /// <summary>The bones on their way from how they lay to the animation, or to how they were where nothing animates them;
    /// false once they are there.</summary>
    private static bool Recover(Limp limp, float recovery, float seconds)
    {
        if (limp.Recovered == 0) limp.Lying = limp.Put.ToArray();
        limp.Recovered += seconds;
        var share = recovery > 0 ? Math.Clamp(limp.Recovered / recovery, 0, 1) : 1;
        // Slow at both ends.
        share = share * share * (3 - 2 * share);
        var bones = limp.Pose.Locals;
        for (var bone = 0; bone < bones.Length; bone++)
        {
            var wanted = bones[bone] == limp.Put[bone] ? limp.Before[bone] : bones[bone];
            ref readonly var lying = ref limp.Lying[bone];
            limp.Put[bone] = share >= 1 ? wanted : new BoneTransform(Vector3.Lerp(lying.Translation, wanted.Translation, share),
                Quaternion.Slerp(lying.Rotation, wanted.Rotation, share), Vector3.Lerp(lying.Scale, wanted.Scale, share));
            bones[bone] = limp.Put[bone];
        }
        limp.Pose.Moved();
        return share < 1;
    }

    private static void LetGo(Limp limp)
    {
        foreach (var body in limp.Bodies)
            if (body.IsAlive) body.Despawn();
        limp.Bodies = [];
        limp.Falling = false;
    }
}
