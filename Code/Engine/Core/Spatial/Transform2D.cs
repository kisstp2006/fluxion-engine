// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

// The name games and their scenes have always written: only the assembly it is in is another.
namespace Fluxion.Renderer2D;

/// <summary>Where a 2D thing is, in its parent's space: y down, the rotation in radians clockwise on screen. One
/// <see cref="Interpolate"/>d is drawn between its last two fixed steps, so what moves in <see cref="Phase.Fixed"/>
/// slides on a screen faster than the steps.</summary>
[Component(Name = "Transform2D", SnakeCaseFields = true)]
[GraphNode("Position (2D)", "Movement", Icon = "move", Words = "transform position rotation scale")]
public struct Transform2D
{
    private const float LeastScale = 1e-12f;

    [Unit("px")] public float X, Y;
    [Unit("°")] public float Rotation;
    public float ScaleX = 1, ScaleY = 1;
    /// <summary>Turned with its parent, or as its own rotation says whatever the parent's.</summary>
    public bool InheritRotation = true;
    public bool InheritScale = true;
    public bool Interpolate;

    public Transform2D() { }

    public static Transform2D At(float x, float y) => new() { X = x, Y = y };

    public readonly Transform2D Interpolated() => this with { Interpolate = true };

    public readonly Transform2D Scaled(float factor) => this with { ScaleX = ScaleX * factor, ScaleY = ScaleY * factor };

    public Vector2 Position
    {
        readonly get => new(X, Y);
        set => (X, Y) = (value.X, value.Y);
    }

    public void Translate(float dx, float dy)
    {
        X += dx;
        Y += dy;
    }

    /// <summary>The rotation's sine and cosine, not worked out for what is not turned, as most things are; the sine of a
    /// nought is that nought, its sign too.</summary>
    public readonly (float Sine, float Cosine) SineCosine
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Rotation == 0 ? (Rotation, 1) : MathF.SinCos(Rotation);
    }

    /// <summary>A point of its own space, in its parent's.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector2 Apply(float x, float y)
    {
        var scaledX = x * ScaleX;
        var scaledY = y * ScaleY;
        var (sine, cosine) = SineCosine;
        return new(X + scaledX * cosine - scaledY * sine, Y + scaledX * sine + scaledY * cosine);
    }

    /// <summary>A point of its parent's space, in its own.</summary>
    public readonly Vector2 Unapply(float x, float y)
    {
        var dx = x - X;
        var dy = y - Y;
        var (sine, cosine) = MathF.SinCos(Rotation);
        return new((dx * cosine + dy * sine) / NonZero(ScaleX), (dy * cosine - dx * sine) / NonZero(ScaleY));
    }

    /// <summary><paramref name="local"/>, which is in <paramref name="parent"/>'s space, in the space the parent is in.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Transform2D Compose(in Transform2D parent, in Transform2D local)
    {
        var placed = parent.Apply(local.X, local.Y);
        return new()
        {
            X = placed.X, Y = placed.Y,
            Rotation = local.InheritRotation ? parent.Rotation + local.Rotation : local.Rotation,
            ScaleX = local.InheritScale ? parent.ScaleX * local.ScaleX : local.ScaleX,
            ScaleY = local.InheritScale ? parent.ScaleY * local.ScaleY : local.ScaleY,
            Interpolate = local.Interpolate,
        };
    }

    private static float NonZero(float value) => MathF.Abs(value) < LeastScale ? LeastScale : value;
}

/// <summary>Where each 2D thing really is, once its parents have had their say, and where the interpolated ones were
/// at the start of the fixed step: worked out where it is wanted, by walking up to a root, so nothing is cached in a
/// second component. Each link is interpolated in its own space before composing.</summary>
public sealed class Transforms2D : WorldModule
{
    private struct Kept
    {
        public EntityId Id;
        public uint Step;
        public float X, Y, Rotation, ScaleX, ScaleY;
    }

    private const int InitialRoom = 256;
    /// <summary>How many links of a chain of parents are kept on the stack: more than most chains have.</summary>
    private const int UsualLinks = 16;
    /// <summary>The links of a longer one, kept for the next by each thread that asks.</summary>
    [ThreadStatic] private static Transform2D[]? _longChain;
    private Kept[] _kept = new Kept[InitialRoom];
    /// <summary>Which fixed step the kept places are from: one kept at another is stale.</summary>
    private uint _step;
    private EntityTree _tree = null!;
    private Ecs.World _entities = null!;
    private ushort _transform;

    protected override void Initialize()
    {
        _tree = World.Tree;
        _entities = World.Entities;
        _transform = _entities.Id<Transform2D>();
    }

