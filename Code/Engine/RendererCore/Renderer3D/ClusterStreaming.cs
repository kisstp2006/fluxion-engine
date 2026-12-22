// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Renderer3D;

/// <summary>What a frame streamed of meshes' levels: the bytes its pages hold on the GPU, the most they may, what the
/// pages it needed would hold, and what every page would hold kept at once; how many pages there are and how many are
/// kept; how many it loaded and dropped; and how many it needed that were not there, each drawn coarser than the error
/// allows until it comes.</summary>
public readonly record struct GeometryStreaming3D(
    long KeptBytes, long Budget, long NeededBytes, long PagedBytes, int Pages, int Kept, int Loaded, int Dropped, int Missing);

/// <summary>The pages of streamed meshes. A page is a group of a mesh's meshlets that was simplified into coarser ones:
/// kept on the GPU while some instance is near enough for its coarser meshlets' error to show, within a budget, and
/// dropped, the longest unasked first, when room is wanted. A page is loaded only once the pages holding what it was
/// simplified into are there, and dropped only once the pages simplified into it are gone, so that of each part of a
/// mesh exactly one level is drawn: until a page comes, what it was simplified into is drawn in its place. The
/// meshlets nothing coarser was made of are never dropped. Pages are asked for ahead of when they are needed, where
/// their error covers half the pixels it may.</summary>
internal sealed class ClusterStreaming
{
    /// <summary>Pages are asked for where their error covers this part of the pixels it may: before they are needed.</summary>
    private const float AheadPart = 0.5f;
    /// <summary>The nearest a page is taken to be, so that the nearest of pages one inside another still asks most.</summary>
    private const float LeastAway = 1e-6f;
    /// <summary>The budget's part for vertices, the rest for the meshlets' words, until pages are known: then it is the
    /// part of their bytes their vertices take, which follows the vertex's size.</summary>
    private const float VertexPart = 0.7f;
    /// <summary>Blocks of vertices from 64 to 4,096, and of words from 256 to 4,096: a page has at most 16 meshlets,
    /// each of at most 64 vertices and 124 triangles.</summary>
    private const int LeastVertices = 64, VertexOrders = 6, LeastWords = 256, WordOrders = 4;
    private const long DefaultFrameBytes = 8 << 20;
    private const int NoPage = -1;

    private sealed class Page
    {
        public required GeometryPool.Entry Entry;
        /// <summary>The mesh's meshlets in its group, and those simplified from it.</summary>
        public required int[] Members;
        public required int[] Outputs;
        /// <summary>The pages holding its outputs: kept before it, dropped after it.</summary>
        public int[] Parents = [];
        public int VertexCount, WordCount;
        public Vector4 Sphere;
        public float Error;
        public bool Kept;
        public int KeptChildren;
        public int VertexBlock, WordBlock;
        public long AskedFrame = -1, NeededFrame = -1;
        /// <summary>How much its error shows to the instance it shows most to: past one it is needed.</summary>
        public float Asked;
        public long Bytes;
    }

    private readonly GeometryPool _pool;
    private readonly List<Page> _pages = [];
    private readonly List<int> _asked = [];
    private readonly List<int> _records = [];
    private BlockArena<GpuVertex>? _vertices;
    private BlockArena<uint>? _words;
    private int[] _order = [];
    private float[] _keys = [];
    private int[] _drops = [];
    private double[] _dropKeys = [];
    private int _dropCount, _dropAt;
    private bool _droppedSince;
    private int[] _placeOf = [], _stampOf = [];
    private int _stamp;
    private long _frame, _keptBytes, _pagedBytes, _pagedVertexBytes;
    private int _keptCount;
    private Vector3 _eye;
    private bool _orthographic;
    private float _detail;

    public ClusterStreaming(GeometryPool pool) => _pool = pool;

    /// <summary>Bytes of the GPU the pages may take; nought keeps every mesh whole.</summary>
    public long Budget { get; set; }
    public long FrameBytes { get; set; } = DefaultFrameBytes;
    public GeometryStreaming3D Stats { get; private set; }

