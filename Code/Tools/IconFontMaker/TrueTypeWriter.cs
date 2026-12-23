// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text;

namespace Fluxion.IconFontMaker;

/// <summary>Writes a TrueType font of icons, each as wide as it is high, with the tables a font is read from.</summary>
internal static class TrueTypeWriter
{
    /// <summary>An icon's side in the font's units, and how much of it stands above a text's line: its middle is then at
    /// the middle of the text's capitals.</summary>
    private const int Side = 2100, Ascent = 1800;
    private const uint Version = 0x00010000, HeadMagic = 0x5F0F3CF5, WholeSum = 0xB1B0AFBA;
    private const int HeadSumAt = 8;
    // A point's flags: on the outline; its x or y in one byte; and that byte's sign, or for two bytes, no change at all.
    private const byte OnOutline = 1, ShortX = 2, ShortY = 4, SignOrSameX = 16, SignOrSameY = 32;

    private readonly record struct Dot(int X, int Y, bool On);

    internal static byte[] Write(IReadOnlyList<(List<Contour> Outlines, float Side)> icons, char first)
    {
        Table glyphs = new(), places = new(), metrics = new();
        var (low, high, mostPoints, mostContours) = (new Dot(Side, Side, true), new Dot(0, -Side, true), 0, 0);
        // The character a font has none for: nothing.
        places.Long(0);
        metrics.Short(Side).Short(0);
        places.Long(0);
        foreach (var (outlines, side) in icons)
        {
            Dot[][] contours = [.. outlines.Select(outline => Dots(outline, Side / side)).Where(dots => dots.Length > 2)];
            Dot[] all = [.. contours.SelectMany(dots => dots)];
            var left = 0;
            if (all.Length > 0)
            {
                var (from, to) = (new Dot(all.Min(dot => dot.X), all.Min(dot => dot.Y), true), new Dot(all.Max(dot => dot.X), all.Max(dot => dot.Y), true));
                Glyph(glyphs, contours, all, from, to);
                left = from.X;
                (low, high) = (new(Math.Min(low.X, from.X), Math.Min(low.Y, from.Y), true), new(Math.Max(high.X, to.X), Math.Max(high.Y, to.Y), true));
                (mostPoints, mostContours) = (Math.Max(mostPoints, all.Length), Math.Max(mostContours, contours.Length));
            }
            places.Long((uint)glyphs.Length);
            metrics.Short(left);
        }

        var last = first + icons.Count - 1;
        // One run of characters, in the order of the glyphs, and the end mark the format asks for.
        var characters = new Table().Short(0).Short(1).Short(3).Short(1).Long(12)
            .Short(4).Short(32).Short(0).Short(4).Short(4).Short(1).Short(0)
            .Short(last).Short(0xFFFF).Short(0).Short(first).Short(0xFFFF).Short(1 - first).Short(1).Short(0).Short(0);
        var head = new Table().Long(Version).Long(Version).Long(0).Long(HeadMagic).Short(0).Short(Side).Long(0).Long(0).Long(0).Long(0)
            .Short(low.X).Short(low.Y).Short(high.X).Short(high.Y).Short(0).Short(8).Short(2).Short(1).Short(0);
        var lines = new Table().Long(Version).Short(Ascent).Short(Ascent - Side).Short(0).Short(Side).Short(low.X).Short(Side - high.X).Short(high.X)
            .Short(1).Short(0).Short(0).Short(0).Short(0).Short(0).Short(0).Short(0).Short(1);
        var sizes = new Table().Long(Version).Short(icons.Count + 1).Short(mostPoints).Short(mostContours).Short(0).Short(0).Short(2);
        for (var unused = 0; unused < 8; unused++) sizes.Short(0);
        return Whole([("cmap", characters), ("glyf", glyphs), ("head", head), ("hhea", lines), ("hmtx", metrics), ("loca", places), ("maxp", sizes)]);
    }

