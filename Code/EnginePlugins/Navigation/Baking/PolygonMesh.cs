// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>A corner on the grid: cells across and deep, steps up.</summary>
internal readonly record struct GridVertex(int X, int Y, int Z);

/// <summary>The outlines made polygons: each cut into triangles by its ears, the triangles joined into convex polygons
/// of up to six corners, corners shared where outlines meet, and each polygon told which is across each of its
/// edges.</summary>
internal sealed class PolygonMesh
{
    public const int MaxVertices = NavigationMesh.MaxVertices;
    public const uint None = uint.MaxValue;
    /// <summary>Corners in the same place on the ground and this many steps apart are one.</summary>
    private const int WeldSteps = 2;
    /// <summary>A corner that can be cut off as an ear.</summary>
    private const uint Removable = 0x8000_0000;
    private const uint IndexMask = 0x0fff_ffff;

    public readonly List<GridVertex> Vertices = [];
    public readonly List<NavigationPolygon> Polygons = [];
    /// <summary>Outlines that would not be cut into triangles whole.</summary>
    public int BadOutlines;

    private readonly Dictionary<(int X, int Z), int> _firstAt = [];
    private readonly List<int> _nextAt = [];

    public static PolygonMesh Build(List<Contour> outlines)
    {
        var mesh = new PolygonMesh();
        var indices = new List<uint>();
        var triangles = new List<(int First, int Second, int Third)>();
        var polygons = new List<NavigationPolygon>();
        var shared = new List<uint>();
        foreach (var outline in outlines)
        {
            var points = outline.Points;
            if (points.Length < 3) continue;
            indices.Clear();
            for (var index = 0; index < points.Length; index++) indices.Add((uint)index);
            triangles.Clear();
            if (!Triangulate(points, CollectionsMarshal.AsSpan(indices), triangles)) mesh.BadOutlines++;
            // The outline's corners, shared with any other's in the same place.
            shared.Clear();
            foreach (var point in points) shared.Add(mesh.Weld(new GridVertex(point.X, point.Y, point.Z)));
            polygons.Clear();
            foreach (var (first, second, third) in triangles)
            {
                if (first == second || first == third || second == third) continue;
                var polygon = NavigationPolygon.Empty(outline.Area);
                polygon.Corners[0] = shared[first];
                polygon.Corners[1] = shared[second];
                polygon.Corners[2] = shared[third];
                polygon.Count = 3;
                polygons.Add(polygon);
            }
            mesh.JoinConvex(polygons);
            mesh.Polygons.AddRange(polygons);
        }
        Connect(CollectionsMarshal.AsSpan(mesh.Polygons));
        return mesh;
    }

    /// <summary>How well two polygons join: the squared length of their shared edge, nought for two that do not, and
    /// which edge of each it is.</summary>
    private readonly record struct Join(long Length, sbyte FirstEdge, sbyte SecondEdge);

    /// <summary>Each pair's join, by the outline's first count of polygons: a pair is scored again only when one of the
    /// two changed.</summary>
    private Join[] _joins = [];

    /// <summary>The two whose shared edge is longest, joined while the join is convex and small enough: the first such
    /// pair in order wins a tie.</summary>
    private void JoinConvex(List<NavigationPolygon> polygons)
    {
        var stride = polygons.Count;
        if (stride < 2) return;
        if (_joins.Length < stride * stride) _joins = new Join[stride * stride];
        var all = CollectionsMarshal.AsSpan(polygons);
        for (var first = 0; first < all.Length - 1; first++)
            for (var second = first + 1; second < all.Length; second++) _joins[first * stride + second] = Score(all[first], all[second]);
        while (polygons.Count > 1)
        {
            all = CollectionsMarshal.AsSpan(polygons);
            long best = 0;
            int bestFirst = 0, bestSecond = 0;
            for (var first = 0; first < all.Length - 1; first++)
            {
                var row = _joins.AsSpan(first * stride, all.Length);
                for (var second = first + 1; second < row.Length; second++)
                {
                    if (row[second].Length <= best) continue;
                    best = row[second].Length;
                    bestFirst = first;
                    bestSecond = second;
                }
            }
            if (best == 0) break;
            var join = _joins[bestFirst * stride + bestSecond];
            all[bestFirst] = Merged(all[bestFirst], all[bestSecond], join.FirstEdge, join.SecondEdge);
            all[bestSecond] = all[^1];
            polygons.RemoveAt(polygons.Count - 1);
            all = CollectionsMarshal.AsSpan(polygons);
            // Only the pairs of the joined polygon and of the one moved into the gap are new.
            Rescore(all, bestFirst, stride);
            if (bestSecond < all.Length) Rescore(all, bestSecond, stride);
        }
    }

