// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Csg;

/// <summary>A point or a way in a solid's space. Solids are cut in doubles: a corner found by cutting twice must land
/// where the one found by cutting once does.</summary>
internal readonly record struct Point(double X, double Y, double Z)
{
    public static Point Of(Vector3 v) => new(v.X, v.Y, v.Z);
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Point operator *(Point a, double by) => new(a.X * by, a.Y * by, a.Z * by);

    public double Length => Math.Sqrt(Dot(this, this));
    public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);

    public static double Dot(Point a, Point b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    public static Point Cross(Point a, Point b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>This point moved by <paramref name="place"/>.</summary>
    public Point Through(in Matrix4x4 place) => new(
        X * place.M11 + Y * place.M21 + Z * place.M31 + place.M41,
        X * place.M12 + Y * place.M22 + Z * place.M32 + place.M42,
        X * place.M13 + Y * place.M23 + Z * place.M33 + place.M43);
}

/// <summary>A flat cut through space: what is in front of it is where <paramref name="Normal"/> points.</summary>
internal readonly record struct Plane(Point Normal, double Distance)
{
    public Plane Flipped => new(Normal * -1, -Distance);

    /// <summary>How far in front of it <paramref name="point"/> is; below nought behind it.</summary>
    public double InFront(Point point) => Point.Dot(Normal, point) - Distance;

    /// <summary>The plane the polygon <paramref name="corners"/> lies in, by Newell's sum over its edges, which stays
    /// steady however thin it is; false for a polygon of no area.</summary>
    public static bool TryThrough(ReadOnlySpan<Corner> corners, out Plane plane)
    {
        Point normal = default, middle = default;
        for (var at = 0; at < corners.Length; at++)
        {
            var (a, b) = (corners[at].Place, corners[(at + 1) % corners.Length].Place);
            normal += new Point((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y));
            middle += a;
        }
        var length = normal.Length;
        if (!(length > Solid.LeastArea))
        {
            plane = default;
            return false;
        }
        normal *= 1 / length;
        plane = new Plane(normal, Point.Dot(normal, middle) / corners.Length);
        return true;
    }
}

/// <summary>A corner of a face, and the way the surface is lit there.</summary>
internal readonly record struct Corner(Point Place, Vector3 Normal)
{
    public static Corner Between(in Corner a, in Corner b, double share) =>
        new(a.Place + (b.Place - a.Place) * share, Vector3.Lerp(a.Normal, b.Normal, (float)share));
}

/// <summary>A flat convex polygon of a solid: a run of its corners, going round anticlockwise seen from outside, the
/// plane they lie in, the material it is drawn with, by its number, and the box round it.</summary>
internal readonly record struct Face(int First, int Count, Plane Plane, int Material, Bounds Box);

/// <summary>An upright box round points.</summary>
internal struct Bounds()
{
    public Point Low = new(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
    public Point High = new(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);

    public static Bounds Of(ReadOnlySpan<Corner> corners)
    {
        var bounds = new Bounds();
        foreach (ref readonly var corner in corners)
        {
            var (at, low, high) = (corner.Place, bounds.Low, bounds.High);
            bounds.Low = new Point(Math.Min(low.X, at.X), Math.Min(low.Y, at.Y), Math.Min(low.Z, at.Z));
            bounds.High = new Point(Math.Max(high.X, at.X), Math.Max(high.Y, at.Y), Math.Max(high.Z, at.Z));
        }
        return bounds;
    }

    public readonly bool IsApartFrom(in Bounds other, double gap) =>
        High.X + gap < other.Low.X || other.High.X + gap < Low.X ||
        High.Y + gap < other.Low.Y || other.High.Y + gap < Low.Y ||
        High.Z + gap < other.Low.Z || other.High.Z + gap < Low.Z;
}