    /// <summary>Keeps where every interpolated transform is: at the start of each fixed step.</summary>
    internal void Snapshot()
    {
        _step++;
        foreach (var chunk in _entities.Query<Transform2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < places.Length; row++)
            {
                ref readonly var place = ref places[row];
                if (!place.Interpolate) continue;
                var id = entities[row];
                var index = (int)id.Index;
                if (index >= _kept.Length) Array.Resize(ref _kept, Math.Max(index + 1, _kept.Length * 2));
                _kept[index] = new Kept { Id = id, Step = _step, X = place.X, Y = place.Y, Rotation = place.Rotation, ScaleX = place.ScaleX, ScaleY = place.ScaleY };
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
    /// <paramref name="alpha"/> of the way: itself when it is not interpolated or was not there.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transform2D Stepped(EntityId entity, in Transform2D local, float alpha)
    {
        if (!local.Interpolate) return local;
        var index = entity.Index;
        if (index >= (uint)_kept.Length) return local;
        ref readonly var was = ref _kept[index];
        if (was.Id != entity || was.Step != _step) return local;
        var blended = local;
        blended.X = float.Lerp(was.X, local.X, alpha);
        blended.Y = float.Lerp(was.Y, local.Y, alpha);
        blended.Rotation = float.Lerp(was.Rotation, local.Rotation, alpha);
        blended.ScaleX = float.Lerp(was.ScaleX, local.ScaleX, alpha);
        blended.ScaleY = float.Lerp(was.ScaleY, local.ScaleY, alpha);
        return blended;
    }

    /// <summary>Where <paramref name="entity"/>, whose own transform is <paramref name="local"/>, is in the world,
    /// each link interpolated <paramref name="alpha"/> of the way; false when its chain has a dead link.</summary>
    [SkipLocalsInit] // Only the links written are read, and clearing room for all of them takes longer than the walk.
    public bool TryResolve(EntityId entity, in Transform2D local, float alpha, out Transform2D placed)
    {
        var above = _tree.ParentOf(entity);
        if (above.IsNone)
        {
            placed = Stepped(entity, local, alpha);
            return true;
        }
        Span<Transform2D> chain = stackalloc Transform2D[UsualLinks];
        chain[0] = Stepped(entity, local, alpha);
        var depth = 1;
        while (!above.IsNone)
        {
            ref var parentLocal = ref _entities.Find<Transform2D>(above, _transform);
            if (Unsafe.IsNullRef(ref parentLocal))
            {
                // A parent with no place of its own is where the world's origin is; a dead one takes its children.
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
        for (var at = depth - 2; at >= 0; at--) placed = Transform2D.Compose(placed, chain[at]);
        return true;
    }

    /// <summary>The rest of <see cref="TryResolve"/> for a chain of any length, on from its <paramref name="first"/> links, the last
    /// of which hangs from <paramref name="above"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryResolveLong(ReadOnlySpan<Transform2D> first, EntityId above, float alpha, out Transform2D placed)
    {
        var chain = _longChain ??= new Transform2D[4 * UsualLinks];
        first.CopyTo(chain);
        var depth = first.Length;
        for (; !above.IsNone; above = _tree.ParentOf(above))
        {
            ref var parentLocal = ref _entities.Find<Transform2D>(above, _transform);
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
        for (var at = depth - 2; at >= 0; at--) placed = Transform2D.Compose(placed, chain[at]);
        return true;
    }

    /// <summary>Where <paramref name="entity"/> is in the world as its transforms stand, not interpolated.</summary>
    public bool TryWorldTransform(EntityId entity, out Transform2D placed)
    {
        ref var local = ref _entities.Find<Transform2D>(entity, _transform);
        if (Unsafe.IsNullRef(ref local))
        {
            placed = default;
            return false;
        }
        return TryResolve(entity, local, 1, out placed);
    }

    /// <summary>The place of <see cref="TryWorldTransform"/> alone, to the last bit, without its turn and its scale.</summary>
    public bool TryWorldPosition(EntityId entity, out Vector2 position)
    {
        position = default;
        ref var local = ref _entities.Find<Transform2D>(entity, _transform);
        if (Unsafe.IsNullRef(ref local)) return false;
        position = local.Position;
        var above = _tree.ParentOf(entity);
        if (above.IsNone) return true;
        ref var aboveLocal = ref _entities.Find<Transform2D>(above, _transform);
        // One with no place of its own is where the world's origin is; a dead one takes its children.
        if (Unsafe.IsNullRef(ref aboveLocal)) return _entities.IsAlive(above);
        if (!TryResolve(above, aboveLocal, 1, out var parent)) return false;
        position = parent.Apply(local.X, local.Y);
        return true;
    }

    /// <summary>Whether a parent of <paramref name="entity"/> is a resolved place's: a root's own transform is already
    /// the world's.</summary>
    public bool HasParent(EntityId entity) => !_tree.ParentOf(entity).IsNone;
}

/// <summary>Keeps where the interpolated transforms are at the start of each fixed step, before anything moves them.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always), RunBefore(typeof(FixedTimers))]
public sealed class SnapshotTransforms2D : GameSystem
{
    private Transforms2D _transforms = null!;

    protected override void OnAdded() => _transforms = World.ModuleOrAdd<Transforms2D>();

    protected override void Update() => _transforms.Snapshot();
}
