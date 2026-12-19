// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>The places to stand: one span for each top of the heightfield that can be stood on, with how much air is
/// above it and which spans beside it a step can reach. Here it is worn back from the walls by the agent's radius and
/// cut into regions, each a piece of floor a contour can go round.</summary>
internal sealed class CompactHeightfield
{
    public const uint None = uint.MaxValue;
    public const byte NullArea = Heightfield.NullArea;
    private const ushort Far = ushort.MaxValue;
    private const ushort StraightStep = 2, CornerStep = 3;

    [InlineArray(4)]
    public struct Connections
    {
        private uint _first;
    }

    public struct Span
    {
        /// <summary>Its floor, in steps.</summary>
        public ushort Floor;
        /// <summary>The air above it, in steps.</summary>
        public ushort Room;
        /// <summary>The span a step reaches in each of the four ways, or <see cref="None"/>.</summary>
        public Connections Connected;
        public ushort Region;
        public byte Area;
    }

    public readonly record struct Cell(int First, int Count);

    /// <summary>The tops of <paramref name="field"/> that can be stood on, joined to their neighbours where the agent
    /// can step across: no more than <paramref name="climb"/> up or down, with <paramref name="height"/> of air over
    /// both.</summary>
    public CompactHeightfield(Heightfield field, int height, int climb)
    {
        Width = field.Width;
        Depth = field.Depth;
        Origin = field.Origin;
        CellSize = field.CellSize;
        CellHeight = field.CellHeight;
        Cells = new Cell[field.Columns.Length];
        var count = 0;
        foreach (var head in field.Columns)
            for (var at = head; at != Heightfield.None; at = field.At(at).Next)
                if (field.At(at).Area != NullArea) count++;
        Spans = new Span[count];
        var index = 0;
        for (var column = 0; column < field.Columns.Length; column++)
        {
            var first = index;
            for (var at = field.Columns[column]; at != Heightfield.None; at = field.At(at).Next)
            {
                var span = field.At(at);
                if (span.Area == NullArea) continue;
                int bottom = span.Top;
                var top = span.Next != Heightfield.None ? field.At(span.Next).Bottom : Heightfield.MaxHeight;
                ref var made = ref Spans[index++];
                made.Floor = (ushort)Math.Clamp(bottom, 0, ushort.MaxValue);
                made.Room = (ushort)Math.Clamp(top - bottom, 0, ushort.MaxValue);
                made.Area = span.Area;
                for (var direction = 0; direction < 4; direction++) made.Connected[direction] = None;
            }
            Cells[column] = new Cell(first, index - first);
        }
        // Who can step to whom.
        for (var z = 0; z < Depth; z++)
        {
            for (var x = 0; x < Width; x++)
            {
                var cell = CellAt(x, z);
                for (var spanIndex = cell.First; spanIndex < cell.First + cell.Count; spanIndex++)
                {
                    ref var span = ref Spans[spanIndex];
                    for (var direction = 0; direction < 4; direction++)
                    {
                        var nextX = x + Heightfield.StepX[direction];
                        var nextZ = z + Heightfield.StepZ[direction];
                        if (nextX < 0 || nextZ < 0 || nextX >= Width || nextZ >= Depth) continue;
                        var other = CellAt(nextX, nextZ);
                        for (var besideIndex = other.First; besideIndex < other.First + other.Count; besideIndex++)
                        {
                            ref readonly var beside = ref Spans[besideIndex];
                            var bottom = Math.Max(span.Floor, beside.Floor);
                            var top = Math.Min(span.Floor + span.Room, beside.Floor + beside.Room);
                            if (top - bottom < height || Math.Abs(beside.Floor - span.Floor) > climb) continue;
                            span.Connected[direction] = (uint)besideIndex;
                            break;
                        }
                    }
                }
            }
        }
    }

    public int Width { get; }
    public int Depth { get; }
    public Vector3 Origin { get; }
    public float CellSize { get; }
    public float CellHeight { get; }
    public Cell[] Cells { get; }
    public Span[] Spans { get; }
    /// <summary>How many regions, nought being none.</summary>
    public ushort RegionCount { get; private set; }

