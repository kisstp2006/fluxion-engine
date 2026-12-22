// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Csg;

public sealed partial class Solid
{
    public const int LeastSides = 3, LeastRings = 2;

    /// <summary>A box this big about its middle, moved by <paramref name="place"/>.</summary>
    public static Solid Box(Vector3 size, in Matrix4x4 place, int material = 0)
    {
        // A corner by its bits: 1 is the right, 2 the top, 4 the front.
        ReadOnlySpan<byte> sides = [0, 4, 6, 2, 1, 3, 7, 5, 0, 1, 5, 4, 2, 6, 7, 3, 0, 2, 3, 1, 4, 5, 7, 6];
        ReadOnlySpan<Vector3> ways = [-Vector3.UnitX, Vector3.UnitX, -Vector3.UnitY, Vector3.UnitY, -Vector3.UnitZ, Vector3.UnitZ];
        const int cornersASide = 4;
        var building = new Building(place, material);
        Span<Corner> corners = stackalloc Corner[cornersASide];
        for (var side = 0; side < ways.Length; side++)
        {
            for (var at = 0; at < cornersASide; at++)
            {
                var bits = sides[side * cornersASide + at];
                var place3 = new Vector3((bits & 1) != 0 ? 0.5f : -0.5f, (bits & 2) != 0 ? 0.5f : -0.5f, (bits & 4) != 0 ? 0.5f : -0.5f) * size;
                corners[at] = new Corner(Point.Of(place3), ways[side]);
            }
            building.Add(corners);
        }
        return building.Finish();
    }

    /// <summary>A cylinder standing along y about its middle, with this many flat sides, lit as if round where
    /// <paramref name="smooth"/>.</summary>
    public static Solid Cylinder(float radius, float height, int sides, bool smooth, in Matrix4x4 place, int material = 0)
    {
        sides = Math.Max(sides, LeastSides);
        var building = new Building(place, material);
        var half = height / 2.0;
        var (top, bottom) = (new Corner[sides], new Corner[sides]);
        for (var side = 0; side < sides; side++)
        {
            var (from, to) = (OnBall(side, sides, 1, 2), OnBall(side + 1, sides, 1, 2));
            // Without a way of its own a corner is lit the way its face looks.
            var (lit, litNext) = smooth ? (from.ToVector3(), to.ToVector3()) : default;
            var (low, high) = (new Point(0, -half, 0), new Point(0, half, 0));
            building.Add([new(from * radius + low, lit), new(to * radius + low, litNext), new(to * radius + high, litNext), new(from * radius + high, lit)]);
            top[side] = new Corner(from * radius + high, Vector3.UnitY);
            bottom[sides - 1 - side] = new Corner(from * radius + low, -Vector3.UnitY);
        }
        building.Add(top);
        building.Add(bottom);
        return building.Finish();
    }

    /// <summary>A ball with this many faces round it and bands from pole to pole.</summary>
    public static Solid Sphere(float radius, int sides, int rings, bool smooth, in Matrix4x4 place, int material = 0)
    {
        (sides, rings) = (Math.Max(sides, LeastSides), Math.Max(rings, LeastRings));
        var building = new Building(place, material);
        var ways = new List<Point>();
        for (var side = 0; side < sides; side++)
            for (var ring = 0; ring < rings; ring++)
            {
                // Down one side, across, and back up. At a pole two corners are one, and the face a triangle.
                ways.Clear();
                ways.Add(OnBall(side, sides, ring, rings));
                ways.Add(OnBall(side, sides, ring + 1, rings));
                if (ring + 1 < rings) ways.Add(OnBall(side + 1, sides, ring + 1, rings));
                if (ring > 0) ways.Add(OnBall(side + 1, sides, ring, rings));
                building.Add(ways.ConvertAll(way => new Corner(way * radius, smooth ? way.ToVector3() : default)).ToArray());
            }
        return building.Finish();
    }

    /// <summary>The way from a ball's middle to its surface, this far round it and down it.</summary>
    private static Point OnBall(int side, int sides, int ring, int rings)
    {
        // The last side ends exactly where the first began.
        var (sinRound, cosRound) = Math.SinCos(side % sides * Math.Tau / sides);
        var (sinDown, cosDown) = Math.SinCos(ring * Math.PI / rings);
        return new Point(cosRound * sinDown, cosDown, -sinRound * sinDown);
    }

