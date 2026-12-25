// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Every mesh drawn, kept on the GPU in buffers shared by all: their vertices in one pool, their meshlets of
/// every level of detail and the meshlets' vertex and triangle words, the meshes themselves and their levels, and for
/// bent meshes their joints and weights, their morphs by vertex and the bones each meshlet hangs from. A mesh is added
/// the first frame it is drawn in, and leaves once its last holder has let it go. With a budget for streaming, an
/// unbent mesh's finer levels come and go a page at a time: see <see cref="ClusterStreaming"/>.</summary>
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
        /// <summary>All it takes in the pool's lists.</summary>
        public GpuRooms Rooms { get; } = new();
        /// <summary>The most work items of 32 meshlets an instance of it hands on: those of every level.</summary>
        public uint Runs;
        /// <summary>The most an instance of it draws: what its level with the most of each has.</summary>
        public DrawnMost Most;
        /// <summary>Each joint's vertices' sphere, in the mesh's space, grown by the morphs; a radius below nought is a
        /// joint no vertex hangs from.</summary>
        public Vector4[] JointSpheres = [];
        /// <summary>How far all its morphs at full weight move a vertex at most.</summary>
        public float MorphReach;
        /// <summary>Whether its instances are bent: by bones, morphs or both.</summary>
        public bool Bendable => Mesh.Skinned || Mesh.MorphCount > 0;
        public int JointCount => JointSpheres.Length;
        /// <summary>A streamed mesh's pages, one after another among <see cref="ClusterStreaming"/>'s; none for a mesh
        /// kept whole.</summary>
        public int FirstPage, PageCount;
        /// <summary>A streamed mesh's: where each of its meshlets is among the pool's, where its levels start, each
        /// level's least error, how many of each level's meshlets have their finer ones away, and the largest error of
        /// its pages.</summary>
        public int[] PlaceOfMeshlet = [];
        public int FirstLevel;
        public float[] LeastErrors = [];
        public int[] FinerAway = [];
        public float MostPageError;
        /// <summary>Its surfaces drawn after the opaque ones, which have no meshlets.</summary>
        public AfterSurface[] After = [];
        /// <summary>Its toon surfaces, drawn again whole for their outlines and their character's own shadow.</summary>
        public ToonDraw3D[] Toon = [];
    }

    /// <summary>How many meshlets, vertices of them and corners of their triangles.</summary>
    internal readonly record struct DrawnMost(long Meshlets, long Vertices, long Indices)
    {
        public static DrawnMost operator +(DrawnMost one, DrawnMost other) =>
            new(one.Meshlets + other.Meshlets, one.Vertices + other.Vertices, one.Indices + other.Indices);

        public static DrawnMost operator -(DrawnMost one, DrawnMost other) =>
            new(one.Meshlets - other.Meshlets, one.Vertices - other.Vertices, one.Indices - other.Indices);

        public DrawnMost Or(DrawnMost other) =>
            new(Math.Max(Meshlets, other.Meshlets), Math.Max(Vertices, other.Vertices), Math.Max(Indices, other.Indices));
    }

    /// <summary>A toon surface drawn whole, from its triangles' corners among <see cref="AfterIndices"/>: where they
    /// start and how many, its material's place, whether it has an outline, whether it casts its character's own shadow
    /// (a face does not), and whether both its faces are drawn.</summary>
    internal readonly record struct ToonDraw3D(int FirstIndex, int IndexCount, uint Material, bool Outlined, bool CastsOwnShadow, bool DoubleSided);

    /// <summary>A surface drawn after the opaque ones, from its triangles' corners among <see cref="AfterIndices"/>:
    /// where they start and how many, its material's place, the middle of its corners in the mesh's space, what it is
    /// sorted by, whether it is drawn with weighted blending rather than sorted, whether it shows what is behind it bent,
    /// and whether both its faces are drawn.</summary>
    internal readonly record struct AfterSurface(int FirstIndex, int IndexCount, uint Material, Vector3 Middle, bool Weighted, bool Refracts,
                                                 bool DoubleSided);

    public GeometryPool(Device device, BufferCopy3D copy)
    {
        Vertices = new(device, "3D vertices", FirstVertices, BufferKind.Vertex, copy: copy);
        Meshlets = new(device, "3D meshlets", FirstMeshlets, copy: copy);
        MeshletData = new(device, "3D meshlet words", FirstMeshlets * 64, copy: copy);
        Meshes = new(device, "3D meshes", FirstMeshes, copy: copy);
        Levels = new(device, "3D mesh levels", FirstMeshes, copy: copy);
        SkinVertices = new(device, "3D joints and weights", 1, copy: copy);
        MorphRanges = new(device, "3D morph ranges", 1, copy: copy);
        MorphDeltas = new(device, "3D morph deltas", 1, copy: copy);
        MeshletSkins = new(device, "3D meshlet bones", 1, copy: copy);
        MeshletBones = new(device, "3D meshlet bone list", 1, copy: copy);
        AfterIndices = new(device, "3D corners drawn after", 1, BufferKind.Index, copy: copy);
        Streaming = new ClusterStreaming(this);
    }

    public GpuList<GpuVertex> Vertices { get; }
    public GpuList<GpuMeshlet> Meshlets { get; }
    public GpuList<uint> MeshletData { get; }
    public GpuList<GpuMesh> Meshes { get; }
    public GpuList<GpuLevel> Levels { get; }
    public GpuList<GpuSkinVertex> SkinVertices { get; }
    public GpuList<GpuMorphRange> MorphRanges { get; }
    public GpuList<GpuMorphDelta> MorphDeltas { get; }
    public GpuList<GpuMeshletSkin> MeshletSkins { get; }
    public GpuList<uint> MeshletBones { get; }
    /// <summary>The corners of the triangles of the surfaces drawn after the opaque ones, each its vertex's number in its
    /// mesh.</summary>
    public GpuList<uint> AfterIndices { get; }
    /// <summary>The computer's memory its lists take, which hold again what is on the graphics card.</summary>
    public long ComputerBytes => ((IGivesRoom[])[Vertices, Meshlets, MeshletData, Meshes, Levels, SkinVertices, MorphRanges, MorphDeltas, MeshletSkins, MeshletBones, AfterIndices])
        .Sum(list => list.ComputerBytes);
    /// <summary>The meshes by their place; none where one left.</summary>
    public List<Entry?> Entries { get; } = [];
    /// <summary>Counts up when a mesh comes or leaves.</summary>
    public int Revision { get; private set; }
    public ClusterStreaming Streaming { get; }
    private readonly List<Mesh3D> _leaving = [];

    private Entry? EntryOf(Mesh3D mesh) => mesh.Places.In(this) is >= 0 and var place ? Entries[place] : null;

    /// <summary>Whether <paramref name="mesh"/> is on the GPU already.</summary>
    public bool Holds(Mesh3D mesh) => EntryOf(mesh) is not null;

    /// <summary>The meshes let go since the last time leave: <paramref name="scene"/> stops drawing each, and its room
    /// is there for others.</summary>
    public void Leave(GpuScene scene)
    {
        foreach (var mesh in _leaving)
        {
            mesh.LetGo -= _leaving.Add;
            if (EntryOf(mesh) is not { } entry) continue;
            scene.Forget(entry);
            if (entry.PageCount > 0) Streaming.Remove(entry);
            entry.Rooms.GiveBack();
            Entries[entry.Index] = null;
            mesh.Places.Forget(this);
            Revision++;
        }
        _leaving.Clear();
    }

    /// <summary>Room for <paramref name="meshes"/>, which are to be added over some frames.</summary>
    public void MakeRoom(IReadOnlyList<Mesh3D> meshes)
    {
        var (vertices, meshlets, words) = (0, 0, 0);
        foreach (var mesh in meshes)
        {
            vertices += mesh.VertexCount;
            meshlets += mesh.Meshlets.Length;
            words += mesh.MeshletVertices.Length + mesh.MeshletTriangles.Length;
        }
        // Streamed meshes keep less here than they are: the room there is grows as they are added.
        if (Streaming.Budget > 0) return;
        Vertices.MakeRoom(vertices);
        Meshlets.MakeRoom(meshlets);
        MeshletData.MakeRoom(words);
    }

    /// <summary>Whether that room is still on its way.</summary>
    public bool MakesRoom => Vertices.MakesRoom || Meshlets.MakesRoom || MeshletData.MakesRoom;

    /// <summary>A mesh's place on the GPU, adding it the first time: its meshlets ordered solid first, then alpha-tested,
    /// each kind finest level first, each with its material's place; the surfaces drawn after the opaque ones as lists of
    /// corners instead, and the mesh then kept whole.</summary>
    // Compiled well at the first call, as PackVertices is: a scene opened brings hundreds of meshes in one frame.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public Entry Add(Mesh3D mesh, MaterialTable materials)
    {
        if (EntryOf(mesh) is { } known) return known;
        var meshlets = mesh.Meshlets;
        var meshletVertices = mesh.MeshletVertices;
        var meshletTriangles = mesh.MeshletTriangles;
        var surfaceMaterials = new int[mesh.Surfaces.Length];
        var surfaceMasked = new bool[mesh.Surfaces.Length];
        var surfaceTwoSided = new bool[mesh.Surfaces.Length];
        var surfaceAfter = new bool[mesh.Surfaces.Length];
        var anyAfter = false;
        var anyToon = false;
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var (index, material) = materials.Resolve(mesh.Surfaces[surface].Material);
            surfaceMaterials[surface] = index;
            surfaceMasked[surface] = material.AlphaMode == AlphaMode3D.Mask;
            surfaceTwoSided[surface] = material.DoubleSided;
            surfaceAfter[surface] = material.DrawnAfter;
            anyAfter |= material.DrawnAfter;
            if (material.NeedsTangents) mesh.PrepareTangents();
            if (material.Toon is { Outlined: true }) mesh.PrepareOutlineNormals();
            anyToon |= material.Toon is not null && !material.DrawnAfter;
        }
        var entry = new Entry { Mesh = mesh };
        var rooms = entry.Rooms;
        entry.Index = rooms.Take(Meshes, 1);
        var vertexCount = mesh.VertexCount;
        // A streamed mesh keeps here only the vertices of the meshlets never dropped; its pages bring the rest.
        var streamed = !anyAfter && !anyToon && Streaming.Takes(mesh);
        int[]? keptPlace = null;
        var keptCount = vertexCount;
        if (streamed) keptPlace = ClusterStreaming.KeptVertices(mesh, out keptCount);
        entry.VertexBase = rooms.Take(Vertices, keptCount);
        OnEveryCore(vertexCount, VerticesAtOnce, (from, to) => PackVertices(mesh, entry.VertexBase, keptPlace, from, to));
        var densities = new float[meshlets.Length];
        OnEveryCore(meshlets.Length, MeshletsAtOnce, (from, to) => FindUvDensities(mesh, densities, from, to));

        var skinBase = GpuConstants.NoSkin;
        if (mesh.Skinned) skinBase = (uint)AddSkin(mesh, rooms);
        var morphBase = GpuConstants.NoMorphs;
        var vertexReach = mesh.MorphCount > 0 ? new float[vertexCount] : null;
        if (vertexReach is not null) morphBase = (uint)AddMorphs(mesh, vertexReach, rooms);
        entry.MorphReach = vertexReach is null ? 0 : vertexReach.Max();

        // A streamed mesh's meshlet in a page starts away, its words brought with the page.
        bool Away(in Meshlet3D meshlet) => streamed && meshlet.ParentError < float.MaxValue;
        int levelCount = 1, wordCount = 0;
        foreach (ref readonly var meshlet in meshlets)
        {
            levelCount = Math.Max(levelCount, meshlet.Level + 1);
            if (surfaceAfter[meshlet.Surface]) continue;
            entry.MeshletCount++;
            if (!Away(meshlet)) wordCount += meshlet.VertexCount + meshlet.TriangleCount;
        }
        entry.FirstMeshlet = rooms.Take(Meshlets, entry.MeshletCount);
        var (nextMeshlet, nextWord) = (entry.FirstMeshlet, rooms.Take(MeshletData, wordCount));
        var bent = mesh.Skinned || mesh.MorphCount > 0;
        var nextSkin = bent ? rooms.Take(MeshletSkins, entry.MeshletCount) : 0;
        var bones = new List<uint>();
        var levels = new GpuLevel[levelCount];
        var drawnOfLevel = new DrawnMost[levelCount];
        var levelLow = new Vector3[levelCount];
        var levelHigh = new Vector3[levelCount];
        for (var level = 0; level < levelCount; level++)
            (levels[level].LeastError, levelLow[level], levelHigh[level]) = (float.MaxValue, new Vector3(float.MaxValue), new Vector3(float.MinValue));
        var solid = 0;
        Span<bool> jointUsed = mesh.Skinned ? new bool[JointCount(mesh)] : default;
        var finerAway = streamed ? new int[levelCount] : null;
        if (streamed) entry.PlaceOfMeshlet = new int[meshlets.Length];
        foreach (var at in KindAndLevelOrder(meshlets, surfaceMasked, levelCount))
        {
            ref readonly var meshlet = ref meshlets[at];
            if (surfaceAfter[meshlet.Surface]) continue;
            ref var level = ref levels[meshlet.Level];
            if (surfaceMasked[meshlet.Surface])
            {
                if (level.MaskedCount++ == 0) level.FirstMasked = (uint)nextMeshlet;
            }
            else
            {
                solid++;
                if (level.SolidCount++ == 0) level.FirstSolid = (uint)nextMeshlet;
            }
            drawnOfLevel[meshlet.Level] += new DrawnMost(1, meshlet.VertexCount, meshlet.TriangleCount * 3);
            level.LeastError = MathF.Min(level.LeastError, meshlet.LodError);
            level.MostParentError = MathF.Max(level.MostParentError, meshlet.ParentError);
            foreach (var sphere in (ReadOnlySpan<Vector4>)[meshlet.LodSphere, meshlet.ParentSphere])
            {
                var (center, radius) = (new Vector3(sphere.X, sphere.Y, sphere.Z), new Vector3(sphere.W));
                (levelLow[meshlet.Level], levelHigh[meshlet.Level]) = (Vector3.Min(levelLow[meshlet.Level], center - radius), Vector3.Max(levelHigh[meshlet.Level], center + radius));
            }
            // One simplified from a page starts with its finer meshlets away.
            var away = Away(meshlet);
            var fromPage = streamed && meshlet.Source != Meshlet3D.NoGroup;
            if (streamed) entry.PlaceOfMeshlet[at] = nextMeshlet;
            if (fromPage) finerAway![meshlet.Level]++;
            int vertexOffset = 0, triangleOffset = 0;
            if (!away)
            {
                vertexOffset = nextWord;
                foreach (var vertex in meshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount))
                    MeshletData[nextWord++] = keptPlace is null ? vertex : (uint)keptPlace[vertex];
                triangleOffset = nextWord;
                foreach (var triangle in meshletTriangles.Slice(meshlet.TriangleOffset, meshlet.TriangleCount)) MeshletData[nextWord++] = triangle;
            }
            var counts = (uint)meshlet.VertexCount | (uint)meshlet.TriangleCount << 8;
            if (meshlet.ConeCutoff >= 1) counts |= GpuConstants.MeshletNoCone;
            if (surfaceTwoSided[meshlet.Surface]) counts |= GpuConstants.MeshletDoubleSided;
            if (away) counts |= GpuConstants.MeshletAway;
            if (fromPage) counts |= GpuConstants.MeshletFinerAway;
            var skin = nextSkin;
            if (bent)
                MeshletSkins[nextSkin++] = MeshletSkin(mesh, meshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount), vertexReach, jointUsed, bones);
            Meshlets[nextMeshlet++] = new GpuMeshlet
            {
                Sphere = new Vector4(meshlet.Center, meshlet.Radius),
                Cone = new Vector4(meshlet.ConeAxis, meshlet.ConeCutoff),
                Apex = meshlet.ConeApex,
                VertexOffset = (uint)vertexOffset, TriangleOffset = (uint)triangleOffset, Counts = counts,
                Material = (uint)surfaceMaterials[meshlet.Surface], Skin = (uint)skin,
                LodSphere = meshlet.LodSphere, ParentSphere = meshlet.ParentSphere,
                LodError = meshlet.LodError, ParentError = meshlet.ParentError, Level = (uint)meshlet.Level,
                UvDensity = densities[at],
            };
        }
        var firstBone = (uint)rooms.Take(MeshletBones, CollectionsMarshal.AsSpan(bones));
        if (bent)
            foreach (ref var skin in MeshletSkins.Items.Slice(nextSkin - entry.MeshletCount, entry.MeshletCount)) skin.FirstBone += firstBone;
        var firstLevel = rooms.Take(Levels, levelCount);
        if (streamed) (entry.FirstLevel, entry.LeastErrors, entry.FinerAway) = (firstLevel, new float[levelCount], finerAway!);
        for (var level = 0; level < levelCount; level++)
        {
            // The box round the level's groups, and the sphere round the box.
            var (low, high) = (levelLow[level], levelHigh[level]);
            levels[level].Sphere = low.X > high.X ? Vector4.Zero : new Vector4((low + high) / 2, Vector3.Distance(low, high) / 2);
            // A level with meshlets whose finer ones are away may be drawn however near.
            if (streamed)
            {
                entry.LeastErrors[level] = levels[level].LeastError;
                if (finerAway![level] > 0) levels[level].LeastError = 0;
            }
            Levels[firstLevel + level] = levels[level];
            entry.Most = entry.Most.Or(drawnOfLevel[level]);
            entry.Runs += RunsOf(levels[level].SolidCount) + RunsOf(levels[level].MaskedCount);
        }
        if (mesh.Skinned) entry.JointSpheres = JointSpheres(mesh, entry.MorphReach);
        if (anyAfter) entry.After = AfterSurfaces(mesh, surfaceAfter, surfaceMaterials, materials, rooms);
        if (anyToon) entry.Toon = ToonDraws(mesh, surfaceAfter, surfaceMaterials, materials, rooms);
        Meshes.Set(entry.Index, new GpuMesh
        {
            Sphere = mesh.Bounds with { W = mesh.Bounds.W + entry.MorphReach },
            FirstMeshlet = (uint)entry.FirstMeshlet, SolidMeshlets = (uint)solid, MaskedMeshlets = (uint)(entry.MeshletCount - solid),
            VertexBase = (uint)entry.VertexBase, VertexCount = (uint)vertexCount, MorphBase = morphBase, SkinBase = skinBase,
            FirstLevel = (uint)firstLevel, LevelCount = (uint)levelCount,
        });
        mesh.Places.Put(this, entry.Index);
        mesh.LetGo += _leaving.Add;
        while (Entries.Count <= entry.Index) Entries.Add(null);
        Entries[entry.Index] = entry;
        Revision++;
        if (streamed) Streaming.Add(entry);
        return entry;
    }

    /// <summary>So many vertices and meshlets are packed on one core at a time.</summary>
    private const int VerticesAtOnce = 4096, MeshletsAtOnce = 32;

    /// <summary>A mesh is packed as it is first drawn, and the frame waits: so on every core.</summary>
    private static void OnEveryCore(int count, int atOnce, Action<int, int> pack)
    {
        if (count <= atOnce) pack(0, count);
        else Parallel.ForEach(Partitioner.Create(0, count, atOnce), range => pack(range.Item1, range.Item2));
    }

    // Compiled well at the first call: most meshes are packed once, before the runtime would have it so.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PackVertices(Mesh3D mesh, int first, int[]? keptPlace, int from, int to)
    {
        for (var vertex = from; vertex < to; vertex++)
        {
            var place = keptPlace is null ? vertex : keptPlace[vertex];
            if (place >= 0) Vertices[first + place] = Vertex(mesh, vertex);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void FindUvDensities(Mesh3D mesh, float[] densities, int from, int to)
    {
        for (var at = from; at < to; at++)
        {
            ref readonly var meshlet = ref mesh.Meshlets[at];
            densities[at] = UvDensity(mesh, mesh.MeshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount),
                                      mesh.MeshletTriangles.Slice(meshlet.TriangleOffset, meshlet.TriangleCount));
        }
    }

    /// <summary>The surfaces of <paramref name="mesh"/> drawn after the opaque ones, their corners added to
    /// <see cref="AfterIndices"/>.</summary>
    private AfterSurface[] AfterSurfaces(Mesh3D mesh, bool[] surfaceAfter, int[] surfaceMaterials, MaterialTable materials, GpuRooms rooms)
    {
        var after = new List<AfterSurface>();
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            if (!surfaceAfter[surface]) continue;
            var (firstIndex, indexCount, handle) = mesh.Surfaces[surface];
            var corners = mesh.Indices.AsSpan(firstIndex, indexCount);
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var corner in corners) (low, high) = (Vector3.Min(low, mesh.Positions[corner]), Vector3.Max(high, mesh.Positions[corner]));
            var material = materials.Resolve(handle).Material;
            var refracts = material.Transmission > 0 || material.OpenPbr is { TransmissionWeight: > 0 };
            after.Add(new AfterSurface(rooms.Take(AfterIndices, corners), indexCount, (uint)surfaceMaterials[surface], (low + high) / 2,
                material.Transparency == Transparency3D.WeightedBlended, refracts, material.DoubleSided));
        }
        return [.. after];
    }

    /// <summary>The toon surfaces of <paramref name="mesh"/> drawn with the opaque ones, their corners added to
    /// <see cref="AfterIndices"/> for their outlines and own shadows.</summary>
    private ToonDraw3D[] ToonDraws(Mesh3D mesh, bool[] surfaceAfter, int[] surfaceMaterials, MaterialTable materials, GpuRooms rooms)
    {
        var toon = new List<ToonDraw3D>();
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var (firstIndex, indexCount, handle) = mesh.Surfaces[surface];
            var material = materials.Resolve(handle).Material;
            if (surfaceAfter[surface] || material.Toon is not { } look || indexCount == 0) continue;
            var face = look.Part is ToonPart3D.Face or ToonPart3D.FaceDetail;
            toon.Add(new ToonDraw3D(rooms.Take(AfterIndices, mesh.Indices.AsSpan(firstIndex, indexCount)), indexCount, (uint)surfaceMaterials[surface],
                look.Outlined, !face, material.DoubleSided));
        }
        return [.. toon];
    }

    /// <summary>The UV a unit of a meshlet's surface spans, the root of their areas' ratio over its triangles; nought
    /// where it has no area or no UV.</summary>
    private static float UvDensity(Mesh3D mesh, ReadOnlySpan<uint> vertices, ReadOnlySpan<uint> triangles)
    {
        const int CornerBits = 8, CornerMask = 0xFF;
        if (mesh.Uvs.Length < mesh.VertexCount) return 0;
        double area = 0, uvArea = 0;
        foreach (var triangle in triangles)
        {
            var first = (int)vertices[(int)(triangle & CornerMask)];
            var second = (int)vertices[(int)(triangle >> CornerBits & CornerMask)];
            var third = (int)vertices[(int)(triangle >> 2 * CornerBits & CornerMask)];
            var corner = mesh.Positions[first];
            area += Vector3.Cross(mesh.Positions[second] - corner, mesh.Positions[third] - corner).Length();
            var (along, across) = (mesh.Uvs[second] - mesh.Uvs[first], mesh.Uvs[third] - mesh.Uvs[first]);
            uvArea += MathF.Abs(along.X * across.Y - along.Y * across.X);
        }
        return area > 0 && uvArea > 0 ? (float)Math.Sqrt(uvArea / area) : 0;
    }

    internal static GpuVertex Vertex(Mesh3D mesh, int vertex) =>
        new()
        {
            Position = mesh.Positions[vertex], Normal = PackedNormal(mesh.Normals[vertex]), Uv = mesh.Uvs[vertex], Tangent = mesh.Tangents?[vertex] ?? 0,
            Outline = mesh.OutlineNormals is { } outlines ? PackedNormal(outlines[vertex]) : 0,
            Lightmap = mesh.LightmapUvs is { } lightmap ? PackedFractions(lightmap[vertex]) : 0,
        };

    /// <summary>A place from nought to one each way as two 16-bit fractions, x in the low half.</summary>
    internal static uint PackedFractions(Vector2 place)
    {
        var clamped = Vector2.Clamp(place, Vector2.Zero, Vector2.One) * ushort.MaxValue;
        return (uint)MathF.Round(clamped.X) | ((uint)MathF.Round(clamped.Y) << 16);
    }

    private static uint RunsOf(uint meshlets) => ThreadGroups.For(meshlets, GpuScene.RunLength);

    /// <summary>Its meshlets' places, the solid ones first and then the alpha-tested, each kind finest level first.</summary>
    private static int[] KindAndLevelOrder(ReadOnlySpan<Meshlet3D> meshlets, bool[] surfaceMasked, int levelCount)
    {
        var starts = new int[2 * levelCount + 1];
        foreach (ref readonly var meshlet in meshlets) starts[KeyOf(meshlet) + 1]++;
        for (var key = 1; key < starts.Length; key++) starts[key] += starts[key - 1];
        var order = new int[meshlets.Length];
        for (var at = 0; at < meshlets.Length; at++) order[starts[KeyOf(meshlets[at])]++] = at;
        return order;

        int KeyOf(in Meshlet3D meshlet) => (surfaceMasked[meshlet.Surface] ? levelCount : 0) + meshlet.Level;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int JointCount(Mesh3D mesh)
    {
        var most = 0;
        foreach (var joint in mesh.Joints!) most = Math.Max(most, joint);
        return most + 1;
    }

    private int AddSkin(Mesh3D mesh, GpuRooms rooms)
    {
        var at = rooms.Take(SkinVertices, mesh.VertexCount);
        OnEveryCore(mesh.VertexCount, VerticesAtOnce, (from, to) => PackSkin(mesh, at, from, to));
        return at;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PackSkin(Mesh3D mesh, int at, int from, int to)
    {
        var joints = mesh.Joints!;
        var weights = mesh.Weights!;
        for (var vertex = from; vertex < to; vertex++)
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
    }

    private static uint Fraction(float weight) => (uint)Math.Clamp(MathF.Round(weight * WeightScale), 0, WeightScale);

    /// <summary>Each vertex's morph deltas, together: a range for each vertex, and how far its morphs reach.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int AddMorphs(Mesh3D mesh, float[] vertexReach, GpuRooms rooms)
    {
        var morphs = mesh.Morphs!;
        var perVertex = new int[mesh.VertexCount];
        foreach (var morph in morphs)
            foreach (var delta in morph) perVertex[delta.Vertex]++;
        var first = rooms.Take(MorphDeltas, perVertex.Sum());
        var rangeBase = rooms.Take(MorphRanges, mesh.VertexCount);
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

    /// <summary>The joints a meshlet's vertices hang from, added to <paramref name="bones"/>, and how far their morphs
    /// reach.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static GpuMeshletSkin MeshletSkin(Mesh3D mesh, ReadOnlySpan<uint> vertices, float[]? vertexReach, Span<bool> used, List<uint> bones)
    {
        used.Clear();
        var reach = 0f;
        var firstBone = bones.Count;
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
                bones.Add(joint);
            }
        }
        return new GpuMeshletSkin { FirstBone = (uint)firstBone, BoneCount = (uint)(bones.Count - firstBone), Reach = reach };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
        var x = (uint)MathF.Floor(Math.Clamp(flat.X * 0.5f + 0.5f, 0, 1) * ushort.MaxValue + 0.5f);
        var y = (uint)MathF.Floor(Math.Clamp(flat.Y * 0.5f + 0.5f, 0, 1) * ushort.MaxValue + 0.5f);
        return x | y << 16;
    }

    /// <summary>Writes what changed; true when a buffer was made again.</summary>
    public bool Upload()
    {
        var remade = Vertices.Upload();
        remade |= Meshlets.Upload();
        remade |= MeshletData.Upload();
        remade |= Meshes.Upload();
        remade |= Levels.Upload();
        remade |= SkinVertices.Upload();
        remade |= MorphRanges.Upload();
        remade |= MorphDeltas.Upload();
        remade |= MeshletSkins.Upload();
        remade |= MeshletBones.Upload();
        remade |= AfterIndices.Upload();
        return remade;
    }

    public void Dispose()
    {
        // The meshes stay, for another renderer to take in, and know this one no more.
        foreach (var entry in Entries)
        {
            if (entry is null) continue;
            entry.Mesh.LetGo -= _leaving.Add;
            entry.Mesh.Places.Forget(this);
        }
        Vertices.Dispose();
        Meshlets.Dispose();
        MeshletData.Dispose();
        Meshes.Dispose();
        Levels.Dispose();
        SkinVertices.Dispose();
        MorphRanges.Dispose();
        MorphDeltas.Dispose();
        MeshletSkins.Dispose();
        MeshletBones.Dispose();
        AfterIndices.Dispose();
    }
}
