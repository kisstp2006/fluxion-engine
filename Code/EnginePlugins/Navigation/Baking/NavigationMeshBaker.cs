// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>A box on the ground a bake keeps to: only what is between its two corners, x and z, is kept, cut straight
/// at them.</summary>
public readonly record struct NavigationBakeBounds(Vector3 Low, Vector3 High);

/// <summary>What a navigation mesh is baked for, and how finely.</summary>
public readonly record struct NavigationBakeSettings()
{
    public const float DefaultCellSize = 0.25f;
    public const float DefaultCellHeight = 0.25f;
    public const float DefaultAgentHeight = 1.5f;
    public const float DefaultAgentRadius = 0.5f;
    public const float DefaultAgentMaxClimb = 0.25f;
    public const float DefaultAgentMaxSlope = MathF.PI / 4;
    public const float DefaultMinRegionArea = 1;
    public const float DefaultEdgeMaxError = 1.3f;
    public const float DefaultEdgeMaxLength = 12;
    public const float DefaultDetailSampleDistance = 0.5f;

    /// <summary>A cell's side on the ground, and its step up: smaller is truer and slower.</summary>
    public float CellSize { get; init; } = DefaultCellSize;
    public float CellHeight { get; init; } = DefaultCellHeight;
    /// <summary>The agent: how tall, how wide from its middle, how high a step it climbs, and the steepest slope it
    /// walks up, in radians.</summary>
    public float AgentHeight { get; init; } = DefaultAgentHeight;
    public float AgentRadius { get; init; } = DefaultAgentRadius;
    public float AgentMaxClimb { get; init; } = DefaultAgentMaxClimb;
    public float AgentMaxSlope { get; init; } = DefaultAgentMaxSlope;
    /// <summary>Pieces of floor smaller than this, in square metres, are left out.</summary>
    public float MinRegionArea { get; init; } = DefaultMinRegionArea;
    /// <summary>How far an edge along a wall may stray from the cells, in cells, and how long it may be, in metres:
    /// nought for any length.</summary>
    public float EdgeMaxError { get; init; } = DefaultEdgeMaxError;
    public float EdgeMaxLength { get; init; } = DefaultEdgeMaxLength;
    /// <summary>How far apart the heights sampled inside each polygon are, in metres; nought samples none, and a
    /// polygon's height is its corners'.</summary>
    public float DetailSampleDistance { get; init; } = DefaultDetailSampleDistance;
    /// <summary>Only what is inside is kept, cut straight at its sides. What is round them is still looked at, as far
    /// as the agent's radius and a little more, so the mesh is not worn back from where it is cut: two meshes cut along
    /// one line meet there. None keeps all.</summary>
    public NavigationBakeBounds? Bounds { get; init; }
}

/// <summary>The triangles a navigation mesh is baked from: wound counter-clockwise seen from outside, so what faces up
/// is floor.</summary>
public sealed class NavigationBakeInput
{
    public List<Vector3> Vertices { get; } = [];
    /// <summary>Three corner indices a triangle.</summary>
    public List<uint> Indices { get; } = [];
    /// <summary>Runs of triangles (first and how many) that each close a convex solid: a box, a ball, a hull. Filled to
    /// the top, so there is no floor inside them, as there would be inside a box standing on the floor if only its
    /// faces were laid down. The rest are surfaces.</summary>
    public List<(int First, int Count)> Solids { get; } = [];

    public const int UsualRoundSides = 12;
    internal const int LeastRoundSides = 3, MostRoundSides = 64;

    /// <summary>How many sides a ball, a capsule or a cylinder is given as it is made into triangles, 3 to 64: more keeps ways closer
    /// round it, and takes longer to bake.</summary>
    public int RoundSides { get; set => field = Math.Clamp(value, LeastRoundSides, MostRoundSides); } = UsualRoundSides;

    public int TriangleCount => Indices.Count / 3;

    public void Clear()
    {
        Vertices.Clear();
        Indices.Clear();
        Solids.Clear();
    }

    /// <summary>A vertex: its index.</summary>
    public uint AddVertex(Vector3 vertex)
    {
        Vertices.Add(vertex);
        return (uint)(Vertices.Count - 1);
    }

    /// <summary>A triangle of the vertices from <paramref name="first"/>, turned round when <paramref name="mirrored"/>.</summary>
    public void AddTriangle(uint first, uint a, uint b, uint c, bool mirrored = false)
    {
        Indices.Add(first + a);
        Indices.Add(first + (mirrored ? c : b));
        Indices.Add(first + (mirrored ? b : c));
    }

