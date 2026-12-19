// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>A corner of an outline: on the grid of cell corners, its height in steps; <see cref="Beside"/> the region
/// beside the edge that starts here.</summary>
internal record struct ContourPoint(int X, int Y, int Z, uint Beside);

internal sealed record Contour(ContourPoint[] Points, ushort Region, byte Area);

/// <summary>Each region's outline: walked round its border cell edge by cell edge, then drawn with as few corners as
/// keep it within the most error of the cells. A corner is kept wherever the region beside the outline changes, so two
/// regions' outlines meet at the same points: the doorways a path goes through.</summary>
internal static class Contours
{
    /// <summary>The region beside an outline's edge, in a point's <see cref="ContourPoint.Beside"/>.</summary>
    public const uint RegionMask = 0xffff;
    /// <summary>Beside the edge is a floor of another kind.</summary>
    public const uint AreaBorder = 0x20000;
    private const byte AllSides = 0xf;
    private const int MostSteps = 1 << 18;

    /// <summary>Every region's outline. <paramref name="maxError"/> is in cells, how far the outline may stray from
    /// the cells' edges along a wall; <paramref name="maxEdge"/> in cells, how long an edge along a wall may be: any
    /// length when nought.</summary>
    public static List<Contour> Build(CompactHeightfield field, float maxError, int maxEdge)
    {
        var spans = field.Spans;
        var borders = new byte[spans.Length];
        // Which edges of each span are on its region's border.
        for (var index = 0; index < spans.Length; index++)
        {
            ref readonly var span = ref spans[index];
            if (span.Region == 0) continue;
            byte same = 0;
            for (var direction = 0; direction < 4; direction++)
            {
                var beside = span.Connected[direction];
                ushort region = beside != CompactHeightfield.None ? spans[beside].Region : (ushort)0;
                if (region == span.Region) same |= (byte)(1 << direction);
            }
            borders[index] = (byte)(same ^ AllSides);
        }
        var outlines = new List<Contour>();
        var raw = new List<ContourPoint>();
        var simple = new List<ContourPoint>();
        for (var z = 0; z < field.Depth; z++)
        {
            for (var x = 0; x < field.Width; x++)
            {
                var cell = field.CellAt(x, z);
                for (var index = cell.First; index < cell.First + cell.Count; index++)
                {
                    // On no border, or alone on all four sides: nothing to go round.
                    if (borders[index] is 0 or AllSides)
                    {
                        borders[index] = 0;
                        continue;
                    }
                    ref readonly var span = ref spans[index];
                    if (span.Region == 0) continue;
                    raw.Clear();
                    simple.Clear();
                    Walk(field, x, z, index, borders, raw);
                    Simplify(raw, simple, maxError, maxEdge);
                    RemoveDegenerate(simple);
                    if (simple.Count < 3) continue;
                    var points = simple.ToArray();
                    // An outline wound the other way is a hole, which regions made by rows never have: dropped.
                    if (SignedArea(points) < 0) continue;
                    outlines.Add(new Contour(points, span.Region, span.Area));
                }
            }
        }
        return outlines;
    }

    /// <summary>Twice the area on the ground, positive for an outline and negative for a hole.</summary>
    public static long SignedArea(ReadOnlySpan<ContourPoint> points)
    {
        long area = 0;
        var previous = points.Length - 1;
        for (var index = 0; index < points.Length; index++)
        {
            var point = points[index];
            var before = points[previous];
            area += (long)point.X * before.Z - (long)before.X * point.Z;
            previous = index;
        }
        return area;
    }

