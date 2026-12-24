// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>A mesh, and where it is in the world.</summary>
public readonly record struct NavigationMapPart(NavigationMesh Mesh, Matrix4x4 ToWorld, Matrix4x4 ToLocal)
{
    public NavigationMapPart(NavigationMesh mesh) : this(mesh, Matrix4x4.Identity, Matrix4x4.Identity) { }

    public Vector3 World(Vector3 local) => ToWorld.IsIdentity ? local : Vector3.Transform(local, ToWorld);

    /// <summary>A corner of a polygon of its mesh, in the world.</summary>
    internal Vector3 CornerOf(in NavigationPolygon polygon, int corner) => World(Mesh.Vertices[polygon.Corners[corner]]);

    public Vector3 Local(Vector3 world) => ToLocal.IsIdentity ? world : Vector3.Transform(world, ToLocal);
}

public enum NavigationLinkKind : byte
{
    /// <summary>Where two meshes' edges meet.</summary>
    Doorway,
    /// <summary>A jump across a gap, a drop off a ledge, a ladder.</summary>
    Jump,
}

/// <summary>A way out of a polygon besides its own edges.</summary>
/// <param name="Into">The polygon it comes into, by the map's numbering.</param>
/// <param name="Start">A doorway's end on the left going through it; a jump's start.</param>
/// <param name="End">A doorway's end on the right; where a jump lands.</param>
/// <param name="Id">For a jump: what it was given as.</param>
public readonly record struct NavigationLink(uint Into, Vector3 Start, Vector3 End, NavigationLinkKind Kind, float TravelCost = 1, float EnterCost = 0, uint Id = 0);

/// <summary>A link to make: from near <paramref name="Start"/> to near <paramref name="End"/>.</summary>
/// <param name="TravelCost">Going along it costs its length times this.</param>
/// <param name="EnterCost">And this added.</param>
/// <param name="Id">Said back in the way's marks.</param>
public readonly record struct NavigationJump(Vector3 Start, Vector3 End, bool Bidirectional = true, float TravelCost = 1, float EnterCost = 0, uint Id = 0);

/// <summary>How the meshes of a map are joined.</summary>
public readonly record struct NavigationMapSettings()
{
    /// <summary>How far apart two meshes' edges may be on the ground, and in height, and still meet.</summary>
    public float EdgeMargin { get; init; } = 0.25f;
    public float EdgeHeightMargin { get; init; } = 0.5f;
    /// <summary>How far from a mesh a jump's ends may be.</summary>
    public float JumpSearch { get; init; } = 1;
}

/// <summary>A disc a way does not go through: what stands in a doorway closes it, or leaves only the part of it beside
/// itself.</summary>
/// <param name="Center">Its foot.</param>
public readonly record struct NavigationBlocker(Vector3 Center, float Radius, float Height = 2);

/// <summary>What a way does not go through, and how far from it the middle of what walks keeps: its radius.</summary>
public readonly record struct NavigationQuery(ReadOnlyMemory<NavigationBlocker> Blockers, float Clearance);

public enum PathMarkKind : byte
{
    Corner,
    LinkStart,
    LinkEnd,
}

/// <summary>A corner of a way: an ordinary one, or where a jump starts or lands, with the jump's id.</summary>
public readonly record struct PathMark(PathMarkKind Kind = PathMarkKind.Corner, uint Link = 0);

/// <summary>A way across a map, kept to be found into again.</summary>
public sealed class NavigationPath
{
    /// <summary>The corners to walk through, the start first and the end last, in the world, and what each is.</summary>
    public List<Vector3> Points { get; } = [];
    public List<PathMark> Marks { get; } = [];
    /// <summary>The polygons gone through, by the map's numbering.</summary>
    public List<uint> Corridor { get; } = [];
    /// <summary>The end could not be reached: the path goes as near it as it can.</summary>
    public bool Partial { get; set; }

    public void Clear()
    {
        Points.Clear();
        Marks.Clear();
        Corridor.Clear();
        Partial = false;
    }
}

