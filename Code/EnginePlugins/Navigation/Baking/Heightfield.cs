// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>The solid of a world in columns: a grid over the ground, a cell's size a side, and in each column the
/// spans the triangles fill, a cell's height a step up. A span says whether its top can be stood on: the triangle
/// that made it lies no steeper than the agent climbs. What is not a span is air.</summary>
internal sealed class Heightfield
{
    /// <summary>No span: the end of a column.</summary>
    public const uint None = uint.MaxValue;
    /// <summary>A span's top no one stands on.</summary>
    public const byte NullArea = 0;
    public const byte WalkableArea = 63;
    /// <summary>As high as a span reaches, in steps.</summary>
    public const int MaxHeight = 0xffff;
    /// <summary>The most corners a triangle cut by a row and a column of cells has.</summary>
    private const int MostCorners = 7;
    private const int FirstRoom = 1024;

    /// <summary>The four neighbours, in order: -x, +z, +x, -z.</summary>
    public static ReadOnlySpan<int> StepX => [-1, 0, 1, 0];
    public static ReadOnlySpan<int> StepZ => [0, 1, 0, -1];

    public struct Span
    {
        /// <summary>Its bottom and top, in steps above the origin.</summary>
        public ushort Bottom, Top;
        public byte Area;
        /// <summary>The span above it in its column.</summary>
        public uint Next;
    }

    private Span[] _spans = new Span[FirstRoom];
    private int _count;
    /// <summary>Spans merged away, kept for the next.</summary>
    private uint _free = None;
    /// <summary>What a solid reaches over each cell of its box, and which solid each was last written by: a stamp, so
    /// nothing is cleared between solids.</summary>
    private Extent[] _solidCells = [];
    private uint[] _solidStamps = [];
    private uint _solidStamp;

    public Heightfield(Vector3 low, Vector3 high, float cellSize, float cellHeight)
    {
        Width = (int)MathF.Max(1, MathF.Ceiling((high.X - low.X) / cellSize));
        Depth = (int)MathF.Max(1, MathF.Ceiling((high.Z - low.Z) / cellSize));
        Origin = low;
        CellSize = cellSize;
        CellHeight = cellHeight;
        Columns = new uint[Width * Depth];
        Columns.AsSpan().Fill(None);
    }

    /// <summary>Columns across, along x, and deep, along z.</summary>
    public int Width { get; }
    public int Depth { get; }
    /// <summary>The grid's low corner.</summary>
    public Vector3 Origin { get; }
    public float CellSize { get; }
    public float CellHeight { get; }
    /// <summary>Each column's lowest span.</summary>
    public uint[] Columns { get; }

    public ref Span At(uint index) => ref _spans[index];

    public uint Column(int x, int z) => Columns[z * Width + x];

    /// <summary>Puts a span into column (x, z), merged with every span it overlaps: the two become one reaching both,
    /// and where their tops are within <paramref name="merge"/> steps of each other the top that can be stood on
    /// wins.</summary>
    public void AddSpan(int x, int z, ushort bottom, ushort top, byte area, int merge)
    {
        var column = z * Width + x;
        var made = new Span { Bottom = bottom, Top = top, Area = area, Next = None };
        var before = None;
        var current = Columns[column];
        while (current != None)
        {
            ref var held = ref _spans[current];
            if (held.Bottom > made.Top) break;
            if (held.Top < made.Bottom)
            {
                before = current;
                current = held.Next;
                continue;
            }
            made.Bottom = Math.Min(made.Bottom, held.Bottom);
            made.Top = Math.Max(made.Top, held.Top);
            if (Math.Abs(made.Top - held.Top) <= merge) made.Area = Math.Max(made.Area, held.Area);
            var next = held.Next;
            Release(current);
            if (before != None) _spans[before].Next = next;
            else Columns[column] = next;
            current = next;
        }
        made.Next = current;
        var index = Take(made);
        if (before != None) _spans[before].Next = index;
        else Columns[column] = index;
    }

    private uint Take(in Span span)
    {
        if (_free != None)
        {
            var reused = _free;
            _free = _spans[reused].Next;
            _spans[reused] = span;
            return reused;
        }
        if (_count == _spans.Length) Array.Resize(ref _spans, _count * 2);
        _spans[_count] = span;
        return (uint)_count++;
    }

    private void Release(uint index)
    {
        _spans[index] = new Span { Area = NullArea, Next = _free };
        _free = index;
    }

    /// <summary>Fills the cells a triangle passes through: each cell's span reaches from the lowest to the highest
    /// point of the part of the triangle over it.</summary>
    public void Rasterize(Vector3 first, Vector3 second, Vector3 third, byte area, int merge)
    {
        var fill = new Fill(this, area, merge);
        Cover(first, second, third, ref fill);
    }

