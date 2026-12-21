// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using Fluxion.Core.Resources;
using Fluxion.Import;

namespace Fluxion.Renderer3D;

/// <summary>A run of a mesh's triangles drawn with one material.</summary>
public readonly record struct MeshSurface3D(int FirstIndex, int IndexCount, Handle<Material> Material);

/// <summary>What one morph moves a vertex by at full weight, and how it turns its normal.</summary>
public readonly record struct MorphDelta3D(int Vertex, Vector3 Position, Vector3 Normal);

/// <summary>At most 64 vertices and 124 triangles of one surface, as the GPU culls and draws them: its vertices, a
/// word each (the vertex of the mesh), its triangles, a word each (three corners into its own vertices, a byte each),
/// its bounds, the cone its triangles face within, and where it stands among the levels of detail. It is drawn where
/// the group it was simplified from looks fine enough on the screen and the group it is in, simplified further, would
/// not: of the meshlets over any part of the mesh, exactly one is.</summary>
public struct Meshlet3D
{
    public Meshlet3D() { }

    public int VertexOffset, VertexCount, TriangleOffset, TriangleCount, Surface;
    public Vector3 Center;
    public float Radius;
    public Vector3 ConeAxis;
    /// <summary>The cosine past which no triangle faces the eye; one or more is no cone at all.</summary>
    public float ConeCutoff;
    public Vector3 ConeApex;
    /// <summary>Nought for the mesh's own triangles; each level is simplified from groups of the one before.</summary>
    public int Level;
    /// <summary>The sphere and error of the group it was simplified from, in the mesh's space; no error at level nought.</summary>
    public Vector4 LodSphere;
    public float LodError;
    /// <summary>The sphere and error of the group it is in: <see cref="float.MaxValue"/> where nothing coarser was made
    /// of it.</summary>
    public Vector4 ParentSphere;
    public float ParentError = float.MaxValue;
    /// <summary>The group it is in and the group it was simplified from, among the mesh's: what a streamed mesh loads
    /// and drops together. <see cref="NoGroup"/> where there is none: a level-nought meshlet's source, and both for
    /// meshlets given by hand.</summary>
    public int Group = NoGroup, Source = NoGroup;

    public const int NoGroup = -1;
}

/// <summary>A mesh of the 3D world: its vertices, its triangles in surfaces of one material each, and the meshlets
/// the GPU draws them as, with their coarser levels - the importer's, or cut from the triangles by its code when first
/// asked. A skinned mesh has four joints and weights a vertex; a morphed one, deltas by morph. Kept on the GPU from the
/// first frame it is drawn in, until it is let go.</summary>
public sealed class Mesh3D
{
    private const int TriangleCorners = 3;
    private const int NoMaterial = -1;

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

    /// <summary>Its lightmap UVs: a second place for each vertex, from nought to one, where no two triangles overlap, so
    /// that a lightmap holds a light of its own for every part of it; null where it has none (<see cref="Unwrapped"/>
    /// makes them).</summary>
    public Vector2[]? LightmapUvs { get; init; }
    /// <summary>The side of its lightmap UVs' square in its own units, against which an instance's size on the lightmap
    /// is reckoned.</summary>
    public float LightmapSide { get; init; }
    /// <summary>How many texels across its lightmap UVs' square needs at least for the gaps between its charts to keep
    /// their light apart: as many as it was made for.</summary>
    public int LightmapTexels { get; init; }

    /// <summary>This mesh with lightmap UVs of its own, its vertices split where its charts meet, made for a lightmap of
    /// <paramref name="texelsPerUnit"/> texels a unit of it (<see cref="LightmapGI.TexelsPerUnit"/>); itself where it has
    /// them already.</summary>
    public Mesh3D Unwrapped(float texelsPerUnit = 8) => LightmapUvs is not null ? this : LightmapUnwrap3D.Unwrap(this, texelsPerUnit);

    public bool Skinned => Joints is not null && Weights is not null;
    public int MorphCount => Morphs?.Length ?? 0;
    public int VertexCount => Positions.Length;

    internal uint[]? Tangents { get; private set; }

    /// <summary>The normals a toon outline's hull is pushed out along: each vertex's normal averaged with those of every
    /// vertex at its place, so the hull does not split where the mesh is cut; made from <see cref="Normals"/> when
    /// first drawn with an outline if none was given (an importer's are).</summary>
    public Vector3[]? OutlineNormals { get; set; }

    internal void PrepareOutlineNormals()
    {
        if (OutlineNormals is not null) return;
        var sums = new Dictionary<Vector3, Vector3>(VertexCount);
        for (var vertex = 0; vertex < VertexCount; vertex++)
            sums[Positions[vertex]] = sums.GetValueOrDefault(Positions[vertex]) + Normals[vertex];
        var outlines = new Vector3[VertexCount];
        for (var vertex = 0; vertex < VertexCount; vertex++)
        {
            var sum = sums[Positions[vertex]];
            outlines[vertex] = sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : Normals[vertex];
        }
        OutlineNormals = outlines;
    }