    /// <summary>An outline drawn out along y, this high about its middle. Each point of the outline is a corner seen from
    /// above, its x and z, in order round it either way. Fewer than three corners, or no area, make nothing.</summary>
    public static Solid Prism(ReadOnlySpan<Vector2> outline, float height, in Matrix4x4 place, int material = 0)
    {
        var points = new List<Vector2>(outline.Length);
        foreach (var point in outline)
            if (points.Count == 0 || Vector2.Distance(point, points[^1]) > OnPlane) points.Add(point);
        while (points.Count > 1 && Vector2.Distance(points[0], points[^1]) <= OnPlane) points.RemoveAt(points.Count - 1);
        if (points.Count < LeastSides) return Empty;

        var twiceArea = 0.0;
        for (var at = 0; at < points.Count; at++) twiceArea += Turn(default, points[at], points[(at + 1) % points.Count]);
        if (!(Math.Abs(twiceArea) > LeastArea)) return Empty;
        if (twiceArea < 0) points.Reverse();

        var building = new Building(place, material);
        var half = height / 2.0;
        Corner At(Vector2 point, double y, Vector3 normal) => new(new Point(point.X, y, point.Y), normal);
        foreach (var (a, b, c) in Triangles(CollectionsMarshal.AsSpan(points)))
        {
            building.Add([At(a, -half, -Vector3.UnitY), At(b, -half, -Vector3.UnitY), At(c, -half, -Vector3.UnitY)]);
            building.Add([At(c, half, Vector3.UnitY), At(b, half, Vector3.UnitY), At(a, half, Vector3.UnitY)]);
        }
        for (var at = 0; at < points.Count; at++)
        {
            var (from, to) = (points[at], points[(at + 1) % points.Count]);
            var way = Vector3.Normalize(new Vector3(to.Y - from.Y, 0, from.X - to.X));
            building.Add([At(from, -half, way), At(from, half, way), At(to, half, way), At(to, -half, way)]);
        }
        return building.Finish();
    }

    /// <summary>An outline cut into triangles by its ears: a corner whose triangle with the two beside it holds no other
    /// corner is cut off, until three are left. An outline that crosses itself runs out of ears; what is left of it is
    /// cut as a fan.</summary>
    private static List<(Vector2 A, Vector2 B, Vector2 C)> Triangles(ReadOnlySpan<Vector2> outline)
    {
        var made = new List<(Vector2, Vector2, Vector2)>(outline.Length - 2);
        List<Vector2> left = [.. outline];
        while (left.Count > LeastSides)
        {
            var ear = 0;
            while (ear < left.Count && !IsEar(left, ear)) ear++;
            if (ear == left.Count) break;
            made.Add((left[(ear + left.Count - 1) % left.Count], left[ear], left[(ear + 1) % left.Count]));
            left.RemoveAt(ear);
        }
        for (var at = 1; at + 1 < left.Count; at++) made.Add((left[0], left[at], left[at + 1]));
        return made;
    }

    private static bool IsEar(List<Vector2> outline, int at)
    {
        var (before, after) = ((at + outline.Count - 1) % outline.Count, (at + 1) % outline.Count);
        var (a, b, c) = (outline[before], outline[at], outline[after]);
        if (!(Turn(a, b, c) > LeastArea)) return false;
        for (var other = 0; other < outline.Count; other++)
        {
            if (other == before || other == at || other == after) continue;
            var point = outline[other];
            if (Turn(a, b, point) >= 0 && Turn(b, c, point) >= 0 && Turn(c, a, point) >= 0) return false;
        }
        return true;
    }

    /// <summary>Twice the area of a triangle: more than nought where it turns left.</summary>
    private static double Turn(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);

    /// <summary>A closed mesh's triangles, three indices each, facing out; lit by <paramref name="normals"/> where there
    /// is one for each corner, and flat where not.</summary>
    public static Solid Mesh(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals, ReadOnlySpan<uint> indices, in Matrix4x4 place, int material = 0)
    {
        const int triangle = 3;
        var building = new Building(place, material);
        Span<Corner> corners = stackalloc Corner[triangle];
        for (var first = 0; first + triangle <= indices.Length; first += triangle)
        {
            for (var at = 0; at < triangle; at++)
            {
                var index = (int)indices[first + at];
                corners[at] = new Corner(Point.Of(positions[index]), normals.Length == positions.Length ? normals[index] : default);
            }
            building.Add(corners);
        }
        return building.Finish();
    }

    /// <summary>The faces of a shape being made, moved to their place as they are added.</summary>
    private sealed class Building
    {
        private readonly List<Corner> _corners = [];
        private readonly List<Face> _faces = [];
        private readonly Matrix4x4 _place, _turn;
        private readonly bool _mirrored;
        private readonly int _material;

        public Building(in Matrix4x4 place, int material)
        {
            (_place, _material, _mirrored) = (place, material, place.GetDeterminant() < 0);
            // A normal stays square to a stretched surface by the inverse, turned over.
            _turn = Matrix4x4.Invert(place, out var inverse) ? Matrix4x4.Transpose(inverse) : Matrix4x4.Identity;
        }

        public void Add(ReadOnlySpan<Corner> corners)
        {
            var first = _corners.Count;
            CollectionsMarshal.SetCount(_corners, first + corners.Length);
            var placed = CollectionsMarshal.AsSpan(_corners)[first..];
            for (var at = 0; at < corners.Length; at++)
                placed[at] = new Corner(corners[at].Place.Through(_place), Vector3.TransformNormal(corners[at].Normal, _turn));
            // A mirror turns a face over; going round it the other way turns it back.
            if (_mirrored) placed.Reverse();
            if (Plane.TryThrough(placed, out var plane)) _faces.Add(new Face(first, corners.Length, plane, _material, Bounds.Of(placed)));
            else _corners.RemoveRange(first, corners.Length);
        }

        public Solid Finish() => new([.. _corners], [.. _faces]);
    }
}
