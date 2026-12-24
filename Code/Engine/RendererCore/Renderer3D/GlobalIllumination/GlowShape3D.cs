// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Renderer3D;

/// <summary>A part of what glows, as the probes sample it: its middle; how much of its area shows from along each axis of its
/// mesh and from the other way, as shares; how round it is, from nought for what has flat sides along the axes to one for a
/// ball; and four places on its pictures.</summary>
internal record struct GlowPart3D(Vector3 Middle, Vector3 Along, Vector3 Against, float Round, Vector4 FirstUvs, Vector4 SecondUvs);

/// <summary>One surface of a mesh taken apart into parts of the same area each, few where it is small and more along a long
/// arch, for its light to be found by asking for it rather than by chance (<see cref="Glows3D"/>). In the mesh's space,
/// scaled as its instance is but neither turned nor moved.</summary>
internal sealed class GlowShape3D
{
    /// <summary>The most parts of a surface, and the points on it each is made of at the least.</summary>
    private const int MostParts = 32, PointsPerPart = 8, PointCount = MostParts * PointsPerPart;
    /// <summary>How large a part may be where there are parts left, in metres.</summary>
    private const float PartSize = 0.5f;
    private const int MortonBits = 10;

    private readonly record struct Point(uint Order, Vector3 Place, Vector3 Facing, Vector2 Uv);

    /// <summary>All its parts' area together, one side of it.</summary>
    public float Area { get; private init; }
    public GlowPart3D[] Parts { get; private init; } = [];

    /// <summary>Surface <paramref name="number"/> of <paramref name="mesh"/>, scaled by <paramref name="scale"/>: points spread
    /// evenly over its area, those near each other put together.</summary>
    public static GlowShape3D Of(Mesh3D mesh, int number, Vector3 scale)
    {
        var surface = mesh.Surfaces[number];
        var triangles = surface.IndexCount / 3;
        var upTo = new float[triangles];
        var area = 0f;
        for (var triangle = 0; triangle < triangles; triangle++)
        {
            var (first, second, third) = Corners(mesh, surface.FirstIndex + triangle * 3, scale);
            area += Vector3.Cross(second - first, third - first).Length() / 2;
            upTo[triangle] = area;
        }
        if (!(area > 0) || !float.IsFinite(area)) return new GlowShape3D();
        var points = new Point[PointCount];
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        for (int point = 0, at = 0; point < PointCount; point++)
        {
            while (at < triangles - 1 && upTo[at] < area * (point + 0.5f) / PointCount) at++;
            points[point] = On(mesh, surface.FirstIndex + at * 3, scale, point);
            (low, high) = (Vector3.Min(low, points[point].Place), Vector3.Max(high, points[point].Place));
        }
        // In the order of a curve that fills space, points next to each other in it are near each other.
        var size = high - low;
        var side = MathF.Max(MathF.Max(size.X, MathF.Max(size.Y, size.Z)), Least.Length);
        for (var point = 0; point < PointCount; point++) points[point] = points[point] with { Order = Morton((points[point].Place - low) / side) };
        Array.Sort(points, static (one, other) => one.Order.CompareTo(other.Order));
        var parts = new GlowPart3D[Math.Min((int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(MathF.Ceiling(size.Length() / PartSize), 1f, MostParts)), MostParts)];
        var each = PointCount / parts.Length;
        for (var part = 0; part < parts.Length; part++) parts[part] = Together(points.AsSpan(part * each, each));
        return new GlowShape3D { Area = area, Parts = parts };
    }

    private static (Vector3, Vector3, Vector3) Corners(Mesh3D mesh, int index, Vector3 scale) =>
        (mesh.Positions[mesh.Indices[index]] * scale, mesh.Positions[mesh.Indices[index + 1]] * scale, mesh.Positions[mesh.Indices[index + 2]] * scale);

    /// <summary>A point of the triangle that begins at <paramref name="index"/>, spread over triangles and over the points of
    /// one by a sequence that leaves no gaps (Roberts' R2).</summary>
    private static Point On(Mesh3D mesh, int index, Vector3 scale, int number)
    {
        var (first, second, third) = Corners(mesh, index, scale);
        var (along, across) = ((0.5f + number * 0.7548777f) % 1, (0.5f + number * 0.5698403f) % 1);
        if (along + across > 1) (along, across) = (1 - along, 1 - across);
        var uvs = mesh.Uvs;
        var (firstUv, secondUv, thirdUv) = (uvs[mesh.Indices[index]], uvs[mesh.Indices[index + 1]], uvs[mesh.Indices[index + 2]]);
        var facing = Vector3.Cross(second - first, third - first);
        return new Point(0, first + (second - first) * along + (third - first) * across, facing / MathF.Max(facing.Length(), float.Epsilon),
            firstUv + (secondUv - firstUv) * along + (thirdUv - firstUv) * across);
    }

    private static GlowPart3D Together(ReadOnlySpan<Point> points)
    {
        var (middle, along, against) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
        foreach (var point in points)
        {
            middle += point.Place / points.Length;
            along += Vector3.Max(point.Facing, Vector3.Zero) / points.Length;
            against += Vector3.Max(-point.Facing, Vector3.Zero) / points.Length;
        }
        // Flat sides along the axes show their area once among them all, a ball half as much again.
        var round = Math.Clamp(2 * (Vector3.Dot(along + against, Vector3.One) - 1), 0, 1);
        Vector2 Uv(ReadOnlySpan<Point> all, int quarter) => all[(quarter * 2 + 1) * all.Length / 8].Uv;
        var (one, two, three, four) = (Uv(points, 0), Uv(points, 1), Uv(points, 2), Uv(points, 3));
        return new GlowPart3D(middle, along, against, round, new Vector4(one, two.X, two.Y), new Vector4(three, four.X, four.Y));
    }

    /// <summary>Where a place in the unit cube is along the curve: its coordinates' bits taken in turn.</summary>
    private static uint Morton(Vector3 place)
    {
        const float steps = (1 << MortonBits) - 1;
        static uint Spread(uint bits)
        {
            var spread = 0u;
            for (var bit = 0; bit < MortonBits; bit++) spread |= (bits >> bit & 1) << (bit * 3);
            return spread;
        }
        return Spread((uint)(place.X * steps)) | Spread((uint)(place.Y * steps)) << 1 | Spread((uint)(place.Z * steps)) << 2;
    }
}