/// <summary>Several navigation meshes as one map: each put into the world by its own transform, joined where their
/// edges meet (doorways) and joined by links: a jump across a gap, a drop off a ledge, a ladder. The way across is A*
/// from polygon to polygon through both, pulled tight through the doorways, and broken at each jump: its start and its
/// end are corners of the way, marked, so what walks it knows to jump there. What stands in the way may close the
/// doorways it stands in, or narrow them: <see cref="NavigationQuery.Blockers"/>, discs a way does not go
/// through.</summary>
public sealed class NavigationMap
{
    public const uint None = NavigationMesh.None;
    /// <summary>The share of the straight distance A* guesses is left, a little under all of it.</summary>
    private const float GuessScale = 0.999f;
    private const float ShortestEdge = 1e-4f;
    private const float NarrowestDoor = 0.05f;
    private const float SameSpot = 1e-6f;
    private const float FootSlack = 0.5f;
    private const int MostCovers = 16;
    private const float FlatDoor = 1e-10f;
    private const float SmallestOverlap = 1e-6f;

    private readonly NavigationMapPart[] _parts;
    /// <summary>The map's number of each part's first polygon.</summary>
    private readonly uint[] _firsts;
    /// <summary>The links out of each polygon: those of polygon i are links[linkFirst[i]..linkFirst[i + 1]].</summary>
    private readonly NavigationLink[] _links;
    private readonly int[] _linkFirst;

    // What a search keeps, by polygon, marked as this search's by its stamp.
    private Node[] _nodes = [];
    private uint[] _stamps = [];
    private uint _stamp;
    private readonly PriorityQueue<uint, float> _open = new();
    private readonly List<Via> _vias = [];
    private readonly List<(Vector3 Left, Vector3 Right)> _portals = [];

    /// <summary>The meshes of <paramref name="parts"/> as one map, joined where their edges meet and by
    /// <paramref name="jumps"/>.</summary>
    public NavigationMap(ReadOnlySpan<NavigationMapPart> parts, ReadOnlySpan<NavigationJump> jumps, NavigationMapSettings settings)
    {
        _parts = parts.ToArray();
        _firsts = new uint[parts.Length];
        uint count = 0;
        for (var part = 0; part < parts.Length; part++)
        {
            _firsts[part] = count;
            count += (uint)parts[part].Mesh.Polygons.Length;
        }
        PolygonCount = count;
        var made = new List<(uint From, NavigationLink Link)>();
        JoinEdges(settings, made);
        foreach (var jump in jumps) AddJump(jump, settings, made);
        // Out of each polygon, in order: counted, then placed.
        _linkFirst = new int[count + 1];
        foreach (var (from, _) in made) _linkFirst[from + 1]++;
        for (var index = 1; index < _linkFirst.Length; index++) _linkFirst[index] += _linkFirst[index - 1];
        _links = new NavigationLink[made.Count];
        var placed = new int[count];
        foreach (var (from, link) in made) _links[_linkFirst[from] + placed[from]++] = link;
    }

    public ReadOnlySpan<NavigationMapPart> Parts => _parts;
    public ReadOnlySpan<NavigationLink> Links => _links;
    public uint PolygonCount { get; }

    /// <summary>Which part a polygon of the map is in, and its number there.</summary>
    public (int Part, uint Polygon) Where(uint id)
    {
        var part = _parts.Length - 1;
        while (part > 0 && _firsts[part] > id) part--;
        return (part, id - _firsts[part]);
    }

    /// <summary>A corner of a polygon of the map, in the world.</summary>
    public Vector3 Corner(uint id, int corner)
    {
        var (part, polygon) = Where(id);
        ref readonly var placed = ref _parts[part];
        return placed.World(placed.Mesh.Corner(polygon, corner));
    }

    public ReadOnlySpan<NavigationLink> LinksOf(uint id) => _links.AsSpan(_linkFirst[id], _linkFirst[id + 1] - _linkFirst[id]);

