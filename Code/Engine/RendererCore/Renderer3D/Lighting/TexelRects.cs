// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Fluxion.Renderer3D;

/// <summary>A few rectangles that hold all that was added to them, none of which meets another. One round everything would hold much that nothing is in.</summary>
internal struct TexelRects
{
    public const int Most = 8;
    /// <summary>Two become one where that adds no more texels than these: a rectangle of its own costs more than they do.</summary>
    private const int WorthJoining = 128 * 128;

    [InlineArray(Most)]
    private struct Places
    {
        private TexelRect _first;
    }

    private Places _places;
    private int _count;

    public readonly bool IsEmpty => _count == 0;
    [UnscopedRef]
    public readonly ReadOnlySpan<TexelRect> All => ((ReadOnlySpan<TexelRect>)_places)[.._count];

    public void Clear() => _count = 0;

    /// <param name="most">How many there may be: past that, those become one that grow the least by it.</param>
    public void Add(TexelRect rect, int most)
    {
        if (rect.IsEmpty) return;
        for (var at = 0; at < _count; at++)
        {
            if (_places[at].Holds(rect)) return;
            if (!_places[at].Meets(rect) && Wasted(_places[at], rect) > WorthJoining) continue;
            // What is larger now may meet one that it did not before.
            rect = TakenInto(rect, at);
            at = -1;
        }
        if (_count < most)
        {
            _places[_count++] = rect;
            return;
        }
        var best = 0;
        for (var at = 1; at < _count; at++)
            if (Wasted(_places[at], rect) < Wasted(_places[best], rect)) best = at;
        Add(TakenInto(rect, best), most);
    }

    /// <summary>All of them moved within a window <paramref name="side"/> texels wide, out of which they may come.</summary>
    public void Shift(int across, int down, int side)
    {
        for (var at = _count - 1; at >= 0; at--)
        {
            var was = _places[at];
            _places[at] = new TexelRect(was.Left + across, was.Top + down, was.Right + across, was.Bottom + down).Within(side);
            if (_places[at].IsEmpty) _places[at] = _places[--_count];
        }
    }

    private TexelRect TakenInto(TexelRect rect, int at)
    {
        var both = rect.Union(_places[at]);
        _places[at] = _places[--_count];
        return both;
    }

    private static int Wasted(TexelRect one, TexelRect other) => one.Union(other).Area - one.Area - other.Area;
}
