// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Core.Spatial;

/// <summary>Where a 3D thing is, which way it faces and how large it is, in its parent's space: metres, +y up,
/// right-handed, and a thing faces its own -z. One <see cref="Interpolate"/>d is drawn between its last two fixed
/// steps. A parent with no <see cref="Transform3D"/> places nothing: a 3D entity under a 2D one is a root of its
/// own.</summary>
[Component(Name = "Transform3D", SnakeCaseFields = true)]
[GraphNode("Position (3D)", "Movement", Icon = "move", Words = "transform position rotation scale")]
public struct Transform3D
{
    private const float LeastScale = 1e-12f;
    /// <summary>How near a right angle the pitch is where the yaw and the roll stop being told apart.</summary>
    private const float GimbalSine = 0.99999f;
    private const float LeastLookDistance = 1e-12f;
    /// <summary>How near to straight up, as a cosine, a way is before up no longer gives it a side.</summary>
    private const float NearlyUp = 0.9f;

    [Unit("m")] public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    /// <summary>How much bigger than itself it is along each of its own axes.</summary>
    public Vector3 Scale = Vector3.One;
    /// <summary>Turned with its parent, or as its own rotation says whatever the parent's. Its offset turns either
    /// way.</summary>
    public bool InheritRotation = true;
    public bool InheritScale = true;
    public bool Interpolate;

    public Transform3D() { }

    public static Transform3D At(float x, float y, float z) => new() { Position = new Vector3(x, y, z) };

    public static Transform3D At(Vector3 position) => new() { Position = position };

    public readonly Transform3D Interpolated() => this with { Interpolate = true };

    /// <summary>Moves by <paramref name="offset"/>, in the space it is in.</summary>
    public void Translate(Vector3 offset) => Position += offset;

    /// <summary>Moves along its own axes: (0, 0, -1) is a step forward whichever way it faces. Its scale is not
    /// applied.</summary>
    public void TranslateLocal(Vector3 offset) => Position += Vector3.Transform(offset, Rotation);

