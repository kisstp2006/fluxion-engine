// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Csg;

/// <summary>Joins, cuts and meets two solids: the faces of each are cut where they meet the other's, and the pieces on
/// the side the operation throws away are dropped.
/// <para>A face is only cut by the faces it meets, whose planes are put in a tree that halves the space round it again
/// and again, so that every leaf is wholly inside the other solid or wholly outside. A face that meets none is all
/// inside or all outside, as is every face it shares a corner with that meets none. And a face that lost nothing is kept
/// whole, however many planes crossed it. So two large round solids are quick, and meshes stay small.</para></summary>
internal sealed class SolidCutter
{
    /// <summary>Where a node has no child: everything on its front is outside the other solid, on its back inside.</summary>
    private const int Leaf = -1;
    /// <summary>How far round a face the faces it may meet are looked for, so that those lying on it are found.</summary>
    private const double Reach = 4 * Solid.OnPlane;

    private enum Side { OnPlane = 0, Front = 1, Back = 2, Both = Front | Back }

    private struct Node(Plane plane)
    {
        public Plane Plane = plane;
        public int Front = Leaf, Back = Leaf;
    }

    /// <summary>Faces waiting to be put under a node: the last <paramref name="Count"/> of the waiting ones. The node is
    /// the child of <paramref name="Parent"/> on its front or back.</summary>
    private readonly record struct Branch(int Parent, bool OnFront, int Count);

    /// <summary>What to keep of a solid's faces.</summary>
    /// <param name="Inside">Whether the pieces inside the other solid are kept, or those outside.</param>
    /// <param name="AlikeInside">Whether a piece lying in a face of the other that looks the same way counts as inside.</param>
    /// <param name="OpposedInside">The same, for one that looks the opposite way.</param>
    private readonly record struct Rule(bool Inside, bool AlikeInside, bool OpposedInside);

    // Kept from one operation to the next, one cutter a thread, so that cutting again needs no new memory.
    [ThreadStatic] private static SolidCutter? _ofThread;
    private readonly List<Corner> _corners = [];
    private readonly List<Node> _nodes = [];
    private readonly List<Face> _waiting = [], _front = [], _kept = [];
    private readonly List<Branch> _branches = [];
    private readonly List<(int Node, Face Piece)> _pieces = [];
    private readonly Dictionary<Point, bool> _insideAt = [];

    public static Solid Combine(Solid a, Solid b, CsgOperation operation) => (_ofThread ??= new SolidCutter()).Make(a, b, operation);

    private Solid Make(Solid a, Solid b, CsgOperation operation)
    {
        _corners.Clear();
        _kept.Clear();
        _corners.AddRange(a.Corners);
        _corners.AddRange(b.Corners);

        // Where the two share a face, one of them must be kept once: always the first's, and only where the solid that
        // comes out ends there. The second's shared faces go to the side that is thrown away.
        var union = operation == CsgOperation.Union;
        Keep(a, 0, b, a.Corners.Length, new Rule(Inside: operation == CsgOperation.Intersect, AlikeInside: !union, OpposedInside: union));
        var ofFirst = _kept.Count;
        Keep(b, a.Corners.Length, a, 0, new Rule(Inside: !union, AlikeInside: union, OpposedInside: union));
        // A cutter's faces line the hole it leaves: they look the other way.
        return Finished(uncut: a.Corners.Length + b.Corners.Length, flipFrom: operation == CsgOperation.Subtract ? ofFirst : _kept.Count);
    }

    /// <summary>Keeps the pieces of <paramref name="solid"/>'s faces that are inside, or outside, <paramref name="other"/>.</summary>
    private void Keep(Solid solid, int firstCorner, Solid other, int othersFirstCorner, in Rule rule)
    {
        _insideAt.Clear();
        var near = new FacesByPlace(other, solid.Faces.Length);
        foreach (var own in solid.Faces)
        {
            var face = own with { First = firstCorner + own.First };
            if (own.Box.IsApartFrom(other.Extent, Solid.OnPlane))
            {
                if (!rule.Inside) _kept.Add(face);
                continue;
            }
            _waiting.Clear();
            foreach (var at in near.From(own.Box))
            {
                var meets = other.Faces[at];
                if (meets.Box.IsApartFrom(own.Box, Reach)) continue;
                if (TryInBox(meets with { First = othersFirstCorner + meets.First }, own.Box, out var piece)) _waiting.Add(piece);
            }
            if (_waiting.Count > 0) KeepPieces(face, rule);
            else if (IsInside(face, other) == rule.Inside) _kept.Add(face);
        }
    }