    /// <summary>An outline's points in the font's units with y up, going the way a font's do.</summary>
    private static Dot[] Dots(Contour outline, float scale)
    {
        List<Dot> dots = [];
        foreach (var piece in outline.Pieces)
        {
            Add(piece.From, true);
            if (!piece.Straight) Add(piece.Control, false);
        }
        while (dots.Count > 1 && dots[^1] == dots[0]) dots.RemoveAt(dots.Count - 1);
        dots.Reverse();
        return [.. dots];

        void Add(Vector2 place, bool on)
        {
            var dot = new Dot((int)MathF.Round(place.X * scale), Ascent - (int)MathF.Round(place.Y * scale), on);
            if (dots.Count == 0 || dots[^1] != dot) dots.Add(dot);
        }
    }

    private static void Glyph(Table glyphs, Dot[][] contours, Dot[] all, Dot from, Dot to)
    {
        glyphs.Short(contours.Length).Short(from.X).Short(from.Y).Short(to.X).Short(to.Y);
        var end = -1;
        foreach (var contour in contours) glyphs.Short(end += contour.Length);
        glyphs.Short(0);
        Table flags = new(), xs = new(), ys = new();
        var before = new Dot(0, 0, true);
        foreach (var dot in all)
        {
            var flag = dot.On ? OnOutline : (byte)0;
            flag |= Step(xs, dot.X - before.X, ShortX, SignOrSameX);
            flag |= Step(ys, dot.Y - before.Y, ShortY, SignOrSameY);
            flags.Byte(flag);
            before = dot;
        }
        glyphs.Add(flags).Add(xs).Add(ys).Pad();
    }

    private static byte Step(Table steps, int by, byte isShort, byte signOrSame)
    {
        if (by == 0) return signOrSame;
        if (Math.Abs(by) > byte.MaxValue)
        {
            steps.Short(by);
            return 0;
        }
        steps.Byte((byte)Math.Abs(by));
        return (byte)(isShort | (by > 0 ? signOrSame : 0));
    }

    private static byte[] Whole((string Tag, Table Table)[] tables)
    {
        const int header = 12, entry = 16;
        var power = (int)Math.Log2(tables.Length);
        var search = (1 << power) * entry;
        var font = new Table().Long(Version).Short(tables.Length).Short(search).Short(power).Short(tables.Length * entry - search);
        var at = header + tables.Length * entry;
        var headAt = 0;
        foreach (var (tag, table) in tables)
        {
            if (tag == "head") headAt = at;
            font.Long(BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(tag))).Long(table.Pad().Sum).Long((uint)at).Long((uint)table.Said);
            at += table.Length;
        }
        foreach (var (_, table) in tables) font.Add(table);
        var bytes = font.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(headAt + HeadSumAt), WholeSum - font.Sum);
        return bytes;
    }

    /// <summary>A table's bytes, its numbers written with their highest byte first.</summary>
    private sealed class Table
    {
        private readonly List<byte> _bytes = [];

        internal int Length => _bytes.Count;
        /// <summary>Its length before it was filled up to a whole number of four bytes.</summary>
        internal int Said { get; private set; }

        internal uint Sum
        {
            get
            {
                uint sum = 0;
                var bytes = ToArray();
                for (var at = 0; at < bytes.Length; at += sizeof(uint)) sum += BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
                return sum;
            }
        }

        internal Table Byte(byte value)
        {
            _bytes.Add(value);
            return this;
        }

        internal Table Short(int value) => Byte((byte)(value >> 8)).Byte((byte)value);
        internal Table Long(uint value) => Short((int)(value >> 16)).Short((int)value);

        internal Table Add(Table other)
        {
            _bytes.AddRange(other._bytes);
            return this;
        }

        internal Table Pad()
        {
            Said = Length;
            while (Length % sizeof(uint) != 0) Byte(0);
            return this;
        }

        internal byte[] ToArray() => [.. _bytes];
    }
}