    /// <summary>Round the border from span <paramref name="start"/>, keeping the region to the left, a corner at every
    /// border edge.</summary>
    private static void Walk(CompactHeightfield field, int startX, int startZ, int start, byte[] borders, List<ContourPoint> points)
    {
        var spans = field.Spans;
        int x = startX, z = startZ, index = start;
        var direction = 0;
        while ((borders[index] & (1 << direction)) == 0) direction++;
        var startDirection = direction;
        var area = spans[index].Area;
        for (var step = 0; step < MostSteps; step++)
        {
            if ((borders[index] & (1 << direction)) != 0)
            {
                // A border edge: its corner.
                var cornerX = x;
                var cornerZ = z;
                switch (direction)
                {
                    case 0: cornerZ++; break;
                    case 1: cornerX++; cornerZ++; break;
                    case 2: cornerX++; break;
                }
                uint beside = 0;
                var across = spans[index].Connected[direction];
                if (across != CompactHeightfield.None)
                {
                    beside = spans[across].Region;
                    if (area != spans[across].Area) beside |= AreaBorder;
                }
                points.Add(new ContourPoint(cornerX, CornerHeight(field, index, direction), cornerZ, beside));
                borders[index] &= (byte)~(1 << direction);
                direction = (direction + 1) & 3;
            }
            else
            {
                var next = spans[index].Connected[direction];
                if (next == CompactHeightfield.None) return;
                x += Heightfield.StepX[direction];
                z += Heightfield.StepZ[direction];
                index = (int)next;
                direction = (direction + 3) & 3;
            }
            if (index == start && direction == startDirection) break;
        }
    }

    /// <summary>The highest floor round a corner: the outline goes over what it meets.</summary>
    private static int CornerHeight(CompactHeightfield field, int index, int direction)
    {
        var spans = field.Spans;
        ref readonly var span = ref spans[index];
        int height = span.Floor;
        var turned = (direction + 1) & 3;
        var across = span.Connected[direction];
        if (across != CompactHeightfield.None)
        {
            ref readonly var beside = ref spans[across];
            height = Math.Max(height, beside.Floor);
            if (beside.Connected[turned] != CompactHeightfield.None) height = Math.Max(height, spans[beside.Connected[turned]].Floor);
        }
        var side = span.Connected[turned];
        if (side != CompactHeightfield.None)
        {
            ref readonly var beside = ref spans[side];
            height = Math.Max(height, beside.Floor);
            if (beside.Connected[direction] != CompactHeightfield.None) height = Math.Max(height, spans[beside.Connected[direction]].Floor);
        }
        return height;
    }

