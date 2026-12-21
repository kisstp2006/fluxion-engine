// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;

namespace Fluxion.Plugins.Navigation;

/// <summary>A polygon's corners, past its count unused.</summary>
[InlineArray(NavigationMesh.MaxVertices)]
public struct PolygonCorners
{
    private uint _first;
}

/// <summary>A convex polygon of a navigation mesh: its corners, counter-clockwise seen from above, and the polygon
/// across the edge from each corner to the next, or <see cref="NavigationMesh.None"/>.</summary>
public struct NavigationPolygon
{
    public PolygonCorners Corners;
    public PolygonCorners Neighbours;
    public byte Count;
    public byte Area;

    /// <summary>No corners and no neighbours yet.</summary>
    public static NavigationPolygon Empty(byte area)
    {
        var polygon = new NavigationPolygon { Area = area };
        ((Span<uint>)polygon.Corners).Fill(NavigationMesh.None);
        ((Span<uint>)polygon.Neighbours).Fill(NavigationMesh.None);
        return polygon;
    }
}

/// <summary>What a navigation mesh was baked for.</summary>
public readonly record struct NavigationAgentSize(float Height, float Radius, float MaxClimb, float MaxSlope);

/// <summary>A polygon's heights inside it, sampled on a grid on the ground: what its corners alone cannot say where it
/// reaches from a floor up a ramp to a platform.</summary>
/// <param name="X">The grid's low corner on the ground.</param>
/// <param name="Step">How far apart the samples are.</param>
/// <param name="First">Where its heights start in <see cref="NavigationMesh.DetailHeights"/>, row by row; NaN where no
/// floor was found.</param>
public readonly record struct NavigationDetail(float X, float Z, float Step, ushort Width, ushort Depth, uint First);

/// <summary>The point of a mesh nearest one asked about.</summary>
/// <param name="Over">Straight above or below it, rather than at the nearest edge.</param>
public readonly record struct NavigationMeshPoint(uint Polygon, Vector3 Point, bool Over);

/// <summary>A baked navigation mesh: convex polygons on the floor where an agent's middle may go, each knowing the
/// polygon across each of its edges. It says where on it a point is nearest, and the way from one point to another:
/// A* from polygon to polygon, then pulled tight through the doorways between them. It is written to and read from a
/// <c>.navmesh</c>, as the Zig engine writes one.</summary>
public sealed class NavigationMesh
{
    public const int MaxVertices = 6;
    public const uint None = uint.MaxValue;
    /// <summary>What its file ends in.</summary>
    public const string Extension = ".navmesh";
    /// <summary>The version is the last two letters. A file of the first version has no heights inside its polygons;
    /// it is still read.</summary>
    public const string Magic = "FXNAV002";
    private const string FirstMagic = "FXNAV001";
    private const int WordSize = 4;
    private const int MostItems = 1 << 24;
    private const int MostHeights = 1 << 26;
    private const float SampleNudge = 1e-4f;
    private const float FlatTriangle = 1e-12f;
    private const float InsideTolerance = 1e-4f;

    private readonly Vector3[] _low, _high;
    private NavigationMap? _alone;

    /// <summary>Takes the two arrays as its own.</summary>
    public NavigationMesh(Vector3[] vertices, NavigationPolygon[] polygons, NavigationAgentSize agent)
    {
        Vertices = vertices;
        Polygons = polygons;
        Agent = agent;
        _low = new Vector3[polygons.Length];
        _high = new Vector3[polygons.Length];
        for (var index = 0; index < polygons.Length; index++)
        {
            ref readonly var polygon = ref polygons[index];
            var low = vertices[polygon.Corners[0]];
            var high = low;
            for (var corner = 1; corner < polygon.Count; corner++)
            {
                low = Vector3.Min(low, vertices[polygon.Corners[corner]]);
                high = Vector3.Max(high, vertices[polygon.Corners[corner]]);
            }
            _low[index] = low;
            _high[index] = high;
        }
    }

    public Vector3[] Vertices { get; }
    public NavigationPolygon[] Polygons { get; }
    public NavigationAgentSize Agent { get; }
    /// <summary>One for each polygon, or none: then a polygon's height is its corners'.</summary>
    public NavigationDetail[] Details { get; private set; } = [];
    public float[] DetailHeights { get; private set; } = [];

