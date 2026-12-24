// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>What a ray met: how far along it, where, and the way out of the surface there.</summary>
public readonly record struct Picked3D(Entity Entity, float Distance, Vector3 Point, Vector3 Normal);

/// <summary>The box of a mesh, from its lowest corner to its highest as the mesh has them, and where the mesh stands in the
/// world.</summary>
public readonly record struct Box3D(Vector3 Low, Vector3 High, Transform3D Placed)
{
    private const int CornerCount = 8;

    /// <summary>A corner in the world: of <paramref name="which"/>'s three lowest bits, each set for the high side of an
    /// axis.</summary>
    public Vector3 Corner(int which) => Placed.Apply(new Vector3((which & 1) != 0 ? High.X : Low.X, (which & 2) != 0 ? High.Y : Low.Y, (which & 4) != 0 ? High.Z : Low.Z));

    /// <summary>The upright box of the world round it.</summary>
    public (Vector3 Low, Vector3 High) Upright
    {
        get
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            for (var corner = 0; corner < CornerCount; corner++) (low, high) = (Vector3.Min(low, Corner(corner)), Vector3.Max(high, Corner(corner)));
            return (low, high);
        }
    }
}

/// <summary>Says which meshes of a 3D world a ray meets and where things are in it, for a tool or a game that lets its
/// player point. It asks the world, not the picture, so nothing need be drawn. A mesh's triangles are sorted the first time
/// a ray comes near it and kept as long as the mesh is.
/// <code>
/// if (camera.RayThrough(pointer, width, height) is var (from, along) &amp;&amp; picker.PickAt(world, from, along) is { } picked)
///     Select(picked.Entity);
/// </code></summary>
public sealed class Picker3D(ResourceManager resources)
{
    /// <summary>A triangle this near to edge-on to a ray is not met by it.</summary>
    private const float Edgewise = 1e-12f;
    private const int Corners = 3;

    /// <summary>What is worked out once of a mesh.</summary>
    private sealed class Known
    {
        public Vector3 Low, High;
        public TriangleTree3D? Tree;
    }

    private readonly ConditionalWeakTable<Mesh3D, Known> _known = [];