    /// <summary>A convex solid's triangles, filled from its lowest point to its highest over each cell: no floor inside
    /// it, as there would be inside a box standing on the floor if only its faces were laid down. The top is stood on
    /// when the triangle highest over the cell is walkable.</summary>
    public void RasterizeSolid(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<uint> indices, float maxSlope, int merge)
    {
        if (indices.Length < 3) return;
        // The cells of the solid's box on the ground, within the grid.
        var low = vertices[(int)indices[0]];
        var high = low;
        foreach (var index in indices[1..])
        {
            low = Vector3.Min(low, vertices[(int)index]);
            high = Vector3.Max(high, vertices[(int)index]);
        }
        var across = 1 / CellSize;
        var firstX = Math.Max((int)MathF.Floor((low.X - Origin.X) * across), 0);
        var firstZ = Math.Max((int)MathF.Floor((low.Z - Origin.Z) * across), 0);
        var lastX = Math.Min((int)MathF.Floor((high.X - Origin.X) * across), Width - 1);
        var lastZ = Math.Min((int)MathF.Floor((high.Z - Origin.Z) * across), Depth - 1);
        if (firstX > lastX || firstZ > lastZ) return;
        var boxWidth = lastX - firstX + 1;
        var cellCount = boxWidth * (lastZ - firstZ + 1);
        if (_solidCells.Length < cellCount)
        {
            _solidCells = new Extent[cellCount];
            _solidStamps = new uint[cellCount];
            _solidStamp = 0;
        }
        if (++_solidStamp == 0)
        {
            Array.Clear(_solidStamps);
            _solidStamp = 1;
        }
        for (var corner = 0; corner + 2 < indices.Length; corner += 3)
        {
            Vector3 first = vertices[(int)indices[corner]], second = vertices[(int)indices[corner + 1]], third = vertices[(int)indices[corner + 2]];
            var gather = new Gather(_solidCells, _solidStamps, _solidStamp, firstX, firstZ, boxWidth,
                                    Walkable(first, second, third, maxSlope) ? WalkableArea : NullArea);
            Cover(first, second, third, ref gather);
        }
        for (var z = firstZ; z <= lastZ; z++)
        {
            var row = (z - firstZ) * boxWidth - firstX;
            for (var x = firstX; x <= lastX; x++)
            {
                if (_solidStamps[row + x] != _solidStamp) continue;
                ref readonly var extent = ref _solidCells[row + x];
                AddSpan(x, z, extent.Bottom, extent.Top, extent.Area, merge);
            }
        }
    }

    /// <summary>What is told of each cell a triangle passes over.</summary>
    private interface ICells
    {
        void Cell(int x, int z, ushort bottom, ushort top);
    }

    private readonly struct Fill(Heightfield field, byte area, int merge) : ICells
    {
        public void Cell(int x, int z, ushort bottom, ushort top) => field.AddSpan(x, z, bottom, top, area, merge);
    }

    private record struct Extent(ushort Bottom, ushort Top, byte Area);

    private readonly struct Gather(Extent[] cells, uint[] stamps, uint stamp, int firstX, int firstZ, int width, byte area) : ICells
    {
        public void Cell(int x, int z, ushort bottom, ushort top)
        {
            var index = (z - firstZ) * width + (x - firstX);
            if ((uint)(x - firstX) >= (uint)width || (uint)index >= (uint)stamps.Length) return;
            ref var extent = ref cells[index];
            if (stamps[index] != stamp)
            {
                stamps[index] = stamp;
                extent = new Extent(bottom, top, area);
                return;
            }
            extent.Bottom = Math.Min(extent.Bottom, bottom);
            if (top > extent.Top || (top == extent.Top && area > extent.Area)) extent.Area = area;
            extent.Top = Math.Max(extent.Top, top);
        }
    }

