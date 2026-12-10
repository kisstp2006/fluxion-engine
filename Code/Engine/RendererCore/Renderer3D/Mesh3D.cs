// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>A run of a mesh's triangles drawn with one material.</summary>
public readonly record struct MeshSurface3D(int FirstIndex, int IndexCount, Handle<Material> Material);

/// <summary>What one morph moves a vertex by at full weight, and how it turns its normal.</summary>
public readonly record struct MorphDelta3D(int Vertex, Vector3 Position, Vector3 Normal);

/// <summary>At most 64 vertices and 124 triangles of one surface, as the GPU culls and draws them: its vertices, a
/// word each (the vertex of the mesh), its triangles, a word each (three corners into its own vertices, a byte each),
/// its bounds and the cone its triangles face within.</summary>
public struct Meshlet3D
{
    public int VertexOffset, VertexCount, TriangleOffset, TriangleCount, Surface;
    public Vector3 Center;
    public float Radius;
    public Vector3 ConeAxis;
    /// <summary>The cosine past which no triangle faces the eye; one or more is no cone at all.</summary>
    public float ConeCutoff;
    public Vector3 ConeApex;
}

/// <summary>A mesh of the 3D world: its vertices, its triangles in surfaces of one material each, and the meshlets
/// the GPU draws them as - the importer's, or cut here from the triangles. A skinned mesh has four joints and weights a
/// vertex; a morphed one, deltas by morph. Kept on the GPU from the first frame it is drawn in, until it is let go.</summary>
public sealed class Mesh3D
{
    private const float NoConeBelow = 0.1f;

