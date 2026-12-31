// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Memory;
using Fluxion.Core.Threading;

namespace Fluxion.Renderer3D;

/// <summary>A mesh's signed distance field, made once on the CPU when the mesh first takes part in the global
/// illumination, in the mesh's own space: a grid of voxels over its bounds and a margin (cubes, but finer across a thin
/// side), each holding how far its middle is from the nearest triangle (below nought inside a solid part), less half
/// its least side, and that triangle's
/// picture place and material, which is what a ray that stops there is shaded by. A voxel is inside where a flood from
/// the grid's edge through every voxel no surface crosses never reaches it, and it is behind its nearest triangle, one
/// drawn on its front alone: so a plane or an open room is all outside, and so is a closed room seen from within,
/// whose walls face in or show both faces. The half side gives the thinnest wall a thickness a ray stops at.</summary>
internal sealed class MeshDistanceField3D
{
    /// <summary>How much larger a voxel is made each time a side has too many.</summary>
    private const float VoxelGrowth = 1.25f;
    /// <summary>Voxels across the mesh's largest side and the most along any side, both times its <see cref="Mesh3D.DistanceFieldDetail"/>;
    /// the voxels of margin round it; and the most a side may have however fine it is asked: a side is a byte where the shaders read it.</summary>
    public const int VoxelsAcross = 48, UsualMostVoxels = 128, Margin = 2, MostVoxels = byte.MaxValue;
    /// <summary>The smallest voxel, in the mesh's units: finer only wastes memory on small things.</summary>
    public const float LeastVoxel = 0.02f;
    /// <summary>The widest voxel that still keeps the light on its side of a usual wall, in metres of the world: a level or a house in one mesh,
    /// whose voxels are wider, is worth a finer field (<see cref="FinerFor"/>).</summary>
    private const float WallVoxel = 0.35f;
    /// <summary>A finer field is made where its voxels are less than this much of those there are.</summary>
    private const float WorthFiner = 0.75f;
    /// <summary>The triangles of a box, which has no rooms the light could come into.</summary>
    private const int BoxTriangles = 12;
    /// <summary>Voxels across a thin side of a mesh (a floor's, a wall's): its voxels are that much finer across it, so
    /// the half side every surface is thickened by keeps a broad thin slab (a ground under a floor) as thin as it is.</summary>
    private const float ThinVoxels = 4;
    /// <summary>How far from a surface a voxel still holds it, in voxels: the flood does not pass through such a voxel.</summary>
    private const float SurfaceBand = 0.75f;
    private const int TrianglesPerLeaf = 4;
    /// <summary>The most voxels a side of the coarsest field has at least: its margins, and some between them.</summary>
    private const int LeastMostVoxels = 16;
    /// <summary>Steps of a picture place's fraction, twelve bits a coordinate, in a voxel's word under its surface's
    /// number; the surfaces past the most a word tells apart share the last number.</summary>
    public const int PictureSteps = 4095, PictureShift = 4096;
    private const int PlaceBits = 24;
    public const int MostSurfaces = 1 << 32 - PlaceBits;

    internal MeshDistanceField3D(int width, int height, int depth, Vector3 corner, Vector3 voxel, float cube, float finest, float deepest, WorkMemory<Half> distances, WorkMemory<uint> surfaces)
    {
        (Width, Height, Depth, Corner, Voxel, Cube, Finest) = (width, height, depth, corner, voxel, cube, finest);
        (Deepest, Distances, Surfaces) = (deepest, distances, surfaces);
    }

