// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Every mesh drawn, kept on the GPU in buffers shared by all: their vertices in one pool, their meshlets and
/// the meshlets' vertex and triangle words, the meshes themselves, and for bent meshes their joints and weights, their
/// morphs by vertex and the bones each meshlet hangs from. A mesh is added the first frame it is drawn in.</summary>
internal sealed class GeometryPool : IDisposable
{
    private const int FirstVertices = 1 << 16, FirstMeshlets = 1 << 12, FirstMeshes = 64;
    private const float WeightScale = 65535;

    /// <summary>What the CPU keeps of a mesh on the GPU: where its parts are, and the spheres each joint's vertices are
    /// in, for a bent instance's bounds.</summary>
    internal sealed class Entry
    {
        public required Mesh3D Mesh;
        public int Index, FirstMeshlet, MeshletCount, VertexBase;
        /// <summary>Each joint's vertices' sphere, in the mesh's space, grown by the morphs; a radius below nought is a
        /// joint no vertex hangs from.</summary>
        public Vector4[] JointSpheres = [];
        /// <summary>How far all its morphs at full weight move a vertex at most.</summary>
        public float MorphReach;
        /// <summary>Whether its instances are bent: by bones, morphs or both.</summary>
        public bool Bendable => Mesh.Skinned || Mesh.MorphCount > 0;
        public int JointCount => JointSpheres.Length;
    }

    public GeometryPool(Device device)
    {
        Vertices = new(device, "3D vertices", FirstVertices);
        Meshlets = new(device, "3D meshlets", FirstMeshlets);
        MeshletData = new(device, "3D meshlet words", FirstMeshlets * 64);
        Meshes = new(device, "3D meshes", FirstMeshes);
        SkinVertices = new(device, "3D joints and weights", 1);
        MorphRanges = new(device, "3D morph ranges", 1);
        MorphDeltas = new(device, "3D morph deltas", 1);
        MeshletSkins = new(device, "3D meshlet bones", 1);
        MeshletBones = new(device, "3D meshlet bone list", 1);
    }

    public GpuList<GpuVertex> Vertices { get; }
    public GpuList<GpuMeshlet> Meshlets { get; }
    public GpuList<uint> MeshletData { get; }
    public GpuList<GpuMesh> Meshes { get; }
    public GpuList<GpuSkinVertex> SkinVertices { get; }
    public GpuList<GpuMorphRange> MorphRanges { get; }
    public GpuList<GpuMorphDelta> MorphDeltas { get; }
    public GpuList<GpuMeshletSkin> MeshletSkins { get; }
    public GpuList<uint> MeshletBones { get; }
    public List<Entry> Entries { get; } = [];

    /// <summary>A mesh's place on the GPU, adding it the first time: its meshlets ordered solid first, then alpha-tested,
    /// each with its material's place.</summary>
    public Entry Add(Mesh3D mesh, MaterialTable materials)
    {
        if (mesh.GpuIndex >= 0) return Entries[mesh.GpuIndex];
        var meshlets = mesh.Meshlets;
        var meshletVertices = mesh.MeshletVertices;
        var meshletTriangles = mesh.MeshletTriangles;
        var surfaceMaterials = new int[mesh.Surfaces.Length];
        var surfaceMasked = new bool[mesh.Surfaces.Length];
        var surfaceTwoSided = new bool[mesh.Surfaces.Length];
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var (index, material) = materials.Resolve(mesh.Surfaces[surface].Material);
            surfaceMaterials[surface] = index;
            surfaceMasked[surface] = material.AlphaMode == AlphaMode3D.Mask;
            surfaceTwoSided[surface] = material.DoubleSided;
        }
        var entry = new Entry { Mesh = mesh, Index = Entries.Count };
        var vertexCount = mesh.VertexCount;
        entry.VertexBase = Vertices.Reserve(vertexCount);
        for (var vertex = 0; vertex < vertexCount; vertex++)
            Vertices[entry.VertexBase + vertex] = new GpuVertex
            {
                Position = mesh.Positions[vertex], Normal = PackedNormal(mesh.Normals[vertex]), Uv = mesh.Uvs[vertex],
            };

        var skinBase = GpuConstants.NoSkin;
        if (mesh.Skinned) skinBase = (uint)AddSkin(mesh);
        var morphBase = GpuConstants.NoMorphs;
        var vertexReach = mesh.MorphCount > 0 ? new float[vertexCount] : null;
        if (vertexReach is not null) morphBase = (uint)AddMorphs(mesh, vertexReach);
        entry.MorphReach = vertexReach is null ? 0 : vertexReach.Max();