    /// <summary>Each cell the triangle passes over, with the lowest and highest steps of the part of it over that
    /// cell.</summary>
    private void Cover<TCells>(Vector3 first, Vector3 second, Vector3 third, ref TCells cells) where TCells : struct, ICells
    {
        var low = Vector3.Min(first, Vector3.Min(second, third));
        var high = Vector3.Max(first, Vector3.Max(second, third));
        var across = 1 / CellSize;
        var top = Depth * CellSize + Origin.Z;
        var right = Width * CellSize + Origin.X;
        if (high.X < Origin.X || low.X > right || high.Z < Origin.Z || low.Z > top) return;
        var firstRow = (int)MathF.Floor((low.Z - Origin.Z) * across);
        var lastRow = Math.Min((int)MathF.Floor((high.Z - Origin.Z) * across), Depth - 1);
        Span<Vector3> remaining = stackalloc Vector3[MostCorners], below = stackalloc Vector3[MostCorners], above = stackalloc Vector3[MostCorners];
        remaining[0] = first;
        remaining[1] = second;
        remaining[2] = third;
        var left = 3;
        // A triangle starting before the grid is cut at its edge first.
        if (firstRow < 0)
        {
            var (_, aboveCount) = Split(remaining[..left], below, above, Origin.Z, alongZ: true);
            above[..aboveCount].CopyTo(remaining);
            left = aboveCount;
        }
        for (var z = Math.Max(firstRow, 0); z <= lastRow; z++)
        {
            var rowEnd = Origin.Z + z * CellSize + CellSize;
            var (belowCount, aboveCount) = Split(remaining[..left], below, above, rowEnd, alongZ: true);
            if (belowCount >= 3) CoverRow(below[..belowCount], z, ref cells);
            // What is left, for the next row: the two buffers change places rather than copy.
            var spare = remaining;
            remaining = above;
            above = spare;
            left = aboveCount;
        }
    }

    private void CoverRow<TCells>(ReadOnlySpan<Vector3> part, int z, ref TCells cells) where TCells : struct, ICells
    {
        var across = 1 / CellSize;
        var up = 1 / CellHeight;
        var highest = MaxHeight * CellHeight;
        var lowX = part[0].X;
        var highX = lowX;
        foreach (var corner in part[1..])
        {
            lowX = MathF.Min(lowX, corner.X);
            highX = MathF.Max(highX, corner.X);
        }
        var firstColumn = (int)MathF.Floor((lowX - Origin.X) * across);
        var lastColumn = (int)MathF.Floor((highX - Origin.X) * across);
        if (lastColumn < 0 || firstColumn > Width - 1) return;
        Span<Vector3> remaining = stackalloc Vector3[MostCorners], cell = stackalloc Vector3[MostCorners], rest = stackalloc Vector3[MostCorners];
        part.CopyTo(remaining);
        var left = part.Length;
        if (firstColumn < 0)
        {
            var (_, restCount) = Split(remaining[..left], cell, rest, Origin.X, alongZ: false);
            rest[..restCount].CopyTo(remaining);
            left = restCount;
            firstColumn = 0;
        }
        lastColumn = Math.Min(lastColumn, Width - 1);
        for (var x = firstColumn; x <= lastColumn; x++)
        {
            var columnEnd = Origin.X + x * CellSize + CellSize;
            var (cellCount, restCount) = Split(remaining[..left], cell, rest, columnEnd, alongZ: false);
            var spare = remaining;
            remaining = rest;
            rest = spare;
            left = restCount;
            if (cellCount < 3) continue;
            var bottom = cell[0].Y;
            var top = bottom;
            foreach (var corner in cell[1..cellCount])
            {
                bottom = MathF.Min(bottom, corner.Y);
                top = MathF.Max(top, corner.Y);
            }
            bottom -= Origin.Y;
            top -= Origin.Y;
            if (top < 0 || bottom > highest) continue;
            bottom = MathF.Max(bottom, 0);
            top = MathF.Min(top, highest);
            var lowStep = Math.Clamp((int)MathF.Floor(bottom * up), 0, MaxHeight);
            var highStep = Math.Min(Math.Max((int)MathF.Ceiling(top * up), lowStep + 1), MaxHeight);
            cells.Cell(x, z, (ushort)lowStep, (ushort)highStep);
        }
    }

    /// <summary>A convex polygon cut by the plane where x, or z, is <paramref name="at"/>: how many corners of it are on
    /// the low side, put in <paramref name="below"/>, and on the high side, in <paramref name="above"/>.</summary>
    private static (int Below, int Above) Split(ReadOnlySpan<Vector3> polygon, Span<Vector3> below, Span<Vector3> above, float at, bool alongZ)
    {
        if (polygon.Length == 0) return (0, 0);
        Span<float> distance = stackalloc float[MostCorners];
        for (var corner = 0; corner < polygon.Length; corner++) distance[corner] = at - (alongZ ? polygon[corner].Z : polygon[corner].X);
        int belowCount = 0, aboveCount = 0;
        var previous = polygon.Length - 1;
        for (var corner = 0; corner < polygon.Length; corner++)
        {
            var previousIn = distance[previous] >= 0;
            var cornerIn = distance[corner] >= 0;
            if (previousIn != cornerIn)
            {
                var along = distance[previous] / (distance[previous] - distance[corner]);
                var crossing = polygon[previous] + (polygon[corner] - polygon[previous]) * along;
                below[belowCount++] = crossing;
                above[aboveCount++] = crossing;
                if (distance[corner] > 0) below[belowCount++] = polygon[corner];
                else if (distance[corner] < 0) above[aboveCount++] = polygon[corner];
            }
            else
            {
                if (distance[corner] >= 0)
                {
                    below[belowCount++] = polygon[corner];
                    if (distance[corner] != 0)
                    {
                        previous = corner;
                        continue;
                    }
                }
                above[aboveCount++] = polygon[corner];
            }
            previous = corner;
        }
        return (belowCount, aboveCount);
    }