    /// <summary>Turns about <paramref name="axis"/>, in the space it is in.</summary>
    public void RotateAbout(Vector3 axis, float radians) =>
        Rotation = Quaternion.Normalize(Quaternion.Concatenate(Rotation, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), radians)));

    /// <summary>Turns about one of its own axes: (1, 0, 0) tips its nose up and down, whichever way it faces.</summary>
    public void RotateLocal(Vector3 axis, float radians) =>
        Rotation = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), radians), Rotation));

    public void RotateX(float radians) => RotateAbout(Vector3.UnitX, radians);

    public void RotateY(float radians) => RotateAbout(Vector3.UnitY, radians);

    public void RotateZ(float radians) => RotateAbout(Vector3.UnitZ, radians);

    /// <summary>Turns to face <paramref name="target"/>, a point in the space it is in, with <paramref name="up"/> as
    /// near its own +y as it can be. A target where it stands leaves it as it was.</summary>
    public void LookAt(Vector3 target, Vector3 up)
    {
        if (Facing(target - Position, up) is { } facing) Rotation = facing;
    }

    /// <summary>The rotation that turns -z to <paramref name="direction"/> with <paramref name="up"/> as near +y as
    /// it can be; none for no direction.</summary>
    public static Quaternion? Facing(Vector3 direction, Vector3 up)
    {
        if (direction.LengthSquared() < LeastLookDistance) return null;
        var forward = Vector3.Normalize(direction);
        var right = Vector3.Cross(forward, up);
        if (right.LengthSquared() < LeastLookDistance) right = Vector3.Cross(forward, MathF.Abs(forward.Y) < NearlyUp ? Vector3.UnitY : Vector3.UnitX);
        right = Vector3.Normalize(right);
        var above = Vector3.Cross(right, forward);
        var basis = new Matrix4x4(right.X, right.Y, right.Z, 0, above.X, above.Y, above.Z, 0, -forward.X, -forward.Y, -forward.Z, 0, 0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
    }

    /// <summary>Its own -z, the way it faces, in the space it is in.</summary>
    public readonly Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);
    public readonly Vector3 Back => Vector3.Transform(Vector3.UnitZ, Rotation);
    public readonly Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public readonly Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);

    /// <summary>Pitch, yaw and roll in degrees, about x, y and z, the yaw applied last: what a person reads and
    /// types.</summary>
    public Vector3 RotationDegrees
    {
        readonly get
        {
            var (x, y, z, w) = (Rotation.X, Rotation.Y, Rotation.Z, Rotation.W);
            var sinePitch = Math.Clamp(-2 * (y * z - w * x), -1, 1);
            var pitch = MathF.Asin(sinePitch);
            float yaw, roll;
            if (MathF.Abs(sinePitch) > GimbalSine)
            {
                yaw = MathF.Atan2(-2 * (x * z - w * y), 1 - 2 * (y * y + z * z));
                roll = 0;
            }
            else
            {
                yaw = MathF.Atan2(2 * (x * z + w * y), 1 - 2 * (x * x + y * y));
                roll = MathF.Atan2(2 * (x * y + w * z), 1 - 2 * (x * x + z * z));
            }
            return new Vector3(float.RadiansToDegrees(pitch), float.RadiansToDegrees(yaw), float.RadiansToDegrees(roll));
        }
        set => Rotation = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(value.Y), float.DegreesToRadians(value.X), float.DegreesToRadians(value.Z));
    }

    /// <summary>The matrix that takes its own space into its parent's, for row vectors as System.Numerics has them.</summary>
    public readonly Matrix4x4 Matrix =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

    /// <summary>A point of its own space, in its parent's.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 Apply(Vector3 point) => Position + Vector3.Transform(point * Scale, Rotation);

    /// <summary>A point of its parent's space, in its own; a scale of nought is left out rather than divided by.</summary>
    public readonly Vector3 Unapply(Vector3 point) =>
        Vector3.Transform(point - Position, Quaternion.Conjugate(Rotation)) / new Vector3(NonZero(Scale.X), NonZero(Scale.Y), NonZero(Scale.Z));

    /// <summary>A direction of its own space, turned into its parent's: not moved, not scaled.</summary>
    public readonly Vector3 Turn(Vector3 direction) => Vector3.Transform(direction, Rotation);

    /// <summary><paramref name="local"/>, which is in <paramref name="parent"/>'s space, in the space the parent is in.
    /// Exact under a parent of even scale; under a stretched one, the nearest transform to the sheared truth.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Transform3D Compose(in Transform3D parent, in Transform3D local) => new()
    {
        Position = parent.Apply(local.Position),
        Rotation = local.InheritRotation ? Quaternion.Concatenate(local.Rotation, parent.Rotation) : local.Rotation,
        Scale = local.InheritScale ? parent.Scale * local.Scale : local.Scale,
        InheritRotation = local.InheritRotation,
        InheritScale = local.InheritScale,
        Interpolate = local.Interpolate,
    };

    /// <summary>The local transform that puts a thing at <paramref name="placed"/> in the world, under a parent placed
    /// at <paramref name="parent"/>, keeping what it inherits as <paramref name="local"/> says.</summary>
    public static Transform3D Within(in Transform3D parent, in Transform3D local, Vector3 position, Quaternion rotation)
    {
        var inside = local;
        inside.Position = parent.Unapply(position);
        inside.Rotation = local.InheritRotation ? Quaternion.Normalize(Quaternion.Concatenate(rotation, Quaternion.Conjugate(parent.Rotation))) : rotation;
        return inside;
    }

    private static float NonZero(float value) => MathF.Abs(value) < LeastScale ? LeastScale : value;
}

/// <summary>Where each 3D thing really is, once its parents have had their say, and where the interpolated ones were
/// at the start of the fixed step: worked out where it is wanted, by walking up to a root.</summary>
public sealed class Transforms3D : WorldModule
{
    private struct Kept
    {
        public EntityId Id;
        public uint Step;
        public Vector3 Position, Scale;
        public Quaternion Rotation;
    }