    // ---- Joining ---------------------------------------------------------------------------------

    private readonly record struct Edge(uint Id, int Part, Vector3 Start, Vector3 End);

    /// <summary>Doorways where an edge with nothing across it lies along another part's, within the margin: through the
    /// stretch where the two overlap.</summary>
    private void JoinEdges(NavigationMapSettings settings, List<(uint, NavigationLink)> made)
    {
        if (_parts.Length < 2) return;
        var edges = new List<Edge>();
        for (var part = 0; part < _parts.Length; part++)
        {
            var mesh = _parts[part].Mesh;
            for (var index = 0; index < mesh.Polygons.Length; index++)
            {
                ref readonly var polygon = ref mesh.Polygons[index];
                for (var corner = 0; corner < polygon.Count; corner++)
                {
                    if (polygon.Neighbours[corner] != NavigationMesh.None) continue;
                    edges.Add(new Edge(_firsts[part] + (uint)index, part, _parts[part].World(mesh.Corner((uint)index, corner)),
                                       _parts[part].World(mesh.Corner((uint)index, (corner + 1) % polygon.Count))));
                }
            }
        }
        // Edges by the cells of a grid they cross, to look only at those near.
        var cellSize = MathF.Max(settings.EdgeMargin * 8, 2);
        var grid = new Dictionary<(int X, int Z), List<int>>();
        var margin = new Vector3(settings.EdgeMargin);
        for (var index = 0; index < edges.Count; index++)
        {
            var low = Vector3.Min(edges[index].Start, edges[index].End) - margin;
            var high = Vector3.Max(edges[index].Start, edges[index].End) + margin;
            for (var x = (int)MathF.Floor(low.X / cellSize); x <= (int)MathF.Floor(high.X / cellSize); x++)
                for (var z = (int)MathF.Floor(low.Z / cellSize); z <= (int)MathF.Floor(high.Z / cellSize); z++)
                {
                    ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(grid, (x, z), out _);
                    (list ??= []).Add(index);
                }
        }
        var seen = new HashSet<(int, int)>();
        foreach (var list in grid.Values)
            foreach (var first in list)
                foreach (var second in list)
                {
                    if (first == second) continue;
                    var edge = edges[first];
                    var other = edges[second];
                    if (edge.Part == other.Part || !seen.Add((first, second))) continue;
                    if (Overlap(edge, other, settings) is not { } door) continue;
                    made.Add((edge.Id, new NavigationLink(other.Id, door.Start, door.End, NavigationLinkKind.Doorway)));
                }
    }

    /// <summary>The stretch of <paramref name="edge"/> along which <paramref name="other"/> lies, within the margins:
    /// its two ends on the first edge, in its order.</summary>
    private static (Vector3 Start, Vector3 End)? Overlap(Edge edge, Edge other, NavigationMapSettings settings)
    {
        var alongX = edge.End.X - edge.Start.X;
        var alongZ = edge.End.Z - edge.Start.Z;
        var length = MathF.Sqrt(alongX * alongX + alongZ * alongZ);
        if (length < ShortestEdge) return null;
        var unitX = alongX / length;
        var unitZ = alongZ / length;
        // Along the first edge, and off it, for each end of the other.
        Span<float> along = stackalloc float[2];
        for (var end = 0; end < 2; end++)
        {
            var point = end == 0 ? other.Start : other.End;
            var offsetX = point.X - edge.Start.X;
            var offsetZ = point.Z - edge.Start.Z;
            if (MathF.Abs(offsetX * unitZ - offsetZ * unitX) > settings.EdgeMargin) return null;
            along[end] = offsetX * unitX + offsetZ * unitZ;
        }
        var from = MathF.Max(MathF.Min(along[0], along[1]), 0);
        var to = MathF.Min(MathF.Max(along[0], along[1]), length);
        if (to - from < NarrowestDoor) return null;
        var start = Vector3.Lerp(edge.Start, edge.End, from / length);
        var finish = Vector3.Lerp(edge.Start, edge.End, to / length);
        // The two at about the same height.
        var stretch = along[1] - along[0];
        for (var end = 0; end < 2; end++)
        {
            var at = end == 0 ? from : to;
            var point = end == 0 ? start : finish;
            var share = MathF.Abs(stretch) > SmallestOverlap ? (at - along[0]) / stretch : 0;
            var across = Vector3.Lerp(other.Start, other.End, Math.Clamp(share, 0, 1));
            if (MathF.Abs(across.Y - point.Y) > settings.EdgeHeightMargin) return null;
        }
        return (start, finish);
    }