    /// <summary>Whether a triangle's top can be stood on: its normal, by its winding (counter-clockwise from outside),
    /// no further from up than <paramref name="maxSlope"/>.</summary>
    public static bool Walkable(Vector3 first, Vector3 second, Vector3 third, float maxSlope)
    {
        var normal = Vector3.Cross(second - first, third - first);
        var length = normal.Length();
        return length > 0 && normal.Y / length > MathF.Cos(maxSlope);
    }

    /// <summary>A span not to be stood on just above one that is (a kerb, a stair's edge) is stood on, when it is no
    /// more than <paramref name="climb"/> higher.</summary>
    public void FilterLowObstacles(int climb)
    {
        foreach (var head in Columns)
        {
            var previousWalkable = false;
            var previousArea = NullArea;
            var previousTop = 0;
            for (var at = head; at != None;)
            {
                ref var span = ref _spans[at];
                var wasWalkable = span.Area != NullArea;
                if (!wasWalkable && previousWalkable && span.Top - previousTop <= climb) span.Area = previousArea;
                // Only one step up from what is stood on: the walkable flag does not climb a tower of obstacles.
                previousWalkable = wasWalkable;
                previousArea = span.Area;
                previousTop = span.Top;
                at = span.Next;
            }
        }
    }

    /// <summary>A span at the edge of a drop deeper than <paramref name="climb"/>, or among neighbours further apart in
    /// height than <paramref name="steep"/>, is not stood on: what stands there would fall, or is on a slope too
    /// steep.</summary>
    public void FilterLedges(int height, int climb, int steep)
    {
        // Decided on the spans as they were, then marked.
        var ledges = new List<uint>();
        for (var z = 0; z < Depth; z++)
        {
            for (var x = 0; x < Width; x++)
            {
                for (var at = Column(x, z); at != None; at = _spans[at].Next)
                {
                    var span = _spans[at];
                    if (span.Area == NullArea) continue;
                    int bottom = span.Top;
                    var top = span.Next != None ? _spans[span.Next].Bottom : MaxHeight;
                    var lowest = MaxHeight;
                    int reachLow = span.Top, reachHigh = span.Top;
                    for (var direction = 0; direction < 4; direction++)
                    {
                        var nextX = x + StepX[direction];
                        var nextZ = z + StepZ[direction];
                        if (nextX < 0 || nextZ < 0 || nextX >= Width || nextZ >= Depth)
                        {
                            lowest = Math.Min(lowest, -climb - bottom);
                            continue;
                        }
                        var beside = Column(nextX, nextZ);
                        // The air under the neighbour's lowest span.
                        var besideBottom = -climb;
                        var besideTop = beside != None ? _spans[beside].Bottom : MaxHeight;
                        if (Math.Min(top, besideTop) - Math.Max(bottom, besideBottom) > height) lowest = Math.Min(lowest, besideBottom - bottom);
                        for (; beside != None; beside = _spans[beside].Next)
                        {
                            var neighbour = _spans[beside];
                            besideBottom = neighbour.Top;
                            besideTop = neighbour.Next != None ? _spans[neighbour.Next].Bottom : MaxHeight;
                            if (Math.Min(top, besideTop) - Math.Max(bottom, besideBottom) <= height) continue;
                            lowest = Math.Min(lowest, besideBottom - bottom);
                            if (Math.Abs(besideBottom - bottom) > climb) continue;
                            reachLow = Math.Min(reachLow, besideBottom);
                            reachHigh = Math.Max(reachHigh, besideBottom);
                        }
                    }
                    if (lowest < -climb || reachHigh - reachLow > steep) ledges.Add(at);
                }
            }
        }
        foreach (var at in ledges) _spans[at].Area = NullArea;
    }

    /// <summary>A span with less than <paramref name="height"/> of air above it is not stood on.</summary>
    public void FilterLowCeilings(int height)
    {
        foreach (var head in Columns)
        {
            for (var at = head; at != None;)
            {
                ref var span = ref _spans[at];
                var top = span.Next != None ? _spans[span.Next].Bottom : MaxHeight;
                if (top - span.Top <= height) span.Area = NullArea;
                at = span.Next;
            }
        }
    }
}
