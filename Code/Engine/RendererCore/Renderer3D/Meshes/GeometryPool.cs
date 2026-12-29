// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Threading;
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

    /// <summary>What of a mesh on the GPU is the same whatever it is drawn with: its vertices, what bends them, and the words of its meshlets. All ways
    /// the mesh is laid out share one; a streamed mesh's, whose pages are each way's own, do not.</summary>
    internal sealed class Body
    {
        /// <summary>The place of a meshlet's words where no layout has drawn it yet, or its page is away.</summary>
        public const int NoWords = -1;

        public required int MeshletCount { init => (Words, UvDensities) = (Filled(value), new float[value]); }
        /// <summary>The layouts that share it.</summary>
        public int Users;
        public GpuRooms Rooms { get; } = new();
        /// <summary>Whether its vertices have the way their pictures run across it, and which way their outline goes.</summary>
        public required bool HasTangents, HasOutlines;
        public int VertexBase;
        public uint SkinBase = GpuConstants.NoSkin, MorphBase = GpuConstants.NoMorphs;
        /// <summary>Where the bones of a bent mesh's meshlets start, one after another as the mesh has them.</summary>
        public int FirstMeshletSkin;
        /// <summary>By the mesh's meshlets, where each one's words start, and how much of the pictures a unit of it spans.</summary>
        public int[] Words { get; private init; } = [];
        public float[] UvDensities { get; private init; } = [];
        /// <summary>Each joint's vertices' sphere, in the mesh's space, grown by the morphs; a radius below nought is a
        /// joint no vertex hangs from.</summary>
        public Vector4[] JointSpheres = [];
        /// <summary>How far all its morphs at full weight move a vertex at most.</summary>
        public float MorphReach;

        private static int[] Filled(int count)
        {
            var words = new int[count];
            Array.Fill(words, NoWords);
            return words;
        }
    }

    /// <summary>What the CPU keeps of a mesh on the GPU as it is laid out for what it is drawn with: where its parts are, and the spheres each joint's
    /// vertices are in, for a bent instance's bounds.</summary>
    internal sealed class Entry
    {
        public required Mesh3D Mesh;
        public required Body Body;
        /// <summary>The place of each surface's material in the table it was laid out with, the default's for one that was not there yet; none for
        /// a mesh laid out for a material worn over them.</summary>
        public required int[] Materials;
        /// <summary>Whether some of those are given to single surfaces by what is drawn, and are not the mesh's own.</summary>
        public bool IsDressed;
        public bool HasTangents => Body.HasTangents;
        /// <summary>How many instances draw it, and the frame the last of them stopped in.</summary>
        public int Users;
        public long UnusedSince;
        /// <summary>While it is being let go: what draws it is to be placed again.</summary>
        public bool IsLeaving;
        public int Index, FirstMeshlet, MeshletCount;
        public int VertexBase => Body.VertexBase;
        /// <summary>All it takes in the pool's lists besides its body.</summary>
        public GpuRooms Rooms { get; } = new();
        /// <summary>The most work items of 32 meshlets an instance of it hands on: those of every level.</summary>
        public uint Runs;
        /// <summary>The most an instance of it draws: what its level with the most of each has.</summary>
        public DrawnMost Most;
        public Vector4[] JointSpheres => Body.JointSpheres;
        public float MorphReach => Body.MorphReach;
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
    internal readonly record struct ToonDraw3D(int FirstIndex, int IndexCount, uint Material, bool Outlined, bool CastsOwnShadow);

    /// <summary>A surface drawn after the opaque ones, from its triangles' corners among <see cref="AfterIndices"/>:
    /// where they start and how many, its material's place, the middle of its corners in the mesh's space, what it is
    /// sorted by, whether it is drawn with weighted blending rather than sorted, whether it shows what is behind it bent,
    /// and whether both its faces are drawn.</summary>
    internal readonly record struct AfterSurface(int FirstIndex, int IndexCount, uint Material, Vector3 Middle, bool Weighted, bool Refracts,
                                                 Cull3D Cull);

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
    /// <summary>The meshes laid out while a material of theirs was still on its way.</summary>
    private readonly List<Entry> _incomplete = [];

    /// <summary>What each mesh is drawn by where a material is worn over its own: by how that is laid out, one of its own or the mesh as it is.</summary>
    private readonly Dictionary<Mesh3D, List<(WornLayout Worn, Entry Entry)>> _worn = [];
    /// <summary>What each mesh is drawn by where single surfaces are given materials: one for each set of them.</summary>
    private readonly Dictionary<Mesh3D, List<Entry>> _dressed = [];
    private readonly Dictionary<Mesh3D, List<Body>> _bodies = [];

    /// <summary>A mesh laid out for a set of materials nobody wears any more is kept so many frames, for what is switched off and on again: a game may make
    /// up as many sets as it likes.</summary>
    private const int FramesKept = 600;
    private readonly Queue<(Entry Entry, long Since)> _unused = new();
    private long _frame;

    /// <summary>How a mesh is laid out for a material worn over its own.</summary>
    /// <param name="IsWhole">Whether it is not streamed, though it could be: a shader moves its corners, which then are all there.</param>
    private readonly record struct WornLayout(MaterialLayout Layout, bool IsWhole);

    private WornLayout LayoutFor(Mesh3D mesh, MaterialTable materials, Material worn) =>
        new(worn.Layout.Worn, materials.MoverOf(worn.Places.In(materials)) is not null && (EntryOf(mesh) is { } own ? own.PageCount > 0 : Streaming.Takes(mesh)));

    private Entry? EntryOf(Mesh3D mesh) => mesh.Places.In(this) is >= 0 and var place ? Entries[place] : null;

    /// <summary>Whether <paramref name="mesh"/> is on the GPU already.</summary>
    public bool Holds(Mesh3D mesh) => EntryOf(mesh) is not null;

    /// <summary>What <paramref name="mesh"/> is drawn by, with <paramref name="worn"/> over its own materials where one is given, or with
    /// <paramref name="dress"/>, the place of a material for each of its surfaces; null while it is not on the GPU.</summary>
    public Entry? Find(Mesh3D mesh, MaterialTable materials, Material? worn, ReadOnlySpan<int> dress = default)
    {
        if (!dress.IsEmpty)
        {
            if (_dressed.TryGetValue(mesh, out var dressed))
                foreach (var entry in dressed)
                    if (dress.SequenceEqual(entry.Materials)) return entry;
            return null;
        }
        if (worn is null) return EntryOf(mesh);
        if (!_worn.TryGetValue(mesh, out var known)) return null;
        var layout = LayoutFor(mesh, materials, worn);
        foreach (var (one, entry) in known)
            if (one == layout) return entry;
        return null;
    }

    /// <summary>The same, put on the GPU the first time. A mesh is there once for all materials that are drawn alike, and once more for each
    /// other way: glass over a solid mesh has no meshlets, and a toon outline needs normals of its own. For each set of its surfaces' materials it has
    /// meshlets of its own too, over the same vertices.</summary>
    public Entry Add(Mesh3D mesh, MaterialTable materials, Material? worn, ReadOnlySpan<int> dress = default)
    {
        if (Find(mesh, materials, worn, dress) is { } there) return there;
        if (!dress.IsEmpty)
        {
            var made = AddAs(mesh, materials, null, dress);
            if (!_dressed.TryGetValue(mesh, out var dressed)) _dressed[mesh] = dressed = [];
            dressed.Add(made);
            return made;
        }
        if (worn is null) return Add(mesh, materials);
        var layout = LayoutFor(mesh, materials, worn);
        var entry = !layout.IsWhole && Suits(mesh, layout.Layout, materials) ? Add(mesh, materials) : AddAs(mesh, materials, layout);
        if (!_worn.TryGetValue(mesh, out var known)) _worn[mesh] = known = [];
        known.Add((layout, entry));
        return entry;
    }

    /// <summary>Whether a mesh as its own materials have it laid out serves one worn over them too.</summary>
    private bool Suits(Mesh3D mesh, MaterialLayout worn, MaterialTable materials)
    {
        if (worn.Tangents && (mesh.Tangents is null || EntryOf(mesh) is { HasTangents: false })) return false;
        return Array.TrueForAll(mesh.Surfaces, surface => materials.LayoutOf(surface.Material).Worn with { Tangents = worn.Tangents } == worn);
    }

    /// <summary>The meshes let go since the last time leave: <paramref name="scene"/> stops drawing each, and its room
    /// is there for others. So do those to be laid out again, which come back as they are drawn: for a material among
    /// <paramref name="laidOut"/>, or one that has come. A streamed one does too where a shader begins to move its corners, for a material among
    /// <paramref name="moved"/>.</summary>
    public void Leave(GpuScene scene, MaterialTable materials, HashSet<int> laidOut, HashSet<int> moved)
    {
        _frame++;
        while (_unused.TryPeek(out var first) && _frame - first.Since > FramesKept)
        {
            _unused.Dequeue();
            if (first.Entry.Users == 0 && first.Entry.UnusedSince == first.Since) Undress(first.Entry);
        }
        if (laidOut.Count + moved.Count > 0)
        {
            bool IsMoved(int material) => moved.Contains(material) && materials.MoverOf(material) is not null;
            for (var at = 0; at < Entries.Count; at++)
            {
                if (Entries[at] is not { } entry || !Array.Exists(entry.Materials, laidOut.Contains) && !(entry.PageCount > 0 && Array.Exists(entry.Materials, IsMoved))) continue;
                if (entry.IsDressed) Undress(entry);
                else _leaving.Add(entry.Mesh);
            }
            // What was laid out for a material as it is no more.
            foreach (var known in _worn.Values)
                known.RemoveAll(one => one.Entry is { Users: 0, Materials.Length: 0 } && LetGo(one.Entry));
        }
        for (var at = _incomplete.Count - 1; at >= 0; at--)
        {
            if (Array.TrueForAll(_incomplete[at].Mesh.Surfaces, surface => materials.IsMissing(surface.Material))) continue;
            _leaving.Add(_incomplete[at].Mesh);
            _incomplete.RemoveAt(at);
        }
        foreach (var mesh in _leaving)
        {
            mesh.LetGo -= _leaving.Add;
            if (EntryOf(mesh) is { } own) LetGo(own);
            if (_worn.Remove(mesh, out var worn))
                foreach (var (_, entry) in worn) LetGo(entry);
            if (_dressed.Remove(mesh, out var dressed))
                foreach (var entry in dressed) LetGo(entry);
            mesh.Places.Forget(this);
        }
        _leaving.Clear();
        if (_gone.Count == 0) return;
        scene.Forget(_gone);
        foreach (var entry in _gone) GiveBack(entry);
        _gone.Clear();
    }

    /// <summary>The entries let go in this frame: what draws them is found once for all of them.</summary>
    private readonly List<Entry> _gone = [];

    private bool LetGo(Entry entry)
    {
        if (Entries[entry.Index] != entry || entry.IsLeaving) return true;
        entry.IsLeaving = true;
        _gone.Add(entry);
        return true;
    }

    private void GiveBack(Entry entry)
    {
        if (entry.PageCount > 0) Streaming.Remove(entry);
        entry.Rooms.GiveBack();
        if (--entry.Body.Users == 0)
        {
            entry.Body.Rooms.GiveBack();
            if (_bodies.TryGetValue(entry.Mesh, out var bodies) && bodies.Remove(entry.Body) && bodies.Count == 0) _bodies.Remove(entry.Mesh);
        }
        _incomplete.Remove(entry);
        Entries[entry.Index] = null;
        Revision++;
    }

    /// <summary>One instance fewer draws an entry. The mesh as it is stays until it is let go; laid out for a set of materials it leaves some time after its
    /// last.</summary>
    internal void Drop(Entry entry)
    {
        if (--entry.Users > 0 || !entry.IsDressed) return;
        entry.UnusedSince = _frame;
        _unused.Enqueue((entry, _frame));
    }

    private void Undress(Entry entry)
    {
        if (_dressed.TryGetValue(entry.Mesh, out var dressed) && dressed.Remove(entry) && dressed.Count == 0) _dressed.Remove(entry.Mesh);
        LetGo(entry);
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
    public Entry Add(Mesh3D mesh, MaterialTable materials)
    {
        if (EntryOf(mesh) is { } known) return known;
        var entry = AddAs(mesh, materials, null);
        mesh.Places.Put(this, entry.Index);
        return entry;
    }

    /// <param name="worn">How a material worn over the mesh's own has it laid out; none for as its own have it.</param>
    /// <param name="dress">The place of each surface's material; none for the mesh's own.</param>
    // Compiled well at the first call, as PackVertices is: a scene opened brings hundreds of meshes in one frame.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Entry AddAs(Mesh3D mesh, MaterialTable materials, WornLayout? worn, ReadOnlySpan<int> dress = default)
    {
        var meshlets = mesh.Meshlets;
        var surfaceMaterials = new int[mesh.Surfaces.Length];
        var layouts = new MaterialLayout[mesh.Surfaces.Length];
        var anyAfter = false;
        var anyToon = false;
        var anyMoved = worn is { IsWhole: true };
        var (needsTangents, needsOutlines) = (false, false);
        for (var surface = 0; surface < layouts.Length; surface++)
        {
            var index = dress.IsEmpty ? materials.Resolve(worn is null ? mesh.Surfaces[surface].Material : default).Index : dress[surface];
            var layout = worn?.Layout ?? materials.At(index).Layout;
            anyMoved |= worn is null && materials.MoverOf(index) is not null;
            (surfaceMaterials[surface], layouts[surface]) = (index, layout);
            anyAfter |= layout.DrawnAfter;
            anyToon |= layout is { IsToon: true, DrawnAfter: false };
            needsTangents |= layout.Tangents;
            needsOutlines |= layout.Outlined;
        }
        if (needsTangents) mesh.PrepareTangents();
        if (needsOutlines) mesh.PrepareOutlineNormals();
        // A streamed mesh keeps here only the vertices of the meshlets never dropped; its pages bring the rest.
        var streamed = !anyAfter && !anyToon && !anyMoved && Streaming.Takes(mesh);
        var keptCount = mesh.VertexCount;
        var keptPlace = streamed ? ClusterStreaming.KeptVertices(mesh, out keptCount) : null;
        var body = streamed ? MakeBody(mesh, keptPlace, keptCount) : BodyOf(mesh, needsTangents, needsOutlines);
        body.Users++;
        AddWords(body, mesh, layouts, keptPlace);
        var entry = new Entry { Mesh = mesh, Body = body, Materials = worn is null ? surfaceMaterials : [], IsDressed = !dress.IsEmpty };
        if (worn is null && Array.Exists(mesh.Surfaces, surface => materials.IsMissing(surface.Material))) _incomplete.Add(entry);
        var rooms = entry.Rooms;
        entry.Index = rooms.Take(Meshes, 1);

        // A streamed mesh's meshlet in a page starts away, its words brought with the page.
        bool Away(in Meshlet3D meshlet) => streamed && meshlet.ParentError < float.MaxValue;
        var levelCount = 1;
        foreach (ref readonly var meshlet in meshlets)
        {
            levelCount = Math.Max(levelCount, meshlet.Level + 1);
            if (!layouts[meshlet.Surface].DrawnAfter) entry.MeshletCount++;
        }
        entry.FirstMeshlet = rooms.Take(Meshlets, entry.MeshletCount);
        var nextMeshlet = entry.FirstMeshlet;
        var levels = new GpuLevel[levelCount];
        var drawnOfLevel = new DrawnMost[levelCount];
        var levelLow = new Vector3[levelCount];
        var levelHigh = new Vector3[levelCount];
        for (var level = 0; level < levelCount; level++)
            (levels[level].LeastError, levelLow[level], levelHigh[level]) = (float.MaxValue, new Vector3(float.MaxValue), new Vector3(float.MinValue));
        var solid = 0;
        var finerAway = streamed ? new int[levelCount] : null;
        if (streamed) entry.PlaceOfMeshlet = new int[meshlets.Length];
        foreach (var at in KindAndLevelOrder(meshlets, layouts, levelCount))
        {
            ref readonly var meshlet = ref meshlets[at];
            if (layouts[meshlet.Surface].DrawnAfter) continue;
            ref var level = ref levels[meshlet.Level];
            if (layouts[meshlet.Surface].Alpha == AlphaMode3D.Mask)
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
            var (vertexOffset, triangleOffset) = away ? (0, 0) : (body.Words[at], body.Words[at] + meshlet.VertexCount);
            var counts = (uint)meshlet.VertexCount | (uint)meshlet.TriangleCount << 8;
            if (meshlet.ConeCutoff >= 1) counts |= GpuConstants.MeshletNoCone;
            if (layouts[meshlet.Surface].ShowsBack) counts |= GpuConstants.MeshletBackDrawn;
            if (!layouts[meshlet.Surface].ShowsFront) counts |= GpuConstants.MeshletFrontHidden;
            if (away) counts |= GpuConstants.MeshletAway;
            if (fromPage) counts |= GpuConstants.MeshletFinerAway;
            Meshlets[nextMeshlet++] = new GpuMeshlet
            {
                Sphere = new Vector4(meshlet.Center, meshlet.Radius),
                Cone = new Vector4(meshlet.ConeAxis, meshlet.ConeCutoff),
                Apex = meshlet.ConeApex,
                VertexOffset = (uint)vertexOffset, TriangleOffset = (uint)triangleOffset, Counts = counts,
                Material = (uint)surfaceMaterials[meshlet.Surface], Skin = entry.Bendable ? (uint)(body.FirstMeshletSkin + at) : 0,
                LodSphere = meshlet.LodSphere, ParentSphere = meshlet.ParentSphere,
                LodError = meshlet.LodError, ParentError = meshlet.ParentError, Level = (uint)meshlet.Level,
                UvDensity = body.UvDensities[at],
            };
        }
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
        if (anyAfter) entry.After = AfterSurfaces(mesh, layouts, surfaceMaterials, rooms);
        if (anyToon) entry.Toon = ToonDraws(mesh, layouts, surfaceMaterials, rooms);
        Meshes.Set(entry.Index, new GpuMesh
        {
            Sphere = mesh.Bounds with { W = mesh.Bounds.W + entry.MorphReach },
            FirstMeshlet = (uint)entry.FirstMeshlet, SolidMeshlets = (uint)solid, MaskedMeshlets = (uint)(entry.MeshletCount - solid),
            VertexBase = (uint)body.VertexBase, VertexCount = (uint)mesh.VertexCount, MorphBase = body.MorphBase, SkinBase = body.SkinBase,
            FirstLevel = (uint)firstLevel, LevelCount = (uint)levelCount,
        });
        // Once, however often the mesh is here.
        mesh.LetGo -= _leaving.Add;
        mesh.LetGo += _leaving.Add;
        while (Entries.Count <= entry.Index) Entries.Add(null);
        Entries[entry.Index] = entry;
        Revision++;
        if (streamed) Streaming.Add(entry);
        return entry;
    }

    /// <summary>What a mesh has here for all the ways it is laid out: there already, or put there now.</summary>
    private Body BodyOf(Mesh3D mesh, bool needsTangents, bool needsOutlines)
    {
        if (!_bodies.TryGetValue(mesh, out var bodies)) _bodies[mesh] = bodies = [];
        foreach (var there in bodies)
            if ((there.HasTangents || !needsTangents) && (there.HasOutlines || !needsOutlines)) return there;
        var made = MakeBody(mesh, null, mesh.VertexCount);
        bodies.Add(made);
        return made;
    }

    /// <param name="keptPlace">The place of each vertex among the <paramref name="keptCount"/> kept, for a streamed mesh; none for all of them.</param>
    private Body MakeBody(Mesh3D mesh, int[]? keptPlace, int keptCount)
    {
        var body = new Body { MeshletCount = mesh.Meshlets.Length, HasTangents = mesh.Tangents is not null, HasOutlines = mesh.OutlineNormals is not null };
        var rooms = body.Rooms;
        body.VertexBase = rooms.Take(Vertices, keptCount);
        OnEveryCore(mesh.VertexCount, VerticesAtOnce, (from, to) => PackVertices(mesh, body.VertexBase, keptPlace, from, to));
        OnEveryCore(body.UvDensities.Length, MeshletsAtOnce, (from, to) => FindUvDensities(mesh, body.UvDensities, from, to));
        if (mesh.Skinned) body.SkinBase = (uint)AddSkin(mesh, rooms);
        var vertexReach = mesh.MorphCount > 0 ? new float[mesh.VertexCount] : null;
        if (vertexReach is not null)
        {
            body.MorphBase = (uint)AddMorphs(mesh, vertexReach, rooms);
            body.MorphReach = vertexReach.Max();
        }
        if (mesh.Skinned) body.JointSpheres = JointSpheres(mesh, body.MorphReach);
        if (mesh.Skinned || vertexReach is not null) AddMeshletSkins(body, mesh, vertexReach);
        return body;
    }

    /// <summary>Puts the words of the meshlets there that <paramref name="layouts"/> has drawn and no layout before had.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AddWords(Body body, Mesh3D mesh, MaterialLayout[] layouts, int[]? keptPlace)
    {
        var meshlets = mesh.Meshlets;
        bool Lacks(int at, in Meshlet3D meshlet) =>
            body.Words[at] == Body.NoWords && !layouts[meshlet.Surface].DrawnAfter && (keptPlace is null || meshlet.ParentError == float.MaxValue);
        var count = 0;
        for (var at = 0; at < meshlets.Length; at++)
            if (Lacks(at, meshlets[at])) count += meshlets[at].VertexCount + meshlets[at].TriangleCount;
        var next = body.Rooms.Take(MeshletData, count);
        for (var at = 0; at < meshlets.Length; at++)
        {
            ref readonly var meshlet = ref meshlets[at];
            if (!Lacks(at, meshlet)) continue;
            body.Words[at] = next;
            foreach (var vertex in mesh.MeshletVertices.Slice(meshlet.VertexOffset, meshlet.VertexCount)) MeshletData[next++] = keptPlace is null ? vertex : (uint)keptPlace[vertex];
            foreach (var triangle in mesh.MeshletTriangles.Slice(meshlet.TriangleOffset, meshlet.TriangleCount)) MeshletData[next++] = triangle;
        }
    }

    /// <summary>The bones each of a bent mesh's meshlets hangs from, and how far its morphs reach.</summary>
    private void AddMeshletSkins(Body body, Mesh3D mesh, float[]? vertexReach)
    {
        var meshlets = mesh.Meshlets;
        body.FirstMeshletSkin = body.Rooms.Take(MeshletSkins, meshlets.Length);
        var bones = new List<uint>();
        Span<bool> used = mesh.Skinned ? new bool[JointCount(mesh)] : default;
        for (var at = 0; at < meshlets.Length; at++)
            MeshletSkins[body.FirstMeshletSkin + at] = MeshletSkin(mesh, mesh.MeshletVertices.Slice(meshlets[at].VertexOffset, meshlets[at].VertexCount), vertexReach, used, bones);
        var firstBone = (uint)body.Rooms.Take(MeshletBones, CollectionsMarshal.AsSpan(bones));
        foreach (ref var skin in MeshletSkins.Items.Slice(body.FirstMeshletSkin, meshlets.Length)) skin.FirstBone += firstBone;
    }

    /// <summary>So many vertices and meshlets are packed on one core at a time.</summary>
    private const int VerticesAtOnce = 4096, MeshletsAtOnce = 32;

    /// <summary>A mesh is packed as it is first drawn, and the frame waits: so on every core.</summary>
    private static void OnEveryCore(int count, int atOnce, Action<int, int> pack)
    {
        if (count <= atOnce) pack(0, count);
        else Parallel.ForEach(Partitioner.Create(0, count, atOnce), BackgroundWork.WaitedFor, range => pack(range.Item1, range.Item2));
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
    private AfterSurface[] AfterSurfaces(Mesh3D mesh, MaterialLayout[] layouts, int[] surfaceMaterials, GpuRooms rooms)
    {
        var after = new List<AfterSurface>();
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            if (!layouts[surface].DrawnAfter) continue;
            var (firstIndex, indexCount, _) = mesh.Surfaces[surface];
            var corners = mesh.Indices.AsSpan(firstIndex, indexCount);
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var corner in corners) (low, high) = (Vector3.Min(low, mesh.Positions[corner]), Vector3.Max(high, mesh.Positions[corner]));
            after.Add(new AfterSurface(rooms.Take(AfterIndices, corners), indexCount, (uint)surfaceMaterials[surface], (low + high) / 2,
                layouts[surface].Weighted, layouts[surface].Refracts, layouts[surface].Cull));
        }
        return [.. after];
    }

    /// <summary>The toon surfaces of <paramref name="mesh"/> drawn with the opaque ones, their corners added to
    /// <see cref="AfterIndices"/> for their outlines and own shadows.</summary>
    private ToonDraw3D[] ToonDraws(Mesh3D mesh, MaterialLayout[] layouts, int[] surfaceMaterials, GpuRooms rooms)
    {
        var toon = new List<ToonDraw3D>();
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var (firstIndex, indexCount, _) = mesh.Surfaces[surface];
            var layout = layouts[surface];
            if (layout is not { IsToon: true, DrawnAfter: false } || indexCount == 0) continue;
            toon.Add(new ToonDraw3D(rooms.Take(AfterIndices, mesh.Indices.AsSpan(firstIndex, indexCount)), indexCount, (uint)surfaceMaterials[surface],
                layout.Outlined, !layout.IsFace));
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
    private static int[] KindAndLevelOrder(ReadOnlySpan<Meshlet3D> meshlets, MaterialLayout[] layouts, int levelCount)
    {
        var starts = new int[2 * levelCount + 1];
        foreach (ref readonly var meshlet in meshlets) starts[KeyOf(meshlet) + 1]++;
        for (var key = 1; key < starts.Length; key++) starts[key] += starts[key - 1];
        var order = new int[meshlets.Length];
        for (var at = 0; at < meshlets.Length; at++) order[starts[KeyOf(meshlets[at])]++] = at;
        return order;

        int KeyOf(in Meshlet3D meshlet) => (layouts[meshlet.Surface].Alpha == AlphaMode3D.Mask ? levelCount : 0) + meshlet.Level;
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