    private void AddJump(NavigationJump jump, NavigationMapSettings settings, List<(uint, NavigationLink)> made)
    {
        if (ClosestPoint(jump.Start) is not { } from || ClosestPoint(jump.End) is not { } to) return;
        if (Vector3.Distance(from.Point, jump.Start) > settings.JumpSearch || Vector3.Distance(to.Point, jump.End) > settings.JumpSearch) return;
        if (from.Id == to.Id) return;
        made.Add((from.Id, new NavigationLink(to.Id, from.Point, to.Point, NavigationLinkKind.Jump, jump.TravelCost, jump.EnterCost, jump.Id)));
        if (jump.Bidirectional)
            made.Add((to.Id, new NavigationLink(from.Id, to.Point, from.Point, NavigationLinkKind.Jump, jump.TravelCost, jump.EnterCost, jump.Id)));
    }

    // ---- Asking ----------------------------------------------------------------------------------

    /// <summary>The point of the map nearest <paramref name="point"/>, in the world: of the polygons straight above or
    /// below it, the nearest in height; else the nearest edge.</summary>
    public (uint Id, Vector3 Point)? ClosestPoint(Vector3 point)
    {
        (uint Id, Vector3 Point)? best = null;
        var bestOver = false;
        var bestDistance = float.PositiveInfinity;
        for (var part = 0; part < _parts.Length; part++)
        {
            ref readonly var placed = ref _parts[part];
            if (placed.Mesh.Closest(placed.Local(point)) is not { } found) continue;
            var world = placed.World(found.Point);
            var distance = found.Over ? MathF.Abs(world.Y - point.Y) : Vector3.Distance(world, point);
            if (bestOver && !found.Over) continue;
            if ((!found.Over || bestOver) && distance >= bestDistance) continue;
            bestOver = found.Over;
            bestDistance = distance;
            best = (_firsts[part] + found.Polygon, world);
        }
        return best;
    }

    /// <summary>The point of polygon <paramref name="id"/> nearest <paramref name="point"/>, in the world.</summary>
    public Vector3 ClosestOnPolygon(uint id, Vector3 point)
    {
        var (part, polygon) = Where(id);
        ref readonly var placed = ref _parts[part];
        return placed.World(placed.Mesh.ClosestOnPolygon(polygon, placed.Local(point)));
    }

    /// <summary>How the corridor came into a polygon: from the start, across its own mesh's edge, or by a link.</summary>
    private readonly record struct Via(int Link)
    {
        public const int Start = -2, Edge = -1;
        public bool IsLink => Link >= 0;
    }

    private struct Node
    {
        public Vector3 Position;
        public float Cost, Total;
        public uint Parent;
        public Via Via;
        public bool Closed;
    }

    /// <summary>The way from <paramref name="start"/> to <paramref name="end"/>, each first moved to the nearest point of
    /// the map, into <paramref name="path"/>.</summary>
    public void FindPath(Vector3 start, Vector3 end, NavigationPath path, NavigationQuery query = default)
    {
        path.Clear();
        if (ClosestPoint(start) is not { } from || ClosestPoint(end) is not { } to) return;
        FindCorridor(from, to, path, query.Blockers.Span, query.Clearance);
        var goal = to.Point;
        if (path.Partial) goal = ClosestOnPolygon(path.Corridor[^1], to.Point);
        PullTight(from.Point, goal, path, query.Blockers.Span, query.Clearance);
    }