    /// <summary>Whether a mesh is streamed: with a budget, unbent, of the importer's levels, with something coarser
    /// made of it, and each group's page within a block.</summary>
    public bool Takes(Mesh3D mesh)
    {
        if (Budget <= 0 || mesh.Skinned || mesh.MorphCount > 0) return false;
        var meshlets = mesh.Meshlets;
        var groupCount = 0;
        var paged = false;
        foreach (ref readonly var meshlet in meshlets)
        {
            if (meshlet.Group == Meshlet3D.NoGroup) return false;
            groupCount = Math.Max(groupCount, meshlet.Group + 1);
            paged |= meshlet.ParentError < float.MaxValue;
        }
        if (!paged) return false;
        var vertices = new int[groupCount];
        var words = new int[groupCount];
        foreach (ref readonly var meshlet in meshlets)
        {
            vertices[meshlet.Group] += meshlet.VertexCount;
            words[meshlet.Group] += meshlet.VertexCount + meshlet.TriangleCount;
        }
        for (var group = 0; group < groupCount; group++)
            if (vertices[group] > LeastVertices << VertexOrders || words[group] > LeastWords << WordOrders) return false;
        return true;
    }

    /// <summary>Each of a mesh's vertices' place among those of the meshlets never dropped, or -1; how many those are.</summary>
    public static int[] KeptVertices(Mesh3D mesh, out int count)
    {
        var place = new int[mesh.VertexCount];
        Array.Fill(place, -1);
        count = 0;
        var words = mesh.MeshletVertices;
        foreach (ref readonly var meshlet in mesh.Meshlets)
        {
            if (meshlet.ParentError < float.MaxValue) continue;
            foreach (var vertex in words.Slice(meshlet.VertexOffset, meshlet.VertexCount))
                if (place[vertex] < 0) place[vertex] = count++;
        }
        return place;
    }

    /// <summary>A streamed mesh's pages, every one away.</summary>
    public void Add(GeometryPool.Entry entry)
    {
        var mesh = entry.Mesh;
        var meshlets = mesh.Meshlets;
        var groupCount = 0;
        foreach (ref readonly var meshlet in meshlets) groupCount = Math.Max(groupCount, meshlet.Group + 1);
        var members = new int[groupCount];
        var outputs = new int[groupCount];
        foreach (ref readonly var meshlet in meshlets)
        {
            if (meshlet.ParentError < float.MaxValue) members[meshlet.Group]++;
            if (meshlet.Source != Meshlet3D.NoGroup) outputs[meshlet.Source]++;
        }
        // A page for each group something coarser was made of.
        var pageOf = new int[groupCount];
        entry.FirstPage = _pages.Count;
        for (var group = 0; group < groupCount; group++)
        {
            pageOf[group] = members[group] == 0 ? NoPage : _pages.Count;
            if (members[group] > 0) _pages.Add(new Page { Entry = entry, Members = new int[members[group]], Outputs = new int[outputs[group]] });
        }
        entry.PageCount = _pages.Count - entry.FirstPage;
        Array.Clear(members);
        Array.Clear(outputs);
        for (var at = 0; at < meshlets.Length; at++)
        {
            ref readonly var meshlet = ref meshlets[at];
            if (meshlet.ParentError < float.MaxValue)
            {
                var page = _pages[pageOf[meshlet.Group]];
                page.Members[members[meshlet.Group]++] = at;
                (page.Sphere, page.Error) = (meshlet.ParentSphere, meshlet.ParentError);
                page.WordCount += meshlet.VertexCount + meshlet.TriangleCount;
                entry.MostPageError = MathF.Max(entry.MostPageError, meshlet.ParentError);
            }
            if (meshlet.Source != Meshlet3D.NoGroup && pageOf[meshlet.Source] != NoPage)
                _pages[pageOf[meshlet.Source]].Outputs[outputs[meshlet.Source]++] = at;
        }
        var parents = new List<int>();
        for (var at = entry.FirstPage; at < _pages.Count; at++)
        {
            var page = _pages[at];
            Stamp(mesh.VertexCount);
            foreach (var member in page.Members)
                foreach (var vertex in mesh.MeshletVertices.Slice(meshlets[member].VertexOffset, meshlets[member].VertexCount))
                    if (_stampOf[vertex] != _stamp)
                    {
                        _stampOf[vertex] = _stamp;
                        page.VertexCount++;
                    }
            var vertexBytes = VertexBytes(page);
            page.Bytes = vertexBytes + BlockArena<uint>.BlockItems(LeastWords, page.WordCount) * sizeof(uint);
            _pagedBytes += page.Bytes;
            _pagedVertexBytes += vertexBytes;
            parents.Clear();
            foreach (var output in page.Outputs)
            {
                var parent = pageOf[meshlets[output].Group];
                if (parent != NoPage && !parents.Contains(parent)) parents.Add(parent);
            }
            page.Parents = [.. parents];
        }
        if (_order.Length < _pages.Count)
        {
            _order = new int[_pages.Count];
            _keys = new float[_pages.Count];
            _drops = new int[_pages.Count];
            _dropKeys = new double[_pages.Count];
        }
    }

