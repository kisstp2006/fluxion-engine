// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.Platformer.Paints;

namespace Fluxion.SampleMaker.Platformer;

/// <summary>What lies in the earth of the platformer, one thing in the middle of a tile. All of it is of nearly the colour of the earth: it is there
/// to be found by who looks, and not to be taken for a coin.</summary>
internal static class BuriedPictures
{
    public const int Kinds = 8;
    private const uint Light = 0xD9A585, Own = 0xB07A6C, Shade = 0x77495A, Hollow = 0x673748;

    public static void Paint(Cell cell, int kind)
    {
        switch (kind)
        {
            case 0: Shell(cell); break;
            case 1: Bone(cell); break;
            case 2: Crystals(cell); break;
            case 3: Stones(cell); break;
            case 4: Jar(cell); break;
            case 5: Worm(cell); break;
            case 6: Row(cell); break;
            default: Leaf(cell); break;
        }
    }

    /// <summary>A hollow around a thing, so that it lies in the earth and not on it.</summary>
    private static Cell In(Cell cell, Figure figure) => cell.Fill(figure.Grown(4), Hollow, 0.55f, 5);

    private static void Shell(Cell cell)
    {
        In(cell, Figure.Ball(0, 0, 23)).Lit(Figure.Ball(0, 0, 23), Light, Own, Shade, 16);
        const int Pieces = 26;
        for (var piece = 0; piece < Pieces; piece++)
        {
            Vector2 At(int step) => new Vector2(MathF.Cos(step * 0.52f), MathF.Sin(step * 0.52f)) * (21 - 18.5f * step / Pieces);
            cell.Fill(Figure.Line(At(piece), At(piece + 1), 3 - 1.6f * piece / Pieces), Hollow, 0.8f);
        }
        for (var rib = 0; rib < 12; rib++) cell.Turned(rib / 12f).Fill(Figure.Line(new(0, -21), new(0, -15), 1.5f), Hollow, 0.5f);
    }

    private static void Bone(Cell cell)
    {
        var turned = cell.Turned(0.06f);
        var bone = Figure.Any(Figure.Line(new(-19, 0), new(19, 0), 9), Figure.Ball(-22, -5, 6.5f), Figure.Ball(-22, 5, 6.5f), Figure.Ball(22, -5, 6.5f), Figure.Ball(22, 5, 6.5f));
        In(turned, bone).Lit(bone, 0xEBC8AA, 0xCB9C88, 0x8D5C66, 7);
    }

    private static void Crystals(Cell cell)
    {
        foreach (var (x, turn, high, wide) in ((float, float, float, float)[])[(-13, -0.09f, 24, 6), (13, 0.1f, 20, 6), (0, 0.01f, 34, 8)])
        {
            var place = cell.Moved(x, 18).Turned(turn);
            var crystal = Figure.Corners(0.5f, new(-wide, 0), new(-wide, -high), new(0, -high - wide * 1.4f), new(wide, -high), new(wide, 0));
            In(place, crystal).Fill(crystal, Down(-high, 0xE6B2C4, 0, 0x9A6488));
            place.Fill(Figure.Corners(0.5f, new(wide * 0.2f, 0), new(wide * 0.2f, -high), new(0, -high - wide * 1.4f), new(wide, -high), new(wide, 0)), 0x7A4874, 0.55f);
        }
    }

    private static void Stones(Cell cell)
    {
        foreach (var (x, y, wide, high) in ((float, float, float, float)[])[(-15, 6, 19, 14), (17, 10, 14, 10), (6, -13, 13, 10)])
            In(cell, Figure.Egg(x, y, wide, high)).Lit(Figure.Egg(x, y, wide, high), Light, 0xA8736A, Shade, high);
    }

    private static void Jar(Cell cell)
    {
        var turned = cell.Turned(-0.07f);
        var jar = Figure.Egg(0, 6, 18, 19).Melted(Figure.Box(0, -16, 8, 6, 2), 8);
        In(turned, jar).Lit(jar, 0xE6A57C, 0xB86C58, 0x73404F, 14).Lit(Figure.Box(0, -21, 12, 3.5f, 3), 0xE6A57C, 0xB86C58, 0x73404F, 4);
        turned.Fill(Figure.Box(0, 4, 17, 1.6f, 0).Within(jar.Grown(-1)), 0xEBC09A, 0.7f).Fill(Figure.Box(0, 10, 17, 1.6f, 0).Within(jar.Grown(-1)), 0xEBC09A, 0.7f);
        // It has a crack.
        turned.Fill(Figure.Any(Figure.Line(new(9, -8), new(4, -1), 1.6f), Figure.Line(new(4, -1), new(9, 5), 1.6f)), Hollow);
    }

    /// <summary>It sleeps in its tunnel.</summary>
    private static void Worm(Cell cell)
    {
        Figure[] parts = [Figure.Curl(new(-28, 8), new(-16, -18), new(-2, 0), 6, 7), Figure.Curl(new(-2, 0), new(10, 18), new(24, -6), 7, 7)];
        cell.Fill(Figure.Any(parts).Grown(5), Hollow, 0.8f, 3);
        foreach (var part in parts) cell.Fill(part, Down(-10, 0xEFA596, 14, 0xB4626C));
        foreach (var (x, y) in ((float, float)[])[(-19, -5), (-10, -6), (3, 6), (12, 5)]) cell.Fill(Figure.Line(new(x - 2, y - 4), new(x + 2, y + 4), 1.4f), 0x9C5262, 0.6f);
        cell.Fill(Figure.Curl(new(21, -8), new(23.5f, -5), new(26, -8), 1.1f, 1.1f), 0x4A2440);
    }

    /// <summary>A row of pebbles, as an old brook leaves them.</summary>
    private static void Row(Cell cell)
    {
        foreach (var (x, y, wide) in ((float, float, float)[])[(-33, 3, 6), (-19, -2, 8), (-3, -3, 7), (11, 1, 6), (24, 4, 7), (36, 9, 4)])
            In(cell, Figure.Egg(x, y, wide, wide * 0.72f)).Lit(Figure.Egg(x, y, wide, wide * 0.72f), Light, 0xA8736A, Shade, wide * 0.7f);
    }

    /// <summary>The print of a leaf in a flat stone.</summary>
    private static void Leaf(Cell cell)
    {
        var stone = Figure.Egg(0, 0, 27, 21);
        In(cell, stone).Lit(stone, Light, Own, Shade, 12);
        cell.Fill(Figure.Leaf(new(-15, 11), new(16, -12), 17), 0x7E4C58, 0.75f).Fill(Figure.Line(new(-17, 13), new(12, -9), 1.6f), Light, 0.8f);
        foreach (var along in (float[])[0.3f, 0.5f, 0.7f])
        {
            var at = Vector2.Lerp(new(-15, 11), new(16, -12), along);
            cell.Fill(Figure.Line(at, at + new Vector2(6, 1), 1.1f), Light, 0.6f).Fill(Figure.Line(at, at + new Vector2(0, -6), 1.1f), Light, 0.6f);
        }
    }
}