    private ref Node Visit(uint id, out bool known)
    {
        known = _stamps[id] == _stamp;
        return ref _nodes[id];
    }

    private void FindCorridor((uint Id, Vector3 Point) from, (uint Id, Vector3 Point) to, NavigationPath path,
                              ReadOnlySpan<NavigationBlocker> blockers, float clearance)
    {
        if (_nodes.Length < PolygonCount)
        {
            _nodes = new Node[PolygonCount];
            _stamps = new uint[PolygonCount];
        }
        if (++_stamp == 0)
        {
            Array.Clear(_stamps);
            _stamp = 1;
        }
        _open.Clear();
        _vias.Clear();
        var startGuess = Vector3.Distance(to.Point, from.Point) * GuessScale;
        _stamps[from.Id] = _stamp;
        _nodes[from.Id] = new Node { Position = from.Point, Total = startGuess, Parent = None, Via = new Via(Via.Start) };
        _open.Enqueue(from.Id, startGuess);
        var best = from.Id;
        var bestGuess = startGuess;
        while (_open.TryDequeue(out var top, out var total))
        {
            ref var node = ref _nodes[top];
            if (node.Closed || total > node.Total) continue;
            node.Closed = true;
            if (top == to.Id)
            {
                best = to.Id;
                break;
            }
            var here = node;
            var (part, local) = Where(top);
            ref readonly var placed = ref _parts[part];
            ref readonly var polygon = ref placed.Mesh.Polygons[local];
            // Its own edges.
            for (var edge = 0; edge < polygon.Count; edge++)
            {
                var neighbour = polygon.Neighbours[edge];
                if (neighbour == NavigationMesh.None) continue;
                var id = _firsts[part] + neighbour;
                if (id == here.Parent) continue;
                if (Narrowed(placed.CornerOf(polygon, edge), placed.CornerOf(polygon, (edge + 1) % polygon.Count), blockers, clearance) is not { } door) continue;
                Consider(top, here, id, Vector3.Lerp(door.Start, door.End, 0.5f), 0, new Via(Via.Edge), to, ref best, ref bestGuess);
            }
            // And the links out of it.
            var first = _linkFirst[top];
            var links = LinksOf(top);
            for (var index = 0; index < links.Length; index++)
            {
                ref readonly var link = ref links[index];
                if (link.Into == here.Parent && link.Kind == NavigationLinkKind.Doorway) continue;
                if (link.Kind == NavigationLinkKind.Doorway)
                {
                    if (Narrowed(link.Start, link.End, blockers, clearance) is not { } door) continue;
                    Consider(top, here, link.Into, Vector3.Lerp(door.Start, door.End, 0.5f), 0, new Via(first + index), to, ref best, ref bestGuess);
                }
                else
                {
                    // To where it starts, then along it at its own cost.
                    var at = here;
                    at.Position = link.Start;
                    at.Cost += Vector3.Distance(link.Start, here.Position);
                    var extra = Vector3.Distance(link.End, link.Start) * (link.TravelCost - 1) + link.EnterCost;
                    Consider(top, at, link.Into, link.End, extra, new Via(first + index), to, ref best, ref bestGuess);
                }
            }
        }
        path.Partial = best != to.Id;
        // Back from the last to the first.
        for (var at = best; at != None; at = _nodes[at].Parent)
        {
            path.Corridor.Add(at);
            _vias.Add(_nodes[at].Via);
        }
        path.Corridor.Reverse();
        _vias.Reverse();
    }

    private void Consider(uint from, in Node here, uint id, Vector3 position, float extra, Via via, (uint Id, Vector3 Point) to,
                          ref uint best, ref float bestGuess)
    {
        var cost = here.Cost + Vector3.Distance(position, here.Position) + extra;
        var guess = 0f;
        if (id == to.Id) cost += Vector3.Distance(to.Point, position);
        else guess = Vector3.Distance(to.Point, position) * GuessScale;
        var total = cost + guess;
        ref var node = ref Visit(id, out var known);
        if (known && total >= node.Total) return;
        _stamps[id] = _stamp;
        node = new Node { Position = position, Cost = cost, Total = total, Parent = from, Via = via };
        _open.Enqueue(id, total);
        if (guess >= bestGuess) return;
        bestGuess = guess;
        best = id;
    }