    private void Rescore(ReadOnlySpan<NavigationPolygon> all, int changed, int stride)
    {
        for (var other = 0; other < all.Length; other++)
        {
            if (other == changed) continue;
            var (first, second) = other < changed ? (other, changed) : (changed, other);
            _joins[first * stride + second] = Score(all[first], all[second]);
        }
    }

    private Join Score(in NavigationPolygon first, in NavigationPolygon second) =>
        MergeValue(first, second, out var length, out var firstEdge, out var secondEdge) ? new Join(length, (sbyte)firstEdge, (sbyte)secondEdge) : default;

    /// <summary>Corners in the same place (the same cell corner, within two steps of height) made one.</summary>
    private uint Weld(GridVertex vertex)
    {
        ref var first = ref CollectionsMarshal.GetValueRefOrAddDefault(_firstAt, (vertex.X, vertex.Z), out var known);
        if (known)
            for (var at = first; at >= 0; at = _nextAt[at])
                if (Math.Abs(Vertices[at].Y - vertex.Y) <= WeldSteps) return (uint)at;
        var index = Vertices.Count;
        Vertices.Add(vertex);
        _nextAt.Add(known ? first : -1);
        first = index;
        return (uint)index;
    }

    /// <summary>Whether two polygons share an edge and would make one convex polygon of no more than six corners: how
    /// long the edge is, squared.</summary>
    private bool MergeValue(in NavigationPolygon first, in NavigationPolygon second, out long length, out int firstEdge, out int secondEdge)
    {
        length = 0;
        firstEdge = secondEdge = -1;
        int firstCount = first.Count, secondCount = second.Count;
        if (firstCount + secondCount - 2 > MaxVertices) return false;
        for (var edge = 0; edge < firstCount && firstEdge < 0; edge++)
        {
            var start = first.Corners[edge];
            var end = first.Corners[edge + 1 == firstCount ? 0 : edge + 1];
            for (var other = 0; other < secondCount; other++)
            {
                var otherStart = second.Corners[other];
                if (otherStart != start && otherStart != end) continue;
                var otherEnd = second.Corners[other + 1 == secondCount ? 0 : other + 1];
                if ((otherStart != start || otherEnd != end) && (otherStart != end || otherEnd != start)) continue;
                firstEdge = edge;
                secondEdge = other;
                break;
            }
        }
        if (firstEdge < 0) return false;
        // Convex where the two meet, at both ends of the edge.
        var vertices = CollectionsMarshal.AsSpan(Vertices);
        if (!LeftOf(vertices[(int)first.Corners[(firstEdge + firstCount - 1) % firstCount]], vertices[(int)first.Corners[firstEdge]],
                    vertices[(int)second.Corners[(secondEdge + 2) % secondCount]])) return false;
        if (!LeftOf(vertices[(int)second.Corners[(secondEdge + secondCount - 1) % secondCount]], vertices[(int)second.Corners[secondEdge]],
                    vertices[(int)first.Corners[(firstEdge + 2) % firstCount]])) return false;
        var from = vertices[(int)first.Corners[firstEdge]];
        var to = vertices[(int)first.Corners[(firstEdge + 1) % firstCount]];
        long acrossX = from.X - to.X, acrossZ = from.Z - to.Z;
        length = acrossX * acrossX + acrossZ * acrossZ;
        return true;
    }

    private static bool LeftOf(GridVertex first, GridVertex second, GridVertex third) =>
        (long)(second.X - first.X) * (third.Z - first.Z) - (long)(third.X - first.X) * (second.Z - first.Z) < 0;

