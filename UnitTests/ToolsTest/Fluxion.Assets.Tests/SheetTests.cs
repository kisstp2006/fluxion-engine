// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Image;

namespace Fluxion.Assets.Tests;

/// <summary>Pictures cut into cells and figures.</summary>
static class SheetTests
{
    private const int Channels = 4;
    private const double MostForLarge = 5000;

    public static void Run()
    {
        Grid();
        Figures();
        Guesses();
        Feet();
        AsTheSlowWay();
        Large();
    }

    /// <summary>A picture drawn with letters: a point is empty.</summary>
    private static DecodedImage Drawn(params string[] rows) => Picture(rows[0].Length, rows.Length, (x, y) => rows[y][x] != '.');

    private static DecodedImage Picture(int width, int height, Func<int, int, bool> isFull, byte emptyAlpha = 0)
    {
        // A TGA file of plain pixels, blue before red: the quickest to make and to read.
        const int HeaderLength = 18, TrueColor = 2, Bits = 32;
        const byte FromTheTopWithAlpha = 0x28;
        var file = new byte[HeaderLength + width * height * Channels];
        (file[2], file[12], file[13], file[14], file[15], file[16], file[17]) = (TrueColor, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), Bits, FromTheTopWithAlpha);
        var pixels = file.AsSpan(HeaderLength);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                // What is clear may have a colour, as paint programs leave it.
                (isFull(x, y) ? (ReadOnlySpan<byte>)[10, 20, 30, 1] : [200, 100, 50, emptyAlpha]).CopyTo(pixels[((y * width + x) * Channels)..]);
        if (emptyAlpha == byte.MaxValue)
            for (var alpha = Channels - 1; alpha < pixels.Length; alpha += Channels) pixels[alpha] = byte.MaxValue;
        return Image.Image.Decode(file);
    }

    private static void Grid()
    {
        var cut = new SheetCut(2, 3, MarginX: 1, MarginY: 0, GapX: 1, GapY: 1);
        var picture = Drawn(".aa..x.", ".aa....", ".aa....", ".......", ".......", ".......", "....c..", "zzzzzzz");
        Expect.Equal(cut.On(7, 8), (2, 2), "whole cells");
        var cells = SheetCutter.ByGrid(7, 8, cut);
        Expect.Same(cells, [new(1, 0, 2, 3), new(4, 0, 2, 3), new(1, 4, 2, 3), new PixelBox(4, 4, 2, 3)], "a grid");
        Expect.Same(SheetCutter.WithoutEmpty(picture, cells), [new(1, 0, 2, 3), new(4, 0, 2, 3), new PixelBox(4, 4, 2, 3)], "without the empty cells");
        Expect.Same(SheetCutter.WithoutEmpty(picture, [new(-5, -5, 2, 2), new(6, 7, 9, 9), new(50, 50, 1, 1)]), [new PixelBox(6, 7, 9, 9)], "boxes that reach out of the picture");
        foreach (var odd in (SheetCut[])[default, new(0, 5), new(100, 5), new(5, 5, 100, 100), new(5, 5, 0, 0, -5, 0), new(5, 5, -1)]) Expect.Equal(SheetCutter.ByGrid(7, 8, odd).Count, 0, $"none with {odd}");
    }

    private static void Figures()
    {
        var picture = Drawn(
            "aa....b.",
            "aa...bbb",
            "..a...b.",
            "........",
            "..cc....",
            "........",
            "..cc..d.",
            "........");
        Expect.Same(SheetCutter.BySpace(picture, 0), [new(0, 0, 3, 3), new(5, 0, 3, 3), new(2, 4, 2, 1), new(2, 6, 2, 1), new PixelBox(6, 6, 1, 1)], "what touches, a corner too");
        Expect.Same(SheetCutter.BySpace(picture, 2), [new(0, 0, 4, 7), new(5, 0, 3, 3), new PixelBox(6, 6, 1, 1)], "with one empty pixel between");
        Expect.Equal(SheetCutter.BySpace(picture, 3).Count, 1, "with two");
        var colored = Picture(6, 3, (x, y) => y == 1 && x is 1 or 4, emptyAlpha: byte.MaxValue);
        Expect.Same(SheetCutter.BySpace(colored, 1).Select(box => box.Width), [1, 1], "a picture that is clear nowhere");
        Expect.Equal(SheetCutter.BySpace(Picture(4, 4, (_, _) => false), 3).Count, 0, "an empty picture");
        Expect.Same(SheetCutter.BySpace(Drawn("a.b", "a.b", "..b"), 1), [new(0, 0, 1, 2), new PixelBox(2, 0, 1, 3)], "figures of one line, though not of one height");

        PixelBox[] uneven = [new(0, 2, 3, 6), new(10, 0, 6, 8), new(20, 4, 4, 4)];
        var grown = SheetCutter.OneSize(uneven);
        Expect.Same(grown, [new(-1, 0, 6, 8), new(10, 0, 6, 8), new PixelBox(19, 0, 6, 8)], "one size, on the bottom in the middle");
        Expect.True(grown.Zip(uneven).All(pair => pair.First.Bottom == pair.Second.Bottom), "nobody leaves the floor");
        Expect.Equal(SheetCutter.Crowded(uneven, grown).Count, 0, "each alone");
        PixelBox[] near = [new(0, 0, 8, 8), new(9, 0, 2, 8), new(30, 0, 2, 8)];
        Expect.Same(SheetCutter.Crowded(near, SheetCutter.OneSize(near)), [1], "one that has a neighbour in it now");
        Expect.Equal(SheetCutter.OneSize([]).Count, 0, "none");
    }

    private static void Guesses()
    {
        foreach (var (width, height, size) in ((int, int, int)[])[(256, 256, 64), (512, 64, 64), (64, 512, 64), (192, 192, 48), (100, 100, 16), (96, 96, 24), (1024, 1024, 128), (0, 0, 16)])
            Expect.Equal(SheetCutter.Guess(width, height), new SheetCut(size, size), $"a size for {width} x {height}");
    }

    private static void Feet()
    {
        // Figures of 2 x 3 in cells of 8, and the same with one that reaches over the border of its cell.
        static bool Even(int x, int y) => x % 8 is 3 or 4 && y % 8 is >= 4 and < 7;
        Expect.Equal(SheetCutter.GridOf(Picture(32, 32, Even)), new SheetCut(8, 8), "each figure in its cell");
        Expect.Equal(SheetCutter.GridOf(Picture(32, 32, (x, y) => Even(x, y) || y == 4 && x is >= 11 and < 18)), null, "one that lies in two cells");
        Expect.Equal(SheetCutter.GridOf(Picture(64, 64, (_, _) => true)), new SheetCut(16, 16), "a sheet full of tiles");

        var figure = Drawn("......", "..aa..", "..aaxx", "..aa..", "......");
        Expect.Equal(SheetCutter.FootOf(figure, new(0, 0, 6, 5)), (4, 4), "below its middle by weight, on its lowest pixel");
        Expect.Equal(SheetCutter.FootOf(figure, new(2, 1, 4, 3)), (2, 3), "in its own box");
        Expect.Equal(SheetCutter.FootOf(figure, new(0, 0, 2, 5)), (1, 5), "nobody there");
        Expect.Equal(SheetCutter.FootOf(figure, new(-3, -3, 20, 20)), (7, 7), "a box that reaches out of the picture");
    }

    /// <summary>The same as comparing every pixel with every other.</summary>
    private static void AsTheSlowWay()
    {
        var random = new Random(7);
        for (var round = 0; round < 400; round++)
        {
            var (width, height, nearer, density) = (random.Next(1, 24), random.Next(1, 24), random.Next(6), random.NextDouble() * 0.4);
            var full = new HashSet<(int X, int Y)>();
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    if (random.NextDouble() < density) full.Add((x, y));
            if (full.Count == width * height) continue;
            var picture = Picture(width, height, (x, y) => full.Contains((x, y)));
            var wanted = new List<PixelBox>();
            while (full.Count > 0)
            {
                var (open, figure) = (new Queue<(int X, int Y)>([full.First()]), new List<(int X, int Y)>());
                full.Remove(open.Peek());
                while (open.TryDequeue(out var at))
                {
                    figure.Add(at);
                    foreach (var other in full.Where(other => Math.Max(Math.Abs(other.X - at.X), Math.Abs(other.Y - at.Y)) <= Math.Max(nearer, 1)).ToList())
                    {
                        full.Remove(other);
                        open.Enqueue(other);
                    }
                }
                var (left, top) = (figure.Min(at => at.X), figure.Min(at => at.Y));
                wanted.Add(new(left, top, figure.Max(at => at.X) - left + 1, figure.Max(at => at.Y) - top + 1));
            }
            Expect.Same(InOrder(SheetCutter.BySpace(picture, nearer)), InOrder(wanted), $"round {round}, nearer than {nearer}");
        }

        static IEnumerable<PixelBox> InOrder(IEnumerable<PixelBox> boxes) => boxes.OrderBy(box => box.Y).ThenBy(box => box.X).ThenBy(box => box.Width).ThenBy(box => box.Height);
    }

    private static void Large()
    {
        const int Side = 4096, Cell = 64, Radius = 28;
        var random = new Random(3);
        var figures = Picture(Side, Side, (x, y) => (x % Cell - Cell / 2) * (x % Cell - Cell / 2) + (y % Cell - Cell / 2) * (y % Cell - Cell / 2) < Radius * Radius);
        var dust = Picture(Side, Side, (_, _) => random.Next(3) == 0);
        SheetCutter.BySpace(figures, 1);
        foreach (var (name, picture) in ((string, DecodedImage)[])[("figures", figures), ("dust", dust)])
            foreach (var nearer in (int[])[1, 8, 32])
            {
                var began = Stopwatch.GetTimestamp();
                var count = SheetCutter.BySpace(picture, nearer).Count;
                var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"         {took,8:0.0} ms  {Side} x {Side} of {name} into {count}, nearer than {nearer}"));
                Expect.True(took < MostForLarge, "a large sheet, on a busy computer too");
                if (name == "figures" && nearer == 1) Expect.Equal(count, Side / Cell * (Side / Cell), "each figure");
            }
        var start = Stopwatch.GetTimestamp();
        var cells = SheetCutter.WithoutEmpty(figures, SheetCutter.ByGrid(Side, Side, new(8, 8)));
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"         {Stopwatch.GetElapsedTime(start).TotalMilliseconds,8:0.0} ms  {Side} x {Side} in cells of 8, {cells.Count} not empty"));
    }
}
