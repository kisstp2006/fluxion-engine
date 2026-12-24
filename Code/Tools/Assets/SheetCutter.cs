// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Image;

namespace Fluxion.Assets;

/// <summary>A piece of a picture, in its pixels from the top left.</summary>
public readonly record struct PixelBox(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Overlaps(PixelBox other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

/// <summary>How cells of one size lie on a picture, in its pixels.</summary>
/// <param name="MarginX">What is left free at the left; the margin above is <paramref name="MarginY"/>.</param>
/// <param name="GapX">Between two cells beside each other.</param>
public readonly record struct SheetCut(int Width, int Height, int MarginX = 0, int MarginY = 0, int GapX = 0, int GapY = 0)
{
    /// <summary>How many whole cells a picture has across and down.</summary>
    public (int Across, int Down) On(int width, int height) => (Count(width, MarginX, Width, GapX), Count(height, MarginY, Height, GapY));

    private static int Count(int length, int margin, int cell, int gap) => cell < 1 || cell + gap < 1 || margin < 0 ? 0 : Math.Max((length - margin + gap) / (cell + gap), 0);
}

/// <summary>Cuts a sheet, one picture with many figures or tiles on it, into boxes. A pixel is empty where it is clear; in a
/// picture that is clear nowhere, where it has the colour of the first pixel.
/// <code>
/// var cells = SheetCutter.WithoutEmpty(picture, SheetCutter.ByGrid(picture.Width, picture.Height, new(32, 32)));
/// var figures = SheetCutter.OneSize(SheetCutter.BySpace(picture, nearer: 3));
/// </code></summary>
public static class SheetCutter
{
    /// <summary>Every whole cell, row by row.</summary>
    public static IReadOnlyList<PixelBox> ByGrid(int width, int height, SheetCut cut)
    {
        var (across, down) = cut.On(width, height);
        var boxes = new PixelBox[across * down];
        for (var at = 0; at < boxes.Length; at++)
            boxes[at] = new(cut.MarginX + at % across * (cut.Width + cut.GapX), cut.MarginY + at / across * (cut.Height + cut.GapY), cut.Width, cut.Height);
        return boxes;
    }

    /// <summary>Those that have something in them.</summary>
    public static IReadOnlyList<PixelBox> WithoutEmpty(DecodedImage picture, IReadOnlyList<PixelBox> boxes)
    {
        var pixels = PixelsOf(picture);
        var empty = Emptiness.Of(picture);
        var full = new List<PixelBox>(boxes.Count);
        foreach (var box in boxes)
        {
            var (left, right) = (Math.Clamp(box.X, 0, picture.Width), Math.Clamp(box.Right, 0, picture.Width));
            for (var y = Math.Max(box.Y, 0); y < Math.Min(box.Bottom, picture.Height); y++)
                if (empty.NextFull(pixels.Slice(y * picture.Width + left, Math.Max(right - left, 0))) >= 0)
                {
                    full.Add(box);
                    break;
                }
        }
        return full;
    }

    /// <summary>The figures of a sheet, each in the smallest box around it, line by line as one reads.</summary>
    /// <param name="nearer">Pieces with fewer empty pixels than this between them, straight or slanting, are one figure: a hand that
    /// does not touch its arm. With 0 or 1 only what touches is one.</param>
    public static IReadOnlyList<PixelBox> BySpace(DecodedImage picture, int nearer)
    {
        nearer = Math.Max(nearer, 1);
        var pixels = PixelsOf(picture);
        var empty = Emptiness.Of(picture);
        var runs = new List<Run>();
        // Where the runs of each row start.
        var rows = new int[picture.Height + 1];
        for (var y = 0; y < picture.Height; y++)
        {
            AddRuns(pixels.Slice(y * picture.Width, picture.Width), empty, nearer, runs);
            rows[y + 1] = runs.Count;
        }
        var figures = new Groups(runs.Count);
        var all = CollectionsMarshal.AsSpan(runs);
        for (var y = 1; y < picture.Height; y++)
        {
            var here = all[rows[y]..rows[y + 1]];
            if (here.Length == 0) continue;
            for (var above = y - 1; above >= Math.Max(y - nearer, 0); above--) Join(here, rows[y], all[rows[above]..rows[above + 1]], rows[above], nearer, figures);
        }
        return InReadingOrder(BoxesOf(all, rows, figures));
    }

    /// <summary>Each box grown to the size of the largest, its figure standing on the bottom in the middle, so that a figure does
    /// not jump as its frames follow each other. A box at the edge may reach past the picture.</summary>
    public static IReadOnlyList<PixelBox> OneSize(IReadOnlyList<PixelBox> boxes)
    {
        if (boxes.Count == 0) return boxes;
        var (width, height) = (boxes.Max(box => box.Width), boxes.Max(box => box.Height));
        return [.. boxes.Select(box => new PixelBox(box.X - (width - box.Width) / 2, box.Bottom - height, width, height))];
    }

    /// <summary>Which of the boxes grown by <see cref="OneSize"/> have another's figure in them now, by their places: the sheet is
    /// too narrow there.</summary>
    public static IReadOnlyList<int> Crowded(IReadOnlyList<PixelBox> boxes, IReadOnlyList<PixelBox> grown)
    {
        var crowded = new List<int>();
        for (var at = 0; at < grown.Count; at++)
            for (var other = 0; other < boxes.Count; other++)
                if (other != at && grown[at].Overlaps(boxes[other]) && !boxes[at].Overlaps(boxes[other]))
                {
                    crowded.Add(at);
                    break;
                }
        return crowded;
    }

    /// <summary>A size to begin with: of a strip its shorter side, else the largest usual size that the picture is a whole number of
    /// cells with, four or more to its shorter side.</summary>
    public static SheetCut Guess(int width, int height)
    {
        const int Least = 4, Usual = 16;
        var (shorter, longer) = (Math.Min(width, height), Math.Max(width, height));
        if (shorter > 0 && longer % shorter == 0 && longer / shorter >= Least) return new(shorter, shorter);
        foreach (var size in (ReadOnlySpan<int>)[128, 64, 48, 32, 24, 16, 8])
            if (width % size == 0 && height % size == 0 && shorter >= size * Least) return new(size, size);
        return new(Usual, Usual);
    }

    /// <summary>The grid of a sheet whose figures each lie in a cell of their own; null for one that is better cut by its empty
    /// space. A picture without space between things, as one full of tiles, has the grid of its size.</summary>
    public static SheetCut? GridOf(DecodedImage picture)
    {
        const int Nearer = 2;
        var cut = Guess(picture.Width, picture.Height);
        var figures = BySpace(picture, Nearer);
        bool IsInOneCell(PixelBox figure) => figure.X / cut.Width == (figure.Right - 1) / cut.Width && figure.Y / cut.Height == (figure.Bottom - 1) / cut.Height;
        return figures.Count <= 1 || figures.All(IsInOneCell) ? cut : null;
    }

    /// <summary>The point a figure stands on, in its box: below its middle by weight, as an arm held out is no reason to step aside, at
    /// the foot of its lowest pixel. That of an empty box is below its middle.</summary>
    public static (int X, int Y) FootOf(DecodedImage picture, PixelBox box)
    {
        var pixels = PixelsOf(picture);
        var empty = Emptiness.Of(picture);
        var (left, right) = (Math.Clamp(box.X, 0, picture.Width), Math.Clamp(box.Right, 0, picture.Width));
        var (sum, count, bottom) = (0L, 0L, box.Height);
        for (var y = Math.Max(box.Y, 0); y < Math.Min(box.Bottom, picture.Height); y++)
        {
            var row = pixels.Slice(y * picture.Width + left, Math.Max(right - left, 0));
            for (var at = 0; at < row.Length;)
            {
                var full = empty.NextFull(row[at..]);
                if (full < 0) break;
                var from = at + full;
                var length = empty.NextEmpty(row[from..]);
                at = length < 0 ? row.Length : from + length;
                // Twice the middle of the run for each of its pixels, so that it stays whole.
                sum += (long)(from + at) * (at - from);
                count += at - from;
                bottom = y + 1 - box.Y;
            }
        }
        return count == 0 ? (box.Width / 2, box.Height) : ((int)((sum + count) / (2 * count)) + left - box.X, bottom);
    }

    private static ReadOnlySpan<uint> PixelsOf(DecodedImage picture) => MemoryMarshal.Cast<byte, uint>(picture.Pixels);

    /// <summary>Which pixels are empty: those whose number is from one to another.</summary>
    private readonly record struct Emptiness(uint Lowest, uint Highest)
    {
        /// <summary>A pixel's alpha is the highest byte of its number.</summary>
        private const uint MostClear = 0x00FF_FFFF;

        public static Emptiness Of(DecodedImage picture)
        {
            var pixels = PixelsOf(picture);
            var clear = new Emptiness(0, MostClear);
            return pixels.Length == 0 || pixels.ContainsAnyInRange(0u, MostClear) ? clear : new(pixels[0], pixels[0]);
        }

        public int NextFull(ReadOnlySpan<uint> pixels) => pixels.IndexOfAnyExceptInRange(Lowest, Highest);
        public int NextEmpty(ReadOnlySpan<uint> pixels) => pixels.IndexOfAnyInRange(Lowest, Highest);
    }

    /// <summary>Pixels of one figure in a row, with the gaps in them that are too small to part it.</summary>
    private readonly record struct Run(int Start, int End);

    private static void AddRuns(ReadOnlySpan<uint> row, Emptiness empty, int nearer, List<Run> runs)
    {
        var (start, end) = (-1, -1);
        for (var at = 0; at < row.Length;)
        {
            var full = empty.NextFull(row[at..]);
            if (full < 0) break;
            var from = at + full;
            var length = empty.NextEmpty(row[from..]);
            at = length < 0 ? row.Length : from + length;
            if (start >= 0 && from - end >= nearer)
            {
                runs.Add(new(start, end));
                start = -1;
            }
            if (start < 0) start = from;
            end = at;
        }
        if (start >= 0) runs.Add(new(start, end));
    }

    /// <summary>Joins the runs of two rows that are near enough to each other.</summary>
    private static void Join(ReadOnlySpan<Run> here, int firstHere, ReadOnlySpan<Run> above, int firstAbove, int nearer, Groups figures)
    {
        for (var (one, other) = (0, 0); one < here.Length && other < above.Length;)
        {
            if (above[other].Start - here[one].End < nearer && here[one].Start - above[other].End < nearer) figures.Join(firstHere + one, firstAbove + other);
            if (here[one].End < above[other].End) one++;
            else other++;
        }
    }

    private static List<PixelBox> BoxesOf(ReadOnlySpan<Run> runs, int[] rows, Groups figures)
    {
        var boxes = new Dictionary<int, (int Left, int Top, int Right, int Bottom)>();
        for (var y = 0; y + 1 < rows.Length; y++)
            for (var at = rows[y]; at < rows[y + 1]; at++)
            {
                ref var box = ref CollectionsMarshal.GetValueRefOrAddDefault(boxes, figures.Of(at), out var isKnown);
                box = isKnown ? (Math.Min(box.Left, runs[at].Start), box.Top, Math.Max(box.Right, runs[at].End), y + 1) : (runs[at].Start, y, runs[at].End, y + 1);
            }
        return [.. boxes.Values.Select(box => new PixelBox(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top))];
    }

    /// <summary>In lines from left to right. A figure belongs to a line if its middle is no lower than the line's first ones reach.</summary>
    private static List<PixelBox> InReadingOrder(List<PixelBox> boxes)
    {
        boxes.Sort((one, other) => one.Y != other.Y ? one.Y.CompareTo(other.Y) : one.X.CompareTo(other.X));
        var ordered = new List<PixelBox>(boxes.Count);
        for (var first = 0; first < boxes.Count;)
        {
            var (end, bottom) = (first + 1, boxes[first].Bottom);
            for (; end < boxes.Count && boxes[end].Y + boxes[end].Height / 2 < bottom; end++) bottom = Math.Max(bottom, boxes[end].Bottom);
            ordered.AddRange(boxes[first..end].OrderBy(box => box.X));
            first = end;
        }
        return ordered;
    }

    /// <summary>Numbers that are joined into groups; each group is called by one of its numbers.</summary>
    private readonly struct Groups
    {
        private readonly int[] _next;

        public Groups(int count)
        {
            _next = new int[count];
            for (var at = 0; at < count; at++) _next[at] = at;
        }

        public int Of(int at)
        {
            while (_next[at] != at) at = _next[at] = _next[_next[at]];
            return at;
        }

        public void Join(int one, int other)
        {
            (one, other) = (Of(one), Of(other));
            if (one != other) _next[Math.Max(one, other)] = Math.Min(one, other);
        }
    }
}