    /// <summary>What the ray from <paramref name="from"/> along <paramref name="along"/> meets of <paramref name="world"/>'s
    /// meshes, the nearest first, into <paramref name="met"/>, each once where it is met first. Hidden meshes and the backs of
    /// surfaces that are not drawn from behind are left out. A mesh that bends with a skeleton is met where it was made, not as
    /// it is posed.</summary>
    /// <param name="layers">The render layers that count, as a camera's <see cref="Camera3D.CullMask"/>.</param>
    public void PickAt(GameWorld world, Vector3 from, Vector3 along, List<Picked3D> met, uint layers = uint.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(world);
        met.Clear();
        along = Vector3.Normalize(along);
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var meshes = chunk.Column<MeshInstance3D>(1);
            var materials = chunk.Optional<Material3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < meshes.Length; row++)
            {
                ref readonly var instance = ref meshes[row];
                if (!instance.Visible || (instance.RenderLayers & layers) == 0 || instance.Mesh.IsNone || resources.Get(instance.Mesh) is not { } mesh) continue;
                if (!transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed) || !ComesNear(mesh, placed, from, along)) continue;
                var matrix = placed.Matrix;
                if (!Matrix4x4.Invert(matrix, out var inside)) continue;
                var own = materials.IsEmpty ? default : materials[row].Material;
                // The way is not made one long again: how far along it is stays the world's.
                if (Meet(mesh, own, Vector3.Transform(from, inside), Vector3.TransformNormal(along, inside)) is not var (distance, normal)) continue;
                met.Add(new Picked3D(world.EntityOf(entities[row]), distance, from + along * distance,
                                     Vector3.Normalize(Vector3.TransformNormal(normal, Matrix4x4.Transpose(inside)))));
            }
        }
        met.Sort(static (one, other) => one.Distance.CompareTo(other.Distance));
    }

    /// <summary>The first thing the ray meets, or none.</summary>
    public Picked3D? PickAt(GameWorld world, Vector3 from, Vector3 along, uint layers = uint.MaxValue)
    {
        var met = new List<Picked3D>();
        PickAt(world, from, along, met, layers);
        return met.Count > 0 ? met[0] : null;
    }

    /// <summary>The box <paramref name="entity"/>'s own mesh fills; none for one without a mesh. A hidden one has one all the
    /// same.</summary>
    public Box3D? BoundsOf(Entity entity)
    {
        if (!entity.IsAlive || !entity.TryGet<MeshInstance3D>(out var instance) || !entity.TryGet<Transform3D>(out var local)) return null;
        if (instance.Value.Mesh.IsNone || resources.Get(instance.Value.Mesh) is not { } mesh) return null;
        var world = entity.World;
        if (!world.ModuleOrAdd<Transforms3D>().TryResolve(entity.Id, local.Value, world.Time.Alpha, out var placed)) return null;
        var known = Of(mesh);
        return new Box3D(known.Low, known.High, placed);
    }

    private Known Of(Mesh3D mesh) => _known.GetValue(mesh, static mesh =>
    {
        var known = new Known();
        if (mesh.Positions.Length == 0) return known;
        (known.Low, known.High) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var position in mesh.Positions) (known.Low, known.High) = (Vector3.Min(known.Low, position), Vector3.Max(known.High, position));
        return known;
    });

    /// <summary>Whether the ray goes through the ball round the mesh.</summary>
    private static bool ComesNear(Mesh3D mesh, in Transform3D placed, Vector3 from, Vector3 along)
    {
        var ball = mesh.Bounds;
        var scale = Vector3.Abs(placed.Scale);
        var radius = ball.W * MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z));
        var to = placed.Apply(new Vector3(ball.X, ball.Y, ball.Z)) - from;
        var nearest = MathF.Max(Vector3.Dot(to, along), 0);
        return (to - along * nearest).LengthSquared() <= radius * radius;
    }

    /// <summary>Where the ray first meets the mesh, both as the mesh has them.</summary>
    private (float Distance, Vector3 Normal)? Meet(Mesh3D mesh, Handle<Material> own, Vector3 from, Vector3 along)
    {
        var known = Of(mesh);
        var tree = known.Tree ??= new TriangleTree3D(Array.ConvertAll(mesh.Indices, index => mesh.Positions[index]));
        var nodes = tree.Nodes;
        var inverse = Vector3.One / along;
        var (reach, normal) = (float.PositiveInfinity, Vector3.Zero);
        Span<uint> waiting = stackalloc uint[TriangleTree3D.MostDepth];
        var count = 0;
        waiting[count++] = 0;
        while (count > 0)
        {
            ref readonly var node = ref nodes[(int)waiting[--count]];
            if (!Meets(node, from, inverse, reach)) continue;
            if (node.Count == 0 && mesh.Indices.Length > 0)
            {
                waiting[count++] = node.First + 1;
                waiting[count++] = node.First;
                continue;
            }
            foreach (var triangle in tree.Order.AsSpan((int)node.First, (int)node.Count))
                if (Meet(mesh, own, triangle, from, along, ref reach) is { } way) normal = way;
        }
        return float.IsFinite(reach) ? (reach, normal) : null;
    }

    private static bool Meets(in TriangleTree3D.Node node, Vector3 from, Vector3 inverse, float reach)
    {
        var (one, other) = ((node.Low - from) * inverse, (node.High - from) * inverse);
        var (near, far) = (Vector3.Min(one, other), Vector3.Max(one, other));
        var enters = MathF.Max(near.X, MathF.Max(near.Y, near.Z));
        var leaves = MathF.Min(far.X, MathF.Min(far.Y, far.Z));
        // Written so that a ray along a box's side, where it divides nought by nought, counts as in it.
        return !(leaves < 0) && !(enters > leaves) && !(enters > reach);
    }

    private Vector3? Meet(Mesh3D mesh, Handle<Material> own, int triangle, Vector3 from, Vector3 along, ref float reach)
    {
        var indices = mesh.Indices.AsSpan(triangle * Corners, Corners);
        var corner = mesh.Positions[indices[0]];
        var (edge, other) = (mesh.Positions[indices[1]] - corner, mesh.Positions[indices[2]] - corner);
        var side = Vector3.Cross(along, other);
        var determinant = Vector3.Dot(edge, side);
        if (MathF.Abs(determinant) < Edgewise) return null;
        var inverse = 1 / determinant;
        var offset = from - corner;
        var u = Vector3.Dot(offset, side) * inverse;
        if (u is < 0 or > 1) return null;
        var lifted = Vector3.Cross(offset, edge);
        var v = Vector3.Dot(along, lifted) * inverse;
        if (v < 0 || u + v > 1) return null;
        var distance = Vector3.Dot(other, lifted) * inverse;
        if (distance <= 0 || distance >= reach) return null;
        // Counter-clockwise triangles face the ray when it comes against their normal.
        if (determinant < 0 && !SeenFromBehind(mesh, own, triangle * Corners)) return null;
        reach = distance;
        return Vector3.Cross(edge, other) * MathF.Sign(determinant);
    }

    private bool SeenFromBehind(Mesh3D mesh, Handle<Material> own, int index)
    {
        if (own.IsNone)
            foreach (var surface in mesh.Surfaces)
                if (index >= surface.FirstIndex && index < surface.FirstIndex + surface.IndexCount) own = surface.Material;
        return !own.IsNone && resources.Get(own) is { DoubleSided: true };
    }
}