    private static NavigationPolygon Merged(in NavigationPolygon first, in NavigationPolygon second, int firstEdge, int secondEdge)
    {
        int firstCount = first.Count, secondCount = second.Count;
        var merged = NavigationPolygon.Empty(first.Area);
        var count = 0;
        for (var corner = 0; corner < firstCount - 1; corner++) merged.Corners[count++] = first.Corners[(firstEdge + 1 + corner) % firstCount];
        for (var corner = 0; corner < secondCount - 1; corner++) merged.Corners[count++] = second.Corners[(secondEdge + 1 + corner) % secondCount];
        merged.Count = (byte)count;
        return merged;
    }

    /// <summary>Tells each polygon which polygon is across each of its edges: two that share an edge go along it
    /// opposite ways.</summary>
    public static void Connect(Span<NavigationPolygon> polygons)
    {
        var edges = new Dictionary<(uint Start, uint End), (int Polygon, int Edge)>();
        for (var index = 0; index < polygons.Length; index++)
        {
            ref readonly var polygon = ref polygons[index];
            for (var edge = 0; edge < polygon.Count; edge++)
                edges[(polygon.Corners[edge], polygon.Corners[(edge + 1) % polygon.Count])] = (index, edge);
        }
        for (var index = 0; index < polygons.Length; index++)
        {
            ref var polygon = ref polygons[index];
            for (var edge = 0; edge < polygon.Count; edge++)
            {
                var start = polygon.Corners[edge];
                var end = polygon.Corners[(edge + 1) % polygon.Count];
                if (!edges.TryGetValue((end, start), out var other) || other.Polygon == index) continue;
                polygon.Neighbours[edge] = (uint)other.Polygon;
            }
        }
    }

    // ---- Ears ------------------------------------------------------------------------------------

    /// <summary>Cuts a simple outline into triangles, each time the ear whose cut is shortest; false when the outline
    /// crosses itself and some of it is left.</summary>
    private static bool Triangulate(ContourPoint[] points, Span<uint> indices, List<(int, int, int)> output)
    {
        var count = indices.Length;
        for (var corner = 0; corner < count; corner++)
        {
            var next = Next(corner, count);
            if (Diagonal(corner, Next(next, count), count, points, indices, loose: false)) indices[next] |= Removable;
        }
        while (count > 3)
        {
            long shortest = -1;
            var chosen = -1;
            for (var corner = 0; corner < count; corner++)
            {
                var next = Next(corner, count);
                if ((indices[next] & Removable) == 0) continue;
                var length = LengthSquared(points[indices[corner] & IndexMask], points[indices[Next(next, count)] & IndexMask]);
                if (shortest >= 0 && length >= shortest) continue;
                shortest = length;
                chosen = corner;
            }
            if (chosen < 0)
            {
                // Overlapping edges, as a simplified outline can have: tried again a little looser.
                for (var corner = 0; corner < count; corner++)
                {
                    var next = Next(corner, count);
                    var after = Next(next, count);
                    if (!Diagonal(corner, after, count, points, indices, loose: true)) continue;
                    var length = LengthSquared(points[indices[corner] & IndexMask], points[indices[after] & IndexMask]);
                    if (shortest >= 0 && length >= shortest) continue;
                    shortest = length;
                    chosen = corner;
                }
                if (chosen < 0) return false;
            }
            var ear = Next(chosen, count);
            output.Add(((int)(indices[chosen] & IndexMask), (int)(indices[ear] & IndexMask), (int)(indices[Next(ear, count)] & IndexMask)));
            // The ear's corner gone.
            count--;
            for (var corner = ear; corner < count; corner++) indices[corner] = indices[corner + 1];
            if (ear >= count) ear = 0;
            var before = Previous(ear, count);
            if (Diagonal(Previous(before, count), ear, count, points, indices, loose: false)) indices[before] |= Removable;
            else indices[before] &= IndexMask;
            if (Diagonal(before, Next(ear, count), count, points, indices, loose: false)) indices[ear] |= Removable;
            else indices[ear] &= IndexMask;
        }
        output.Add(((int)(indices[0] & IndexMask), (int)(indices[1] & IndexMask), (int)(indices[2] & IndexMask)));
        return true;
    }