    /// <summary>A mesh that leaves the pool takes its pages with it; those after them move up.</summary>
    public void Remove(GeometryPool.Entry entry)
    {
        foreach (var page in CollectionsMarshal.AsSpan(_pages).Slice(entry.FirstPage, entry.PageCount))
        {
            _pagedBytes -= page.Bytes;
            _pagedVertexBytes -= VertexBytes(page);
            if (!page.Kept) continue;
            _vertices!.Give(page.VertexBlock);
            _words!.Give(page.WordBlock);
            _keptBytes -= page.Bytes;
            _keptCount--;
        }
        _pages.RemoveRange(entry.FirstPage, entry.PageCount);
        for (var at = entry.FirstPage; at < _pages.Count; at += _pages[at].Entry.PageCount)
            _pages[at].Entry.FirstPage = at;
        foreach (var page in CollectionsMarshal.AsSpan(_pages)[entry.FirstPage..])
            foreach (ref var parent in page.Parents.AsSpan()) parent -= entry.PageCount;
    }

    private static long VertexBytes(Page page) => BlockArena<GpuVertex>.BlockItems(LeastVertices, page.VertexCount) * Marshal.SizeOf<GpuVertex>();

    /// <summary>Asks for an instance's pages whose error shows enough to it.</summary>
    public void Ask(GeometryPool.Entry entry, in Matrix4x4 world, float scale)
    {
        var detail = scale * _detail;
        // None of its pages is asked for where even the largest error does not show.
        var bounds = entry.Mesh.Bounds;
        if (entry.MostPageError * detail <= AheadPart * Away(Vector3.Transform(new Vector3(bounds.X, bounds.Y, bounds.Z), world), bounds.W * scale))
            return;
        for (var at = entry.FirstPage; at < entry.FirstPage + entry.PageCount; at++)
        {
            var page = _pages[at];
            var sphere = page.Sphere;
            var shown = page.Error * detail / Away(Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), world), sphere.W * scale);
            if (shown <= AheadPart) continue;
            if (page.AskedFrame != _frame)
            {
                (page.AskedFrame, page.Asked) = (_frame, shown);
                _asked.Add(at);
            }
            else page.Asked = MathF.Max(page.Asked, shown);
            if (shown > 1) page.NeededFrame = _frame;
        }
    }

    /// <summary>How far a sphere's nearest point is from the eye, as the culling shaders see it; one for an
    /// orthographic camera, which sees an error the same from anywhere.</summary>
    private float Away(Vector3 center, float radius) => _orthographic ? 1 : MathF.Max(Vector3.Distance(center, _eye) - radius, LeastAway);

    /// <summary>The frame's pages: those its instances ask for brought in, the most asked first, dropping those not
    /// asked for when there is no room, within the frame's bytes after the first.</summary>
    public void Update(GpuScene scene, in CameraView3D camera, float lodErrorPixels, uint height)
    {
        if (_pages.Count == 0) return;
        _frame++;
        (_eye, _orthographic) = (camera.Eye, camera.Orthographic);
        _detail = camera.Projection.M22 * height / 2 / MathF.Max(lodErrorPixels, Scene3D.LeastLodErrorPixels);
        _asked.Clear();
        scene.AskForPages(this);
        var count = 0;
        foreach (var at in _asked)
        {
            if (_pages[at].Kept) continue;
            (_order[count], _keys[count]) = (at, -_pages[at].Asked);
            count++;
        }
        Array.Sort(_keys, _order, 0, count);
        (_dropCount, _dropAt, _droppedSince) = (0, 0, true);
        int loaded = 0, dropped = 0;
        long brought = 0;
        var everything = _frame == 1;
        for (var at = 0; at < count && (everything || brought < FrameBytes); at++)
        {
            var page = _pages[_order[at]];
            if (!ParentsKept(page)) continue;
            if (!Place(page, page.NeededFrame == _frame, ref dropped)) break;
            Load(page);
            brought += page.Bytes;
            loaded++;
        }
        WriteRecords();
        var missing = 0;
        long needed = 0;
        foreach (var at in _asked)
        {
            if (_pages[at].NeededFrame != _frame) continue;
            needed += _pages[at].Bytes;
            missing += _pages[at].Kept ? 0 : 1;
        }
        Stats = new GeometryStreaming3D(_keptBytes, Budget, needed, _pagedBytes, _pages.Count, _keptCount, loaded, dropped, missing);
    }

    private bool ParentsKept(Page page)
    {
        foreach (var parent in page.Parents)
            if (!_pages[parent].Kept) return false;
        return true;
    }

    /// <summary>Blocks for a page's vertices and words, dropping pages not asked for this frame until there is room, and
    /// for a page needed, those only asked for ahead as well; false when there is none.</summary>
    private bool Place(Page page, bool needed, ref int dropped)
    {
        var vertexPart = _pagedBytes > 0 ? (double)_pagedVertexBytes / _pagedBytes : VertexPart;
        _vertices ??= new BlockArena<GpuVertex>(_pool.Vertices, LeastVertices, VertexOrders, (long)(Budget * vertexPart / Marshal.SizeOf<GpuVertex>()));
        _words ??= new BlockArena<uint>(_pool.MeshletData, LeastWords, WordOrders, (long)(Budget * (1 - vertexPart) / sizeof(uint)));
        while (true)
        {
            var vertexBlock = _vertices.Take(page.VertexCount);
            if (vertexBlock >= 0)
            {
                var wordBlock = _words.Take(page.WordCount);
                if (wordBlock >= 0)
                {
                    (page.VertexBlock, page.WordBlock) = (vertexBlock, wordBlock);
                    return true;
                }
                _vertices.Give(vertexBlock);
            }
            if (!DropOne(needed ? double.MaxValue : _frame)) return false;
            dropped++;
        }
    }

    /// <summary>Drops one of the pages nothing kept was simplified from and no instance needs this frame, below
    /// <paramref name="below"/> in their order: first those asked for longest ago, the finest first, which are below
    /// this frame; then those only asked for ahead, the least asked first.</summary>
    private bool DropOne(double below)
    {
        while (true)
        {
            for (; _dropAt < _dropCount; _dropAt++)
            {
                if (_dropKeys[_dropAt] >= below) break;
                var page = _pages[_drops[_dropAt]];
                if (!page.Kept || page.KeptChildren > 0 || page.NeededFrame == _frame) continue;
                Drop(page);
                _droppedSince = true;
                _dropAt++;
                return true;
            }
            if (!_droppedSince) return false;
            // Pages dropped since the list was made may have let those they were simplified into go too.
            _droppedSince = false;
            (_dropCount, _dropAt) = (0, 0);
            for (var at = 0; at < _pages.Count; at++)
            {
                var page = _pages[at];
                if (!page.Kept || page.KeptChildren > 0 || page.NeededFrame == _frame) continue;
                var key = page.AskedFrame == _frame ? _frame + page.Asked : page.AskedFrame + page.Error / (1.0 + page.Error);
                (_drops[_dropCount], _dropKeys[_dropCount]) = (at, key);
                _dropCount++;
            }
            Array.Sort(_dropKeys, _drops, 0, _dropCount);
        }
    }

    /// <summary>A page's vertices and words written to its blocks, its meshlets drawn, and what was simplified from it
    /// left for them where they show.</summary>
    private void Load(Page page)
    {
        var entry = page.Entry;
        var mesh = entry.Mesh;
        var meshlets = mesh.Meshlets;
        var vertexWords = mesh.MeshletVertices;
        var triangleWords = mesh.MeshletTriangles;
        var vertices = _pool.Vertices;
        var words = _pool.MeshletData;
        Stamp(mesh.VertexCount);
        var vertexCount = 0;
        var wordAt = page.WordBlock;
        foreach (var member in page.Members)
        {
            ref readonly var meshlet = ref meshlets[member];
            var vertexOffset = wordAt;
            foreach (var vertex in vertexWords.Slice(meshlet.VertexOffset, meshlet.VertexCount))
            {
                if (_stampOf[vertex] != _stamp)
                {
                    (_stampOf[vertex], _placeOf[vertex]) = (_stamp, vertexCount);
                    vertices[page.VertexBlock + vertexCount++] = GeometryPool.Vertex(mesh, (int)vertex);
                }
                // Read from the instance's vertex base, as every vertex of the mesh is: the block's place from there.
                words[wordAt++] = unchecked((uint)(page.VertexBlock + _placeOf[vertex] - entry.VertexBase));
            }
            var triangleOffset = wordAt;
            foreach (var triangle in triangleWords.Slice(meshlet.TriangleOffset, meshlet.TriangleCount)) words[wordAt++] = triangle;
            var place = entry.PlaceOfMeshlet[member];
            ref var record = ref _pool.Meshlets[place];
            (record.VertexOffset, record.TriangleOffset) = ((uint)vertexOffset, (uint)triangleOffset);
            record.Counts &= ~GpuConstants.MeshletAway;
            _records.Add(place);
        }
        vertices.WriteThrough(page.VertexBlock, vertexCount);
        words.WriteThrough(page.WordBlock, wordAt - page.WordBlock);
        foreach (var output in page.Outputs) SetFinerAway(entry, output, false);
        foreach (var parent in page.Parents) _pages[parent].KeptChildren++;
        page.Kept = true;
        _keptBytes += page.Bytes;
        _keptCount++;
    }

    private void Drop(Page page)
    {
        var entry = page.Entry;
        foreach (var member in page.Members)
        {
            var place = entry.PlaceOfMeshlet[member];
            _pool.Meshlets[place].Counts |= GpuConstants.MeshletAway;
            _records.Add(place);
        }
        foreach (var output in page.Outputs) SetFinerAway(entry, output, true);
        foreach (var parent in page.Parents) _pages[parent].KeptChildren--;
        _vertices!.Give(page.VertexBlock);
        _words!.Give(page.WordBlock);
        page.Kept = false;
        _keptBytes -= page.Bytes;
        _keptCount--;
    }

    /// <summary>Whether a meshlet's finer meshlets are away; a level with any such may be drawn however near.</summary>
    private void SetFinerAway(GeometryPool.Entry entry, int meshlet, bool away)
    {
        var place = entry.PlaceOfMeshlet[meshlet];
        ref var record = ref _pool.Meshlets[place];
        var level = entry.Mesh.Meshlets[meshlet].Level;
        if (away)
        {
            record.Counts |= GpuConstants.MeshletFinerAway;
            if (entry.FinerAway[level]++ == 0) SetLeastError(entry, level, 0);
        }
        else
        {
            record.Counts &= ~GpuConstants.MeshletFinerAway;
            if (--entry.FinerAway[level] == 0) SetLeastError(entry, level, entry.LeastErrors[level]);
        }
        _records.Add(place);
    }

    private void SetLeastError(GeometryPool.Entry entry, int level, float error)
    {
        _pool.Levels[entry.FirstLevel + level].LeastError = error;
        _pool.Levels.Changed(entry.FirstLevel + level, 1);
    }

    /// <summary>The meshlets' records changed, a run at a time.</summary>
    private void WriteRecords()
    {
        var places = CollectionsMarshal.AsSpan(_records);
        places.Sort();
        for (var at = 0; at < places.Length;)
        {
            var end = at + 1;
            while (end < places.Length && places[end] <= places[end - 1] + 1) end++;
            _pool.Meshlets.WriteThrough(places[at], places[end - 1] - places[at] + 1);
            at = end;
        }
        _records.Clear();
    }

    /// <summary>A new mark for the vertices met, with room for a mesh's.</summary>
    private void Stamp(int vertexCount)
    {
        if (_stampOf.Length < vertexCount)
        {
            _stampOf = new int[vertexCount];
            _placeOf = new int[vertexCount];
            _stamp = 0;
        }
        _stamp++;
    }
}

