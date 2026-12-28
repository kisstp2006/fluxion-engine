// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker.ThirdPerson;

/// <summary>The pictures of the starter "third-person": where its paths go, and the sign of a light for the top of the screen.</summary>
internal static class IslandPictures
{
    private const int Channels = 4;

    /// <summary>The paths as they are seen from above, white on black, north up. Their edges are soft: the grass eats into them.</summary>
    /// <param name="Metres">How wide the picture is in the world, with <paramref name="Middle"/> in its middle.</param>
    private static readonly (int Side, float Metres, Vector2 Middle) Ground = (1024, 64, new(0, -4));

    private static readonly (float Wide, Vector2[] Through)[] Paths =
    [
        (1.5f, [new(0, 15.5f), new(-0.6f, 13), new(-2.6f, 11), new(-3, 9), new(-3, 5), new(-2.6f, 2), new(0, 0.6f), new(3, -0.6f), new(4, -3), new(4, -7)]),
        (1.1f, [new(-1.4f, 12), new(2.4f, 9.6f), new(7, 6.4f), new(13, 4), new(19, 3)]),
        (1.0f, [new(-2.8f, 9.6f), new(-7, 7.8f), new(-11.4f, 4.4f), new(-15, 3.4f)]),
        (0.9f, [new(4, -5), new(4, -10)]),
    ];

    private static readonly (Vector2 Middle, float Radius)[] Places = [(new(0, 15), 2.1f), (new(4, -11.5f), 3.5f), (new(-15.2f, 2.8f), 2.3f)];

    public static byte[] PathsFromAbove()
    {
        var (side, metres, middle) = Ground;
        var pixels = new byte[side * side * Channels];
        Parallel.For(0, side, y =>
        {
            for (var x = 0; x < side; x++)
            {
                var place = (new Vector2(x + 0.5f, y + 0.5f) / side - new Vector2(0.5f)) * metres + middle;
                var inside = Places.Max(each => each.Radius - Vector2.Distance(place, each.Middle));
                foreach (var (wide, through) in Paths)
                    for (var at = 0; at + 1 < through.Length; at++) inside = MathF.Max(inside, wide - Apart(place, through[at], through[at + 1]));
                // A metre from none to all of it.
                var share = (byte)MathF.Round(255 * Math.Clamp(0.5f + inside, 0, 1));
                pixels.AsSpan((y * side + x) * Channels, Channels).Fill(share);
                pixels[(y * side + x) * Channels + 3] = 255;
            }
        });
        return Fluxion.Image.Image.EncodePng(pixels, side, side);
    }

    private static float Apart(Vector2 place, Vector2 from, Vector2 to) =>
        Vector2.Distance(place, Vector2.Lerp(from, to, Math.Clamp(Vector2.Dot(place - from, to - from) / (to - from).LengthSquared(), 0, 1)));

    /// <summary>What the project wizard shows: the tower on a floating island, and the figure before it.</summary>
    public static byte[] Preview()
    {
        const int side = 128, cream = 0xFFF7E8, coral = 0xE4572E, dark = 0x24323B;
        var pixels = new byte[side * side * Channels];
        new Drawing(side, side)
            .Add(0xFFE9A8, Corners(new(14, -44), new(62, -58), new(62, -28)))
            .Add(0xA98A68, Corners(new(-46, 20), new(48, 20), new(26, 42), new(8, 61), new(-16, 48)))
            .Add(0x8C6E52, Any(Corners(new(-34, 31), new(38, 29), new(31, 36), new(-26, 38)), Corners(new(-14, 47), new(18, 45), new(12, 53), new(-6, 54))))
            .Add(0x5BA534, Moved(Box(51, 8, 8), 0, 20)).Add(0x83CC48, Moved(Box(49, 5, 5), 0, 17))
            .Add(cream, Corners(new(-4, 16), new(32, 16), new(26, -32), new(2, -32))).Add(0xE6D5B6, Corners(new(20, 16), new(32, 16), new(26, -32), new(18, -32)))
            .Add(coral, Corners(new(-2, -2), new(30, -2), new(28.3f, -16), new(-0.3f, -16))).Add(0x8B5A33, Any(Moved(Box(5, 6, 1), 14, 10), Circle(14, 5, 5)))
            .Add(0x7D7264, Moved(Box(17, 2.5f, 2), 14, -33)).Add(0xFFC24A, Moved(Box(8, 7, 1), 14, -42)).Add(0xFFF6DA, Circle(14, -42, 4.5f))
            .Add(coral, Any(Both(Circle(14, -49, 12), point => point.Y < -48), Circle(14, -62, 2)))
            .Add(dark, Any(Moved(Box(2.2f, 7, 1), -30, 10), Moved(Box(2.2f, 7, 1), -22, 10))).Add(coral, Any(Moved(Box(5, 3.5f, 3), -31, 17), Moved(Box(5, 3.5f, 3), -21, 17)))
            .Add(cream, Moved(Box(9, 9, 6), -26, 0)).Add(coral, Moved(Box(9, 2.5f, 2), -26, -8)).Add(cream, Moved(Box(16, 13, 9), -26, -22))
            .Add(dark, Moved(Box(11, 6.5f, 5), -26, -21)).Add(0x8DF0FF, Any(Moved(Box(1.8f, 3.4f, 1.8f), -31, -21), Moved(Box(1.8f, 3.4f, 1.8f), -21, -21)))
            .Add(0xFFC24A, Any(Corners(new(-26, -61), new(-20, -50), new(-26, -39), new(-32, -50)), Corners(new(-51, -34), new(-47, -26), new(-51, -18), new(-55, -26))))
            .Add(0xFFE6A6, Any(Corners(new(-26, -61), new(-26, -48), new(-32, -50)), Corners(new(-51, -34), new(-51, -25), new(-55, -26))))
            .Add(0xFFFFFF, Any(Circle(40, 44, 9), Circle(52, 46, 7), Circle(29, 48, 6), Moved(Box(16, 4, 4), 41, 50))).Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }

    /// <summary>The shine round something bright: a white dot that thins out toward its rim.</summary>
    public static byte[] Halo()
    {
        const int side = 128;
        var pixels = new byte[side * side * Channels];
        for (var at = 0; at < side * side; at++)
        {
            var far = Vector2.Distance(new(at % side + 0.5f, at / side + 0.5f), new(side / 2f)) / (side / 2f);
            var share = MathF.Pow(Math.Clamp(1 - far, 0, 1), 2.6f);
            pixels.AsSpan(at * Channels, Channels - 1).Fill(255);
            pixels[at * Channels + Channels - 1] = (byte)MathF.Round(255 * share);
        }
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }

    /// <summary>The sign of a light: a crystal that shines.</summary>
    public static byte[] Light()
    {
        const int side = 96;
        var pixels = new byte[side * side * Channels];
        new Drawing(side, side).Add(0xFFD98A, Turning(Around(4, Line(At(0.125f, 25), At(0.125f, 38), 6)), 0))
            .Add(0xFFC24A, Corners(new(0, -40), new(20, -4), new(0, 40), new(-20, -4)))
            .Add(0xFFE6A6, Corners(new(0, -40), new(20, -4), new(4, -8))).Add(0xFFF6DA, Corners(new(0, -40), new(4, -8), new(-20, -4)))
            .Add(0xF09E24, Corners(new(4, -8), new(20, -4), new(0, 40))).Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }
}
