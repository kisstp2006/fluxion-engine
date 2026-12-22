// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Resources;
using Fluxion.Renderer3D;

/// <summary>Meshes made of fewer triangles: how few, how near the surface they were, and what must not move.</summary>
static class Simplifying
{
    private const float Near = 1e-4f;

    public static void Run(Action<bool, string> check)
    {
        Ball(check);
        Sheets(check);
        Skin(check);
    }

    private static void Ball(Action<bool, string> check)
    {
        // Its picture is wrapped round it once: a seam runs down one side.
        var ball = Mesh3D.Sphere(1, 64, 32);
        var before = ball.Indices.Length / 3;
        var fewer = ball.Simplified(0.25f, 0.05f);
        var after = fewer.Indices.Length / 3;
        check(Limit.AtMost(after, before * 0.3), $"a ball of {before} triangles is made of a quarter: {after}");
        check(IsClosed(fewer), "it is closed still, its seam too");
        var (facing, crossing) = (1f, 0f);
        for (var at = 0; at < fewer.Indices.Length; at += 3)
        {
            var (a, b, c) = Triangle(fewer, at);
            facing = MathF.Min(facing, Vector3.Dot(Vector3.Normalize(Vector3.Cross(b - a, c - a)), Vector3.Normalize(a + b + c)));
            var (low, high) = (1f, 0f);
            for (var corner = at; corner < at + 3; corner++)
            {
                // At the poles every place on the picture's edge is one.
                if (MathF.Abs(fewer.Positions[fewer.Indices[corner]].Y) > 1 - Near) continue;
                var across = fewer.Uvs[fewer.Indices[corner]].X;
                (low, high) = (MathF.Min(low, across), MathF.Max(high, across));
            }
            crossing = MathF.Max(crossing, high - low);
        }
        check(Limit.Above(facing, 0.2), "every triangle faces out, none stands across the surface");
        check(Limit.Below(crossing, 0.5), "and none has a picture that runs the whole way round: each side of the seam keeps its vertices");
        check(Limit.AtLeast(ball.Simplified(0, 0.0001f).Indices.Length, ball.Indices.Length * 0.8), "with no error allowed it keeps nearly all it had");
        check(ball.Simplified(1).Indices.Length <= ball.Indices.Length && fewer.VertexCount < ball.VertexCount, "vertices no longer used are left out");
    }

    private static void Sheets(Action<bool, string> check)
    {
        const int Cells = 16;
        var flat = Sheet(Cells, Cells, place => place, 1);
        var fewer = flat.Simplified(0);
        check(fewer.Indices.Length / 3 <= 8 && MathF.Abs(AreaOf(fewer, 0) - Cells * Cells) < Near, $"a flat sheet is left with {fewer.Indices.Length / 3} triangles and is the same square");
        var squeezed = Sheet(Cells, Cells, place => place with { X = place.X * place.X }, 1).Simplified(0);
        check(squeezed.Indices.Length > fewer.Indices.Length * 4, $"one whose picture lies unevenly keeps the corners the picture needs: {squeezed.Indices.Length / 3} triangles");

        var halves = Sheet(Cells, Cells, place => place, 2);
        var both = halves.Simplified(0);
        check(both.Surfaces.Length == 2 && both.Indices.Length / 3 <= 12, $"two surfaces side by side are left with {both.Indices.Length / 3} triangles");
        for (var surface = 0; surface < 2; surface++)
        {
            var side = surface;
            check(MathF.Abs(AreaOf(both, surface) - Cells * Cells / 2) < Near
                  && CornersOf(both, surface).All(corner => side == 0 ? corner.X <= Cells / 2 : corner.X >= Cells / 2), $"surface {surface} is the same half");
        }
        var line = CornersOf(both, 0).Where(corner => corner.X == Cells / 2).ToHashSet();
        check(line.SetEquals(CornersOf(both, 1).Where(corner => corner.X == Cells / 2)), "and they meet corner to corner, with no gap");
    }

    private static void Skin(Action<bool, string> check)
    {
        // Two sheets, one half over the other, each on a joint of its own: they are never joined.
        const int Cells = 8;
        var (one, count) = (Sheet(Cells, Cells, place => place, 1), (Cells + 1) * (Cells + 1));
        var positions = one.Positions.Concat(one.Positions.Select(place => place + new Vector3(Cells / 2, 0, 0))).ToArray();
        var both = new Mesh3D(positions, [.. one.Normals, .. one.Normals], [.. one.Uvs, .. one.Uvs],
            [.. one.Indices, .. one.Indices.Select(index => index + (uint)count)], [new MeshSurface3D(0, one.Indices.Length * 2, default)])
        {
            Joints = [.. Enumerable.Range(0, count * 2 * 4).Select(slot => (ushort)(slot % 4 == 0 ? slot / 4 / count : 0))],
            Weights = [.. Enumerable.Repeat(Vector4.UnitX, count * 2)],
            Morphs = [[new MorphDelta3D(0, Vector3.UnitY, Vector3.Zero), new MorphDelta3D(count / 2, Vector3.UnitY, Vector3.Zero)]],
        };
        var fewer = both.Simplified(0);
        var mixed = 0;
        for (var at = 0; at < fewer.Indices.Length; at += 3)
            if (Enumerable.Range(at, 3).Select(corner => fewer.Joints![fewer.Indices[corner] * 4]).Distinct().Count() > 1) mixed++;
        check(fewer.Skinned && mixed == 0 && MathF.Abs(AreaOf(fewer, 0) - 2 * Cells * Cells) < Near, "parts that lie on each other are not joined, and each keeps its joint");
        check(fewer.Morphs![0].Length == 1 && fewer.Positions[fewer.Morphs[0][0].Vertex] == both.Positions[0], "a morph stays with the vertices that are left");
    }

