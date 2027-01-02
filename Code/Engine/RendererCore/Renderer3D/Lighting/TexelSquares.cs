// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Fluxion.Renderer3D;

/// <summary>The squares of a view's window that something was drawn in. However many things there are and wherever they stand, hardly more than their own places is
/// marked, where a few rectangles round all of them (<see cref="TexelRects"/>) would hold the whole window.</summary>
internal struct TexelSquares
{
    /// <summary>The most squares across a window, a bit of a row's number each, and the fewest texels across a square, as a power of two: smaller ones cost more than
    /// the texels they leave out.</summary>
    private const int Across = 64, LeastDoublings = 4;

    [InlineArray(Across)]
    private struct Rows
    {
        private ulong _first;
    }

    private Rows _rows;

    public readonly bool IsEmpty => !((ReadOnlySpan<ulong>)_rows).ContainsAnyExcept(0UL);

    /// <summary>How many times one texel is doubled to be a square's side. There are thousands to mark in a frame: a shift is far quicker than a division.</summary>
    private static int DoublingsIn(int side) => Math.Max(BitOperations.Log2(BitOperations.RoundUpToPowerOf2((uint)side)) - BitOperations.Log2(Across), LeastDoublings);
    private static int SquareIn(int side) => 1 << DoublingsIn(side);

    /// <param name="rect">Within the window.</param>
    /// <param name="side">The window's side in texels.</param>
    public void Mark(TexelRect rect, int side)
    {
        if (rect.IsEmpty) return;
        var doublings = DoublingsIn(side);
        var first = rect.Left >> doublings;
        var run = Run(first, (rect.Right - 1 >> doublings) - first + 1);
        var last = rect.Bottom - 1 >> doublings;
        for (var row = rect.Top >> doublings; row <= last; row++) _rows[row] |= run;
    }

    public void Mark(in TexelSquares others)
    {
        for (var row = 0; row < Across; row++) _rows[row] |= others._rows[row];
    }

    /// <summary>What is marked, moved within a window <paramref name="side"/> texels wide, out of which it may come.</summary>
    public void Shift(int across, int down, int side)
    {
        var square = SquareIn(side);
        var was = _rows;
        _rows = default;
        // What moves by a part of a square lies in two of them.
        var (right, bottom) = ((int)MathF.Ceiling(across / (float)square), (int)MathF.Ceiling(down / (float)square));
        var (left, top) = ((int)MathF.Floor(across / (float)square), (int)MathF.Floor(down / (float)square));
        for (var row = 0; row < Across; row++)
        {
            var moved = Moved(was[row], left) | Moved(was[row], right);
            if (row + top is >= 0 and < Across) _rows[row + top] |= moved;
            if (row + bottom is >= 0 and < Across) _rows[row + bottom] |= moved;
        }
    }

    /// <summary>Adds what is marked as rectangles, none of which meets another: one round all of it where there would be more than <paramref name="most"/>.</summary>
    public readonly void AddTo(List<ShadowPiece> pieces, int view, int side, int most)
    {
        var (square, before) = (SquareIn(side), pieces.Count);
        var (rows, all) = (_rows, TexelRect.Empty);
        for (var row = 0; row < Across; row++)
            while (rows[row] != 0)
            {
                var first = BitOperations.TrailingZeroCount(rows[row]);
                var count = BitOperations.TrailingZeroCount(~(rows[row] >> first));
                var run = Run(first, count);
                // As far down as all of it is marked.
                var end = row;
                do rows[end++] &= ~run;
                while (end < Across && (rows[end] & run) == run);
                var rect = new TexelRect(first * square, row * square, (first + count) * square, end * square).Within(side);
                if (rect.IsEmpty) continue;
                pieces.Add(new ShadowPiece(view, rect));
                all = all.Union(rect);
            }
        if (pieces.Count - before <= most) return;
        pieces.RemoveRange(before, pieces.Count - before);
        pieces.Add(new ShadowPiece(view, all));
    }

    /// <summary>One rectangle round all that is marked.</summary>
    /// <param name="side">The window's side in texels.</param>
    public readonly TexelRect Round(int side)
    {
        var (square, all) = (SquareIn(side), 0UL);
        var (top, bottom) = (Across, 0);
        for (var row = 0; row < Across; row++)
        {
            if (_rows[row] == 0) continue;
            all |= _rows[row];
            (top, bottom) = (Math.Min(top, row), row + 1);
        }
        if (all == 0) return TexelRect.Empty;
        return new TexelRect(BitOperations.TrailingZeroCount(all) * square, top * square, (Across - BitOperations.LeadingZeroCount(all)) * square, bottom * square).Within(side);
    }

    private static ulong Run(int first, int count) => (count >= Across ? ulong.MaxValue : (1UL << count) - 1) << first;
    private static ulong Moved(ulong row, int by) => Math.Abs(by) >= Across ? 0 : by >= 0 ? row << by : row >> -by;
}
