// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;

namespace Fluxion.Renderer3D;

/// <summary>Simple shapes made in code, and meshes put together from others.</summary>
public sealed partial class Mesh3D
{
    /// <summary>A box <paramref name="size"/> across, its middle at the origin, with a surface of <paramref name="material"/>.</summary>
    public static Mesh3D Box(Vector3 size, Handle<Material> material = default)
    {
        var half = size / 2;
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        ReadOnlySpan<Vector3> faces = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        foreach (var normal in faces)
        {
            var across = MathF.Abs(normal.Y) > 0.5f ? Vector3.UnitX : Vector3.Cross(Vector3.UnitY, normal);
            var up = Vector3.Cross(normal, across);
            var first = (uint)positions.Count;
            ReadOnlySpan<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            foreach (var corner in corners)
            {
                positions.Add((normal + across * corner.X + up * corner.Y) * half);
                normals.Add(normal);
                uvs.Add(new Vector2((corner.X + 1) / 2, (1 - corner.Y) / 2));
            }
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return new Mesh3D([.. positions], [.. normals], [.. uvs], [.. indices], [new MeshSurface3D(0, indices.Count, material)]) { Name = "box" };
    }

    /// <summary>A sphere <paramref name="radius"/> round, of <paramref name="segments"/> around and <paramref name="rings"/>
    /// from pole to pole.</summary>
    public static Mesh3D Sphere(float radius, int segments = 32, int rings = 16, Handle<Material> material = default)
    {
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        for (var ring = 0; ring <= rings; ring++)
        {
            var (ringSine, ringCosine) = MathF.SinCos(MathF.PI * ring / rings);
            for (var segment = 0; segment <= segments; segment++)
            {
                var (sine, cosine) = MathF.SinCos(2 * MathF.PI * segment / segments);
                var normal = new Vector3(ringSine * cosine, ringCosine, -ringSine * sine);
                positions.Add(normal * radius);
                normals.Add(normal);
                uvs.Add(new Vector2((float)segment / segments, (float)ring / rings));
            }
        }
        var across = (uint)(segments + 1);
        for (var ring = 0; ring < rings; ring++)
            for (var segment = 0; segment < segments; segment++)
            {
                var first = (uint)(ring * across + segment);
                if (ring > 0) indices.AddRange([first, first + across, first + 1]);
                if (ring < rings - 1) indices.AddRange([first + 1, first + across, first + across + 1]);
            }
        return new Mesh3D([.. positions], [.. normals], [.. uvs], [.. indices], [new MeshSurface3D(0, indices.Count, material)]) { Name = "sphere" };
    }

    /// <summary>A flat square <paramref name="size"/> across in x and z, facing up.</summary>
    public static Mesh3D Plane(float size, Handle<Material> material = default) => Plane(new Vector2(size), material);

    /// <summary>A flat rectangle, as wide in x and as deep in z as <paramref name="size"/>, facing up.</summary>
    public static Mesh3D Plane(Vector2 size, Handle<Material> material = default)
    {
        var half = size / 2;
        Vector3[] positions = [new(-half.X, 0, half.Y), new(half.X, 0, half.Y), new(half.X, 0, -half.Y), new(-half.X, 0, -half.Y)];
        Vector3[] normals = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY];
        Vector2[] uvs = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
        return new Mesh3D(positions, normals, uvs, [0, 1, 2, 0, 2, 3], [new MeshSurface3D(0, 6, material)]) { Name = "plane" };
    }