    /// <summary>The triangles added since <paramref name="firstTriangle"/>, one solid.</summary>
    public void CloseSolid(int firstTriangle)
    {
        var count = TriangleCount - firstTriangle;
        if (count > 0) Solids.Add((firstTriangle, count));
    }
}

/// <summary>From triangles to a navigation mesh: the solid in columns, what can be stood on kept, worn back from the
/// walls by the agent's radius, cut into regions, outlined, and the outlines made polygons.</summary>
public static class NavigationMeshBaker
{
    private const float LeastCell = 0.01f;
    private const float SteepestSlope = 1.4f;
    private const int BorderCells = 3;
    private const int MostClipped = 16;
    private const float WeldScale = 1000;

    /// <summary>The mesh of <paramref name="input"/>'s floor; <paramref name="badOutlines"/> says how many outlines could
    /// not be cut into triangles whole, some floor left out.</summary>
    public static NavigationMesh Bake(NavigationBakeInput input, in NavigationBakeSettings settings, out int badOutlines)
    {
        badOutlines = 0;
        var agent = new NavigationAgentSize(settings.AgentHeight, settings.AgentRadius, settings.AgentMaxClimb, settings.AgentMaxSlope);
        var vertices = CollectionsMarshal.AsSpan(input.Vertices);
        var indices = CollectionsMarshal.AsSpan(input.Indices);
        if (indices.Length < 3 || vertices.IsEmpty) return new NavigationMesh([], [], agent);
        var low = vertices[0];
        var high = low;
        foreach (var vertex in vertices[1..])
        {
            low = Vector3.Min(low, vertex);
            high = Vector3.Max(high, vertex);
        }
        var cellSize = MathF.Max(settings.CellSize, LeastCell);
        var cellHeight = MathF.Max(settings.CellHeight, LeastCell);
        // Room above the highest floor for the agent to stand.
        high.Y += settings.AgentHeight + cellHeight;
        if (settings.Bounds is { } bounds)
        {
            // What is round the bounds, as far as the radius wears and a few cells more, so nothing is worn back from
            // where the mesh is cut.
            var border = MathF.Ceiling(settings.AgentRadius / cellSize) * cellSize + BorderCells * cellSize;
            low.X = MathF.Max(low.X, MathF.Min(bounds.Low.X, bounds.High.X) - border);
            low.Z = MathF.Max(low.Z, MathF.Min(bounds.Low.Z, bounds.High.Z) - border);
            high.X = MathF.Min(high.X, MathF.Max(bounds.Low.X, bounds.High.X) + border);
            high.Z = MathF.Min(high.Z, MathF.Max(bounds.Low.Z, bounds.High.Z) + border);
            if (low.X >= high.X || low.Z >= high.Z) return new NavigationMesh([], [], agent);
        }
        var height = (int)MathF.Ceiling(settings.AgentHeight / cellHeight);
        var climb = (int)MathF.Floor(settings.AgentMaxClimb / cellHeight);
        // Walking across a cell of a slope no steeper than the agent walks, the floor rises as much as this: a step
        // between neighbours, however little the agent climbs, or a slope is cut up by its own rounding.
        var rise = (int)MathF.Ceiling(cellSize * MathF.Tan(Math.Clamp(settings.AgentMaxSlope, 0, SteepestSlope)) / cellHeight);
        var reach = Math.Max(climb, rise);
        var radius = (int)MathF.Ceiling(settings.AgentRadius / cellSize);
        var field = new Heightfield(low, high, cellSize, cellHeight);
        var triangleCount = indices.Length / 3;
        var inSolid = new bool[triangleCount];
        foreach (var (first, count) in input.Solids)
        {
            var start = Math.Min(first, triangleCount);
            var end = Math.Min(start + count, triangleCount);
            inSolid.AsSpan(start, end - start).Fill(true);
            field.RasterizeSolid(vertices, indices.Slice(start * 3, (end - start) * 3), settings.AgentMaxSlope, climb);
        }
        for (var triangle = 0; triangle < triangleCount; triangle++)
        {
            if (inSolid[triangle]) continue;
            var first = vertices[(int)indices[triangle * 3]];
            var second = vertices[(int)indices[triangle * 3 + 1]];
            var third = vertices[(int)indices[triangle * 3 + 2]];
            var area = Heightfield.Walkable(first, second, third, settings.AgentMaxSlope) ? Heightfield.WalkableArea : Heightfield.NullArea;
            field.Rasterize(first, second, third, area, climb);
        }
        field.FilterLowObstacles(climb);
        field.FilterLedges(height, reach, Math.Max(climb, 2 * rise));
        field.FilterLowCeilings(height);
        var compact = new CompactHeightfield(field, height, reach);
        compact.Erode(radius);
        compact.BuildRegions((int)MathF.Max(0, MathF.Ceiling(settings.MinRegionArea / (cellSize * cellSize))));
        var outlines = Contours.Build(compact, settings.EdgeMaxError, (int)MathF.Ceiling(settings.EdgeMaxLength / cellSize));
        var mesh = PolygonMesh.Build(outlines);
        badOutlines = mesh.BadOutlines;
        var placed = new List<Vector3>(mesh.Vertices.Count);
        foreach (var vertex in mesh.Vertices) placed.Add(low + new Vector3(vertex.X * cellSize, vertex.Y * cellHeight, vertex.Z * cellSize));
        var polygons = mesh.Polygons;
        if (settings.Bounds is { } cut) (placed, polygons) = ClipToBounds(placed, polygons, cut);
        var baked = new NavigationMesh(placed.ToArray(), polygons.ToArray(), agent);
        if (settings.DetailSampleDistance > 0) SampleHeights(baked, compact, settings.DetailSampleDistance);
        return baked;
    }

