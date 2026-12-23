// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;
using PlacedShape = Fluxion.Physics3D.Transform;

namespace Fluxion.Plugins.Navigation;

/// <summary>More of what navigation regions are baked from: the renderer's meshes (<see cref="NavigationMeshSource3D"/>), a
/// terrain, a level format's own geometry. Added to a world's <see cref="NavigationWorld3D"/>, it is asked by every region that bakes from meshes.</summary>
public interface INavigationGeometrySource
{
    /// <summary>Adds what <paramref name="region"/> is baked from that this source knows to <paramref name="input"/>:
    /// each point through <paramref name="toRegion"/> into the region's space, each closed convex shape as a solid.
    /// <see cref="NavigationGeometry3D.InScope"/> and <see cref="NavigationGeometry3D.Moves"/> say what the region
    /// takes.</summary>
    void Gather(GameWorld world, EntityId region, NavigationScope3D scope, Matrix4x4 toRegion, NavigationBakeInput input);
}

/// <summary>What a navigation region is baked from: the triangles of the still colliders that hang from it, or the whole
/// scene's, in its own space, and what each geometry source adds. Every collider but a mesh is a closed convex solid,
/// filled when baked; a mesh is its surface. What moves is left out: a rigid body that is not static, a character, an
/// area, and what hangs from one.</summary>
public static class NavigationGeometry3D
{
    private const int MostAncestors = 64;
    /// <summary>How finely a round solid is made into triangles: around it, and from its bottom to its middle.</summary>
    private const int Segments = 12;
    private const int Rings = 4;
    private const int SphereProfile = 2 * Rings + 1;

    /// <summary>A box's corners, bit 0 x, bit 1 y, bit 2 z, and its faces, wound outwards.</summary>
    private static ReadOnlySpan<byte> BoxFaces => [2, 6, 7, 3, 0, 1, 5, 4, 1, 3, 7, 5, 0, 4, 6, 2, 4, 5, 7, 6, 0, 2, 3, 1];

    /// <summary>Whether <paramref name="entity"/> is in the region's reach.</summary>
    public static bool InScope(EntityTree tree, EntityId entity, EntityId region, NavigationScope3D scope)
    {
        if (scope == NavigationScope3D.Scene) return true;
        var at = entity;
        for (var step = 0; step < MostAncestors && !at.IsNone; step++)
        {
            if (at == region) return true;
            at = tree.ParentOf(at);
        }
        return false;
    }

    /// <summary>Whether <paramref name="entity"/>, or what it hangs from, moves on its own.</summary>
    public static bool Moves(GameWorld world, EntityId entity)
    {
        var entities = world.Entities;
        var at = entity;
        for (var step = 0; step < MostAncestors && !at.IsNone; step++)
        {
            ref var rigid = ref entities.Find<RigidBody3D>(at);
            if (!Unsafe.IsNullRef(ref rigid) && rigid.Kind != BodyKind3D.Static) return true;
            if (entities.Has<CharacterBody3D>(at) || entities.Has<Area3D>(at)) return true;
            at = world.Tree.ParentOf(at);
        }
        return false;
    }