    /// <summary>Whether a face that meets none of <paramref name="other"/>'s is inside it. Asking the solid is slow, so
    /// it is asked once for all the faces that share corners.</summary>
    private bool IsInside(in Face face, Solid other)
    {
        var corners = CollectionsMarshal.AsSpan(_corners).Slice(face.First, face.Count);
        bool? known = null;
        foreach (ref readonly var corner in corners)
            if (_insideAt.TryGetValue(corner.Place, out var inside)) known = inside;
        var answer = known ?? other.Holds(corners[0].Place);
        foreach (ref readonly var corner in corners) _insideAt[corner.Place] = answer;
        return answer;
    }

    /// <summary>Cuts <paramref name="face"/> by the faces waiting, and keeps what the rule says.</summary>
    private void KeepPieces(Face face, in Rule rule)
    {
        MakeTree();
        var (firstKept, firstCut, lostNone) = (_kept.Count, _corners.Count, true);
        _pieces.Clear();
        _pieces.Add((0, face));
        while (_pieces.Count > 0)
        {
            var (at, piece) = Pop(_pieces);
            var node = _nodes[at];
            var side = Split(piece, node.Plane, out var inFront, out var behind);
            if (side == Side.OnPlane)
            {
                var alike = Point.Dot(piece.Plane.Normal, node.Plane.Normal) > 0;
                side = (alike ? rule.AlikeInside : rule.OpposedInside) ? Side.Back : Side.Front;
            }
            if ((side & Side.Front) != 0)
            {
                if (node.Front != Leaf) _pieces.Add((node.Front, inFront));
                else if (!rule.Inside) _kept.Add(inFront);
                else lostNone = false;
            }
            if ((side & Side.Back) != 0)
            {
                if (node.Back != Leaf) _pieces.Add((node.Back, behind));
                else if (rule.Inside) _kept.Add(behind);
                else lostNone = false;
            }
        }
        if (!lostNone && _kept.Count > firstKept) return;
        // Whole, or wholly gone: the corners the cutting made are not needed.
        _kept.RemoveRange(firstKept, _kept.Count - firstKept);
        _corners.RemoveRange(firstCut, _corners.Count - firstCut);
        if (lostNone) _kept.Add(face);
    }

    /// <summary>Puts the planes of the faces waiting in a tree, whose root is the first node. It is made with a list, not
    /// by recursion, as it may be as deep as there are faces.</summary>
    private void MakeTree()
    {
        _nodes.Clear();
        _branches.Clear();
        _branches.Add(new Branch(Leaf, false, _waiting.Count));
        while (_branches.Count > 0)
        {
            var branch = Pop(_branches);
            var first = _waiting.Count - branch.Count;
            var plane = _waiting[first].Plane;
            var node = _nodes.Count;
            _nodes.Add(new Node(plane));
            if (branch.Parent != Leaf)
            {
                ref var parent = ref CollectionsMarshal.AsSpan(_nodes)[branch.Parent];
                (branch.OnFront ? ref parent.Front : ref parent.Back) = node;
            }
            // What is behind the plane is written over what was waiting, what is in front of it after that.
            _front.Clear();
            var back = first;
            for (var at = first; at < first + branch.Count; at++)
            {
                var side = Split(_waiting[at], plane, out var inFront, out var behind);
                if ((side & Side.Front) != 0) _front.Add(inFront);
                if ((side & Side.Back) != 0) _waiting[back++] = behind;
            }
            _waiting.RemoveRange(back, _waiting.Count - back);
            _waiting.AddRange(_front);
            if (back > first) _branches.Add(new Branch(node, false, back - first));
            if (_front.Count > 0) _branches.Add(new Branch(node, true, _front.Count));
        }
    }

    /// <summary>The part of <paramref name="face"/> in <paramref name="box"/>, or false where none is.</summary>
    private bool TryInBox(Face face, in Bounds box, out Face inside)
    {
        ReadOnlySpan<Plane> walls =
        [
            new(new(1, 0, 0), box.High.X + Reach), new(new(-1, 0, 0), Reach - box.Low.X),
            new(new(0, 1, 0), box.High.Y + Reach), new(new(0, -1, 0), Reach - box.Low.Y),
            new(new(0, 0, 1), box.High.Z + Reach), new(new(0, 0, -1), Reach - box.Low.Z),
        ];
        inside = face;
        foreach (var wall in walls)
            if ((Split(inside, wall, out _, out inside) & Side.Back) == 0) return false;
        return true;
    }