    public Cell CellAt(int x, int z) => Cells[z * Width + x];

    /// <summary>The span a step from <paramref name="index"/> the way <paramref name="direction"/> reaches, if it is
    /// stood on; <see cref="None"/> otherwise.</summary>
    public uint Neighbour(int index, int direction)
    {
        var beside = Spans[index].Connected[direction];
        return beside == None || Spans[beside].Area == NullArea ? None : beside;
    }

    /// <summary>No standing nearer a wall or a drop than <paramref name="radius"/> cells: the agent's middle never goes
    /// there, so the mesh stops short of it.</summary>
    public void Erode(int radius)
    {
        var distances = new ushort[Spans.Length];
        // At an edge: nought.
        for (var index = 0; index < Spans.Length; index++)
        {
            ref readonly var span = ref Spans[index];
            if (span.Area == NullArea) continue;
            var joined = 0;
            for (var direction = 0; direction < 4; direction++)
            {
                var beside = span.Connected[direction];
                if (beside != None && Spans[beside].Area != NullArea) joined++;
            }
            distances[index] = joined == 4 ? Far : (ushort)0;
        }
        // Twice a cell straight across, three times one across a corner; down and across first, then back up.
        for (var z = 0; z < Depth; z++)
        {
            for (var x = 0; x < Width; x++)
            {
                var cell = CellAt(x, z);
                for (var index = cell.First; index < cell.First + cell.Count; index++)
                {
                    Relax(distances, index, 0, 3);
                    Relax(distances, index, 3, 2);
                }
            }
        }
        for (var z = Depth - 1; z >= 0; z--)
        {
            for (var x = Width - 1; x >= 0; x--)
            {
                var cell = CellAt(x, z);
                for (var index = cell.First; index < cell.First + cell.Count; index++)
                {
                    Relax(distances, index, 2, 1);
                    Relax(distances, index, 1, 0);
                }
            }
        }
        var limit = radius * 2;
        for (var index = 0; index < Spans.Length; index++)
            if (distances[index] < limit) Spans[index].Area = NullArea;
    }

    /// <summary>The distance at <paramref name="index"/> through its neighbour the way <paramref name="direction"/>, and
    /// through that one's neighbour the way <paramref name="turn"/>.</summary>
    private void Relax(ushort[] distances, int index, int direction, int turn)
    {
        var beside = Spans[index].Connected[direction];
        if (beside == None) return;
        Through(distances, index, beside, StraightStep);
        var corner = Spans[beside].Connected[turn];
        if (corner != None) Through(distances, index, corner, CornerStep);
    }

    private static void Through(ushort[] distances, int index, uint from, ushort step)
    {
        var through = Math.Min(distances[from] + step, Far);
        if (through < distances[index]) distances[index] = (ushort)through;
    }

    private struct Sweep
    {
        /// <summary>The region of the row before it joins: nought for none, <see cref="Several"/> for more than one.</summary>
        public ushort Joins;
        /// <summary>How many of its spans join <see cref="Joins"/>.</summary>
        public int Joining;
        public ushort Region;
        public const ushort Several = ushort.MaxValue;
    }

