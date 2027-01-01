// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using Fluxion.Core.Resources;
using Fluxion.Import;

namespace Fluxion.Renderer3D;

/// <summary>A run of a mesh's triangles drawn with one material.</summary>
public readonly record struct MeshSurface3D(int FirstIndex, int IndexCount, Handle<Material> Material)
{
    /// <summary>What it is called, for a <see cref="SurfaceMaterials3D"/> to give it another material: as the model's file calls its own. One without a
    /// name goes by its number (<see cref="Mesh3D.NameOf"/>).</summary>
    public SurfaceName Name { get; init; }
}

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
public sealed partial class Mesh3D
{
    /// <summary>A tangent's length squared, under which it points no way.</summary>
    private const float LeastTangentSquared = 1e-16f;
    private const int TriangleCorners = 3;
    private const int NoMaterial = -1;

    public Mesh3D(Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] indices, MeshSurface3D[] surfaces)
    {
        if (normals.Length != positions.Length || uvs.Length != positions.Length)
            throw new ArgumentException("a mesh has a normal and a place on its pictures for each vertex");
        (Positions, Normals, Uvs, Indices, Surfaces) = (positions, normals, uvs, indices, surfaces);
        LocalBox = BoxAround(positions);
        Bounds = SphereAround(positions, LocalBox);
    }

    public string Name { get; init; } = "mesh";
    /// <summary>Whether it was read from a file, and so is the same at every run: what takes long to work out of it is
    /// kept on disk.</summary>
    internal bool FromFile { get; set; }
    public Vector3[] Positions { get; }
    public Vector3[] Normals { get; }
    public Vector2[] Uvs { get; }
    public uint[] Indices { get; }
    public MeshSurface3D[] Surfaces { get; }
    /// <summary>What a surface is called: its own name, or else its number, the first being 1.</summary>
    public SurfaceName NameOf(int surface) => Surfaces[surface].Name is { IsNone: false } name ? name : SurfaceName.Numbered(surface);
    /// <summary>Its sphere in its own space: the middle and the radius.</summary>
    public Vector4 Bounds { get; }
    /// <summary>Its box in its own space.</summary>
    internal (Vector3 Low, Vector3 High) LocalBox { get; }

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

    /// <summary>The least and the most <see cref="DistanceFieldDetail"/> asks for.</summary>
    public const float LeastFieldDetail = 0.25f, MostFieldDetail = 5;
    /// <summary>How fine the distance field is that the light from everywhere is found with (<see cref="GlobalIllumination3D"/>), as a factor: for
    /// a whole building in one mesh, whose walls are thinner than a voxel of the usual field and let light through. Twice as fine
    /// takes eight times the memory and the time it is made in. Set before the mesh is first drawn.</summary>
    public float DistanceFieldDetail { get; set; } = 1;

    /// <summary>This mesh with lightmap UVs of its own, its vertices split where its charts meet, made for a lightmap of
    /// <paramref name="texelsPerUnit"/> texels a unit of it (<see cref="LightmapGI3D.TexelsPerUnit"/>); itself where it has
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
            outlines[vertex] = sum.LengthSquared() > Least.Squared ? Vector3.Normalize(sum) : Normals[vertex];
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
            if (MathF.Abs(det) < Least.Squared) continue;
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
            if (t.LengthSquared() > LeastTangentSquared) words[i] = GeometryPool.PackedNormal(t) | 2u;
        }
        Tangents = words;
    }

    /// <summary>A mesh of other triangles between this one's vertices, which the two share, as are the skin and what was
    /// made of the vertices to draw them; not the morphs. Its meshlets are cut here, on this thread and not in the first
    /// frame that draws it.</summary>
    public Mesh3D WithTriangles(string name, uint[] indices, MeshSurface3D[] surfaces)
    {
        var made = new Mesh3D(Positions, Normals, Uvs, indices, surfaces)
        {
            Name = name, Joints = Joints, Weights = Weights, OutlineNormals = OutlineNormals, Tangents = Tangents,
        };
        made.Cut();
        return made;
    }

    private Meshlet3D[]? _meshlets;
    private uint[]? _meshletVertices, _meshletTriangles;
    private MeshletsOnDisk? _meshletsOnDisk;

    /// <summary>The program's own memory its meshlets take, where they are cut already and not left on disk.</summary>
    internal long MeshletBytes => (_meshlets?.Length ?? 0) * (long)System.Runtime.CompilerServices.Unsafe.SizeOf<Meshlet3D>()
        + ((_meshletVertices?.Length ?? 0) + (_meshletTriangles?.Length ?? 0)) * (long)sizeof(uint);

    /// <summary>Its meshlets of every level, cut from its triangles when first asked if it was not given them.</summary>
    public ReadOnlySpan<Meshlet3D> Meshlets
    {
        get
        {
            if (_meshletsOnDisk is { } kept) return kept.Meshlets;
            if (_meshlets is null) Cut();
            return _meshlets;
        }
    }

    public ReadOnlySpan<uint> MeshletVertices
    {
        get
        {
            if (_meshletsOnDisk is { } kept) return kept.Vertices;
            if (_meshlets is null) Cut();
            return _meshletVertices;
        }
    }

    public ReadOnlySpan<uint> MeshletTriangles
    {
        get
        {
            if (_meshletsOnDisk is { } kept) return kept.Triangles;
            if (_meshlets is null) Cut();
            return _meshletTriangles;
        }
    }

    /// <summary>Gives it meshlets made elsewhere.</summary>
    public void SetMeshlets(Meshlet3D[] meshlets, uint[] vertices, uint[] triangles) =>
        (_meshletsOnDisk, _meshlets, _meshletVertices, _meshletTriangles) = (null, meshlets, vertices, triangles);

    /// <summary>Gives it meshlets kept on disk, in place of any it has.</summary>
    internal void SetMeshlets(MeshletsOnDisk kept) => (_meshletsOnDisk, _meshlets, _meshletVertices, _meshletTriangles) = (kept, null, null, null);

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
        (_meshletsOnDisk, _meshlets, _meshletVertices, _meshletTriangles) = (null, meshlets, mesh.MeshletVertices.ToArray(), triangles);
    }

    /// <summary>Where each renderer keeps it on the GPU.</summary>
    internal GpuPlaces Places;

    /// <summary>Tells those who keep something for it that its last holder let it go.</summary>
    internal event Action<Mesh3D>? LetGo;
    internal void OnLetGo() => LetGo?.Invoke(this);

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

    internal static Vector4 SphereAround(ReadOnlySpan<Vector3> points) => SphereAround(points, BoxAround(points));

    private static (Vector3 Low, Vector3 High) BoxAround(ReadOnlySpan<Vector3> points)
    {
        if (points.IsEmpty) return default;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (var point in points) (low, high) = (Vector3.Min(low, point), Vector3.Max(high, point));
        return (low, high);
    }

    private static Vector4 SphereAround(ReadOnlySpan<Vector3> points, (Vector3 Low, Vector3 High) box)
    {
        var center = (box.Low + box.High) / 2;
        var radius = 0f;
        foreach (var point in points) radius = MathF.Max(radius, Vector3.DistanceSquared(center, point));
        return new Vector4(center, MathF.Sqrt(radius));
    }
}
