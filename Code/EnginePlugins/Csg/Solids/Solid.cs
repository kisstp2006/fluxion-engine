// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Csg;

/// <summary>What a solid does to the one it is combined with.</summary>
public enum CsgOperation : byte
{
    /// <summary>What is in either.</summary>
    Union,
    /// <summary>What is in the first, but not where the second is.</summary>
    Subtract,
    /// <summary>Only where both are.</summary>
    Intersect,
}

/// <summary>A closed shape, held as the flat faces round it: a box, a cylinder, a ball, an outline drawn out or a closed
/// mesh, and whatever joining, cutting and meeting them makes. A solid never changes; combining two makes a third.
/// <code>
/// var wall = Solid.Box(new(6, 3, 0.3f), Matrix4x4.Identity);
/// var door = Solid.Box(new(1, 2, 1), Matrix4x4.CreateTranslation(0, -0.5f, 0), material: 1);
/// SolidMesh mesh = wall.Combine(door, CsgOperation.Subtract).ToMesh();
/// </code></summary>
public sealed partial class Solid
{
    /// <summary>How far from a plane a point is still on it, in metres.</summary>
    internal const double OnPlane = 1e-5;
    /// <summary>What a polygon's area must be over to be one.</summary>
    internal const double LeastArea = OnPlane * OnPlane;

    internal readonly Corner[] Corners;
    internal readonly Face[] Faces;
    internal readonly Bounds Extent;

    internal Solid(Corner[] corners, Face[] faces) => (Corners, Faces, Extent) = (corners, faces, Bounds.Of(corners));

    /// <summary>Nothing at all: what a cut that leaves nothing makes.</summary>
    public static Solid Empty { get; } = new([], []);

    public int FaceCount => Faces.Length;

    internal ReadOnlySpan<Corner> CornersOf(in Face face) => Corners.AsSpan(face.First, face.Count);

    /// <summary>This solid with <paramref name="other"/> joined to it, cut from it or met with it.</summary>
    public Solid Combine(Solid other, CsgOperation operation)
    {
        var apart = Extent.IsApartFrom(other.Extent, OnPlane);
        return operation switch
        {
            CsgOperation.Intersect when apart => Empty,
            CsgOperation.Subtract when apart => this,
            CsgOperation.Union when Faces.Length == 0 => other,
            CsgOperation.Union when other.Faces.Length == 0 => this,
            CsgOperation.Union when apart => BothOf(this, other),
            _ => SolidCutter.Combine(this, other, operation),
        };
    }

    private static Solid BothOf(Solid a, Solid b)
    {
        var faces = new Face[a.Faces.Length + b.Faces.Length];
        a.Faces.CopyTo(faces, 0);
        for (var at = 0; at < b.Faces.Length; at++)
            faces[a.Faces.Length + at] = b.Faces[at] with { First = a.Corners.Length + b.Faces[at].First };
        return new Solid([.. a.Corners, .. b.Corners], faces);
    }

    /// <summary>How much is inside.</summary>
    public double Volume
    {
        get
        {
            // The tetrahedra each triangle makes with the origin; those behind the surface count below nought.
            var sum = 0.0;
            foreach (var face in Faces)
            {
                var corners = CornersOf(face);
                for (var at = 1; at + 1 < corners.Length; at++)
                    sum += Point.Dot(corners[0].Place, Point.Cross(corners[at].Place, corners[at + 1].Place));
            }
            return sum / 6;
        }
    }

    /// <summary>How much surface it has.</summary>
    public double Area
    {
        get
        {
            var sum = 0.0;
            foreach (var face in Faces) sum += AreaOf(face).Length;
            return sum;
        }
    }

    /// <summary>Whether its surface has no hole: the faces' areas, each along the way it faces, cancel out in a closed
    /// one.</summary>
    public bool IsClosed
    {
        get
        {
            const double share = 1e-6;
            Point sum = default;
            foreach (var face in Faces) sum += AreaOf(face);
            return sum.Length <= Area * share;
        }
    }

    /// <summary>A face's area along the way it faces.</summary>
    private Point AreaOf(in Face face)
    {
        Point sum = default;
        var corners = CornersOf(face);
        for (var at = 1; at + 1 < corners.Length; at++)
            sum += Point.Cross(corners[at].Place - corners[0].Place, corners[at + 1].Place - corners[0].Place);
        return sum * 0.5;
    }

    /// <summary>Whether <paramref name="point"/> is inside: seen from inside, the faces cover every direction.</summary>
    internal bool Holds(Point point)
    {
        var solidAngle = 0.0;
        foreach (var face in Faces)
        {
            var corners = CornersOf(face);
            var a = corners[0].Place - point;
            for (var at = 1; at + 1 < corners.Length; at++)
            {
                var (b, c) = (corners[at].Place - point, corners[at + 1].Place - point);
                var (lengthA, lengthB, lengthC) = (a.Length, b.Length, c.Length);
                var under = lengthA * lengthB * lengthC + Point.Dot(a, b) * lengthC + Point.Dot(b, c) * lengthA + Point.Dot(c, a) * lengthB;
                solidAngle += 2 * Math.Atan2(Point.Dot(a, Point.Cross(b, c)), under);
            }
        }
        return solidAngle > Math.Tau;
    }
}