    /// <summary>Cuts what can be stood on into regions: each row is swept into runs, and a run carries on the region of
    /// the run before it when it is the only one to, so no region has a hole, and every one is a piece a contour can go
    /// round. Groups of regions joined to each other covering fewer than <paramref name="leastCells"/> are dropped: the
    /// top of a crate, a ledge too small to matter.</summary>
    public void BuildRegions(int leastCells)
    {
        var sweeps = new List<Sweep>();
        // How many spans of this row join each region of the last.
        var joins = new List<int>();
        var nextRegion = 1;
        for (var z = 0; z < Depth; z++)
        {
            sweeps.Clear();
            sweeps.Add(default);
            joins.Clear();
            for (var region = 0; region <= nextRegion; region++) joins.Add(0);
            for (var x = 0; x < Width; x++)
            {
                var cell = CellAt(x, z);
                for (var index = cell.First; index < cell.First + cell.Count; index++)
                {
                    ref var span = ref Spans[index];
                    if (span.Area == NullArea) continue;
                    // Along the row, from the left.
                    ushort sweep = 0;
                    var left = Neighbour(index, 0);
                    if (left != None && Spans[left].Area == span.Area) sweep = Spans[left].Region;
                    if (sweep == 0)
                    {
                        sweeps.Add(default);
                        sweep = (ushort)(sweeps.Count - 1);
                    }
                    // The row before.
                    var behind = Neighbour(index, 3);
                    if (behind != None)
                    {
                        ref readonly var before = ref Spans[behind];
                        if (before.Region != 0 && before.Area == span.Area)
                        {
                            var run = CollectionsMarshal.AsSpan(sweeps);
                            ref var swept = ref run[sweep];
                            if (swept.Joins == 0 || swept.Joins == before.Region)
                            {
                                swept.Joins = before.Region;
                                swept.Joining++;
                                joins[before.Region]++;
                            }
                            else swept.Joins = Sweep.Several;
                        }
                    }
                    span.Region = sweep;
                }
            }
            // Each sweep its region: the one before, if it is that one's only carrying on; a new one otherwise.
            var sweptRow = CollectionsMarshal.AsSpan(sweeps);
            for (var index = 1; index < sweptRow.Length; index++)
            {
                ref var swept = ref sweptRow[index];
                if (swept.Joins != Sweep.Several && swept.Joins != 0 && joins[swept.Joins] == swept.Joining) swept.Region = swept.Joins;
                else
                {
                    if (nextRegion >= ushort.MaxValue) throw new InvalidOperationException("too many regions of floor to bake");
                    swept.Region = (ushort)nextRegion++;
                }
            }
            for (var x = 0; x < Width; x++)
            {
                var cell = CellAt(x, z);
                for (var index = cell.First; index < cell.First + cell.Count; index++)
                {
                    ref var span = ref Spans[index];
                    if (span.Region != 0) span.Region = sweptRow[span.Region].Region;
                }
            }
        }
        DropSmall(nextRegion, leastCells);
    }

    /// <summary>Drops the groups of joined regions smaller than <paramref name="leastCells"/>, and numbers what is left
    /// from one.</summary>
    private void DropSmall(int count, int leastCells)
    {
        var sizes = new int[count];
        // The groups, by joining the regions that touch.
        var parents = new int[count];
        for (var region = 0; region < count; region++) parents[region] = region;
        for (var index = 0; index < Spans.Length; index++)
        {
            var region = Spans[index].Region;
            if (region == 0) continue;
            sizes[region]++;
            for (var direction = 0; direction < 4; direction++)
            {
                var beside = Neighbour(index, direction);
                if (beside == None) continue;
                var other = Spans[beside].Region;
                if (other != 0 && other != region) Unite(parents, region, other);
            }
        }
        var groupSizes = new int[count];
        for (var region = 1; region < count; region++) groupSizes[Find(parents, region)] += sizes[region];
        var renumbered = new ushort[count];
        ushort next = 1;
        for (var region = 1; region < count; region++)
        {
            if (sizes[region] == 0 || groupSizes[Find(parents, region)] < leastCells) continue;
            renumbered[region] = next++;
        }
        for (var index = 0; index < Spans.Length; index++) Spans[index].Region = renumbered[Spans[index].Region];
        RegionCount = next;
    }

    private static int Find(int[] parents, int region)
    {
        var at = region;
        while (parents[at] != at)
        {
            parents[at] = parents[parents[at]];
            at = parents[at];
        }
        return at;
    }

    private static void Unite(int[] parents, int first, int second)
    {
        var firstRoot = Find(parents, first);
        var secondRoot = Find(parents, second);
        if (firstRoot != secondRoot) parents[Math.Max(firstRoot, secondRoot)] = Math.Min(firstRoot, secondRoot);
    }
}