    /// <summary>The doorway left by what stands in it: the longest stretch of it no blocker is nearer than its radius
    /// and the clearance to. None when nothing wide enough is left.</summary>
    private static (Vector3 Start, Vector3 End)? Narrowed(Vector3 start, Vector3 end, ReadOnlySpan<NavigationBlocker> blockers, float clearance)
    {
        if (blockers.IsEmpty) return (start, end);
        var acrossX = end.X - start.X;
        var acrossZ = end.Z - start.Z;
        var lengthSquared = acrossX * acrossX + acrossZ * acrossZ;
        if (lengthSquared < FlatDoor) return (start, end);
        // The stretches covered, as parts of the doorway from 0 to 1.
        Span<(float From, float To)> covered = stackalloc (float, float)[MostCovers];
        var count = 0;
        var low = MathF.Min(start.Y, end.Y);
        var high = MathF.Max(start.Y, end.Y);
        foreach (var blocker in blockers)
        {
            if (high < blocker.Center.Y - FootSlack || low > blocker.Center.Y + blocker.Height) continue;
            var radius = blocker.Radius + clearance;
            // |start + t across - centre|² = radius², on the ground.
            var offsetX = start.X - blocker.Center.X;
            var offsetZ = start.Z - blocker.Center.Z;
            var linear = 2 * (offsetX * acrossX + offsetZ * acrossZ);
            var constant = offsetX * offsetX + offsetZ * offsetZ - radius * radius;
            var discriminant = linear * linear - 4 * lengthSquared * constant;
            if (discriminant <= 0) continue;
            var root = MathF.Sqrt(discriminant);
            var enters = (-linear - root) / (2 * lengthSquared);
            var leaves = (-linear + root) / (2 * lengthSquared);
            if (leaves <= 0 || enters >= 1) continue;
            if (count == MostCovers) return null;
            covered[count++] = (MathF.Max(enters, 0), MathF.Min(leaves, 1));
        }
        if (count == 0) return (start, end);
        covered[..count].Sort(static (first, second) => first.From.CompareTo(second.From));
        // The widest gap between them.
        (float From, float To) best = (0, 0);
        var reach = 0f;
        foreach (var (from, to) in covered[..count])
        {
            if (from - reach > best.To - best.From) best = (reach, from);
            reach = MathF.Max(reach, to);
        }
        if (1 - reach > best.To - best.From) best = (reach, 1);
        if ((best.To - best.From) * MathF.Sqrt(lengthSquared) < NarrowestDoor) return null;
        return (Vector3.Lerp(start, end, best.From), Vector3.Lerp(start, end, best.To));
    }

    /// <summary>The doorway from one polygon of the corridor into the next, as it was gone through, narrowed by what
    /// stands in it.</summary>
    private (Vector3 Left, Vector3 Right) Doorway(uint from, uint into, Via via, ReadOnlySpan<NavigationBlocker> blockers, float clearance)
    {
        if (via.IsLink)
        {
            ref readonly var link = ref _links[via.Link];
            return Narrowed(link.Start, link.End, blockers, clearance) ?? (link.Start, link.End);
        }
        var (part, local) = Where(from);
        ref readonly var placed = ref _parts[part];
        ref readonly var polygon = ref placed.Mesh.Polygons[local];
        for (var edge = 0; edge < polygon.Count; edge++)
        {
            if (polygon.Neighbours[edge] == NavigationMesh.None || _firsts[part] + polygon.Neighbours[edge] != into) continue;
            var start = placed.CornerOf(polygon, edge);
            var end = placed.CornerOf(polygon, (edge + 1) % polygon.Count);
            return Narrowed(start, end, blockers, clearance) ?? (start, end);
        }
        var nearest = ClosestOnPolygon(into, Corner(from, 0));
        return (nearest, nearest);
    }

