// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Csg;

/// <summary>A run of a <see cref="SolidMesh"/>'s triangles drawn with one material.</summary>
public readonly record struct SolidSurface(int Material, int FirstIndex, int IndexCount);

/// <summary>A solid's faces as triangles: corners that are alike are one vertex, each material's triangles are together,
/// and a picture lies flat on every face, a metre to its width.</summary>
public sealed record SolidMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, uint[] Indices, SolidSurface[] Surfaces);

public sealed partial class Solid
{
    /// <summary>This solid as triangles that meet corner to corner, with no hair of a gap between any two.</summary>
    public SolidMesh ToMesh() => new SolidMesher(this).Make();
}

/// <summary>Turns a solid into triangles. A cut may go through one face and not the one beside it; the corner it made is
/// put into the other's edge too, as light would show through where a triangle's corner only touches another's
/// side. And where two planes all but lie in one another, rounding may leave a sliver open; it is closed.</summary>
internal sealed class SolidMesher(Solid solid)
{
    /// <summary>The boxes corners are looked up in, a side. Far larger than <see cref="Solid.OnPlane"/>, so that a corner
    /// is seldom near two of them.</summary>
    private const double BoxSide = 64 * Solid.OnPlane;

    /// <summary>What makes two corners one vertex.</summary>
    private readonly record struct VertexKey(int Point, Vector3 Normal, int Axis);

    private readonly List<Point> _points = [];
    private readonly Dictionary<(long, long, long), int> _firstInBox = [];
    /// <summary>The next point in the same box; -1 for the last.</summary>
    private readonly List<int> _nextInBox = [];

    private readonly List<Vector3> _positions = [], _normals = [];
    private readonly List<Vector2> _uvs = [];
    private readonly List<uint> _indices = [];
    private readonly Dictionary<VertexKey, uint> _vertices = [];

    public SolidMesh Make()
    {
        var pointOf = new int[solid.Corners.Length];
        for (var corner = 0; corner < pointOf.Length; corner++) pointOf[corner] = PointAt(solid.Corners[corner].Place);
        var (inEdge, slivers) = MendEdges(pointOf);

        // The faces by their material, each material's in the order they were made.
        var order = Enumerable.Range(0, solid.Faces.Length).OrderBy(face => solid.Faces[face].Material);
        var surfaces = new List<SolidSurface>();
        var round = new List<(int Point, Vector3 Normal)>();
        foreach (var faceAt in order)
        {
            var face = solid.Faces[faceAt];
            var corners = solid.CornersOf(face);
            round.Clear();
            var grown = false;
            for (var at = 0; at < corners.Length; at++)
            {
                var next = at + 1 == corners.Length ? 0 : at + 1;
                var (from, to) = (pointOf[face.First + at], pointOf[face.First + next]);
                if (from == to) continue;
                round.Add((from, LitWay(corners[at].Normal, face.Plane)));
                if (!inEdge.TryGetValue((from, to), out var inside)) continue;
                grown = true;
                foreach (var (share, point) in inside)
                    round.Add((point, LitWay(Vector3.Lerp(corners[at].Normal, corners[next].Normal, (float)share), face.Plane)));
            }
            var first = _indices.Count;
            AddFan(CollectionsMarshal.AsSpan(round), face.Plane, fromMiddle: grown);
            foreach (var sliver in slivers[faceAt])
                AddFan(Array.ConvertAll(sliver, point => (point, face.Plane.Normal.ToVector3())), face.Plane, fromMiddle: false);
            var added = _indices.Count - first;
            if (added == 0) continue;
            if (surfaces.Count > 0 && surfaces[^1].Material == face.Material) surfaces[^1] = surfaces[^1] with { IndexCount = surfaces[^1].IndexCount + added };
            else surfaces.Add(new SolidSurface(face.Material, first, added));
        }
        return new SolidMesh([.. _positions], [.. _normals], [.. _uvs], [.. _indices], [.. surfaces]);
    }