    /// <summary>Each polygon cut straight at the bounds on the ground: what is outside goes, a polygon of more than six
    /// corners is cut into a fan, the corners welded again where they meet, and each polygon told again which is
    /// across each of its edges.</summary>
    private static (List<Vector3>, List<NavigationPolygon>) ClipToBounds(List<Vector3> vertices, List<NavigationPolygon> polygons, NavigationBakeBounds bounds)
    {
        var lowX = MathF.Min(bounds.Low.X, bounds.High.X);
        var lowZ = MathF.Min(bounds.Low.Z, bounds.High.Z);
        var highX = MathF.Max(bounds.Low.X, bounds.High.X);
        var highZ = MathF.Max(bounds.Low.Z, bounds.High.Z);
        var keptVertices = new List<Vector3>();
        var keptPolygons = new List<NavigationPolygon>();
        var welded = new Dictionary<(int, int, int), uint>();
        Span<Vector3> first = stackalloc Vector3[MostClipped], second = stackalloc Vector3[MostClipped];
        Span<uint> kept = stackalloc uint[MostClipped];
        foreach (var polygon in polygons)
        {
            var count = (int)polygon.Count;
            for (var corner = 0; corner < count; corner++) first[corner] = vertices[(int)polygon.Corners[corner]];
            // Against each of the four sides.
            count = ClipSide(first[..count], second, alongZ: false, lowX, keepAbove: true);
            count = ClipSide(second[..count], first, alongZ: false, highX, keepAbove: false);
            count = ClipSide(first[..count], second, alongZ: true, lowZ, keepAbove: true);
            count = ClipSide(second[..count], first, alongZ: true, highZ, keepAbove: false);
            // Corners in the same place are one.
            var keptCount = 0;
            foreach (var vertex in first[..count])
            {
                var index = Weld(welded, keptVertices, vertex);
                if (keptCount > 0 && kept[keptCount - 1] == index) continue;
                kept[keptCount++] = index;
            }
            if (keptCount > 1 && kept[0] == kept[keptCount - 1]) keptCount--;
            if (keptCount < 3) continue;
            // A fan of pieces of no more than six corners, each convex as the whole is.
            for (var start = 1; start + 1 < keptCount;)
            {
                var end = Math.Min(start + NavigationMesh.MaxVertices - 2, keptCount - 1);
                var piece = NavigationPolygon.Empty(polygon.Area);
                piece.Corners[0] = kept[0];
                var corners = 1;
                for (var corner = start; corner <= end; corner++) piece.Corners[corners++] = kept[corner];
                piece.Count = (byte)corners;
                keptPolygons.Add(piece);
                start = end;
            }
        }
        PolygonMesh.Connect(CollectionsMarshal.AsSpan(keptPolygons));
        return (keptVertices, keptPolygons);
    }