    public Mesh3D(Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] indices, MeshSurface3D[] surfaces)
    {
        if (normals.Length != positions.Length || uvs.Length != positions.Length)
            throw new ArgumentException("a mesh has a normal and a place on its pictures for each vertex");
        (Positions, Normals, Uvs, Indices, Surfaces) = (positions, normals, uvs, indices, surfaces);
        Bounds = SphereAround(positions);
    }

    public string Name { get; init; } = "mesh";
    public Vector3[] Positions { get; }
    public Vector3[] Normals { get; }
    public Vector2[] Uvs { get; }
    public uint[] Indices { get; }
    public MeshSurface3D[] Surfaces { get; }
    /// <summary>Its sphere in its own space: the middle and the radius.</summary>
    public Vector4 Bounds { get; }

    /// <summary>Four joints a vertex, into the bones its instances are given.</summary>
    public ushort[]? Joints { get; init; }
    /// <summary>The four joints' weights, adding to one.</summary>
    public Vector4[]? Weights { get; init; }
    /// <summary>Each morph's deltas, by morph.</summary>
    public MorphDelta3D[][]? Morphs { get; init; }

    public bool Skinned => Joints is not null && Weights is not null;
    public int MorphCount => Morphs?.Length ?? 0;
    public int VertexCount => Positions.Length;

    private Meshlet3D[]? _meshlets;
    private uint[]? _meshletVertices, _meshletTriangles;

    /// <summary>Its meshlets, cut from its triangles when first asked if it was not given them.</summary>
    public ReadOnlySpan<Meshlet3D> Meshlets
    {
        get
        {
            if (_meshlets is null) Cut();
            return _meshlets;
        }
    }

    public ReadOnlySpan<uint> MeshletVertices
    {
        get
        {
            if (_meshlets is null) Cut();
            return _meshletVertices;
        }
    }

    public ReadOnlySpan<uint> MeshletTriangles
    {
        get
        {
            if (_meshlets is null) Cut();
            return _meshletTriangles;
        }
    }

    /// <summary>Gives it meshlets made elsewhere: the importer's.</summary>
    public void SetMeshlets(Meshlet3D[] meshlets, uint[] vertices, uint[] triangles) =>
        (_meshlets, _meshletVertices, _meshletTriangles) = (meshlets, vertices, triangles);

    /// <summary>Where it is kept on the GPU; -1 until it is.</summary>
    internal int GpuIndex { get; set; } = -1;

    /// <summary>Cuts each surface's triangles into meshlets in their order, starting a new one when the next triangle
    /// would take it past 64 vertices or 124 triangles.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_meshlets), nameof(_meshletVertices), nameof(_meshletTriangles))]
    private void Cut()
    {
        var meshlets = new List<Meshlet3D>();
        var vertices = new List<uint>();
        var triangles = new List<uint>();
        var local = new Dictionary<uint, int>();
        for (var surface = 0; surface < Surfaces.Length; surface++)
        {
            var (first, count, _) = Surfaces[surface];
            var current = new Meshlet3D { VertexOffset = vertices.Count, TriangleOffset = triangles.Count, Surface = surface };
            local.Clear();
            for (var at = first; at + 2 < first + count; at += 3)
            {
                var corners = (Indices[at], Indices[at + 1], Indices[at + 2]);
                var added = (local.ContainsKey(corners.Item1) ? 0 : 1) + (local.ContainsKey(corners.Item2) ? 0 : 1) + (local.ContainsKey(corners.Item3) ? 0 : 1);
                if (current.VertexCount + added > GpuConstants.MeshletVertexLimit || current.TriangleCount + 1 > GpuConstants.MeshletTriangleLimit)
                {
                    meshlets.Add(Finish(current, vertices, triangles));
                    current = new Meshlet3D { VertexOffset = vertices.Count, TriangleOffset = triangles.Count, Surface = surface };
                    local.Clear();
                }
                var a = LocalOf(corners.Item1, ref current);
                var b = LocalOf(corners.Item2, ref current);
                var c = LocalOf(corners.Item3, ref current);
                triangles.Add((uint)a | (uint)b << 8 | (uint)c << 16);
                current.TriangleCount++;
            }
            if (current.TriangleCount > 0) meshlets.Add(Finish(current, vertices, triangles));
        }
        (_meshlets, _meshletVertices, _meshletTriangles) = ([.. meshlets], [.. vertices], [.. triangles]);

        int LocalOf(uint vertex, ref Meshlet3D meshlet)
        {
            if (local.TryGetValue(vertex, out var at)) return at;
            local[vertex] = meshlet.VertexCount;
            vertices.Add(vertex);
            return meshlet.VertexCount++;
        }
    }

    /// <summary>A meshlet's sphere, and the cone its triangles' normals fall within, as meshoptimizer works them out.</summary>
    private Meshlet3D Finish(Meshlet3D meshlet, List<uint> vertices, List<uint> triangles)
    {
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (var at = 0; at < meshlet.VertexCount; at++)
        {
            var place = Positions[vertices[meshlet.VertexOffset + at]];
            (low, high) = (Vector3.Min(low, place), Vector3.Max(high, place));
        }
        var center = (low + high) / 2;
        var radius = 0f;
        for (var at = 0; at < meshlet.VertexCount; at++) radius = MathF.Max(radius, Vector3.Distance(center, Positions[vertices[meshlet.VertexOffset + at]]));
        Span<Vector3> normals = stackalloc Vector3[GpuConstants.MeshletTriangleLimit];
        Span<Vector3> firstCorners = stackalloc Vector3[GpuConstants.MeshletTriangleLimit];
        var sum = Vector3.Zero;
        var faces = 0;
        for (var at = 0; at < meshlet.TriangleCount; at++)
        {
            var word = triangles[meshlet.TriangleOffset + at];
            var a = Positions[vertices[meshlet.VertexOffset + (int)(word & 255)]];
            var b = Positions[vertices[meshlet.VertexOffset + (int)(word >> 8 & 255)]];
            var c = Positions[vertices[meshlet.VertexOffset + (int)(word >> 16 & 255)]];
            var normal = Vector3.Cross(b - a, c - a);
            var length = normal.Length();
            if (length <= 0) continue;
            normals[faces] = normal / length;
            firstCorners[faces] = a;
            sum += normals[faces];
            faces++;
        }
        meshlet.Center = center;
        meshlet.Radius = radius;
        meshlet.ConeCutoff = 1;
        var axisLength = sum.Length();
        if (faces == 0 || axisLength <= 0) return meshlet;
        var axis = sum / axisLength;
        var leastDot = 1f;
        for (var at = 0; at < faces; at++) leastDot = MathF.Min(leastDot, Vector3.Dot(normals[at], axis));
        if (leastDot <= NoConeBelow) return meshlet;
        var farthest = 0f;
        for (var at = 0; at < faces; at++)
        {
            var along = Vector3.Dot(normals[at], axis);
            farthest = MathF.Max(farthest, Vector3.Dot(center - firstCorners[at], normals[at]) / along);
        }
        meshlet.ConeAxis = axis;
        meshlet.ConeCutoff = MathF.Sqrt(1 - leastDot * leastDot);
        meshlet.ConeApex = center - axis * farthest;
        return meshlet;
    }

    internal static Vector4 SphereAround(ReadOnlySpan<Vector3> points)
    {
        if (points.IsEmpty) return Vector4.Zero;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (var point in points) (low, high) = (Vector3.Min(low, point), Vector3.Max(high, point));
        var center = (low + high) / 2;
        var radius = 0f;
        foreach (var point in points) radius = MathF.Max(radius, Vector3.DistanceSquared(center, point));
        return new Vector4(center, MathF.Sqrt(radius));
    }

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
    public static Mesh3D Plane(float size, Handle<Material> material = default)
    {
        var half = size / 2;
        Vector3[] positions = [new(-half, 0, half), new(half, 0, half), new(half, 0, -half), new(-half, 0, -half)];
        Vector3[] normals = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY];
        Vector2[] uvs = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
        return new Mesh3D(positions, normals, uvs, [0, 1, 2, 0, 2, 3], [new MeshSurface3D(0, 6, material)]) { Name = "plane" };
    }
}