    /// <summary>A convex polygon as a fan of triangles from its first corner; from its middle where corners were put into
    /// its edges, as a fan from a corner would have triangles of no area along such an edge.</summary>
    private void AddFan(ReadOnlySpan<(int Point, Vector3 Normal)> round, in Plane plane, bool fromMiddle)
    {
        if (round.Length < 3) return;
        var axis = AxisOf(plane.Normal);
        if (fromMiddle)
        {
            Point place = default;
            var normal = Vector3.Zero;
            foreach (var (point, lit) in round) (place, normal) = (place + _points[point], normal + lit);
            _points.Add(place * (1.0 / round.Length));
            var middle = VertexAt(_points.Count - 1, LitWay(normal, plane), axis);
            for (var at = 0; at < round.Length; at++)
            {
                var next = round[at + 1 == round.Length ? 0 : at + 1];
                AddTriangle(middle, VertexAt(round[at].Point, round[at].Normal, axis), VertexAt(next.Point, next.Normal, axis));
            }
            return;
        }
        var start = VertexAt(round[0].Point, round[0].Normal, axis);
        for (var at = 1; at + 1 < round.Length; at++)
            AddTriangle(start, VertexAt(round[at].Point, round[at].Normal, axis), VertexAt(round[at + 1].Point, round[at + 1].Normal, axis));
    }

