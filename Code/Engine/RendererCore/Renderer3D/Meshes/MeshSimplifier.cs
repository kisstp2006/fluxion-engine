// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Threading;

namespace Fluxion.Renderer3D;

/// <summary>Fewer triangles for a mesh seen from far off. Its triangles' corners are moved onto their neighbours, one
/// edge at a time, the edge that changes the mesh least first, until there are as few triangles as asked or the error
/// allowed is reached. No vertex is new: only the indices are.
/// <para>What an edge changes is the mean squared distance from where the corner goes to the planes of the triangles it
/// was on, and those of all that was moved onto it before (Garland and Heckbert's quadrics); and how far the picture
/// would slide on the surface.</para>
/// <para>What would show keeps its line. A corner on an open edge, or on a seam (one place with two vertices, or where
/// two groups of triangles meet), moves only along it, each side onto a vertex of its own. A corner where such lines
/// meet or end stays, and so does one where the surface is no simple sheet. An edge that would turn a triangle over or
/// join the surface to itself is passed over.</para>
/// <para>It goes in rounds: each finds what every edge would change, then takes the best that touch nothing another
/// took.</para></summary>
internal sealed class MeshSimplifier
{
    private const int Corners = 3, MostRounds = 64;
    /// <summary>A corner with more neighbours than this stays.</summary>
    private const int MostNeighbours = 64;
    /// <summary>How near two vertices are one place, and the side of the boxes they are looked up in, as shares of the
    /// mesh's size.</summary>
    private const float WeldShare = 1e-5f, BoxShare = 64 * WeldShare;
    /// <summary>The cosine a triangle must keep to the way it faced, and to the way the surface round it faces.</summary>
    private const float LeastTurned = 0.2f, LeastFacing = 0.3f;
    /// <summary>Below this a length, an area or a determinant is nought.</summary>
    private const float Nothing = 1e-12f;
    /// <summary>The least length a direction is worked out from.</summary>
    private const float LeastLength = 1e-30f;
    /// <summary>How much more the line of an open edge holds its corners than a triangle's side of a seam does, which
    /// has another on its other side.</summary>
    private const int OpenWeight = 2;

    /// <summary>The vertices' places in a box a unit long, and on their pictures.</summary>
    private readonly Vector3[] _points;
    private readonly Vector2[] _uvs;
    /// <summary>Each corner's vertex, three a triangle, and its place: the first vertex there.</summary>
    private readonly int[] _vertices, _places;
    private readonly int[] _placeOf, _group;
    private readonly bool[] _gone;
    private int _left;
    private readonly Quadric[] _quadrics;
    /// <summary>The triangles round each place: from its first in <see cref="_around"/> to the next one's.</summary>
    private readonly int[] _first, _around;

    private enum Moves : byte
    {
        Nowhere,
        Anywhere,
        AlongSeam,
        AlongOpenEdge,
    }

    /// <summary>How a place may move, and along a line, the next places on it.</summary>
    private readonly record struct Freedom(Moves Moves, int Before = 0, int After = 0)
    {
        public bool Allows(int to) => Moves == Moves.Anywhere || (Moves != Moves.Nowhere && (to == Before || to == After));
    }

    /// <summary>What <paramref name="indices"/>, three a triangle, become when made at most
    /// <paramref name="triangles"/> triangles, with an error of at most <paramref name="mostError"/> as a share of the
    /// mesh's size; where each group of them then ends; and the error there is.</summary>
    /// <param name="groupEnds">Where each group ends in <paramref name="indices"/>: a mesh's surfaces.</param>
    /// <param name="parts">Each vertex's part, for a mesh of pieces that move apart: two pieces that touch are not
    /// joined. None for a mesh of one piece.</param>
    public static (uint[] Indices, int[] GroupEnds, float Error) Simplify(Vector3[] points, Vector2[] uvs, uint[] indices, int[] groupEnds,
                                                                         int[]? parts, int triangles, float mostError)
    {
        var simplifier = new MeshSimplifier(points, uvs, indices, groupEnds, parts);
        var (worst, limit) = (0.0, (double)mostError * mostError);
        for (var round = 0; round < MostRounds && simplifier._left > triangles; round++)
        {
            if (simplifier.Round(triangles, limit) is not { } error) break;
            worst = Math.Max(worst, error);
        }
        var (left, ends) = simplifier.WhatIsLeft(groupEnds.Length);
        return (left, ends, (float)Math.Sqrt(worst));
    }