    /// <summary>Which sides of <paramref name="plane"/> <paramref name="face"/> is on, and its piece on each: itself
    /// where it is all on one.</summary>
    private Side Split(Face face, in Plane plane, out Face front, out Face back)
    {
        front = back = face;
        var corners = CollectionsMarshal.AsSpan(_corners).Slice(face.First, face.Count);
        var sides = Side.OnPlane;
        foreach (ref readonly var corner in corners) sides |= SideOf(plane.InFront(corner.Place));
        if (sides != Side.Both) return sides;

        // A line cuts a convex face into two, each with its own corners and the two where the line crosses.
        var most = face.Count + 2;
        var first = _corners.Count;
        CollectionsMarshal.SetCount(_corners, first + 2 * most);
        var all = CollectionsMarshal.AsSpan(_corners);
        corners = all.Slice(face.First, face.Count);
        var fronts = all.Slice(first, most);
        var backs = all.Slice(first + most, most);
        var (frontCount, backCount) = (0, 0);
        var here = plane.InFront(corners[0].Place);
        for (var at = 0; at < corners.Length; at++)
        {
            ref readonly var corner = ref corners[at];
            ref readonly var next = ref corners[at + 1 == corners.Length ? 0 : at + 1];
            var there = plane.InFront(next.Place);
            var side = SideOf(here);
            if (side != Side.Back) fronts[frontCount++] = corner;
            if (side != Side.Front) backs[backCount++] = corner;
            if ((side | SideOf(there)) == Side.Both) fronts[frontCount++] = backs[backCount++] = Corner.Between(corner, next, here / (here - there));
            here = there;
        }
        front = face with { First = first, Count = frontCount };
        back = face with { First = first + most, Count = backCount };
        return sides;
    }

    private static Side SideOf(double inFront) => inFront > Solid.OnPlane ? Side.Front : inFront < -Solid.OnPlane ? Side.Back : Side.OnPlane;

    /// <summary>A solid of the kept faces, those from <paramref name="flipFrom"/> on turned to look the other way. Those
    /// whose corners are before <paramref name="uncut"/> are as they were.</summary>
    private Solid Finished(int uncut, int flipFrom)
    {
        if (_kept.Count == 0) return Solid.Empty;
        var count = 0;
        foreach (ref readonly var face in CollectionsMarshal.AsSpan(_kept)) count += face.Count;
        var corners = new Corner[count];
        var faces = new Face[_kept.Count];
        var all = CollectionsMarshal.AsSpan(_corners);
        var first = 0;
        for (var at = 0; at < faces.Length; at++)
        {
            var face = _kept[at];
            var own = corners.AsSpan(first, face.Count);
            all.Slice(face.First, face.Count).CopyTo(own);
            if (face.First >= uncut) face = face with { Box = Bounds.Of(own) };
            if (at >= flipFrom)
            {
                own.Reverse();
                foreach (ref var corner in own) corner = corner with { Normal = -corner.Normal };
                face = face with { Plane = face.Plane.Flipped };
            }
            faces[at] = face with { First = first };
            first += face.Count;
        }
        return new Solid(corners, faces);
    }

    private static T Pop<T>(List<T> list)
    {
        var last = list[^1];
        list.RemoveAt(list.Count - 1);
        return last;
    }
}

/// <summary>A solid's faces in order along the way it is longest, so that those round a box are found without looking at
/// them all.</summary>
internal readonly ref struct FacesByPlace
{
    /// <summary>Putting in order is not worth it for fewer faces, or for fewer looks at them.</summary>
    private const int LeastSorted = 32;

    private readonly int[] _order;
    private readonly double[] _starts;
    private readonly double _widest;
    private readonly int _axis;

    public FacesByPlace(Solid solid, int looks)
    {
        var faces = solid.Faces;
        _order = new int[faces.Length];
        for (var at = 0; at < _order.Length; at++) _order[at] = at;
        _starts = [];
        if (Math.Min(faces.Length, looks) < LeastSorted) return;

        var size = solid.Extent.High - solid.Extent.Low;
        _axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
        _starts = new double[faces.Length];
        for (var at = 0; at < faces.Length; at++)
        {
            _starts[at] = Along(faces[at].Box.Low);
            _widest = Math.Max(_widest, Along(faces[at].Box.High) - _starts[at]);
        }
        Array.Sort(_starts, _order);
    }

    /// <summary>The faces that may touch <paramref name="box"/>: every one that does, and some that do not.</summary>
    public ReadOnlySpan<int> From(in Bounds box)
    {
        if (_starts.Length == 0) return _order;
        var first = FirstPast(Along(box.Low) - _widest - Solid.OnPlane);
        return _order.AsSpan(first, FirstPast(Along(box.High) + Solid.OnPlane) - first);
    }

    private double Along(Point point) => _axis switch { 0 => point.X, 1 => point.Y, _ => point.Z };

    private int FirstPast(double value)
    {
        var (low, high) = (0, _starts.Length);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_starts[middle] < value) low = middle + 1;
            else high = middle;
        }
        return low;
    }
}