    private void AddTriangle(uint a, uint b, uint c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    /// <summary>The way a corner is lit, as a unit; the face's own way where the corner's looks behind it.</summary>
    private static Vector3 LitWay(Vector3 normal, in Plane plane)
    {
        var flat = plane.Normal.ToVector3();
        return Vector3.Dot(normal, flat) > 0 ? Vector3.Normalize(normal) : flat;
    }

    private uint VertexAt(int point, Vector3 normal, int axis)
    {
        ref var vertex = ref CollectionsMarshal.GetValueRefOrAddDefault(_vertices, new VertexKey(point, normal, axis), out var known);
        if (known) return vertex;
        vertex = (uint)_positions.Count;
        var position = _points[point].ToVector3();
        _positions.Add(position);
        _normals.Add(normal);
        _uvs.Add(OnPicture(position, axis));
        return vertex;
    }

    /// <summary>The way a face looks most: 0 right, 1 left, 2 up, 3 down, 4 to the front, 5 to the back.</summary>
    private static int AxisOf(Point way)
    {
        var (x, y, z) = (Math.Abs(way.X), Math.Abs(way.Y), Math.Abs(way.Z));
        if (y >= x && y >= z) return way.Y > 0 ? 2 : 3;
        return x >= z ? way.X > 0 ? 0 : 1 : way.Z > 0 ? 4 : 5;
    }

    /// <summary>Where on its picture a point of a face is: the point seen along the axis the face looks most to. So a
    /// picture is as big on every face, upright on the sides, and nowhere mirrored.</summary>
    private static Vector2 OnPicture(Vector3 at, int axis) => axis switch
    {
        0 => new(-at.Z, -at.Y),
        1 => new(at.Z, -at.Y),
        2 => new(at.X, at.Z),
        3 => new(at.X, -at.Z),
        4 => new(at.X, -at.Y),
        _ => new(-at.X, -at.Y),
    };

    /// <summary>The number of the point at <paramref name="place"/>: one already met as good as there, or a new
    /// one.</summary>
    private int PointAt(Point place)
    {
        static long Box(double at) => (long)Math.Floor(at / BoxSide);
        const double near = Solid.OnPlane;
        for (var x = Box(place.X - near); x <= Box(place.X + near); x++)
            for (var y = Box(place.Y - near); y <= Box(place.Y + near); y++)
                for (var z = Box(place.Z - near); z <= Box(place.Z + near); z++)
                    for (var known = _firstInBox.GetValueOrDefault((x, y, z), -1); known >= 0; known = _nextInBox[known])
                        if ((_points[known] - place).Length <= near) return known;
        var point = _points.Count;
        _points.Add(place);
        ref var first = ref CollectionsMarshal.GetValueRefOrAddDefault(_firstInBox, (Box(place.X), Box(place.Y), Box(place.Z)), out var held);
        _nextInBox.Add(held ? first : -1);
        first = point;
        return point;
    }

    /// <summary>What makes the surface whole: for each edge that others' corners lie inside, those corners, by how far
    /// along it they are; and the slivers still open after that, each a loop of points, by the face they go with.</summary>
    private (Dictionary<(int From, int To), List<(double Share, int Point)>> Inside, ILookup<int, int[]> Slivers) MendEdges(int[] pointOf)
    {
        // In a whole surface each edge is gone along as often one way as the other.
        var edges = new Dictionary<(int From, int To), (int Times, int Face)>();
        for (var faceAt = 0; faceAt < solid.Faces.Length; faceAt++)
        {
            var face = solid.Faces[faceAt];
            for (var at = 0; at < face.Count; at++)
            {
                var (from, to) = (pointOf[face.First + at], pointOf[face.First + (at + 1 == face.Count ? 0 : at + 1)]);
                if (from == to) continue;
                ref var edge = ref CollectionsMarshal.GetValueRefOrAddDefault(edges, (from, to), out _);
                edge = (edge.Times + 1, faceAt);
            }
        }
        var open = edges.Where(edge => edges.GetValueOrDefault((edge.Key.To, edge.Key.From)).Times != edge.Value.Times).ToArray();
        var inside = PointsInside(open);

        var parts = new Dictionary<(int From, int To), (int Times, int Face)>();
        foreach (var (edge, (times, face)) in open)
        {
            var from = edge.From;
            foreach (var (_, point) in inside.GetValueOrDefault(edge) ?? [])
            {
                AddPart(from, point);
                from = point;
            }
            AddPart(from, edge.To);

            void AddPart(int start, int end)
            {
                // Gone along the other way already, the two cancel out.
                ref var back = ref CollectionsMarshal.GetValueRefOrNullRef(parts, (end, start));
                var left = times;
                if (!Unsafe.IsNullRef(ref back)) (back.Times, left) = (back.Times - Math.Min(back.Times, times), times - Math.Min(back.Times, times));
                if (left == 0) return;
                ref var part = ref CollectionsMarshal.GetValueRefOrAddDefault(parts, (start, end), out _);
                part = (part.Times + left, face);
            }
        }
        return (inside, SliversOf(parts).ToLookup(sliver => sliver.Face, sliver => sliver.Loop));
    }

    /// <summary>The loops the open edges make, each gone round so that a face there closes them.</summary>
    private static List<(int Face, int[] Loop)> SliversOf(Dictionary<(int From, int To), (int Times, int Face)> parts)
    {
        var before = new Dictionary<int, Stack<(int Point, int Face)>>();
        foreach (var ((from, to), (times, face)) in parts)
            for (var time = 0; time < times; time++)
            {
                if (!before.TryGetValue(to, out var points)) before[to] = points = new Stack<(int, int)>();
                points.Push((from, face));
            }
        var slivers = new List<(int, int[])>();
        foreach (var (start, points) in before)
            while (points.Count > 0)
            {
                var loop = new List<int>();
                var (at, face) = (start, 0);
                do
                {
                    loop.Add(at);
                    (at, face) = before[at].Pop();
                }
                while (at != start);
                slivers.Add((face, [.. loop]));
            }
        return slivers;
    }

    /// <summary>The corners inside each of the open edges. One is always a corner of another open edge.</summary>
    private Dictionary<(int From, int To), List<(double Share, int Point)>> PointsInside(KeyValuePair<(int From, int To), (int Times, int Face)>[] open)
    {
        // The corners from left to right, so that an edge looks only at those beside it.
        var ends = open.SelectMany(edge => new[] { edge.Key.From, edge.Key.To }).Distinct().OrderBy(point => _points[point].X).ToArray();
        var across = Array.ConvertAll(ends, point => _points[point].X);
        var found = new Dictionary<(int, int), List<(double, int)>>();
        foreach (var (edge, _) in open)
        {
            var (from, to) = (_points[edge.From], _points[edge.To]);
            var along = to - from;
            var lengthSquared = Point.Dot(along, along);
            var first = Array.BinarySearch(across, Math.Min(from.X, to.X) - Solid.OnPlane);
            var last = Math.Max(from.X, to.X) + Solid.OnPlane;
            List<(double Share, int Point)>? inside = null;
            for (var at = first < 0 ? ~first : first; at < ends.Length && across[at] <= last; at++)
            {
                if (ends[at] == edge.From || ends[at] == edge.To) continue;
                var away = _points[ends[at]] - from;
                var share = Point.Dot(away, along) / lengthSquared;
                if (share is > 0 and < 1 && (away - along * share).Length <= Solid.OnPlane) (inside ??= []).Add((share, ends[at]));
            }
            if (inside is null) continue;
            inside.Sort();
            found.Add(edge, inside);
        }
        return found;
    }
}