    /// <summary>Gives it heights sampled inside its polygons: one detail for each, its own from here.</summary>
    public void SetDetail(NavigationDetail[] details, float[] heights)
    {
        if (details.Length != 0 && details.Length != Polygons.Length) throw new ArgumentException("one detail for each polygon, or none", nameof(details));
        Details = details;
        DetailHeights = heights;
    }

    public Vector3 Corner(uint polygon, int corner) => Vertices[Polygons[polygon].Corners[corner]];

    /// <summary>A polygon's box: its low and high corners.</summary>
    public (Vector3 Low, Vector3 High) BoxOf(uint polygon) => (_low[polygon], _high[polygon]);

    // ---- The file --------------------------------------------------------------------------------

    /// <summary>Little-endian: the magic; the agent's four numbers; how many vertices and polygons; each vertex's three
    /// floats; each polygon's count, area, corners and neighbours; then how many details (none, or one for each
    /// polygon) and heights, each detail's grid corner, step, size and first height, and the heights.</summary>
    public byte[] Write()
    {
        var words = 4 + 2 + Vertices.Length * 3 + Polygons.Length * (1 + 2 * MaxVertices) + 2 + Details.Length * 5 + DetailHeights.Length;
        var bytes = new byte[Magic.Length + words * WordSize];
        System.Text.Encoding.ASCII.GetBytes(Magic, bytes);
        var at = Magic.Length;
        void Put(uint word)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), word);
            at += WordSize;
        }
        void PutFloat(float number) => Put(BitConverter.SingleToUInt32Bits(number));
        PutFloat(Agent.Height);
        PutFloat(Agent.Radius);
        PutFloat(Agent.MaxClimb);
        PutFloat(Agent.MaxSlope);
        Put((uint)Vertices.Length);
        Put((uint)Polygons.Length);
        foreach (var vertex in Vertices)
        {
            PutFloat(vertex.X);
            PutFloat(vertex.Y);
            PutFloat(vertex.Z);
        }
        foreach (var polygon in Polygons)
        {
            Put(polygon.Count | (uint)polygon.Area << 8);
            foreach (var corner in polygon.Corners) Put(corner);
            foreach (var neighbour in polygon.Neighbours) Put(neighbour);
        }
        Put((uint)Details.Length);
        Put((uint)DetailHeights.Length);
        foreach (var detail in Details)
        {
            PutFloat(detail.X);
            PutFloat(detail.Z);
            PutFloat(detail.Step);
            Put(detail.Width | (uint)detail.Depth << 16);
            Put(detail.First);
        }
        foreach (var height in DetailHeights) PutFloat(height);
        return bytes;
    }

    /// <summary>A mesh from a <c>.navmesh</c>'s bytes; throws <see cref="InvalidDataException"/> for what is not
    /// one.</summary>
    public static NavigationMesh Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < Magic.Length) throw Bad();
        var head = bytes[..Magic.Length];
        var firstVersion = head.SequenceEqual("FXNAV001"u8);
        if (!firstVersion && !head.SequenceEqual("FXNAV002"u8)) throw Bad();
        var at = Magic.Length;
        uint Take(ReadOnlySpan<byte> from)
        {
            if (from.Length - at < WordSize) throw Bad();
            var word = BinaryPrimitives.ReadUInt32LittleEndian(from[at..]);
            at += WordSize;
            return word;
        }
        float TakeFloat(ReadOnlySpan<byte> from) => BitConverter.UInt32BitsToSingle(Take(from));
        var agent = new NavigationAgentSize(TakeFloat(bytes), TakeFloat(bytes), TakeFloat(bytes), TakeFloat(bytes));
        var vertexCount = Take(bytes);
        var polygonCount = Take(bytes);
        if (vertexCount > MostItems || polygonCount > MostItems) throw Bad();
        var vertices = new Vector3[vertexCount];
        for (var index = 0; index < vertices.Length; index++) vertices[index] = new Vector3(TakeFloat(bytes), TakeFloat(bytes), TakeFloat(bytes));
        var polygons = new NavigationPolygon[polygonCount];
        for (var index = 0; index < polygons.Length; index++)
        {
            var countAndArea = Take(bytes);
            ref var polygon = ref polygons[index];
            polygon.Count = (byte)countAndArea;
            polygon.Area = (byte)(countAndArea >> 8);
            if (polygon.Count is < 3 or > MaxVertices) throw Bad();
            for (var corner = 0; corner < MaxVertices; corner++) polygon.Corners[corner] = Take(bytes);
            for (var corner = 0; corner < MaxVertices; corner++) polygon.Neighbours[corner] = Take(bytes);
            for (var corner = 0; corner < polygon.Count; corner++)
            {
                if (polygon.Corners[corner] >= vertexCount) throw Bad();
                if (polygon.Neighbours[corner] != None && polygon.Neighbours[corner] >= polygonCount) throw Bad();
            }
        }
        var mesh = new NavigationMesh(vertices, polygons, agent);
        if (firstVersion) return mesh;
        var detailCount = Take(bytes);
        var heightCount = Take(bytes);
        if ((detailCount != 0 && detailCount != polygonCount) || heightCount > MostHeights) throw Bad();
        var details = new NavigationDetail[detailCount];
        for (var index = 0; index < details.Length; index++)
        {
            float x = TakeFloat(bytes), z = TakeFloat(bytes), step = TakeFloat(bytes);
            var size = Take(bytes);
            var first = Take(bytes);
            var detail = new NavigationDetail(x, z, step, (ushort)size, (ushort)(size >> 16), first);
            if ((ulong)detail.First + (ulong)detail.Width * detail.Depth > heightCount) throw Bad();
            details[index] = detail;
        }
        var heights = new float[heightCount];
        for (var index = 0; index < heights.Length; index++) heights[index] = TakeFloat(bytes);
        mesh.SetDetail(details, heights);
        return mesh;
    }

    private static InvalidDataException Bad() => new("not a navigation mesh, or one cut short");

    // ---- Asking ----------------------------------------------------------------------------------

    /// <summary>The point of the mesh nearest <paramref name="point"/>: of the polygons straight above or below it, the
    /// one nearest in height, and the nearest edge where none is. None for an empty mesh.</summary>
    public NavigationMeshPoint? Closest(Vector3 point)
    {
        var overDistance = float.PositiveInfinity;
        var over = None;
        var overHeight = 0f;
        for (var index = 0; index < Polygons.Length; index++)
        {
            Vector3 low = _low[index], high = _high[index];
            if (point.X < low.X || point.X > high.X || point.Z < low.Z || point.Z > high.Z) continue;
            if (HeightAt((uint)index, point) is not { } height) continue;
            var distance = MathF.Abs(height - point.Y);
            if (distance >= overDistance) continue;
            overDistance = distance;
            over = (uint)index;
            overHeight = height;
        }
        if (over != None) return new NavigationMeshPoint(over, point with { Y = overHeight }, true);
        var best = None;
        var bestPoint = Vector3.Zero;
        var bestDistance = float.PositiveInfinity;
        for (var index = 0; index < Polygons.Length; index++)
        {
            // Nothing in this box can be nearer than the box.
            var gap = Vector3.Max(Vector3.Max(_low[index] - point, point - _high[index]), Vector3.Zero);
            if (gap.LengthSquared() >= bestDistance) continue;
            var nearest = ClosestOnPolygon((uint)index, point);
            var distance = Vector3.DistanceSquared(nearest, point);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = (uint)index;
            bestPoint = nearest;
        }
        return best == None ? null : new NavigationMeshPoint(best, bestPoint, false);
    }

    /// <summary>The point of polygon <paramref name="polygon"/> nearest <paramref name="point"/>.</summary>
    public Vector3 ClosestOnPolygon(uint polygon, Vector3 point)
    {
        if (HeightAt(polygon, point) is { } height) return point with { Y = height };
        var count = Polygons[polygon].Count;
        var best = Corner(polygon, 0);
        var bestDistance = float.PositiveInfinity;
        for (var corner = 0; corner < count; corner++)
        {
            var nearest = ClosestOnSegment(Corner(polygon, corner), Corner(polygon, (corner + 1) % count), point);
            var distance = Vector3.DistanceSquared(nearest, point);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = nearest;
        }
        return best;
    }

    /// <summary>The polygon's height under <paramref name="point"/>, if the point is over it: from the heights sampled
    /// inside it where it has them, else from its corners.</summary>
    public float? HeightAt(uint polygon, Vector3 point)
    {
        if (PlanarHeight(polygon, point) is not { } planar) return null;
        return Details.Length > 0 && Sampled(polygon, point) is { } sampled ? sampled : planar;
    }

    /// <summary>The height under <paramref name="point"/> of the polygon as its corners make it, if the point is over
    /// it.</summary>
    public float? PlanarHeight(uint polygon, Vector3 point)
    {
        var count = Polygons[polygon].Count;
        var first = Corner(polygon, 0);
        for (var corner = 1; corner < count - 1; corner++)
        {
            var second = Corner(polygon, corner);
            var third = Corner(polygon, corner + 1);
            if (Barycentric(first, second, third, point) is { } weights) return first.Y * weights.X + second.Y * weights.Y + third.Y * weights.Z;
        }
        return null;
    }

    /// <summary>The height at <paramref name="point"/> from the four samples round it, those that found a floor,
    /// weighted by nearness.</summary>
    private float? Sampled(uint polygon, Vector3 point)
    {
        var detail = Details[polygon];
        if (detail.Width == 0 || detail.Depth == 0 || detail.Step <= 0) return null;
        var alongX = Math.Clamp((point.X - detail.X) / detail.Step, 0, detail.Width - 1);
        var alongZ = Math.Clamp((point.Z - detail.Z) / detail.Step, 0, detail.Depth - 1);
        var column = (int)MathF.Floor(alongX);
        var row = (int)MathF.Floor(alongZ);
        var acrossX = alongX - column;
        var acrossZ = alongZ - row;
        var heights = DetailHeights.AsSpan((int)detail.First, detail.Width * detail.Depth);
        float sum = 0, weights = 0;
        for (var sample = 0; sample < 4; sample++)
        {
            int besideX = sample & 1, besideZ = sample >> 1;
            var weight = (besideX == 0 ? 1 - acrossX : acrossX) * (besideZ == 0 ? 1 - acrossZ : acrossZ);
            var x = Math.Min(column + besideX, detail.Width - 1);
            var z = Math.Min(row + besideZ, detail.Depth - 1);
            var height = heights[z * detail.Width + x];
            if (float.IsNaN(height)) continue;
            // A little for each, so a sample right beside a missing one counts.
            weight += SampleNudge;
            sum += height * weight;
            weights += weight;
        }
        return weights == 0 ? null : sum / weights;
    }

    /// <summary>Where <paramref name="point"/> falls in a triangle on the ground, as weights, if it is in it.</summary>
    private static Vector3? Barycentric(Vector3 first, Vector3 second, Vector3 third, Vector3 point)
    {
        float toThirdX = third.X - first.X, toThirdZ = third.Z - first.Z;
        float toSecondX = second.X - first.X, toSecondZ = second.Z - first.Z;
        float toPointX = point.X - first.X, toPointZ = point.Z - first.Z;
        var denominator = toThirdX * toSecondZ - toThirdZ * toSecondX;
        if (MathF.Abs(denominator) < FlatTriangle) return null;
        var towardThird = (toPointX * toSecondZ - toPointZ * toSecondX) / denominator;
        var towardSecond = (toThirdX * toPointZ - toThirdZ * toPointX) / denominator;
        if (towardThird < -InsideTolerance || towardSecond < -InsideTolerance || towardThird + towardSecond > 1 + InsideTolerance) return null;
        return new Vector3(1 - towardThird - towardSecond, towardSecond, towardThird);
    }

    internal static Vector3 ClosestOnSegment(Vector3 start, Vector3 end, Vector3 point)
    {
        var along = end - start;
        var length = along.LengthSquared();
        if (length == 0) return start;
        return Vector3.Lerp(start, end, Math.Clamp(Vector3.Dot(point - start, along) / length, 0, 1));
    }

    /// <summary>The way from <paramref name="start"/> to <paramref name="end"/>, each first moved to the nearest point
    /// of the mesh, into <paramref name="path"/>: through the polygons A* finds, pulled tight. Empty when the mesh is.
    /// See <see cref="NavigationMap"/> for ways across several meshes, links and what stands in the way.</summary>
    public void FindPath(Vector3 start, Vector3 end, NavigationPath path)
    {
        _alone ??= new NavigationMap([new NavigationMapPart(this)], [], new NavigationMapSettings());
        _alone.FindPath(start, end, path);
    }

    /// <summary>How many polygons can be reached from <paramref name="polygon"/>: all of them for a mesh of one
    /// piece.</summary>
    public int ConnectedFrom(uint polygon)
    {
        var seen = new bool[Polygons.Length];
        var stack = new Stack<uint>();
        stack.Push(polygon);
        seen[polygon] = true;
        var count = 0;
        while (stack.TryPop(out var at))
        {
            count++;
            ref readonly var held = ref Polygons[at];
            for (var corner = 0; corner < held.Count; corner++)
            {
                var neighbour = held.Neighbours[corner];
                if (neighbour == None || seen[neighbour]) continue;
                seen[neighbour] = true;
                stack.Push(neighbour);
            }
        }
        return count;
    }
}