    private const int InitialRoom = 256;
    /// <summary>How many links of a chain of parents are kept on the stack: more than most chains have.</summary>
    private const int UsualLinks = 32;
    /// <summary>The links of a longer one, kept for the next by each thread that asks.</summary>
    [ThreadStatic] private static Transform3D[]? _longChain;
    private Kept[] _kept = new Kept[InitialRoom];
    private uint _step;
    private EntityTree _tree = null!;
    private Ecs.World _entities = null!;
    private ushort _transform;

    protected override void Initialize()
    {
        _tree = World.Tree;
        _entities = World.Entities;
        _transform = _entities.Id<Transform3D>();
    }

    /// <summary>Keeps where every interpolated transform is: at the start of each fixed step.</summary>
    internal void Snapshot()
    {
        _step++;
        foreach (var chunk in _entities.Query<Transform3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < places.Length; row++)
            {
                ref readonly var place = ref places[row];
                if (!place.Interpolate) continue;
                var id = entities[row];
                var index = (int)id.Index;
                if (index >= _kept.Length) Array.Resize(ref _kept, Math.Max(index + 1, _kept.Length * 2));
                _kept[index] = new Kept { Id = id, Step = _step, Position = place.Position, Rotation = place.Rotation, Scale = place.Scale };
            }
        }
    }

    /// <summary>Has an interpolated thing drawn where it is until the next fixed step, and not on its way there from where the last one had it: for one that is moved
    /// each frame rather than each step, as along an animation, or that was put somewhere else at once.</summary>
    public void Jumped(EntityId entity)
    {
        var index = entity.Index;
        if (index < (uint)_kept.Length && _kept[index].Id == entity) _kept[index].Id = default;
    }

    /// <summary><paramref name="local"/> between where it was at the start of the step and where it is,
    /// <paramref name="alpha"/> of the way, the rotation along the shortest arc.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transform3D Stepped(EntityId entity, in Transform3D local, float alpha)
    {
        if (!local.Interpolate) return local;
        var index = entity.Index;
        if (index >= (uint)_kept.Length) return local;
        ref readonly var was = ref _kept[index];
        if (was.Id != entity || was.Step != _step) return local;
        // One at rest is exactly where it is: a blend of equal turns may differ in its last bit.
        if (was.Position == local.Position && was.Rotation == local.Rotation && was.Scale == local.Scale) return local;
        var blended = local;
        blended.Position = Vector3.Lerp(was.Position, local.Position, alpha);
        blended.Rotation = Quaternion.Slerp(was.Rotation, local.Rotation, alpha);
        blended.Scale = Vector3.Lerp(was.Scale, local.Scale, alpha);
        return blended;
    }

    /// <summary>Where <paramref name="entity"/>, whose own transform is <paramref name="local"/>, is in the world;
    /// false when its chain has a dead link.</summary>
    [SkipLocalsInit] // Only the links written are read, and clearing the room for the rest took longer than the walk.
    public bool TryResolve(EntityId entity, in Transform3D local, float alpha, out Transform3D placed)
    {
        var above = _tree.ParentOf(entity);
        if (above.IsNone)
        {
            placed = Stepped(entity, local, alpha);
            return true;
        }
        Span<Transform3D> chain = stackalloc Transform3D[UsualLinks];
        chain[0] = Stepped(entity, local, alpha);
        var depth = 1;
        while (!above.IsNone)
        {
            ref var parentLocal = ref _entities.Find<Transform3D>(above, _transform);
            if (Unsafe.IsNullRef(ref parentLocal))
            {
                if (!_entities.IsAlive(above))
                {
                    placed = default;
                    return false;
                }
                break;
            }
            if (depth == chain.Length) return TryResolveLong(chain, above, alpha, out placed);
            chain[depth++] = Stepped(above, parentLocal, alpha);
            above = _tree.ParentOf(above);
        }
        placed = chain[depth - 1];
        for (var at = depth - 2; at >= 0; at--) placed = Transform3D.Compose(placed, chain[at]);
        return true;
    }

    /// <summary>The rest of <see cref="TryResolve"/> for a chain of any length, on from its <paramref name="first"/> links, the last
    /// of which hangs from <paramref name="above"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryResolveLong(ReadOnlySpan<Transform3D> first, EntityId above, float alpha, out Transform3D placed)
    {
        var chain = _longChain ??= new Transform3D[4 * UsualLinks];
        first.CopyTo(chain);
        var depth = first.Length;
        for (; !above.IsNone; above = _tree.ParentOf(above))
        {
            ref var parentLocal = ref _entities.Find<Transform3D>(above, _transform);
            if (Unsafe.IsNullRef(ref parentLocal))
            {
                if (_entities.IsAlive(above)) break;
                placed = default;
                return false;
            }
            if (depth == chain.Length)
            {
                Array.Resize(ref chain, 2 * depth);
                _longChain = chain;
            }
            chain[depth++] = Stepped(above, parentLocal, alpha);
        }
        placed = chain[depth - 1];
        for (var at = depth - 2; at >= 0; at--) placed = Transform3D.Compose(placed, chain[at]);
        return true;
    }

    /// <summary>Where <paramref name="entity"/> is in the world as its transforms stand, not interpolated.</summary>
    public bool TryWorldTransform(EntityId entity, out Transform3D placed)
    {
        ref var local = ref _entities.Find<Transform3D>(entity, _transform);
        if (Unsafe.IsNullRef(ref local))
        {
            placed = default;
            return false;
        }
        return TryResolve(entity, local, 1, out placed);
    }

    /// <summary>The place of <see cref="TryWorldTransform"/> alone, to the last bit, without its turn and its scale.</summary>
    public bool TryWorldPosition(EntityId entity, out Vector3 position)
    {
        position = default;
        ref var local = ref _entities.Find<Transform3D>(entity, _transform);
        if (Unsafe.IsNullRef(ref local)) return false;
        position = local.Position;
        var above = _tree.ParentOf(entity);
        if (above.IsNone) return true;
        ref var aboveLocal = ref _entities.Find<Transform3D>(above, _transform);
        // One with no place of its own is where the world's origin is; a dead one takes its children.
        if (Unsafe.IsNullRef(ref aboveLocal)) return _entities.IsAlive(above);
        if (!TryResolve(above, aboveLocal, 1, out var parent)) return false;
        position = parent.Apply(local.Position);
        return true;
    }

    /// <summary>Where the parent of <paramref name="entity"/> is in the world: the origin for none, or for a parent
    /// with no 3D place; false when the chain above is broken.</summary>
    public bool TryParentTransform(EntityId entity, out Transform3D parent)
    {
        parent = new Transform3D();
        var above = _tree.ParentOf(entity);
        if (above.IsNone) return true;
        ref var aboveLocal = ref _entities.Find<Transform3D>(above, _transform);
        if (Unsafe.IsNullRef(ref aboveLocal)) return _entities.IsAlive(above);
        return TryResolve(above, aboveLocal, 1, out parent);
    }

    /// <summary>Puts <paramref name="entity"/> at <paramref name="position"/>, turned by <paramref name="rotation"/>,
    /// in the world, writing its local transform through its parent's.</summary>
    public bool TrySetWorld(EntityId entity, Vector3 position, Quaternion rotation)
    {
        ref var local = ref _entities.Find<Transform3D>(entity, _transform);
        if (Unsafe.IsNullRef(ref local) || !TryParentTransform(entity, out var parent)) return false;
        local = _tree.ParentOf(entity).IsNone ? local with { Position = position, Rotation = rotation } : Transform3D.Within(parent, local, position, rotation);
        return true;
    }

    public bool HasParent(EntityId entity) => !_tree.ParentOf(entity).IsNone;
}

/// <summary>Keeps where the interpolated 3D transforms are at the start of each fixed step, before anything moves
/// them.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always), RunBefore(typeof(FixedTimers))]
public sealed class SnapshotTransforms3D : GameSystem
{
    private Transforms3D _transforms = null!;

    protected override void OnAdded() => _transforms = World.ModuleOrAdd<Transforms3D>();

    protected override void Update() => _transforms.Snapshot();
}