    /// <summary>The outline with fewer corners; while simplifying, each corner's <see cref="ContourPoint.Beside"/> is
    /// the index of its raw point.</summary>
    private static void Simplify(List<ContourPoint> rawList, List<ContourPoint> output, float maxError, int maxEdge)
    {
        var raw = CollectionsMarshal.AsSpan(rawList);
        var count = raw.Length;
        if (count == 0) return;
        var hasPortals = false;
        foreach (var point in raw)
        {
            if ((point.Beside & RegionMask) == 0) continue;
            hasPortals = true;
            break;
        }
        if (hasPortals)
        {
            // A corner wherever the region beside changes.
            for (var index = 0; index < count; index++)
            {
                var point = raw[index];
                var next = raw[(index + 1) % count];
                var different = (point.Beside & RegionMask) != (next.Beside & RegionMask);
                var borders = (point.Beside & AreaBorder) != (next.Beside & AreaBorder);
                if (different || borders) output.Add(point with { Beside = (uint)index });
            }
        }
        if (output.Count == 0)
        {
            // All wall: start from the lowest-left and the highest-right corners.
            int lowLeft = 0, highRight = 0;
            for (var index = 0; index < count; index++)
            {
                var point = raw[index];
                var low = raw[lowLeft];
                var high = raw[highRight];
                if (point.X < low.X || (point.X == low.X && point.Z < low.Z)) lowLeft = index;
                if (point.X > high.X || (point.X == high.X && point.Z > high.Z)) highRight = index;
            }
            output.Add(raw[lowLeft] with { Beside = (uint)lowLeft });
            output.Add(raw[highRight] with { Beside = (uint)highRight });
        }
        // Corners added where the cells stray furthest from an edge, until none strays more than the error.
        var most = maxError * maxError;
        for (var index = 0; index < output.Count;)
        {
            var first = output[index];
            var second = output[(index + 1) % output.Count];
            var firstRaw = (int)first.Beside;
            var secondRaw = (int)second.Beside;
            int step, walked, end;
            // Walked the same way whichever side the edge is seen from, so both regions' outlines agree.
            if (second.X > first.X || (second.X == first.X && second.Z > first.Z))
            {
                step = 1;
                walked = (firstRaw + step) % count;
                end = secondRaw;
            }
            else
            {
                step = count - 1;
                walked = (secondRaw + step) % count;
                end = firstRaw;
                (first, second) = (second, first);
            }
            var furthest = 0f;
            var furthestAt = -1;
            // Only along a wall, or a border between kinds of floor.
            if ((raw[walked].Beside & RegionMask) == 0 || (raw[walked].Beside & AreaBorder) != 0)
            {
                while (walked != end)
                {
                    var distance = DistanceToSegment(raw[walked].X, raw[walked].Z, first.X, first.Z, second.X, second.Z);
                    if (distance > furthest)
                    {
                        furthest = distance;
                        furthestAt = walked;
                    }
                    walked = (walked + step) % count;
                }
            }
            if (furthestAt >= 0 && furthest > most) output.Insert(index + 1, raw[furthestAt] with { Beside = (uint)furthestAt });
            else index++;
        }
        // Long edges along walls split.
        if (maxEdge > 0)
        {
            for (var index = 0; index < output.Count;)
            {
                var first = output[index];
                var second = output[(index + 1) % output.Count];
                var firstRaw = (int)first.Beside;
                var secondRaw = (int)second.Beside;
                var splitAt = -1;
                var walked = (firstRaw + 1) % count;
                if ((raw[walked].Beside & RegionMask) == 0)
                {
                    var alongX = second.X - first.X;
                    var alongZ = second.Z - first.Z;
                    if (alongX * alongX + alongZ * alongZ > maxEdge * maxEdge)
                    {
                        var stretch = secondRaw < firstRaw ? secondRaw + count - firstRaw : secondRaw - firstRaw;
                        if (stretch > 1)
                            splitAt = second.X > first.X || (second.X == first.X && second.Z > first.Z)
                                ? (firstRaw + stretch / 2) % count
                                : (firstRaw + (stretch + 1) / 2) % count;
                    }
                }
                if (splitAt >= 0) output.Insert(index + 1, raw[splitAt] with { Beside = (uint)splitAt });
                else index++;
            }
        }
        // Each corner says the region beside the edge that starts at it.
        var simplified = CollectionsMarshal.AsSpan(output);
        for (var index = 0; index < simplified.Length; index++)
        {
            var rawIndex = (int)simplified[index].Beside;
            simplified[index].Beside = raw[(rawIndex + 1) % count].Beside & (RegionMask | AreaBorder);
        }
    }

    /// <summary>The square of the distance from a point to a segment, on the ground.</summary>
    private static float DistanceToSegment(int x, int z, int startX, int startZ, int endX, int endZ)
    {
        float segmentX = endX - startX, segmentZ = endZ - startZ;
        float offsetX = x - startX, offsetZ = z - startZ;
        var lengthSquared = segmentX * segmentX + segmentZ * segmentZ;
        var along = segmentX * offsetX + segmentZ * offsetZ;
        if (lengthSquared > 0) along /= lengthSquared;
        along = Math.Clamp(along, 0, 1);
        offsetX = startX + along * segmentX - x;
        offsetZ = startZ + along * segmentZ - z;
        return offsetX * offsetX + offsetZ * offsetZ;
    }

    /// <summary>Two corners in the same place on the ground are one.</summary>
    private static void RemoveDegenerate(List<ContourPoint> points)
    {
        for (var index = 0; index < points.Count;)
        {
            var next = (index + 1) % points.Count;
            var point = points[index];
            var after = points[next];
            if (point.X == after.X && point.Z == after.Z && points.Count > 1)
            {
                points.RemoveAt(next);
                if (next == 0) index = 0;
            }
            else index++;
        }
    }
}