    /// <summary>A round shape about the y axis: <paramref name="outline"/> spun once round it. Each point is how far out
    /// and how high it is, from the bottom to the top with the outside on the right; a loop whose end is its start makes a ring.
    /// Two pieces of the outline that meet at less than <paramref name="crease"/> radians are shaded as one curve.</summary>
    public static Mesh3D Lathe(ReadOnlySpan<Vector2> outline, int segments = 32, float crease = MathF.PI / 6, Handle<Material> material = default)
    {
        if (outline.Length < 2) throw new ArgumentException("an outline has two points at least", nameof(outline));
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        var pieces = outline.Length - 1;
        var loops = Vector2.DistanceSquared(outline[0], outline[^1]) < Least.Squared;
        var facings = new Vector2[pieces];
        for (var piece = 0; piece < pieces; piece++)
        {
            var along = outline[piece + 1] - outline[piece];
            facings[piece] = Vector2.Normalize(new Vector2(along.Y, -along.X));
        }

        // The way out at one end of a piece: shared with the piece it meets there, if the two are nearly one curve.
        Vector2 FacingAt(int piece, int neighbour)
        {
            if (loops) neighbour = (neighbour + pieces) % pieces;
            if (neighbour < 0 || neighbour >= pieces || Vector2.Dot(facings[piece], facings[neighbour]) < MathF.Cos(crease)) return facings[piece];
            return Vector2.Normalize(facings[piece] + facings[neighbour]);
        }

        var across = (uint)(segments + 1);
        for (var piece = 0; piece < pieces; piece++)
        {
            var first = (uint)positions.Count;
            for (var end = 0; end < 2; end++)
            {
                var point = outline[piece + end];
                var facing = FacingAt(piece, end == 0 ? piece - 1 : piece + 1);
                for (var segment = 0; segment <= segments; segment++)
                {
                    var (sine, cosine) = MathF.SinCos(2 * MathF.PI * segment / segments);
                    positions.Add(new Vector3(point.X * cosine, point.Y, -point.X * sine));
                    normals.Add(new Vector3(facing.X * cosine, facing.Y, -facing.X * sine));
                    uvs.Add(new Vector2((float)segment / segments, 1 - (float)(piece + end) / pieces));
                }
            }
            for (var segment = 0u; segment < segments; segment++)
            {
                var (low, high) = (first + segment, first + segment + across);
                // An end on the axis is a point, whose half of the piece has no area.
                if (outline[piece].X > 0) indices.AddRange([low, low + 1, high + 1]);
                if (outline[piece + 1].X > 0) indices.AddRange([low, high + 1, high]);
            }
        }
        return new Mesh3D([.. positions], [.. normals], [.. uvs], [.. indices], [new MeshSurface3D(0, indices.Count, material)]) { Name = "lathe" };
    }

    /// <summary>A cylinder standing on its end, its middle at the origin.</summary>
    public static Mesh3D Cylinder(float radius, float height, int segments = 32, Handle<Material> material = default) =>
        Lathe([new(0, -height / 2), new(radius, -height / 2), new(radius, height / 2), new(0, height / 2)], segments, material: material);

    /// <summary>A cone standing on its wide end, its middle at the origin.</summary>
    public static Mesh3D Cone(float radius, float height, int segments = 32, Handle<Material> material = default) =>
        Lathe([new(0, -height / 2), new(radius, -height / 2), new(0, height / 2)], segments, material: material);

    /// <summary>A pole with round ends, <paramref name="height"/> from end to end, its middle at the origin.</summary>
    public static Mesh3D Capsule(float radius, float height, int segments = 32, int rings = 8, Handle<Material> material = default)
    {
        var outline = new Vector2[2 * (rings + 1)];
        var middle = MathF.Max(height / 2 - radius, 0);
        for (var ring = 0; ring <= rings; ring++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * ring / rings);
            outline[ring] = new Vector2(ring == 0 ? 0 : radius * sine, -middle - radius * cosine);
            outline[^(ring + 1)] = outline[ring] with { Y = -outline[ring].Y };
        }
        return Lathe(outline, segments, material: material);
    }

    /// <summary>A ring lying flat, as wide as <paramref name="radius"/> to the middle of its tube.</summary>
    public static Mesh3D Torus(float radius, float tube, int segments = 48, int rings = 12, Handle<Material> material = default)
    {
        var outline = new Vector2[rings + 1];
        for (var ring = 0; ring <= rings; ring++)
        {
            var (sine, cosine) = MathF.SinCos(2 * MathF.PI * (ring % rings) / rings);
            outline[ring] = new Vector2(radius + tube * cosine, tube * sine);
        }
        return Lathe(outline, segments, crease: MathF.PI / 2, material: material);
    }

    /// <summary>Meshes put together into one, each where its place says, their surfaces kept.</summary>
    public static Mesh3D Joined(params ReadOnlySpan<(Mesh3D Mesh, Transform3D Place)> parts)
    {
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<uint>();
        var surfaces = new List<MeshSurface3D>();
        foreach (var (mesh, place) in parts)
        {
            var (firstVertex, firstIndex) = ((uint)positions.Count, indices.Count);
            foreach (var position in mesh.Positions) positions.Add(place.Apply(position));
            foreach (var normal in mesh.Normals) normals.Add(Vector3.Normalize(Vector3.Transform(normal / place.Scale, place.Rotation)));
            uvs.AddRange(mesh.Uvs);
            foreach (var index in mesh.Indices) indices.Add(firstVertex + index);
            foreach (var surface in mesh.Surfaces) surfaces.Add(surface with { FirstIndex = firstIndex + surface.FirstIndex });
        }
        return new Mesh3D([.. positions], [.. normals], [.. uvs], [.. indices], [.. surfaces]) { Name = "joined" };
    }
}