    public int Width { get; }
    public int Height { get; }
    public int Depth { get; }
    /// <summary>The middle of the first voxel, in the mesh's space, and a voxel's sides along x, y and z.</summary>
    public Vector3 Corner { get; }
    public Vector3 Voxel { get; }
    /// <summary>The side its voxels have but across a thin side of the mesh, and the least that a field of the mesh can have.</summary>
    public float Cube { get; }
    public float Finest { get; }
    /// <summary>How far inside it its deepest voxel is, about half the thickness of its thickest part; nought for a mesh
    /// with no inside (a plane, or faces that show both sides), which is thickened where it is read.</summary>
    public float Deepest { get; }
    /// <summary>x fastest, then y, then z; empty once the atlas holds them.</summary>
    public WorkMemory<Half> Distances { get; }
    /// <summary>A word a voxel: the number of the nearest triangle's surface in its mesh above, and below its picture
    /// place's fraction (u plus v times <see cref="PictureShift"/>, each in <see cref="PictureSteps"/>); empty once the
    /// atlas holds them.</summary>
    public WorkMemory<uint> Surfaces { get; }

    /// <summary>Its voxels let go once the atlas holds them; its size and place stay, for its instances' boxes.</summary>
    public void LetGo()
    {
        Distances.Dispose();
        Surfaces.Dispose();
    }