    /// <summary>A flat sheet of cells a unit wide in <paramref name="surfaces"/> surfaces side by side, its picture laid
    /// as <paramref name="picture"/> says.</summary>
    private static Mesh3D Sheet(int wide, int deep, Func<Vector2, Vector2> picture, int surfaces)
    {
        var places = (from z in Enumerable.Range(0, deep + 1) from x in Enumerable.Range(0, wide + 1) select new Vector3(x, 0, z)).ToArray();
        var indices = new List<uint>();
        var runs = new MeshSurface3D[surfaces];
        for (var surface = 0; surface < surfaces; surface++)
        {
            var first = indices.Count;
            for (var z = 0; z < deep; z++)
                for (var x = wide * surface / surfaces; x < wide * (surface + 1) / surfaces; x++)
                {
                    var (corner, below) = ((uint)(z * (wide + 1) + x), (uint)((z + 1) * (wide + 1) + x));
                    indices.AddRange([corner, below, below + 1, corner, below + 1, corner + 1]);
                }
            runs[surface] = new MeshSurface3D(first, indices.Count - first, default);
        }
        return new Mesh3D(places, [.. places.Select(_ => Vector3.UnitY)], [.. places.Select(place => picture(new Vector2(place.X / wide, place.Z / deep)))],
            [.. indices], runs);
    }

    private static (Vector3 A, Vector3 B, Vector3 C) Triangle(Mesh3D mesh, int at) =>
        (mesh.Positions[mesh.Indices[at]], mesh.Positions[mesh.Indices[at + 1]], mesh.Positions[mesh.Indices[at + 2]]);

    private static IEnumerable<Vector3> CornersOf(Mesh3D mesh, int surface) =>
        Enumerable.Range(mesh.Surfaces[surface].FirstIndex, mesh.Surfaces[surface].IndexCount).Select(at => mesh.Positions[mesh.Indices[at]]);

    private static float AreaOf(Mesh3D mesh, int surface)
    {
        var area = 0f;
        for (var at = mesh.Surfaces[surface].FirstIndex; at < mesh.Surfaces[surface].FirstIndex + mesh.Surfaces[surface].IndexCount; at += 3)
        {
            var (a, b, c) = Triangle(mesh, at);
            area += Vector3.Cross(b - a, c - a).Length() / 2;
        }
        return area;
    }

    /// <summary>Whether each edge is gone along as often one way as the other, by the places of its ends.</summary>
    private static bool IsClosed(Mesh3D mesh)
    {
        var edges = new Dictionary<(Vector3, Vector3), int>();
        static Vector3 Rounded(Vector3 place) => new(MathF.Round(place.X, 3), MathF.Round(place.Y, 3), MathF.Round(place.Z, 3));
        for (var at = 0; at < mesh.Indices.Length; at++)
        {
            var (from, to) = (Rounded(mesh.Positions[mesh.Indices[at]]), Rounded(mesh.Positions[mesh.Indices[at % 3 == 2 ? at - 2 : at + 1]]));
            edges[(from, to)] = edges.GetValueOrDefault((from, to)) + 1;
        }
        return edges.All(edge => edges.GetValueOrDefault((edge.Key.Item2, edge.Key.Item1)) == edge.Value);
    }

    /// <summary>How long making balls of a quarter and a fiftieth of their triangles takes, the median of many.</summary>
    public static void Measure()
    {
        foreach (var (slices, stacks, times) in ((int, int, int)[])[(64, 32, 100), (256, 128, 15), (1024, 512, 5)])
        {
            var ball = Mesh3D.Sphere(1, slices, stacks);
            foreach (var share in (float[])[0.25f, 0.02f])
            {
                var (took, left) = (new double[times], 0);
                for (var time = 0; time < times; time++)
                {
                    var clock = Stopwatch.StartNew();
                    left = ball.Simplified(share, 0.05f).Indices.Length / 3;
                    took[time] = clock.Elapsed.TotalMilliseconds;
                }
                Array.Sort(took);
                Console.WriteLine($"{ball.Indices.Length / 3,9} triangles to {left,7}: {took[times / 2],9:0.00} ms");
            }
        }
    }
}
