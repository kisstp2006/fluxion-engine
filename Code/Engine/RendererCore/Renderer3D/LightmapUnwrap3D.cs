// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>Lightmap UVs for a mesh that has none: its surface cut into charts, pieces whose triangles face within
/// sixty degrees of the first one's way across shared edges, each laid flat on the plane across that way, and packed
/// into a square in rows, tallest first, with a gap of <see cref="GapTexels"/> round each at the texels a unit it is
/// made for, so that two charts are twice that apart: as far as a bicubic read reaches. Each chart keeps its size in
/// the world against the others. A vertex on the edge of two charts becomes one in each.</summary>
internal static class LightmapUnwrap3D
{
    /// <summary>A triangle's doubled area squared, under which it faces no way.</summary>
    private const float LeastAreaSquared = 1e-20f;
    /// <summary>How much wider than its charts' area the square they are packed in is, for what lies empty between them.</summary>
    private const float PackingRoom = 1.1f;
    /// <summary>How far from a chart's way a triangle may face and still join it: sixty degrees.</summary>
    private const float JoinFacing = 0.5f;
    public const int GapTexels = 2;
    /// <summary>How much the square grows by each time the charts do not fit in it.</summary>
    private const float Growth = 1.05f;
    /// <summary>Places nearer than this, in the mesh's units, are one where triangles meet.</summary>
    private const float Weld = 1e-5f;