    private static int Next(int index, int count) => index + 1 < count ? index + 1 : 0;

    private static int Previous(int index, int count) => index >= 1 ? index - 1 : count - 1;

    private static long LengthSquared(ContourPoint first, ContourPoint second)
    {
        long acrossX = second.X - first.X, acrossZ = second.Z - first.Z;
        return acrossX * acrossX + acrossZ * acrossZ;
    }

    private static long Area2(ContourPoint first, ContourPoint second, ContourPoint third) =>
        (long)(second.X - first.X) * (third.Z - first.Z) - (long)(third.X - first.X) * (second.Z - first.Z);

    private static bool Left(ContourPoint first, ContourPoint second, ContourPoint third) => Area2(first, second, third) < 0;

    private static bool LeftOn(ContourPoint first, ContourPoint second, ContourPoint third) => Area2(first, second, third) <= 0;

    private static bool Collinear(ContourPoint first, ContourPoint second, ContourPoint third) => Area2(first, second, third) == 0;

    private static bool IntersectProper(ContourPoint first, ContourPoint second, ContourPoint third, ContourPoint fourth)
    {
        if (Collinear(first, second, third) || Collinear(first, second, fourth) || Collinear(third, fourth, first) || Collinear(third, fourth, second))
            return false;
        return Left(first, second, third) != Left(first, second, fourth) && Left(third, fourth, first) != Left(third, fourth, second);
    }

    private static bool Between(ContourPoint first, ContourPoint second, ContourPoint third)
    {
        if (!Collinear(first, second, third)) return false;
        if (first.X != second.X) return (first.X <= third.X && third.X <= second.X) || (first.X >= third.X && third.X >= second.X);
        return (first.Z <= third.Z && third.Z <= second.Z) || (first.Z >= third.Z && third.Z >= second.Z);
    }

    private static bool Intersect(ContourPoint first, ContourPoint second, ContourPoint third, ContourPoint fourth) =>
        IntersectProper(first, second, third, fourth) || Between(first, second, third) || Between(first, second, fourth)
        || Between(third, fourth, first) || Between(third, fourth, second);

    private static bool SameSpot(ContourPoint first, ContourPoint second) => first.X == second.X && first.Z == second.Z;

    /// <summary>Whether the cut from <paramref name="from"/> to <paramref name="to"/> crosses no edge of the outline but
    /// those at its ends.</summary>
    private static bool CrossesNothing(int from, int to, int count, ContourPoint[] points, Span<uint> indices, bool loose)
    {
        var start = points[indices[from] & IndexMask];
        var end = points[indices[to] & IndexMask];
        for (var edge = 0; edge < count; edge++)
        {
            var next = Next(edge, count);
            if (edge == from || next == from || edge == to || next == to) continue;
            var edgeStart = points[indices[edge] & IndexMask];
            var edgeEnd = points[indices[next] & IndexMask];
            if (SameSpot(start, edgeStart) || SameSpot(end, edgeStart) || SameSpot(start, edgeEnd) || SameSpot(end, edgeEnd)) continue;
            if (loose ? IntersectProper(start, end, edgeStart, edgeEnd) : Intersect(start, end, edgeStart, edgeEnd)) return false;
        }
        return true;
    }

    /// <summary>Whether the cut from <paramref name="from"/> to <paramref name="to"/> leaves its corner inwards.</summary>
    private static bool InCone(int from, int to, int count, ContourPoint[] points, Span<uint> indices, bool loose)
    {
        var corner = points[indices[from] & IndexMask];
        var target = points[indices[to] & IndexMask];
        var after = points[indices[Next(from, count)] & IndexMask];
        var before = points[indices[Previous(from, count)] & IndexMask];
        if (LeftOn(before, corner, after))
            return loose ? LeftOn(corner, target, before) && LeftOn(target, corner, after) : Left(corner, target, before) && Left(target, corner, after);
        return !(LeftOn(corner, target, after) && LeftOn(target, corner, before));
    }

    private static bool Diagonal(int from, int to, int count, ContourPoint[] points, Span<uint> indices, bool loose) =>
        InCone(from, to, count, points, indices, loose) && CrossesNothing(from, to, count, points, indices, loose);
}