        entry.FirstMeshlet = Meshlets.Count;
        var solid = 0;
        Span<bool> jointUsed = mesh.Skinned ? new bool[JointCount(mesh)] : default;
        for (var pass = 0; pass < 2; pass++)
            for (var at = 0; at < meshlets.Length; at++)
            {
                ref readonly var meshlet = ref meshlets[at];
                if (surfaceMasked[meshlet.Surface] != (pass == 1)) continue;
                if (pass == 0) solid++;
                var vertexOffset = MeshletData.Add(meshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount));
                var triangleOffset = MeshletData.Add(meshletTriangles.Slice(meshlet.TriangleOffset, meshlet.TriangleCount));
                var counts = (uint)meshlet.VertexCount | (uint)meshlet.TriangleCount << 8;
                if (meshlet.ConeCutoff >= 1) counts |= GpuConstants.MeshletNoCone;
                if (surfaceTwoSided[meshlet.Surface]) counts |= GpuConstants.MeshletDoubleSided;
                var skin = 0u;
                if (mesh.Skinned || mesh.MorphCount > 0)
                    skin = (uint)AddMeshletSkin(mesh, meshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount), vertexReach, jointUsed);
                Meshlets.Add(new GpuMeshlet
                {
                    Sphere = new Vector4(meshlet.Center, meshlet.Radius),
                    Cone = new Vector4(meshlet.ConeAxis, meshlet.ConeCutoff),
                    Apex = meshlet.ConeApex,
                    VertexOffset = (uint)vertexOffset, TriangleOffset = (uint)triangleOffset, Counts = counts,
                    Material = (uint)surfaceMaterials[meshlet.Surface], Skin = skin,
                });
            }
        entry.MeshletCount = Meshlets.Count - entry.FirstMeshlet;
        if (mesh.Skinned) entry.JointSpheres = JointSpheres(mesh, entry.MorphReach);
        Meshes.Add(new GpuMesh
        {
            Sphere = mesh.Bounds with { W = mesh.Bounds.W + entry.MorphReach },
            FirstMeshlet = (uint)entry.FirstMeshlet, SolidMeshlets = (uint)solid, MaskedMeshlets = (uint)(entry.MeshletCount - solid),
            VertexBase = (uint)entry.VertexBase, VertexCount = (uint)vertexCount, MorphBase = morphBase, SkinBase = skinBase,
        });
        mesh.GpuIndex = entry.Index;
        Entries.Add(entry);
        return entry;
    }

    private static int JointCount(Mesh3D mesh)
    {
        var most = 0;
        foreach (var joint in mesh.Joints!) most = Math.Max(most, joint);
        return most + 1;
    }

    private int AddSkin(Mesh3D mesh)
    {
        var joints = mesh.Joints!;
        var weights = mesh.Weights!;
        var at = SkinVertices.Reserve(mesh.VertexCount);
        for (var vertex = 0; vertex < mesh.VertexCount; vertex++)
        {
            var weight = weights[vertex];
            var total = weight.X + weight.Y + weight.Z + weight.W;
            if (total > 0) weight /= total;
            SkinVertices[at + vertex] = new GpuSkinVertex
            {
                JointsLow = joints[vertex * 4] | (uint)joints[vertex * 4 + 1] << 16,
                JointsHigh = joints[vertex * 4 + 2] | (uint)joints[vertex * 4 + 3] << 16,
                WeightsLow = Fraction(weight.X) | Fraction(weight.Y) << 16,
                WeightsHigh = Fraction(weight.Z) | Fraction(weight.W) << 16,
            };
        }
        return at;
    }

    private static uint Fraction(float weight) => (uint)Math.Clamp(MathF.Round(weight * WeightScale), 0, WeightScale);

    /// <summary>Each vertex's morph deltas, together: a range for each vertex, and how far its morphs reach.</summary>
    private int AddMorphs(Mesh3D mesh, float[] vertexReach)
    {
        var morphs = mesh.Morphs!;
        var perVertex = new int[mesh.VertexCount];
        foreach (var morph in morphs)
            foreach (var delta in morph) perVertex[delta.Vertex]++;
        var first = MorphDeltas.Reserve(perVertex.Sum());
        var rangeBase = MorphRanges.Reserve(mesh.VertexCount);
        var next = first;
        for (var vertex = 0; vertex < mesh.VertexCount; vertex++)
        {
            MorphRanges[rangeBase + vertex] = new GpuMorphRange { First = (uint)next, Count = 0 };
            next += perVertex[vertex];
        }
        for (var morph = 0; morph < morphs.Length; morph++)
            foreach (var delta in morphs[morph])
            {
                ref var range = ref MorphRanges[rangeBase + delta.Vertex];
                MorphDeltas[(int)(range.First + range.Count)] = new GpuMorphDelta { Morph = (uint)morph, Position = delta.Position, Normal = delta.Normal };
                range.Count++;
                vertexReach[delta.Vertex] += delta.Position.Length();
            }
        return rangeBase;
    }

    /// <summary>The joints a meshlet's vertices hang from, and how far their morphs reach.</summary>
    private int AddMeshletSkin(Mesh3D mesh, ReadOnlySpan<uint> vertices, float[]? vertexReach, Span<bool> used)
    {
        used.Clear();
        var reach = 0f;
        var firstBone = MeshletBones.Count;
        foreach (var vertex in vertices)
        {
            if (vertexReach is not null) reach = MathF.Max(reach, vertexReach[vertex]);
            if (!mesh.Skinned) continue;
            var weights = mesh.Weights![vertex];
            ReadOnlySpan<float> each = [weights.X, weights.Y, weights.Z, weights.W];
            for (var slot = 0; slot < 4; slot++)
            {
                var joint = mesh.Joints![vertex * 4 + slot];
                if (each[slot] <= 0 || used[joint]) continue;
                used[joint] = true;
                MeshletBones.Add(joint);
            }
        }
        return MeshletSkins.Add(new GpuMeshletSkin { FirstBone = (uint)firstBone, BoneCount = (uint)(MeshletBones.Count - firstBone), Reach = reach });
    }

    private static Vector4[] JointSpheres(Mesh3D mesh, float morphReach)
    {
        var count = JointCount(mesh);
        var low = new Vector3[count];
        var high = new Vector3[count];
        Array.Fill(low, new Vector3(float.MaxValue));
        Array.Fill(high, new Vector3(float.MinValue));
        for (var vertex = 0; vertex < mesh.VertexCount; vertex++)
        {
            var weights = mesh.Weights![vertex];
            ReadOnlySpan<float> each = [weights.X, weights.Y, weights.Z, weights.W];
            for (var slot = 0; slot < 4; slot++)
            {
                if (each[slot] <= 0) continue;
                var joint = mesh.Joints![vertex * 4 + slot];
                (low[joint], high[joint]) = (Vector3.Min(low[joint], mesh.Positions[vertex]), Vector3.Max(high[joint], mesh.Positions[vertex]));
            }
        }
        var spheres = new Vector4[count];
        for (var joint = 0; joint < count; joint++)
            spheres[joint] = low[joint].X > high[joint].X ? new Vector4(0, 0, 0, -1)
                : new Vector4((low[joint] + high[joint]) / 2, Vector3.Distance(low[joint], high[joint]) / 2 + morphReach);
        return spheres;
    }

    /// <summary>A normal folded onto an octahedron, 16 bits a half, as placing.fxs unfolds it.</summary>
    internal static uint PackedNormal(Vector3 normal)
    {
        var sum = MathF.Abs(normal.X) + MathF.Abs(normal.Y) + MathF.Abs(normal.Z);
        if (sum <= 0) return PackedNormal(Vector3.UnitY);
        var onto = normal / sum;
        var flat = new Vector2(onto.X, onto.Y);
        if (onto.Z < 0)
            flat = new Vector2((1 - MathF.Abs(onto.Y)) * (onto.X >= 0 ? 1 : -1), (1 - MathF.Abs(onto.X)) * (onto.Y >= 0 ? 1 : -1));
        var x = (uint)MathF.Floor(Math.Clamp(flat.X * 0.5f + 0.5f, 0, 1) * 65535 + 0.5f);
        var y = (uint)MathF.Floor(Math.Clamp(flat.Y * 0.5f + 0.5f, 0, 1) * 65535 + 0.5f);
        return x | y << 16;
    }

    /// <summary>Writes what changed; true when a buffer was made again.</summary>
    public bool Upload()
    {
        var remade = Vertices.Upload();
        remade |= Meshlets.Upload();
        remade |= MeshletData.Upload();
        remade |= Meshes.Upload();
        remade |= SkinVertices.Upload();
        remade |= MorphRanges.Upload();
        remade |= MorphDeltas.Upload();
        remade |= MeshletSkins.Upload();
        remade |= MeshletBones.Upload();
        return remade;
    }

    public void Dispose()
    {
        Vertices.Dispose();
        Meshlets.Dispose();
        MeshletData.Dispose();
        Meshes.Dispose();
        SkinVertices.Dispose();
        MorphRanges.Dispose();
        MorphDeltas.Dispose();
        MeshletSkins.Dispose();
        MeshletBones.Dispose();
    }
}
