// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

public sealed partial class Mesh3D
{
    private const int JointsPerVertex = 4;

    /// <summary>This mesh with <paramref name="share"/> of its triangles, or as few as <paramref name="mostError"/>
    /// lets: how far its surface and its pictures may move, as a share of its size. Its surfaces, open edges and seams
    /// keep their lines, and its skin and morphs stay on it. For a mesh to collide with, or one that is only ever small;
    /// a mesh drawn has coarser levels already.</summary>
    public Mesh3D Simplified(float share, float mostError = 0.01f)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(share);
        ArgumentOutOfRangeException.ThrowIfNegative(mostError);
        if (Surfaces.Length == 0) return this;
        // Its triangles, a surface after another.
        var indices = new List<uint>(Indices.Length);
        var ends = new int[Surfaces.Length];
        for (var surface = 0; surface < ends.Length; surface++)
        {
            indices.AddRange(Indices.AsSpan(Surfaces[surface].FirstIndex, Surfaces[surface].IndexCount));
            ends[surface] = indices.Count;
        }
        var (left, leftEnds, _) = MeshSimplifier.Simplify(Positions, Uvs, [.. indices], ends, HeaviestJoints(),
            (int)(indices.Count / TriangleCorners * share), mostError);

        // The vertices still used, in the order they are met.
        var place = new int[VertexCount];
        Array.Fill(place, -1);
        var used = new List<int>();
        for (var at = 0; at < left.Length; at++)
        {
            ref var vertexPlace = ref place[left[at]];
            if (vertexPlace < 0)
            {
                vertexPlace = used.Count;
                used.Add((int)left[at]);
            }
            left[at] = (uint)vertexPlace;
        }
        T[] Kept<T>(T[] all) => [.. used.Select(vertex => all[vertex])];

        var surfaces = new MeshSurface3D[ends.Length];
        for (var surface = 0; surface < ends.Length; surface++)
        {
            var first = surface == 0 ? 0 : leftEnds[surface - 1];
            surfaces[surface] = Surfaces[surface] with { FirstIndex = first, IndexCount = leftEnds[surface] - first };
        }
        return new Mesh3D(Kept(Positions), Kept(Normals), Kept(Uvs), left, surfaces)
        {
            Name = Name,
            Joints = Joints is { } joints ? [.. used.SelectMany(vertex => new ArraySegment<ushort>(joints, vertex * JointsPerVertex, JointsPerVertex))] : null,
            Weights = Weights is { } weights ? Kept(weights) : null,
            Morphs = Morphs is { } morphs
                ? Array.ConvertAll(morphs, deltas => (MorphDelta3D[])[.. deltas.Where(delta => place[delta.Vertex] >= 0).Select(delta => delta with { Vertex = place[delta.Vertex] })])
                : null,
            LightmapUvs = LightmapUvs is { } lightmap ? Kept(lightmap) : null,
            LightmapSide = LightmapSide,
            LightmapTexels = LightmapTexels,
            OutlineNormals = OutlineNormals is { } outlines ? Kept(outlines) : null,
        };
    }

    /// <summary>The joint each vertex hangs from most, so that parts that only touch are not joined; none for a mesh
    /// without joints.</summary>
    private int[]? HeaviestJoints()
    {
        if (Joints is not { } joints || Weights is not { } weights) return null;
        var heaviest = new int[VertexCount];
        for (var vertex = 0; vertex < heaviest.Length; vertex++)
        {
            var best = 0;
            for (var slot = 1; slot < JointsPerVertex; slot++)
                if (weights[vertex][slot] > weights[vertex][best]) best = slot;
            heaviest[vertex] = joints[vertex * JointsPerVertex + best];
        }
        return heaviest;
    }
}
