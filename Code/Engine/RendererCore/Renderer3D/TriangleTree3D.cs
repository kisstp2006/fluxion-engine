// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Renderer3D;

/// <summary>Triangles sorted into a tree of boxes, for rays to find what they meet without trying every triangle: each
/// box is split in two where rays are least likely to have to look into both halves (the surface area heuristic over a
/// few evenly spaced cuts), the large ones on every core.</summary>
internal sealed class TriangleTree3D
{
    /// <summary>A box of the tree as path-trace.fxs reads it: with a <see cref="Count"/>, of so many triangles from
    /// <see cref="First"/>; without, of the two boxes at <see cref="First"/> and after it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Node
    {
        public Vector3 Low;
        public uint First;
        public Vector3 High;
        public uint Count;
    }

    private struct Box()
    {
        public Vector3 Low = new(float.MaxValue), High = new(float.MinValue);

        public void Add(in Box other) => (Low, High) = (Vector3.Min(Low, other.Low), Vector3.Max(High, other.High));

        public void Add(Vector3 point) => (Low, High) = (Vector3.Min(Low, point), Vector3.Max(High, point));

        /// <summary>Half the box's surface, which the chance that a ray meets it grows with; nought for an empty one.</summary>
        public readonly float Surface
        {
            get
            {
                var size = Vector3.Max(High - Low, Vector3.Zero);
                return size.X * size.Y + size.Y * size.Z + size.Z * size.X;
            }
        }
    }

    private const int Corners = 3, Cuts = 16;
    /// <summary>The most triangles a box is left unsplit with.</summary>
    private const int MostInLeaf = 4;
    /// <summary>What looking into a box costs a ray, in triangles tried.</summary>
    private const float BoxCost = 1;
    /// <summary>From so deep on, boxes are halved by count, which keeps the tree within <see cref="MostDepth"/>.</summary>
    private const int CutDepth = 30;
    /// <summary>The boxes a ray may have to come back to: path-trace.fxs's stack.</summary>
    public const int MostDepth = 64;
    /// <summary>Boxes of more triangles are split on another core.</summary>
    private const int ApartFrom = 8192;

    private readonly Box[] _boxes;
    private readonly Vector3[] _middles;
    private readonly Node[] _nodes;
    private int _count = 1;

    /// <summary>The triangles in the order the boxes hold them.</summary>
    public int[] Order { get; }
    public ReadOnlySpan<Node> Nodes => _nodes.AsSpan(0, _count);

    /// <summary>The tree of the triangles of <paramref name="corners"/>, three a triangle.</summary>
    public TriangleTree3D(Vector3[] corners)
    {
        var triangles = corners.Length / Corners;
        (_boxes, _middles, Order) = (new Box[triangles], new Vector3[triangles], new int[triangles]);
        _nodes = new Node[Math.Max(triangles * 2, 1)];
        Parallel.For(0, triangles, triangle =>
        {
            var box = new Box();
            for (var corner = 0; corner < Corners; corner++) box.Add(corners[triangle * Corners + corner]);
            (_boxes[triangle], _middles[triangle], Order[triangle]) = (box, (box.Low + box.High) / 2, triangle);
        });
        if (triangles > 0) Split(0, 0, triangles, 0);
    }

    private void Split(int node, int from, int count, int depth)
    {
        var (bounds, middles) = (new Box(), new Box());
        foreach (var triangle in Order.AsSpan(from, count))
        {
            bounds.Add(_boxes[triangle]);
            middles.Add(_middles[triangle]);
        }
        ref var kept = ref _nodes[node];
        (kept.Low, kept.High) = (bounds.Low, bounds.High);
        var first = depth < CutDepth ? CutFor(from, count, bounds, middles) : count > MostInLeaf ? count / 2 : 0;
        if (first == 0)
        {
            (kept.First, kept.Count) = ((uint)from, (uint)count);
            return;
        }
        var children = Interlocked.Add(ref _count, 2) - 2;
        kept.First = (uint)children;
        if (count > ApartFrom)
            Parallel.Invoke(() => Split(children, from, first, depth + 1), () => Split(children + 1, from + first, count - first, depth + 1));
        else
        {
            Split(children, from, first, depth + 1);
            Split(children + 1, from + first, count - first, depth + 1);
        }
    }

    /// <summary>Sorts the triangles to the two sides of the best cut; how many are on the first, nought where the box is
    /// best left whole.</summary>
    private int CutFor(int from, int count, in Box bounds, in Box middles)
    {
        var size = middles.High - middles.Low;
        var axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
        // All in one place: there is nothing to cut between.
        if (size[axis] <= 0) return count > MostInLeaf ? count / 2 : 0;
        var (start, scale) = (middles.Low[axis], Cuts / size[axis]);
        int CellOf(int triangle) => Math.Min((int)((_middles[triangle][axis] - start) * scale), Cuts - 1);

        Span<Box> cells = stackalloc Box[Cuts];
        Span<int> held = stackalloc int[Cuts];
        cells.Fill(new Box());
        held.Clear();
        var order = Order.AsSpan(from, count);
        foreach (var triangle in order)
        {
            var cell = CellOf(triangle);
            cells[cell].Add(_boxes[triangle]);
            held[cell]++;
        }
        // What the triangles after each cut would cost, from the last cut back; then those before it, from the first on.
        Span<float> after = stackalloc float[Cuts];
        var (box, many) = (new Box(), 0);
        for (var cut = Cuts - 1; cut > 0; cut--)
        {
            box.Add(cells[cut]);
            many += held[cut];
            after[cut] = box.Surface * many;
        }
        (box, many) = (new Box(), 0);
        var (best, bestCost) = (0, float.MaxValue);
        for (var cut = 1; cut < Cuts; cut++)
        {
            box.Add(cells[cut - 1]);
            many += held[cut - 1];
            var cost = box.Surface * many + after[cut];
            if (many > 0 && many < count && cost < bestCost) (best, bestCost) = (cut, cost);
        }
        var whole = bounds.Surface;
        if (count <= MostInLeaf && BoxCost * whole + bestCost >= count * whole) return 0;
        var first = 0;
        for (var at = 0; at < count; at++)
            if (CellOf(order[at]) < best)
            {
                (order[first], order[at]) = (order[at], order[first]);
                first++;
            }
        return first;
    }
}