    // Average each chart's U direction at shared vertices before interpolation. A triangle's
    // own UV gradient leaves discontinuities in narrow anisotropic highlights.
    internal void PrepareTangents()
    {
        if (Tangents is not null) return;
        var sums = new Vector3[VertexCount];
        for (var at = 0; at + 2 < Indices.Length; at += 3)
        {
            var a = Indices[at];
            var b = Indices[at + 1];
            var c = Indices[at + 2];
            var ab = Uvs[b] - Uvs[a];
            var ac = Uvs[c] - Uvs[a];
            var det = ab.X * ac.Y - ab.Y * ac.X;
            if (MathF.Abs(det) < 1e-12f) continue;
            var along = ((Positions[b] - Positions[a]) * ac.Y - (Positions[c] - Positions[a]) * ab.Y) / det;
            sums[a] += along;
            sums[b] += along;
            sums[c] += along;
        }
        var words = new uint[VertexCount];
        for (var i = 0; i < words.Length; i++)
        {
            var n = Normals[i];
            var t = sums[i] - n * Vector3.Dot(n, sums[i]);
            if (t.LengthSquared() > 1e-16f) words[i] = GeometryPool.PackedNormal(t) | 2u;
        }
        Tangents = words;
    }

    private Meshlet3D[]? _meshlets;
    private uint[]? _meshletVertices, _meshletTriangles;

    /// <summary>Its meshlets of every level, cut from its triangles when first asked if it was not given them.</summary>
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

    /// <summary>Gives it meshlets made elsewhere.</summary>
    public void SetMeshlets(Meshlet3D[] meshlets, uint[] vertices, uint[] triangles) =>
        (_meshlets, _meshletVertices, _meshletTriangles) = (meshlets, vertices, triangles);

    /// <summary>Gives it the importer's meshlets of every level: their vertex lists as they are, their triangles a word
    /// each.</summary>
    [MemberNotNull(nameof(_meshlets), nameof(_meshletVertices), nameof(_meshletTriangles))]
    public void SetMeshlets(ModelMesh mesh)
    {
        var given = mesh.Meshlets;
        var triangleCount = 0;
        foreach (ref readonly var meshlet in given) triangleCount += (int)meshlet.TriangleCount;
        var meshlets = new Meshlet3D[given.Length];
        var triangles = new uint[triangleCount];
        var corners = mesh.MeshletTriangles;
        var wordAt = 0;
        for (var at = 0; at < meshlets.Length; at++)
        {
            ref readonly var meshlet = ref given[at];
            meshlets[at] = new Meshlet3D
            {
                VertexOffset = (int)meshlet.VertexOffset, VertexCount = (int)meshlet.VertexCount,
                TriangleOffset = wordAt, TriangleCount = (int)meshlet.TriangleCount, Surface = (int)meshlet.Surface,
                Center = meshlet.Center, Radius = meshlet.Radius, ConeAxis = meshlet.ConeAxis, ConeCutoff = meshlet.ConeCutoff, ConeApex = meshlet.ConeApex,
                Level = (int)meshlet.Level,
                LodSphere = new Vector4(meshlet.LodCenter, meshlet.LodRadius), LodError = meshlet.LodError,
                ParentSphere = new Vector4(meshlet.ParentCenter, meshlet.ParentRadius), ParentError = meshlet.ParentError,
                Group = (int)meshlet.Group, Source = meshlet.Source == Meshlet.NoGroup ? Meshlet3D.NoGroup : (int)meshlet.Source,
            };
            for (var triangle = 0; triangle < meshlet.TriangleCount; triangle++)
            {
                var corner = (int)meshlet.TriangleOffset + triangle * TriangleCorners;
                triangles[wordAt++] = corners[corner] | (uint)corners[corner + 1] << 8 | (uint)corners[corner + 2] << 16;
            }
        }
        (_meshlets, _meshletVertices, _meshletTriangles) = (meshlets, mesh.MeshletVertices.ToArray(), triangles);
    }

    /// <summary>Where it is kept on the GPU; -1 until it is.</summary>
    internal int GpuIndex { get; set; } = -1;

    /// <summary>Cuts its triangles into meshlets and simplifies them into coarser levels, as the importer does a
    /// model's meshes.</summary>
    [MemberNotNull(nameof(_meshlets), nameof(_meshletVertices), nameof(_meshletTriangles))]
    private void Cut()
    {
        if (Indices.Length < TriangleCorners)
        {
            (_meshlets, _meshletVertices, _meshletTriangles) = ([], [], []);
            return;
        }
        var surfaces = new MeshSurface[Surfaces.Length];
        for (var at = 0; at < surfaces.Length; at++)
            surfaces[at] = new MeshSurface { FirstIndex = (uint)Surfaces[at].FirstIndex, IndexCount = (uint)Surfaces[at].IndexCount, Material = NoMaterial };
        using var cut = ImportedModel.FromMesh(Positions, Normals, Uvs, Indices, surfaces, ImportFlags.Meshlets | ImportFlags.ClusterLod);
        SetMeshlets(cut.Meshes[0]);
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