    public static Mesh3D Unwrap(Mesh3D mesh, float texelsPerUnit)
    {
        if (mesh.Skinned || mesh.MorphCount > 0)
            throw new InvalidOperationException($"{mesh.Name} bends: the probes light what moves, not a lightmap");
        var indices = mesh.Indices;
        var triangles = indices.Length / 3;
        var positions = mesh.Positions;
        var facing = new Vector3[triangles];
        for (var triangle = 0; triangle < triangles; triangle++)
        {
            var (first, second, third) = (positions[indices[triangle * 3]], positions[indices[triangle * 3 + 1]], positions[indices[triangle * 3 + 2]]);
            var cross = Vector3.Cross(second - first, third - first);
            facing[triangle] = cross.LengthSquared() > LeastAreaSquared ? Vector3.Normalize(cross) : Vector3.UnitY;
        }
        // The triangles round each edge, by their corners' places welded.
        var placeOf = new Dictionary<(long, long, long), int>();
        var welded = new int[positions.Length];
        for (var vertex = 0; vertex < positions.Length; vertex++)
        {
            var key = ((long)MathF.Round(positions[vertex].X / Weld), (long)MathF.Round(positions[vertex].Y / Weld), (long)MathF.Round(positions[vertex].Z / Weld));
            if (!placeOf.TryGetValue(key, out var place)) placeOf[key] = place = placeOf.Count;
            welded[vertex] = place;
        }
        var edges = new Dictionary<(int, int), List<int>>();
        for (var triangle = 0; triangle < triangles; triangle++)
            for (var corner = 0; corner < 3; corner++)
            {
                var (from, to) = (welded[indices[triangle * 3 + corner]], welded[indices[triangle * 3 + (corner + 1) % 3]]);
                var key = from < to ? (from, to) : (to, from);
                if (!edges.TryGetValue(key, out var round)) edges[key] = round = [];
                round.Add(triangle);
            }
        // Charts, grown across edges from each triangle not yet in one.
        var chartOf = new int[triangles];
        Array.Fill(chartOf, -1);
        var chartWays = new List<Vector3>();
        var waiting = new Queue<int>();
        for (var seed = 0; seed < triangles; seed++)
        {
            if (chartOf[seed] >= 0) continue;
            var chart = chartWays.Count;
            chartWays.Add(facing[seed]);
            chartOf[seed] = chart;
            waiting.Enqueue(seed);
            while (waiting.TryDequeue(out var triangle))
                for (var corner = 0; corner < 3; corner++)
                {
                    var (from, to) = (welded[indices[triangle * 3 + corner]], welded[indices[triangle * 3 + (corner + 1) % 3]]);
                    foreach (var next in edges[from < to ? (from, to) : (to, from)])
                        if (chartOf[next] < 0 && Vector3.Dot(facing[next], facing[seed]) >= JoinFacing)
                        {
                            chartOf[next] = chart;
                            waiting.Enqueue(next);
                        }
                }
        }
        // Each chart's vertices laid flat on its plane: a vertex in two charts is split.
        var newOf = new Dictionary<(int Chart, uint Vertex), uint>();
        var source = new List<uint>();
        var flat = new List<Vector2>();
        var newIndices = new uint[indices.Length];
        var chartCount = chartWays.Count;
        var low = new Vector2[chartCount];
        var high = new Vector2[chartCount];
        Array.Fill(low, new Vector2(float.MaxValue));
        Array.Fill(high, new Vector2(float.MinValue));
        var axes = new (Vector3 U, Vector3 V)[chartCount];
        for (var chart = 0; chart < chartCount; chart++)
        {
            var way = chartWays[chart];
            var helper = Axes.Beside(way);
            var u = Vector3.Normalize(Vector3.Cross(helper, way));
            axes[chart] = (u, Vector3.Cross(way, u));
        }
        var vertexChart = new List<int>();
        for (var at = 0; at < indices.Length; at++)
        {
            var chart = chartOf[at / 3];
            if (!newOf.TryGetValue((chart, indices[at]), out var made))
            {
                newOf[(chart, indices[at])] = made = (uint)source.Count;
                source.Add(indices[at]);
                vertexChart.Add(chart);
                var place = positions[indices[at]];
                var laid = new Vector2(Vector3.Dot(place, axes[chart].U), Vector3.Dot(place, axes[chart].V));
                flat.Add(laid);
                (low[chart], high[chart]) = (Vector2.Min(low[chart], laid), Vector2.Max(high[chart], laid));
            }
            newIndices[at] = made;
        }
        // The charts packed in rows, tallest first, into the smallest square of the guesses that holds them.
        var sizes = new Vector2[chartCount];
        var area = 0f;
        for (var chart = 0; chart < chartCount; chart++)
        {
            sizes[chart] = Vector2.Max(high[chart] - low[chart], new Vector2(Least.Length));
            area += sizes[chart].X * sizes[chart].Y;
        }
        var order = Enumerable.Range(0, chartCount).OrderByDescending(chart => sizes[chart].Y).ToArray();
        var gap = GapTexels / MathF.Max(texelsPerUnit, Least.Size);
        var side = MathF.Sqrt(area) * PackingRoom + 2 * gap;
        var corners = new Vector2[chartCount];
        while (!Pack(order, sizes, gap, side, corners)) side *= Growth;
        var lightmapUvs = new Vector2[source.Count];
        for (var vertex = 0; vertex < source.Count; vertex++)
        {
            var chart = vertexChart[vertex];
            lightmapUvs[vertex] = (flat[vertex] - low[chart] + corners[chart]) / side;
        }
        var (newPositions, newNormals, newUvs) = (new Vector3[source.Count], new Vector3[source.Count], new Vector2[source.Count]);
        var outlines = mesh.OutlineNormals is null ? null : new Vector3[source.Count];
        for (var vertex = 0; vertex < source.Count; vertex++)
        {
            var from = (int)source[vertex];
            (newPositions[vertex], newNormals[vertex], newUvs[vertex]) = (positions[from], mesh.Normals[from], mesh.Uvs[from]);
            if (outlines is not null) outlines[vertex] = mesh.OutlineNormals![from];
        }
        return new Mesh3D(newPositions, newNormals, newUvs, newIndices, mesh.Surfaces)
        {
            Name = mesh.Name, OutlineNormals = outlines, LightmapUvs = lightmapUvs, LightmapSide = side,
            LightmapTexels = (int)MathF.Ceiling(side * texelsPerUnit),
        };
    }

    /// <summary>Whether the charts fit in a square <paramref name="side"/> across in rows, each with
    /// <paramref name="gap"/> round it; their lower corners in <paramref name="corners"/>.</summary>
    private static bool Pack(int[] order, Vector2[] sizes, float gap, float side, Vector2[] corners)
    {
        var (x, y, row) = (0f, 0f, 0f);
        foreach (var chart in order)
        {
            var size = sizes[chart] + new Vector2(2 * gap);
            if (size.X > side) return false;
            if (x + size.X > side) (x, y, row) = (0, y + row, 0);
            if (y + size.Y > side) return false;
            corners[chart] = new Vector2(x + gap, y + gap);
            (x, row) = (x + size.X, MathF.Max(row, size.Y));
        }
        return true;
    }
}