    /// <summary>The corridor pulled tight from <paramref name="start"/> to <paramref name="goal"/>, broken at each jump: a
    /// corner wherever the way has to turn round the edge of a doorway, and the two ends of every jump.</summary>
    private void PullTight(Vector3 start, Vector3 goal, NavigationPath path, ReadOnlySpan<NavigationBlocker> blockers, float clearance)
    {
        var corridor = path.Corridor;
        _portals.Clear();
        var from = start;
        Append(path, from, default);
        for (var index = 0; index + 1 < corridor.Count; index++)
        {
            var via = _vias[index + 1];
            if (via.IsLink && _links[via.Link].Kind == NavigationLinkKind.Jump)
            {
                var link = _links[via.Link];
                _portals.Add((link.Start, link.Start));
                Funnel(from, path);
                Append(path, link.Start, new PathMark(PathMarkKind.LinkStart, link.Id));
                Append(path, link.End, new PathMark(PathMarkKind.LinkEnd, link.Id));
                _portals.Clear();
                from = link.End;
                continue;
            }
            _portals.Add(Doorway(corridor[index], corridor[index + 1], via, blockers, clearance));
        }
        _portals.Add((goal, goal));
        Funnel(from, path);
    }

    /// <summary>Twice the signed area on the ground, as the funnel turns: positive when <paramref name="third"/> is to
    /// the right of the first two, walking from the first to the second.</summary>
    private static float Turn(Vector3 first, Vector3 second, Vector3 third)
    {
        var alongX = second.X - first.X;
        var alongZ = second.Z - first.Z;
        var towardX = third.X - first.X;
        var towardZ = third.Z - first.Z;
        return towardX * alongZ - alongX * towardZ;
    }

    private static bool Same(Vector3 first, Vector3 second) => Vector3.DistanceSquared(first, second) < SameSpot * SameSpot;

    /// <summary>The corners from <paramref name="start"/> through the portals, the last of which is the end, a
    /// point.</summary>
    private void Funnel(Vector3 start, NavigationPath path)
    {
        var portals = CollectionsMarshal.AsSpan(_portals);
        Vector3 apex = start, left = start, right = start;
        int apexIndex = 0, leftIndex = 0, rightIndex = 0;
        for (var index = 0; index < portals.Length; index++)
        {
            var (portalLeft, portalRight) = portals[index];
            // The right side of the funnel, narrowed.
            if (Turn(apex, right, portalRight) <= 0)
            {
                if (Same(apex, right) || Turn(apex, left, portalRight) > 0)
                {
                    right = portalRight;
                    rightIndex = index;
                }
                else
                {
                    // Past the left side: the left side's corner is turned round.
                    apex = left;
                    apexIndex = leftIndex;
                    Append(path, apex, default);
                    left = right = apex;
                    leftIndex = rightIndex = apexIndex;
                    index = apexIndex;
                    continue;
                }
            }
            // And the left.
            if (Turn(apex, left, portalLeft) >= 0)
            {
                if (Same(apex, left) || Turn(apex, right, portalLeft) < 0)
                {
                    left = portalLeft;
                    leftIndex = index;
                }
                else
                {
                    apex = right;
                    apexIndex = rightIndex;
                    Append(path, apex, default);
                    left = right = apex;
                    leftIndex = rightIndex = apexIndex;
                    index = apexIndex;
                }
            }
        }
        if (portals.Length > 0) Append(path, portals[^1].Left, default);
    }

    private static void Append(NavigationPath path, Vector3 point, PathMark mark)
    {
        if (path.Points.Count > 0 && Same(path.Points[^1], point))
        {
            // A jump's mark wins over a corner's in the same place.
            if (mark.Kind != PathMarkKind.Corner) path.Marks[^1] = mark;
            return;
        }
        path.Points.Add(point);
        path.Marks.Add(mark);
    }
}