    private MeshSimplifier(Vector3[] points, Vector2[] uvs, uint[] indices, int[] groupEnds, int[]? parts)
    {
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var point in points) (low, high) = (Vector3.Min(low, point), Vector3.Max(high, point));
        var size = high - low;
        var scale = 1 / MathF.Max(MathF.Max(size.X, MathF.Max(size.Y, size.Z)), LeastLength);
        _points = Array.ConvertAll(points, point => (point - low) * scale);
        _uvs = uvs;
        _placeOf = PlacesOf(_points, parts);
        _vertices = Array.ConvertAll(indices, index => (int)index);
        _places = Array.ConvertAll(_vertices, vertex => _placeOf[vertex]);
        _left = indices.Length / Corners;
        _group = new int[_left];
        for (int group = 0, triangle = 0; group < groupEnds.Length; group++)
            for (; triangle < groupEnds[group] / Corners; triangle++) _group[triangle] = group;
        _gone = new bool[_left];
        _quadrics = new Quadric[points.Length];
        _first = new int[points.Length + 1];
        _around = new int[indices.Length];
        _freedom = new Freedom[points.Length];
        _touched = new bool[points.Length];
        _ontoVertex = new int[points.Length];
        _cornerCosts = new (double, double)[indices.Length];

        for (var triangle = 0; triangle < _gone.Length; triangle++)
        {
            var normal = NormalOf(triangle);
            var length = normal.Length();
            if (length > LeastLength && !IsFolded(triangle))
            {
                var plane = Quadric.OfPlane(normal / length, _points[_vertices[triangle * Corners]], length / 2);
                foreach (var place in PlacesOf(triangle)) _quadrics[place].Add(plane);
            }
            else Remove(triangle);
        }
        FindAround();
        HoldLines();
    }

    /// <summary>Planes standing on the open edges and the seams hold the corners on them to them.</summary>
    private void HoldLines()
    {
        for (var triangle = 0; triangle < _gone.Length; triangle++)
        {
            if (_gone[triangle]) continue;
            for (var corner = 0; corner < Corners; corner++)
            {
                var at = triangle * Corners + corner;
                var next = NextCorner(at);
                var (sides, parted) = (0, false);
                foreach (var other in Around(_places[at]))
                {
                    var there = VertexAt(other, _places[next]);
                    if (there < 0) continue;
                    sides++;
                    parted |= there != _vertices[next] || VertexAt(other, _places[at]) != _vertices[at] || _group[other] != _group[triangle];
                }
                if (sides > 2 || (sides == 2 && !parted)) continue;
                var (from, to) = (_points[_vertices[at]], _points[_vertices[next]]);
                var across = Vector3.Cross(to - from, NormalOf(triangle));
                var length = across.Length();
                if (length <= LeastLength) continue;
                var plane = Quadric.OfPlane(across / length, from, Vector3.DistanceSquared(from, to) * (sides == 1 ? OpenWeight : 1));
                _quadrics[_places[at]].Add(plane);
                _quadrics[_places[next]].Add(plane);
            }
        }
    }

    /// <summary>Each vertex's place: the first vertex of its part as near to it as a seam's two sides may be, worked out
    /// apart.</summary>
    private static int[] PlacesOf(Vector3[] points, int[]? parts)
    {
        var places = new int[points.Length];
        // The places in each box, one after another.
        var lastIn = new Dictionary<(int X, int Y, int Z), int>(points.Length);
        var before = new int[points.Length];
        for (var vertex = 0; vertex < points.Length; vertex++)
        {
            var point = points[vertex];
            places[vertex] = Known(vertex, point);
            if (places[vertex] != vertex) continue;
            ref var last = ref CollectionsMarshal.GetValueRefOrAddDefault(lastIn, BoxOf(point), out var any);
            before[vertex] = any ? last : -1;
            last = vertex;
        }
        return places;

        static (int X, int Y, int Z) BoxOf(Vector3 point) => ((int)MathF.Floor(point.X / BoxShare), (int)MathF.Floor(point.Y / BoxShare), (int)MathF.Floor(point.Z / BoxShare));

        int Known(int vertex, Vector3 point)
        {
            // Its own box, and those beside it where it is as near to them.
            var (low, high) = (BoxOf(point - new Vector3(WeldShare)), BoxOf(point + new Vector3(WeldShare)));
            for (var x = low.X; x <= high.X; x++)
                for (var y = low.Y; y <= high.Y; y++)
                    for (var z = low.Z; z <= high.Z; z++)
                    {
                        if (!lastIn.TryGetValue((x, y, z), out var known)) continue;
                        for (; known >= 0; known = before[known])
                        {
                            var apart = Vector3.Abs(points[known] - point);
                            if (MathF.Max(apart.X, MathF.Max(apart.Y, apart.Z)) <= WeldShare && (parts is null || parts[known] == parts[vertex])) return known;
                        }
                    }
            return vertex;
        }
    }

    // What a round works with, kept from one to the next.
    private readonly Freedom[] _freedom;
    private readonly bool[] _touched;
    /// <summary>The vertex each vertex of a moved place becomes: the one on its side of any seam.</summary>
    private readonly int[] _ontoVertex;
    private double[] _costs = [];
    private (int From, int To)[] _edges = [];
    /// <summary>What it takes to move each corner along its triangle's edge to the next, and that one back to it;
    /// <see cref="double.NaN"/> where it may not.</summary>
    private readonly (double On, double Back)[] _cornerCosts;

    /// <summary>So many things are done by one thread at a time.</summary>
    private const int DoneAtOnce = 1024;

    private static void ForAll(int count, Action<int> one)
    {
        if (count > 0)
            Parallel.ForEach(Partitioner.Create(0, count, DoneAtOnce), BackgroundWork.SharedAlike, range =>
            {
                for (var at = range.Item1; at < range.Item2; at++) one(at);
            });
    }

    /// <summary>One round: its worst error, squared, or none if nothing could be moved.</summary>
    private double? Round(int triangles, double limit)
    {
        ForAll(_placeOf.Length, place => _freedom[place] = FreedomOf(place));
        var count = FindEdges(limit);
        Array.Sort(_costs, _edges, 0, count);
        Array.Clear(_touched);
        for (var vertex = 0; vertex < _ontoVertex.Length; vertex++) _ontoVertex[vertex] = vertex;
        double? worst = null;
        var tooMany = _left - triangles;
        for (var at = 0; at < count && tooMany > 0; at++)
        {
            var (from, to) = _edges[at];
            if (_touched[from] || _touched[to]) continue;
            var onEdge = _freedom[from].Moves == Moves.AlongOpenEdge ? 1 : 2;
            if (!StaysASheet(from, to, onEdge) || TurnsOver(from, to) || !MapSides(from, to)) continue;
            // It and every place round it stay as they are for the rest of the round.
            _touched[to] = true;
            foreach (var triangle in Around(from))
                foreach (var place in PlacesOf(triangle)) _touched[place] = true;
            _quadrics[to].Add(_quadrics[from]);
            worst = Math.Max(worst ?? 0, _costs[at]);
            tooMany -= onEdge;
        }
        if (worst is null) return null;
        for (var at = 0; at < _vertices.Length; at++)
        {
            _vertices[at] = _ontoVertex[_vertices[at]];
            _places[at] = _placeOf[_vertices[at]];
        }
        for (var triangle = 0; triangle < _gone.Length; triangle++)
            if (!_gone[triangle] && IsFolded(triangle)) Remove(triangle);
        FindAround();
        return worst;
    }

    /// <summary>Every edge along which a place may move with no more error than <paramref name="limit"/>, and what that
    /// changes; how many.</summary>
    private int FindEdges(double limit)
    {
        // Each edge is met going one way in each of its two triangles; an open one has one triangle for both ways.
        ForAll(_vertices.Length, at =>
        {
            if (_gone[at / Corners]) return;
            var (from, to) = (_places[at], _places[NextCorner(at)]);
            _cornerCosts[at] = (_freedom[from].Allows(to) ? CostOf(from, to, limit) : double.NaN,
                                _freedom[to].Moves == Moves.AlongOpenEdge && _freedom[to].Allows(from) ? CostOf(to, from, limit) : double.NaN);
        });
        var most = _left * Corners * 2;
        if (_costs.Length < most) (_costs, _edges) = (new double[most], new (int, int)[most]);
        var count = 0;
        for (var at = 0; at < _vertices.Length; at++)
        {
            if (_gone[at / Corners]) continue;
            var (on, back) = _cornerCosts[at];
            if (on <= limit) (_costs[count], _edges[count++]) = (on, (_places[at], _places[NextCorner(at)]));
            if (back <= limit) (_costs[count], _edges[count++]) = (back, (_places[NextCorner(at)], _places[at]));
        }
        return count;
    }

    private double CostOf(int from, int to, double limit)
    {
        var shape = Quadric.MeanAt(_quadrics[from], _quadrics[to], _points[to]);
        return shape <= limit ? Math.Max(shape, PictureSlide(from, to)) : shape;
    }

    private static int NextCorner(int at) => at % Corners == Corners - 1 ? at - (Corners - 1) : at + 1;

    /// <summary>How a place may move: anywhere inside a sheet; on a seam of two sides, or an open edge, along it; else
    /// nowhere.</summary>
    [SkipLocalsInit]
    private Freedom FreedomOf(int place)
    {
        var around = Around(place);
        if (around.Length is < 2 or >= MostNeighbours) return default;
        Span<(int Place, int Mine, int Theirs, int Group, bool Open)> neighbours = stackalloc (int, int, int, int, bool)[MostNeighbours];
        Span<int> seam = stackalloc int[2], open = stackalloc int[2];
        var (count, seamCount) = (0, 0);
        var sides = new Sides();
        foreach (var triangle in around)
        {
            var (mine, group) = (VertexAt(triangle, place), _group[triangle]);
            if (sides.IndexOf(mine, group) < 0) return default;
            for (var at = triangle * Corners; at < (triangle + 1) * Corners; at++)
            {
                if (_places[at] == place) continue;
                var known = 0;
                while (known < count && neighbours[known].Place != _places[at]) known++;
                if (known == count)
                {
                    if (count == MostNeighbours) return default;
                    neighbours[count++] = (_places[at], mine, _vertices[at], group, true);
                    continue;
                }
                ref var other = ref neighbours[known];
                // A third triangle on one edge is no sheet, and a seam that ends here or there holds its end.
                if (!other.Open) return default;
                other.Open = false;
                var partedHere = other.Mine != mine || other.Group != group;
                if (partedHere != (other.Theirs != _vertices[at] || other.Group != group)) return default;
                if (!partedHere) continue;
                if (seamCount == seam.Length) return default;
                seam[seamCount++] = _places[at];
            }
        }
        var openCount = 0;
        foreach (ref readonly var neighbour in neighbours[..count])
        {
            if (!neighbour.Open) continue;
            if (openCount == open.Length) return default;
            open[openCount++] = neighbour.Place;
        }
        return (sides.Count, seamCount, openCount) switch
        {
            (1, 0, 0) => new Freedom(Moves.Anywhere),
            (2, 2, 0) => new Freedom(Moves.AlongSeam, seam[0], seam[1]),
            (1, 0, 2) => new Freedom(Moves.AlongOpenEdge, open[0], open[1]),
            _ => default,
        };
    }

    /// <summary>Whether the surface stays a sheet: the two places have no neighbours in common but those the triangles on
    /// their edge make.</summary>
    [SkipLocalsInit]
    private bool StaysASheet(int from, int to, int onEdge)
    {
        Span<int> mine = stackalloc int[MostNeighbours], theirs = stackalloc int[MostNeighbours];
        var (mineCount, theirCount) = (NeighboursOf(from, to, mine), NeighboursOf(to, from, theirs));
        if (mineCount < 0 || theirCount < 0) return false;
        var shared = 0;
        foreach (var place in theirs[..theirCount])
            if (mine[..mineCount].Contains(place)) shared++;
        return shared == onEdge;
    }

    /// <summary>The places round one, but for <paramref name="except"/>; how many, or below nought for too many.</summary>
    private int NeighboursOf(int place, int except, Span<int> neighbours)
    {
        var count = 0;
        foreach (var triangle in Around(place))
            foreach (var other in PlacesOf(triangle))
            {
                if (other == place || other == except || neighbours[..count].Contains(other)) continue;
                if (count == neighbours.Length) return -1;
                neighbours[count++] = other;
            }
        return count;
    }

    /// <summary>Whether a triangle left round <paramref name="from"/> would be turned over, be as good as flat, or stand
    /// up across the surface.</summary>
    private bool TurnsOver(int from, int to)
    {
        var surface = Vector3.Zero;
        foreach (var triangle in Around(from)) surface += NormalOf(triangle);
        var surfaceLength = surface.Length();
        foreach (var triangle in Around(from))
        {
            if (VertexAt(triangle, to) >= 0) continue;
            var before = NormalOf(triangle);
            var after = NormalOf(triangle, from, _points[to]);
            var (lengthBefore, lengthAfter) = (before.Length(), after.Length());
            if (lengthAfter <= Nothing * lengthBefore || Vector3.Dot(before, after) < LeastTurned * lengthBefore * lengthAfter
                || Vector3.Dot(surface, after) < LeastFacing * surfaceLength * lengthAfter) return true;
        }
        return false;
    }

    /// <summary>Finds for each side of <paramref name="from"/> the vertex it becomes: the one at <paramref name="to"/>
    /// that a triangle on that side has. False where a side has none or two, or where a seam would begin or end.</summary>
    private bool MapSides(int from, int to)
    {
        var sides = new Sides();
        Span<int> targets = [-1, -1];
        foreach (var triangle in Around(from))
        {
            var side = sides.IndexOf(VertexAt(triangle, from), _group[triangle]);
            var target = VertexAt(triangle, to);
            if (side < 0) return false;
            if (target < 0) continue;
            if (targets[side] >= 0 && targets[side] != target) return false;
            targets[side] = target;
        }
        if (targets[0] < 0 || (sides.Count == 2 && (targets[1] < 0 || (sides.First.Vertex == sides.Second.Vertex) != (targets[0] == targets[1])))) return false;
        _ontoVertex[sides.First.Vertex] = targets[0];
        if (sides.Count == 2) _ontoVertex[sides.Second.Vertex] = targets[1];
        return true;
    }

    /// <summary>How far the picture would slide on the surface, squared: in each triangle left round
    /// <paramref name="from"/>, what would be shown where it was, against what was shown there.</summary>
    private double PictureSlide(int from, int to)
    {
        if (_uvs.Length == 0) return 0;
        var worst = 0f;
        foreach (var triangle in Around(from))
        {
            if (VertexAt(triangle, to) >= 0) continue;
            var mine = VertexAt(triangle, from);
            // None on this side of a seam: its line holds it.
            var target = -1;
            foreach (var other in Around(from))
                if (VertexAt(other, from) == mine && (target = VertexAt(other, to)) >= 0) break;
            if (target < 0) continue;

            // The triangle's other corners, in order after the one that moves.
            var corner = NextCorner(Array.IndexOf(_vertices, mine, triangle * Corners, Corners));
            var (second, third) = (_vertices[corner], _vertices[NextCorner(corner)]);
            var (along, across, away) = (_points[second] - _points[target], _points[third] - _points[target], _points[from] - _points[target]);
            var (aa, ac, cc) = (Vector3.Dot(along, along), Vector3.Dot(along, across), Vector3.Dot(across, across));
            var determinant = aa * cc - ac * ac;
            if (determinant <= Nothing * aa * cc) continue;
            var (onAlong, onAcross) = (Vector3.Dot(away, along), Vector3.Dot(away, across));
            var uv = _uvs[target] + ((cc * onAlong - ac * onAcross) * (_uvs[second] - _uvs[target]) + (aa * onAcross - ac * onAlong) * (_uvs[third] - _uvs[target])) / determinant;

            // The surface a step on the picture covers.
            var (uvAlong, uvAcross) = (_uvs[second] - _uvs[mine], _uvs[third] - _uvs[mine]);
            var picture = MathF.Abs(uvAlong.X * uvAcross.Y - uvAlong.Y * uvAcross.X);
            if (picture > Nothing) worst = MathF.Max(worst, Vector2.DistanceSquared(uv, _uvs[mine]) * NormalOf(triangle).Length() / picture);
        }
        return worst;
    }

    private (uint[] Indices, int[] GroupEnds) WhatIsLeft(int groups)
    {
        var indices = new uint[_left * Corners];
        var ends = new int[groups];
        var count = 0;
        for (var triangle = 0; triangle < _gone.Length; triangle++)
        {
            if (_gone[triangle]) continue;
            for (var at = triangle * Corners; at < (triangle + 1) * Corners; at++) indices[count++] = (uint)_vertices[at];
            ends[_group[triangle]] = count;
        }
        // A group left with nothing ends where the one before it does.
        for (var group = 1; group < groups; group++) ends[group] = Math.Max(ends[group], ends[group - 1]);
        return (indices, ends);
    }

    private void FindAround()
    {
        Array.Clear(_first);
        for (var at = 0; at < _places.Length; at++)
            if (!_gone[at / Corners]) _first[_places[at]]++;
        for (int place = 0, sum = 0; place < _first.Length; place++) _first[place] = sum += _first[place];
        // Filled from each place's end to its start, which its count then is.
        for (var at = _places.Length - 1; at >= 0; at--)
            if (!_gone[at / Corners]) _around[--_first[_places[at]]] = at / Corners;
    }

    private ReadOnlySpan<int> Around(int place) => _around.AsSpan(_first[place], _first[place + 1] - _first[place]);

    private ReadOnlySpan<int> PlacesOf(int triangle) => _places.AsSpan(triangle * Corners, Corners);

    private bool IsFolded(int triangle)
    {
        var places = PlacesOf(triangle);
        return places[0] == places[1] || places[1] == places[2] || places[2] == places[0];
    }

    private void Remove(int triangle)
    {
        _gone[triangle] = true;
        _left--;
    }

    /// <summary>The vertex a triangle has at a place, or -1.</summary>
    private int VertexAt(int triangle, int place)
    {
        var at = triangle * Corners;
        return _places[at] == place ? _vertices[at] : _places[at + 1] == place ? _vertices[at + 1] : _places[at + 2] == place ? _vertices[at + 2] : -1;
    }

    /// <summary>A triangle's normal, twice its area long; with the corner at <paramref name="moved"/> moved, where one is
    /// given.</summary>
    private Vector3 NormalOf(int triangle, int moved = -1, Vector3 to = default)
    {
        var at = triangle * Corners;
        var first = _places[at] == moved ? to : _points[_vertices[at]];
        var second = _places[at + 1] == moved ? to : _points[_vertices[at + 1]];
        var third = _places[at + 2] == moved ? to : _points[_vertices[at + 2]];
        return Vector3.Cross(second - first, third - first);
    }

    /// <summary>The sides of a place met so far, two at most: a vertex there in one group of triangles.</summary>
    private struct Sides
    {
        public int Count;
        public (int Vertex, int Group) First, Second;

        /// <summary>Which side it is, a new one too; -1 for a third.</summary>
        public int IndexOf(int vertex, int group)
        {
            if (Count > 0 && First == (vertex, group)) return 0;
            if (Count > 1) return Second == (vertex, group) ? 1 : -1;
            if (Count == 0) First = (vertex, group);
            else Second = (vertex, group);
            return Count++;
        }
    }

    /// <summary>The sum of the squared distances from a point to planes, each times its weight, as the ten numbers of a
    /// symmetric matrix.</summary>
    private struct Quadric
    {
        private double _xx, _xy, _xz, _xd, _yy, _yz, _yd, _zz, _zd, _dd, _weight;

        public static Quadric OfPlane(Vector3 normal, Vector3 on, double weight)
        {
            var (x, y, z) = ((double)normal.X, (double)normal.Y, (double)normal.Z);
            var d = -(x * on.X + y * on.Y + z * on.Z);
            return new Quadric
            {
                _xx = x * x * weight, _xy = x * y * weight, _xz = x * z * weight, _xd = x * d * weight, _yy = y * y * weight, _yz = y * z * weight,
                _yd = y * d * weight, _zz = z * z * weight, _zd = z * d * weight, _dd = d * d * weight, _weight = weight,
            };
        }

        public void Add(in Quadric other)
        {
            _xx += other._xx;
            _xy += other._xy;
            _xz += other._xz;
            _xd += other._xd;
            _yy += other._yy;
            _yz += other._yz;
            _yd += other._yd;
            _zz += other._zz;
            _zd += other._zd;
            _dd += other._dd;
            _weight += other._weight;
        }

        private readonly double SumAt(Vector3 point)
        {
            var (x, y, z) = ((double)point.X, (double)point.Y, (double)point.Z);
            return x * (_xx * x + 2 * (_xy * y + _xz * z + _xd)) + y * (_yy * y + 2 * (_yz * z + _yd)) + z * (_zz * z + 2 * _zd) + _dd;
        }

        /// <summary>The mean squared distance from a point to the planes of both.</summary>
        public static double MeanAt(in Quadric one, in Quadric other, Vector3 point)
        {
            var weight = one._weight + other._weight;
            return weight > 0 ? Math.Max(one.SumAt(point) + other.SumAt(point), 0) / weight : 0;
        }
    }
}