    /// <summary>The still colliders <paramref name="region"/> takes, as triangles in its space.</summary>
    public static void GatherColliders(GameWorld world, EntityId region, NavigationScope3D scope, Matrix4x4 toRegion, NavigationBakeInput input)
    {
        if (!world.TryGetModule<PhysicsWorld3D>(out var physics)) return;
        // The colliders where their transforms say now.
        physics.Sync();
        Vector3[] vertices = [];
        uint[] indices = [];
        foreach (var chunk in world.Entities.Query<Transform3D, Collider3D>())
        {
            var colliders = chunk.Column<Collider3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < colliders.Length; row++)
            {
                if (colliders[row].Sensor) continue;
                var entity = entities[row];
                if (!InScope(world.Tree, entity, region, scope) || Moves(world, entity)) continue;
                var shape = physics.ShapeOf(entity);
                if (shape.IsNone || !physics.Physics.TryGet(shape, out var def, out var body, out var placed)) continue;
                if (!physics.Physics.TryGet(body, out var state) || state.Type != BodyType.Static) continue;
                AddGeometry(def.Geometry, MatrixOf(placed) * toRegion, input, ref vertices, ref indices);
            }
        }
    }

    private static Matrix4x4 MatrixOf(PlacedShape placed) => Matrix4x4.CreateFromQuaternion(placed.Rotation) * Matrix4x4.CreateTranslation(placed.Position);

    /// <summary>A collider's shape as triangles, wound outwards, through <paramref name="toRegion"/>.</summary>
    public static void AddGeometry(in Geometry geometry, Matrix4x4 toRegion, NavigationBakeInput input, ref Vector3[] vertices, ref uint[] indices)
    {
        var mirrored = toRegion.GetDeterminant() < 0;
        var firstTriangle = input.TriangleCount;
        var first = (uint)input.Vertices.Count;
        Span<Vector2> profile = stackalloc Vector2[SphereProfile + 1];
        switch (geometry.Type)
        {
            case GeometryType.Box:
                var half = geometry.Half;
                for (var corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3((corner & 1) != 0 ? half.X : -half.X, (corner & 2) != 0 ? half.Y : -half.Y, (corner & 4) != 0 ? half.Z : -half.Z);
                    input.AddVertex(Vector3.Transform(point, toRegion));
                }
                for (var face = 0; face < BoxFaces.Length; face += 4)
                {
                    input.AddTriangle(first, BoxFaces[face], BoxFaces[face + 1], BoxFaces[face + 2], mirrored);
                    input.AddTriangle(first, BoxFaces[face], BoxFaces[face + 2], BoxFaces[face + 3], mirrored);
                }
                break;
            case GeometryType.Sphere:
                Lathe(input, first, toRegion, mirrored, BallProfile(profile, geometry.Radius, 0));
                break;
            case GeometryType.Capsule:
                Lathe(input, first, toRegion, mirrored, CapsuleProfile(profile, geometry.RoundRadius, geometry.HalfHeight));
                break;
            case GeometryType.Cylinder:
                var radius = geometry.RoundRadius;
                var height = geometry.HalfHeight;
                profile[0] = new Vector2(0, -height);
                profile[1] = new Vector2(radius, -height);
                profile[2] = new Vector2(radius, height);
                profile[3] = new Vector2(0, height);
                Lathe(input, first, toRegion, mirrored, profile[..4]);
                break;
            case GeometryType.Hull or GeometryType.Mesh:
                var vertexCount = geometry.VertexCount;
                var indexCount = geometry.IndexCount;
                if (vertices.Length < vertexCount) vertices = new Vector3[vertexCount];
                if (indices.Length < indexCount) indices = new uint[indexCount];
                geometry.CopyVertices(vertices.AsSpan(0, vertexCount));
                geometry.CopyIndices(indices.AsSpan(0, indexCount));
                foreach (var vertex in vertices.AsSpan(0, vertexCount)) input.AddVertex(Vector3.Transform(vertex, toRegion));
                for (var index = 0; index + 2 < indexCount; index += 3) input.AddTriangle(first, indices[index], indices[index + 1], indices[index + 2], mirrored);
                // A mesh is a surface, not a solid.
                if (geometry.Type == GeometryType.Mesh) return;
                break;
            default:
                return;
        }
        input.CloseSolid(firstTriangle);
    }

    /// <summary>A ball's outline from its bottom to its top, as radius and height, its middle <paramref name="middle"/>
    /// up.</summary>
    private static Span<Vector2> BallProfile(Span<Vector2> into, float radius, float middle)
    {
        for (var ring = 0; ring < SphereProfile; ring++)
        {
            var angle = ((float)ring / (2 * Rings) - 0.5f) * MathF.PI;
            into[ring] = new Vector2(radius * MathF.Cos(angle), middle + radius * MathF.Sin(angle));
        }
        return into[..SphereProfile];
    }

    /// <summary>A capsule's: the bottom half of a ball, then the top half of another.</summary>
    private static Span<Vector2> CapsuleProfile(Span<Vector2> into, float radius, float halfHeight)
    {
        Span<Vector2> ball = stackalloc Vector2[SphereProfile];
        BallProfile(ball, radius, -halfHeight);
        ball[..(Rings + 1)].CopyTo(into);
        BallProfile(ball, radius, halfHeight);
        ball[Rings..].CopyTo(into[(Rings + 1)..]);
        return into[..(SphereProfile + 1)];
    }

    /// <summary>A solid turned round y from its outline, bottom to top, its faces outwards.</summary>
    private static void Lathe(NavigationBakeInput input, uint first, Matrix4x4 toRegion, bool mirrored, ReadOnlySpan<Vector2> profile)
    {
        foreach (var point in profile)
            for (var segment = 0; segment < Segments; segment++)
            {
                var angle = (float)segment / Segments * MathF.Tau;
                input.AddVertex(Vector3.Transform(new Vector3(point.X * MathF.Cos(angle), point.Y, point.X * MathF.Sin(angle)), toRegion));
            }
        for (var ring = 0; ring < profile.Length - 1; ring++)
            for (var segment = 0; segment < Segments; segment++)
            {
                var next = (segment + 1) % Segments;
                var lowHere = (uint)(ring * Segments + segment);
                var lowNext = (uint)(ring * Segments + next);
                var highNext = (uint)((ring + 1) * Segments + next);
                var highHere = (uint)((ring + 1) * Segments + segment);
                input.AddTriangle(first, lowHere, highNext, lowNext, mirrored);
                input.AddTriangle(first, lowHere, highHere, highNext, mirrored);
            }
        // The flat caps at the bottom and the top, where the outline has a radius there.
        var top = (uint)((profile.Length - 1) * Segments);
        for (var segment = 1u; segment < Segments - 1; segment++)
        {
            if (profile[0].X > 0) input.AddTriangle(first, 0, segment, segment + 1, mirrored);
            if (profile[^1].X > 0) input.AddTriangle(first, top, top + segment + 1, top + segment, mirrored);
        }
    }
}