    /// <summary>The part of a convex polygon on the kept side of where x, or z, is <paramref name="at"/>: above it with
    /// <paramref name="keepAbove"/>, below otherwise.</summary>
    private static int ClipSide(ReadOnlySpan<Vector3> polygon, Span<Vector3> output, bool alongZ, float at, bool keepAbove)
    {
        if (polygon.IsEmpty) return 0;
        var count = 0;
        var previous = polygon.Length - 1;
        for (var index = 0; index < polygon.Length; index++)
        {
            var from = polygon[previous];
            var to = polygon[index];
            var fromAlong = alongZ ? from.Z : from.X;
            var toAlong = alongZ ? to.Z : to.X;
            var fromInside = keepAbove ? fromAlong - at : at - fromAlong;
            var toInside = keepAbove ? toAlong - at : at - toAlong;
            if ((fromInside >= 0) != (toInside >= 0))
            {
                if (count < output.Length) output[count] = Vector3.Lerp(from, to, fromInside / (fromInside - toInside));
                count++;
            }
            if (toInside >= 0)
            {
                if (count < output.Length) output[count] = to;
                count++;
            }
            previous = index;
        }
        return Math.Min(count, output.Length);
    }

    /// <summary>The index of the corner at <paramref name="vertex"/>, a new one unless one is there already, within a
    /// thousandth of a metre.</summary>
    private static uint Weld(Dictionary<(int, int, int), uint> welded, List<Vector3> vertices, Vector3 vertex)
    {
        var key = ((int)MathF.Round(vertex.X * WeldScale), (int)MathF.Round(vertex.Y * WeldScale), (int)MathF.Round(vertex.Z * WeldScale));
        ref var index = ref CollectionsMarshal.GetValueRefOrAddDefault(welded, key, out var known);
        if (known) return index;
        vertices.Add(vertex);
        index = (uint)(vertices.Count - 1);
        return index;
    }

    /// <summary>Heights sampled inside each polygon, <paramref name="step"/> apart: of the floors in the cell under a
    /// sample, the one nearest the polygon as its corners make it.</summary>
    private static void SampleHeights(NavigationMesh mesh, CompactHeightfield field, float step)
    {
        var details = new NavigationDetail[mesh.Polygons.Length];
        var heights = new List<float>();
        for (var index = 0; index < mesh.Polygons.Length; index++)
        {
            var (low, high) = mesh.BoxOf((uint)index);
            var width = Math.Min((int)MathF.Floor((high.X - low.X) / step) + 2, ushort.MaxValue);
            var depth = Math.Min((int)MathF.Floor((high.Z - low.Z) / step) + 2, ushort.MaxValue);
            var detail = new NavigationDetail(low.X, low.Z, step, (ushort)width, (ushort)depth, (uint)heights.Count);
            details[index] = detail;
            // A height to choose the floor by where a sample is off the polygon: the middle of its corners.
            ref readonly var polygon = ref mesh.Polygons[index];
            var middle = 0f;
            for (var corner = 0; corner < polygon.Count; corner++) middle += mesh.Vertices[polygon.Corners[corner]].Y;
            middle /= polygon.Count;
            for (var z = 0; z < depth; z++)
                for (var x = 0; x < width; x++)
                {
                    var at = new Vector3(detail.X + x * step, 0, detail.Z + z * step);
                    heights.Add(FloorNear(field, at, mesh.PlanarHeight((uint)index, at) ?? middle));
                }
        }
        mesh.SetDetail(details, heights.ToArray());
    }

    /// <summary>The height of the floor in the cell under <paramref name="at"/> nearest <paramref name="near"/>, or
    /// NaN.</summary>
    private static float FloorNear(CompactHeightfield field, Vector3 at, float near)
    {
        var alongX = (at.X - field.Origin.X) / field.CellSize;
        var alongZ = (at.Z - field.Origin.Z) / field.CellSize;
        if (alongX < 0 || alongZ < 0) return float.NaN;
        var x = (int)MathF.Floor(alongX);
        var z = (int)MathF.Floor(alongZ);
        if (x >= field.Width || z >= field.Depth) return float.NaN;
        var cell = field.CellAt(x, z);
        var best = float.NaN;
        var bestDistance = float.PositiveInfinity;
        foreach (var span in field.Spans.AsSpan(cell.First, cell.Count))
        {
            var height = field.Origin.Y + span.Floor * field.CellHeight;
            var distance = MathF.Abs(height - near);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = height;
        }
        return best;
    }
}