    /// <summary>The field of <paramref name="mesh"/>; which of its surfaces show both faces is in
    /// <paramref name="surfaceTwoSided"/>. Null for a mesh with no triangles.</summary>
    /// <param name="widest">The widest voxel it is to have, in the mesh's units, as far as it may have so many.</param>
    public static MeshDistanceField3D? Make(Mesh3D mesh, bool[] surfaceTwoSided, float widest = float.PositiveInfinity)
    {
        var indices = mesh.Indices;
        var triangleCount = indices.Length / 3;
        if (triangleCount == 0) return null;
        var positions = mesh.Positions;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (var index in indices) (low, high) = (Vector3.Min(low, positions[index]), Vector3.Max(high, positions[index]));
        var size = high - low;
        var largest = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        var smallest = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        var detail = DetailOf(mesh);
        var most = (int)Math.Clamp(UsualMostVoxels * detail, LeastMostVoxels, MostVoxels);
        var cube = MathF.Max(largest / (VoxelsAcross * detail), LeastVoxel);
        var finest = MathF.Max(largest / (most - 1 - 2 * Margin), LeastVoxel);
        cube = smallest < cube * ThinVoxels ? finest : MathF.Max(MathF.Min(cube, widest), finest);
        if (triangleCount <= BoxTriangles) finest = cube;
        var voxel = new Vector3(Side(size.X, cube), Side(size.Y, cube), Side(size.Z, cube));
        // The grid's voxels along each side, margin and all, kept under the most by larger voxels along it.
        while (Voxels(size.X, voxel.X) > most) voxel.X *= VoxelGrowth;
        while (Voxels(size.Y, voxel.Y) > most) voxel.Y *= VoxelGrowth;
        while (Voxels(size.Z, voxel.Z) > most) voxel.Z *= VoxelGrowth;
        var least = MathF.Min(voxel.X, MathF.Min(voxel.Y, voxel.Z));
        var (width, height, depth) = (Voxels(size.X, voxel.X), Voxels(size.Y, voxel.Y), Voxels(size.Z, voxel.Z));
        var middle = (low + high) / 2;
        var corner = middle - new Vector3(width - 1, height - 1, depth - 1) * voxel / 2;
        var tree = new TriangleTree(positions, indices);
        var surfaceOf = new int[triangleCount];
        var twoSided = new bool[triangleCount];
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var (first, end) = (mesh.Surfaces[surface].FirstIndex / 3, (mesh.Surfaces[surface].FirstIndex + mesh.Surfaces[surface].IndexCount) / 3);
            for (var triangle = first; triangle < end && triangle < triangleCount; triangle++)
                (surfaceOf[triangle], twoSided[triangle]) = (surface, surfaceTwoSided[surface]);
        }
        var count = width * height * depth;
        using var unsigned = new WorkMemory<float>(count);
        using var behind = new WorkMemory<bool>(count);
        var surfaces = new WorkMemory<uint>(count);
        var uvs = mesh.Uvs;
        Parallel.For(0, depth, BackgroundWork.SharedAlike, z =>
        {
            // The next voxel along is mostly nearest to the same triangle, or to one beside it.
            var likely = 0;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var at = (z * height + y) * width + x;
                    var point = corner + new Vector3(x, y, z) * voxel;
                    var (distanceSquared, triangle, weights) = tree.Nearest(point, likely);
                    var distance = MathF.Sqrt(distanceSquared);
                    unsigned[at] = distance;
                    likely = triangle;
                    var (first, second, third) = (indices[triangle * 3], indices[triangle * 3 + 1], indices[triangle * 3 + 2]);
                    var (firstCorner, secondCorner, thirdCorner) = (positions[first], positions[second], positions[third]);
                    var nearest = firstCorner * weights.X + secondCorner * weights.Y + thirdCorner * weights.Z;
                    var facing = Vector3.Cross(secondCorner - firstCorner, thirdCorner - firstCorner);
                    behind[at] = !twoSided[triangle] && Vector3.Dot(point - nearest, facing) < 0;
                    var place = uvs.Length > 0 ? uvs[first] * weights.X + uvs[second] * weights.Y + uvs[third] * weights.Z : Vector2.Zero;
                    surfaces[at] = (uint)Math.Min(surfaceOf[triangle], MostSurfaces - 1) << PlaceBits | Packed(place);
                }
        });
        var distances = new WorkMemory<Half>(count);
        using var outside = Flood(unsigned, width, height, depth, voxel * SurfaceBand);
        var deepest = 0f;
        for (var at = 0; at < count; at++)
        {
            var inside = !outside[at] && behind[at];
            distances[at] = (Half)((inside ? -unsigned[at] : unsigned[at]) - least * 0.5f);
            if (inside) deepest = MathF.Max(deepest, unsigned[at] + least * 0.5f);
        }
        return new MeshDistanceField3D(width, height, depth, corner, voxel, cube, finest, deepest, distances, surfaces);
    }

    /// <summary>The widest voxel of a field that keeps the light on its side of the walls where a unit of the mesh is <paramref name="metres"/>
    /// long; null where this one does, or a finer one could do little more.</summary>
    public float? FinerFor(float metres)
    {
        if (Cube * metres <= WallVoxel) return null;
        // By whole steps of two, so that a field kept on the disk does for things of about the same size; never wider than a wall asks, but for a
        // scale that is a step by all but its last digits.
        const float LastDigits = 0.05f;
        var widest = WallVoxel / MathF.Pow(2, MathF.Ceiling(MathF.Log2(metres) - LastDigits));
        return MathF.Max(widest, Finest) < Cube * WorthFiner ? widest : null;
    }

    /// <summary>How fine <paramref name="mesh"/>'s field is made, within what a field can be.</summary>
    public static float DetailOf(Mesh3D mesh) => Math.Clamp(mesh.DistanceFieldDetail, Mesh3D.LeastFieldDetail, Mesh3D.MostFieldDetail);

    private static int Voxels(float side, float voxel) => Math.Max((int)MathF.Ceiling(side / voxel), 1) + 1 + 2 * Margin;

    /// <summary>This field with voxels twice as large along each side that has more than <see cref="Margin"/> and a few
    /// voxels besides, every other voxel kept: an eighth of the room for a mesh the atlas cannot fit as it is. Each
    /// distance is thickened by the half of its new least side, as a field made that coarse would be; null where no
    /// side can be halved.</summary>
    public MeshDistanceField3D? Halved()
    {
        const int LeastHalved = 2 * Margin + 4;
        var steps = (X: Width > LeastHalved ? 2 : 1, Y: Height > LeastHalved ? 2 : 1, Z: Depth > LeastHalved ? 2 : 1);
        if (steps is (1, 1, 1)) return null;
        var (width, height, depth) = ((Width - 1) / steps.X + 1, (Height - 1) / steps.Y + 1, (Depth - 1) / steps.Z + 1);
        var voxel = Voxel * new Vector3(steps.X, steps.Y, steps.Z);
        var thickened = (MathF.Min(voxel.X, MathF.Min(voxel.Y, voxel.Z)) - MathF.Min(Voxel.X, MathF.Min(Voxel.Y, Voxel.Z))) * 0.5f;
        var distances = new WorkMemory<Half>(width * height * depth);
        var surfaces = new WorkMemory<uint>(distances.Length);
        for (var z = 0; z < depth; z++)
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var (at, from) = ((z * height + y) * width + x, (z * steps.Z * Height + y * steps.Y) * Width + x * steps.X);
                    distances[at] = (Half)((float)Distances[from] - thickened);
                    surfaces[at] = Surfaces[from];
                }
        return new MeshDistanceField3D(width, height, depth, Corner, voxel, Cube * 2, Cube * 2, Deepest, distances, surfaces);
    }

    /// <summary>A voxel's side along a side of the mesh: the cube's, or finer across a thin side.</summary>
    private static float Side(float side, float cube) => side < cube * ThinVoxels ? MathF.Max(side / ThinVoxels, LeastVoxel) : cube;

    /// <summary>A picture place's fraction in steps, as one whole number: pictures repeat, so the fraction is the place.</summary>
    private static uint Packed(Vector2 place)
    {
        var u = place.X - MathF.Floor(place.X);
        var v = place.Y - MathF.Floor(place.Y);
        return (uint)(u * PictureSteps + 0.5f) + (uint)(v * PictureSteps + 0.5f) * PictureShift;
    }

    /// <summary>Which voxels are outside: reached from the grid's edge without passing a voxel within the band of a
    /// surface along the way it was stepped to (<paramref name="band"/> along x, y and z), or within it and beside one
    /// so reached.</summary>
    private static WorkMemory<bool> Flood(WorkMemory<float> unsigned, int width, int height, int depth, Vector3 band)
    {
        var outside = new WorkMemory<bool>(unsigned.Length);
        outside.AsSpan().Clear();
        var queue = new Queue<int>();
        void Visit(int x, int y, int z, float along)
        {
            var at = (z * height + y) * width + x;
            if (outside[at]) return;
            outside[at] = true;
            if (unsigned[at] > along) queue.Enqueue(at);
        }
        var widest = MathF.Max(band.X, MathF.Max(band.Y, band.Z));
        for (var z = 0; z < depth; z++)
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    if (x == 0 || y == 0 || z == 0 || x == width - 1 || y == height - 1 || z == depth - 1) Visit(x, y, z, widest);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            var x = at % width;
            var y = at / width % height;
            var z = at / (width * height);
            if (x > 0) Visit(x - 1, y, z, band.X);
            if (x < width - 1) Visit(x + 1, y, z, band.X);
            if (y > 0) Visit(x, y - 1, z, band.Y);
            if (y < height - 1) Visit(x, y + 1, z, band.Y);
            if (z > 0) Visit(x, y, z - 1, band.Z);
            if (z < depth - 1) Visit(x, y, z + 1, band.Z);
        }
        return outside;
    }

    /// <summary>The mesh's triangles in a bounding-volume tree, split at the middle of the longest side of their
    /// middles: what finds the nearest triangle to a point without testing them all.</summary>
    private sealed class TriangleTree
    {
        private readonly Vector3[] _corners;
        private readonly int[] _order;
        private readonly Node[] _nodes;
        private int _nodeCount = 1;
        /// <summary>The most boxes that wait at once to be searched: one a level of the tree, which is no deeper.</summary>
        private const int MostWaiting = 128;
        /// <summary>As near as the likely triangle, whatever its distance was rounded to: where several are, the tree's
        /// order says which is taken, not the point before.</summary>
        private const float AsNear = 1.0001f;

        private struct Node
        {
            public Vector3 Low, High;
            /// <summary>A leaf's first triangle in the order and its count; an inner node's first child (the second follows
            /// it) and nought.</summary>
            public int First, Count;
        }

        public TriangleTree(Vector3[] positions, uint[] indices)
        {
            var count = indices.Length / 3;
            _corners = new Vector3[count * 3];
            for (var at = 0; at < count * 3; at++) _corners[at] = positions[indices[at]];
            _order = new int[count];
            var middles = new Vector3[count];
            for (var triangle = 0; triangle < count; triangle++)
            {
                _order[triangle] = triangle;
                middles[triangle] = (_corners[triangle * 3] + _corners[triangle * 3 + 1] + _corners[triangle * 3 + 2]) / 3;
            }
            // A tree of two children a node has fewer than twice as many nodes as leaves.
            _nodes = new Node[count * 2];
            Split(0, 0, count, middles);
        }

        private void Split(int node, int first, int count, Vector3[] middles)
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            var (middleLow, middleHigh) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            for (var at = first; at < first + count; at++)
            {
                var triangle = _order[at];
                for (var corner = 0; corner < 3; corner++)
                    (low, high) = (Vector3.Min(low, _corners[triangle * 3 + corner]), Vector3.Max(high, _corners[triangle * 3 + corner]));
                (middleLow, middleHigh) = (Vector3.Min(middleLow, middles[triangle]), Vector3.Max(middleHigh, middles[triangle]));
            }
            if (count <= TrianglesPerLeaf)
            {
                _nodes[node] = new Node { Low = low, High = high, First = first, Count = count };
                return;
            }
            var spread = middleHigh - middleLow;
            var axis = spread.X >= spread.Y && spread.X >= spread.Z ? 0 : spread.Y >= spread.Z ? 1 : 2;
            var cut = Component(middleLow + spread / 2, axis);
            var split = first;
            for (var at = first; at < first + count; at++)
            {
                if (Component(middles[_order[at]], axis) >= cut) continue;
                (_order[at], _order[split]) = (_order[split], _order[at]);
                split++;
            }
            // Middles all on one side of the cut: halve the run instead.
            if (split == first || split == first + count) split = first + count / 2;
            var child = _nodeCount;
            _nodeCount += 2;
            _nodes[node] = new Node { Low = low, High = high, First = child, Count = 0 };
            Split(child, first, split - first, middles);
            Split(child + 1, split, first + count - split, middles);
        }

        private static float Component(Vector3 vector, int axis) => axis == 0 ? vector.X : axis == 1 ? vector.Y : vector.Z;

        /// <summary>The squared distance to the triangle nearest to <paramref name="point"/>, which it is, and the weights
        /// of its corners at the nearest point. No box further than the triangle <paramref name="likely"/> is opened, so
        /// the nearer that one is, the sooner the nearest is found.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public (float DistanceSquared, int Triangle, Vector3 Weights) Nearest(Vector3 point, int likely)
        {
            var (distance, weights) = ToTriangle(point, likely);
            var best = (DistanceSquared: distance, Triangle: likely, Weights: weights);
            var limit = distance * AsNear + float.Epsilon;
            Span<(int Node, float DistanceSquared)> stack = stackalloc (int, float)[MostWaiting];
            var top = 0;
            stack[top++] = (0, 0);
            while (top > 0)
            {
                var (at, boxDistance) = stack[--top];
                if (boxDistance >= limit) continue;
                ref readonly var node = ref _nodes[at];
                if (node.Count > 0)
                {
                    foreach (var triangle in _order.AsSpan(node.First, node.Count))
                    {
                        (distance, weights) = ToTriangle(point, triangle);
                        if (distance < limit) (limit, best) = (distance, (distance, triangle, weights));
                    }
                    continue;
                }
                var (near, far) = (BoxAt(point, node.First), BoxAt(point, node.First + 1));
                if (near.DistanceSquared > far.DistanceSquared) (near, far) = (far, near);
                // The nearer is searched first: put on top.
                if (far.DistanceSquared < limit) stack[top++] = far;
                if (near.DistanceSquared < limit) stack[top++] = near;
            }
            return best;
        }

        private (int Node, float DistanceSquared) BoxAt(Vector3 point, int node) => (node, BoxDistanceSquared(point, _nodes[node].Low, _nodes[node].High));

        private (float DistanceSquared, Vector3 Weights) ToTriangle(Vector3 point, int triangle) =>
            ToTriangle(point, _corners[triangle * 3], _corners[triangle * 3 + 1], _corners[triangle * 3 + 2]);

        private static float BoxDistanceSquared(Vector3 point, Vector3 low, Vector3 high)
        {
            var outside = Vector3.Max(Vector3.Max(low - point, point - high), Vector3.Zero);
            return outside.LengthSquared();
        }

        /// <summary>The squared distance from a point to a triangle and the weights of its corners at the nearest point
        /// (Ericson's Real-Time Collision Detection, 5.1.5).</summary>
        private static (float, Vector3) ToTriangle(Vector3 point, Vector3 first, Vector3 second, Vector3 third)
        {
            // The sides from the first corner, the point from each corner and how far it reaches along each side; the
            // areas facing each corner, scaled, give its weights where the nearest point is inside.
            var toSecond = second - first;
            var toThird = third - first;
            var fromFirst = point - first;
            var (firstOnSecond, firstOnThird) = (Vector3.Dot(toSecond, fromFirst), Vector3.Dot(toThird, fromFirst));
            if (firstOnSecond <= 0 && firstOnThird <= 0) return (fromFirst.LengthSquared(), new Vector3(1, 0, 0));
            var fromSecond = point - second;
            var (secondOnSecond, secondOnThird) = (Vector3.Dot(toSecond, fromSecond), Vector3.Dot(toThird, fromSecond));
            if (secondOnSecond >= 0 && secondOnThird <= secondOnSecond) return (fromSecond.LengthSquared(), new Vector3(0, 1, 0));
            var thirdArea = firstOnSecond * secondOnThird - secondOnSecond * firstOnThird;
            if (thirdArea <= 0 && firstOnSecond >= 0 && secondOnSecond <= 0)
            {
                var along = firstOnSecond / (firstOnSecond - secondOnSecond);
                return ((point - (first + toSecond * along)).LengthSquared(), new Vector3(1 - along, along, 0));
            }
            var fromThird = point - third;
            var (thirdOnSecond, thirdOnThird) = (Vector3.Dot(toSecond, fromThird), Vector3.Dot(toThird, fromThird));
            if (thirdOnThird >= 0 && thirdOnSecond <= thirdOnThird) return (fromThird.LengthSquared(), new Vector3(0, 0, 1));
            var secondArea = thirdOnSecond * firstOnThird - firstOnSecond * thirdOnThird;
            if (secondArea <= 0 && firstOnThird >= 0 && thirdOnThird <= 0)
            {
                var along = firstOnThird / (firstOnThird - thirdOnThird);
                return ((point - (first + toThird * along)).LengthSquared(), new Vector3(1 - along, 0, along));
            }
            var firstArea = secondOnSecond * thirdOnThird - thirdOnSecond * secondOnThird;
            if (firstArea <= 0 && secondOnThird - secondOnSecond >= 0 && thirdOnSecond - thirdOnThird >= 0)
            {
                var along = (secondOnThird - secondOnSecond) / (secondOnThird - secondOnSecond + (thirdOnSecond - thirdOnThird));
                return ((point - (second + (third - second) * along)).LengthSquared(), new Vector3(0, 1 - along, along));
            }
            var share = 1 / (firstArea + secondArea + thirdArea);
            var (secondWeight, thirdWeight) = (secondArea * share, thirdArea * share);
            var nearest = first + toSecond * secondWeight + toThird * thirdWeight;
            return ((point - nearest).LengthSquared(), new Vector3(1 - secondWeight - thirdWeight, secondWeight, thirdWeight));
        }
    }
}