/// <summary>Room for pages' items in a GPU list: blocks of a power of two times <paramref name="least"/> items, split
/// from tops of <paramref name="least"/> times two to the <paramref name="topOrder"/>, a top added to the list when no
/// block is free, as many as <paramref name="most"/> items allow; a block given back joins its buddy when that is free
/// too.</summary>
internal sealed class BlockArena<T>(GpuList<T> list, int least, int topOrder, long most) where T : unmanaged
{
    private readonly HashSet<int>[] _free = MakeFree(topOrder);
    private readonly Dictionary<int, int> _orderOf = [];
    private readonly List<int> _tops = [];
    private long _reserved;

    /// <summary>The items a block for <paramref name="count"/> has.</summary>
    public static long BlockItems(int least, int count)
    {
        var items = (long)least;
        while (items < count) items *= 2;
        return items;
    }

    /// <summary>A block for <paramref name="count"/> items, where it starts in the list; -1 when there is no room.</summary>
    public int Take(int count)
    {
        var order = 0;
        while ((least << order) < count) order++;
        if (order > topOrder) return -1;
        var from = order;
        while (from <= topOrder && _free[from].Count == 0) from++;
        if (from > topOrder)
        {
            var size = least << topOrder;
            if (_reserved + size > most) return -1;
            var top = list.Reserve(size);
            _tops.Add(top);
            _free[topOrder].Add(top);
            _reserved += size;
            from = topOrder;
        }
        var block = First(_free[from]);
        _free[from].Remove(block);
        // Split down: the upper half of each split left free.
        while (from > order)
        {
            from--;
            _free[from].Add(block + (least << from));
        }
        _orderOf[block] = order;
        return block;
    }

    public void Give(int block)
    {
        _orderOf.Remove(block, out var order);
        var top = TopOf(block);
        while (order < topOrder)
        {
            var buddy = top + ((block - top) ^ (least << order));
            if (!_free[order].Remove(buddy)) break;
            block = Math.Min(block, buddy);
            order++;
        }
        _free[order].Add(block);
    }

    /// <summary>The top a block was split from: the last one starting at or before it, as tops are added in order.</summary>
    private int TopOf(int block)
    {
        var at = CollectionsMarshal.AsSpan(_tops).BinarySearch(block);
        return _tops[at >= 0 ? at : ~at - 1];
    }

    private static int First(HashSet<int> blocks)
    {
        foreach (var block in blocks) return block;
        return -1;
    }

    private static HashSet<int>[] MakeFree(int topOrder)
    {
        var free = new HashSet<int>[topOrder + 1];
        for (var order = 0; order <= topOrder; order++) free[order] = [];
        return free;
    }
}
