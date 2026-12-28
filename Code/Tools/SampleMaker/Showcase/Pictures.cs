// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker.Showcase;

/// <summary>The pictures that the shaders of the showcase read: noise, stones, ripples, strokes of a pen. Each begins again at its sides.</summary>
internal static class Pictures
{
    private const int Channels = 4;

    public static IEnumerable<(string File, byte[] Bytes)> All() =>
    [
        ("Shared/Palette.png", Palette.Picture()), ("Shared/Noise.png", Noise()), ("Shared/Ripples.png", Ripples()),
        ("Patterns/Space.png", Space()), ("Projections/Rock.png", Rock()), ("Projections/Cobbles.png", Cobbles()), ("Projections/Flow.png", Flow()),
        ("Corners/Flag.png", Flag()), ("Light/Strokes.png", Strokes()), ("Light/Pearl.png", Pearl()), ("Hall/Shade.png", Shade()),
    ];

    /// <summary>A picture whose colours are told by where they are, nought to one across and down.</summary>
    internal static byte[] Painted(int width, int height, Func<Vector2, Vector4> colorOf)
    {
        var pixels = new byte[width * height * Channels];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var color = Vector4.Clamp(colorOf(new Vector2((x + 0.5f) / width, (y + 0.5f) / height)), Vector4.Zero, Vector4.One) * 255;
                for (var channel = 0; channel < Channels; channel++) pixels[(y * width + x) * Channels + channel] = (byte)MathF.Round(color[channel]);
            }
        });
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }

    /// <summary>Nothing above, and going over into the dark below: words are read on it whatever is behind them.</summary>
    internal static byte[] Shade() => Painted(4, 64, at => new(0.01f, 0.015f, 0.025f, Smooth(0, 0.75f, at.Y) * 0.82f));

    internal static Vector3 Rgb(uint color) => new Vector3((color >> 16) & 0xFF, (color >> 8) & 0xFF, color & 0xFF) / 255;
    internal static float Smooth(float from, float to, float value)
    {
        var part = Math.Clamp((value - from) / (to - from), 0, 1);
        return part * part * (3 - 2 * part);
    }

    /// <summary>Three noises in one picture: clouds in red, grains in green, and in blue cells that are dark along their borders.</summary>
    private static byte[] Noise() => Painted(256, 256, at =>
    {
        const int cells = 6;
        var (nearest, next, _) = TiledNoise.Cells(at * cells, cells);
        return new(0.5f + TiledNoise.Clouds(new(at * 4, 0), 4) * 0.95f, 0.5f + TiledNoise.Clouds(new(at * 32, 3), 32, 2) * 0.9f, Smooth(0, 0.7f, next - nearest), 1);
    });

    /// <summary>Which way small waves lean, as a normal map.</summary>
    private static byte[] Ripples()
    {
        static float Height(Vector2 at) => TiledNoise.Clouds(new(at * 6, 1), 6, 3);
        return Painted(256, 256, at =>
        {
            const float beside = 1f / 256, steepness = 0.055f;
            var slope = new Vector2(Height(at + new Vector2(beside, 0)) - Height(at), Height(at + new Vector2(0, beside)) - Height(at)) / beside * steepness;
            var normal = Vector3.Normalize(new(-slope.X, slope.Y, 1));
            return new(normal * 0.5f + new Vector3(0.5f), 1);
        });
    }

    /// <summary>Layers of sandstone with cracks through them.</summary>
    private static byte[] Rock()
    {
        const int layers = 9;
        Vector3[] colors = [Rgb(0xB98A62), Rgb(0xA06F4E), Rgb(0xCBA57C), Rgb(0x8A5C45), Rgb(0xC1946C), Rgb(0x9C7458), Rgb(0xD6B78F), Rgb(0x94664C), Rgb(0xB48460)];
        return Painted(512, 512, at =>
        {
            var bent = at.Y * layers + TiledNoise.Clouds(new(at * 3, 2), 3, 4) * 1.6f;
            var layer = (int)MathF.Floor(bent);
            var within = bent - layer;
            Vector3 Of(int number) => colors[(number % layers + layers) % layers];
            var color = Vector3.Lerp(Of(layer), Of(layer + 1), Smooth(0.8f, 1, within));
            var grains = TiledNoise.Clouds(new(at * 24, 5), 24, 4);
            var (nearest, next, _) = TiledNoise.Cells(at * 4 + new Vector2(TiledNoise.Clouds(new(at * 8, 9), 8, 3)) * 0.35f, 4);
            var crack = 1 - Smooth(0.01f, 0.05f, next - nearest);
            var seam = 1 - Smooth(0, 0.14f, MathF.Min(within, 1 - within));
            return new(color * (0.92f + grains * 0.5f) * (1 - crack * 0.55f) * (1 - seam * 0.18f), 1);
        });
    }

    /// <summary>Round stones laid beside each other: their colours, and in alpha how high each place of them is.</summary>
    private static byte[] Cobbles() => Painted(512, 512, at =>
    {
        const int cells = 6;
        var (nearest, next, own) = TiledNoise.Cells(at * cells, cells, 0.75f);
        var inside = next - nearest;
        var grains = TiledNoise.Clouds(new(at * 20, own * 9), 20, 4);
        var height = Smooth(0.02f, 0.55f, inside) * (0.78f + own * 0.22f) + grains * 0.05f;
        var stone = Vector3.Lerp(Vector3.Lerp(Rgb(0x7F8894), Rgb(0xB9A58D), own), Rgb(0x5C6672), Smooth(0.6f, 0.9f, TiledNoise.OfCell((int)(own * 4096), 7)));
        var ground = Rgb(0x2E3A2C) * (1 + grains * 0.8f);
        return new(Vector3.Lerp(ground, stone * (0.94f + grains * 0.5f), Smooth(0.03f, 0.12f, inside)), height);
    });

    /// <summary>Where the stones lie in the picture of the stream, and in the basin itself, as shares of its width; and how large they are.</summary>
    internal static readonly Vector3[] StonesInTheStream = [new(0.5f, 0.5f, 0.12f), new(0.24f, 0.42f, 0.055f), new(0.68f, 0.74f, 0.07f)];

    /// <summary>Where water goes that runs round a middle and past three stones: which way in red and green, about a half, and in blue how much it foams.</summary>
    private static byte[] Flow()
    {
        // How far round the middle the foam behind a stone reaches.
        const float wake = 1.9f;
        static float TurnOf(Vector2 from) => MathF.Atan2(from.Y, from.X);
        return Painted(128, 128, at =>
        {
            var away = at - new Vector2(0.5f);
            var way = new Vector2(-away.Y, away.X) / MathF.Max(away.Length(), 0.1f) * 0.62f;
            var foam = Smooth(0.42f, 0.49f, away.Length()) * 0.6f;
            foreach (var stone in StonesInTheStream)
            {
                var from = at - new Vector2(stone.X, stone.Y);
                var near = MathF.Max(from.Length(), 0.001f);
                var outward = from / near;
                // Beside a stone the water goes along it and not into it.
                var turned = way - outward * MathF.Min(Vector2.Dot(way, outward), 0);
                way = Vector2.Lerp(way, turned * 1.25f, 1 - Smooth(stone.Z, stone.Z * 2.2f, near));
                foam = MathF.Max(foam, 1 - Smooth(stone.Z * 0.95f, stone.Z * 1.7f, near));
                // Behind a stone it foams on, in a streak that grows thin.
                var lies = new Vector2(stone.X, stone.Y) - new Vector2(0.5f);
                if (lies == Vector2.Zero) continue;
                var behind = MathF.IEEERemainder(TurnOf(away) - TurnOf(lies) - MathF.PI, MathF.Tau) + MathF.PI;
                var streak = 1 - Smooth(0, stone.Z * 1.1f, MathF.Abs(away.Length() - lies.Length()));
                foam = MathF.Max(foam, streak * MathF.Max(1 - behind / wake, 0) * 0.8f);
            }
            return new(way.X * 0.5f + 0.5f, way.Y * 0.5f + 0.5f, foam, 1);
        });
    }

    /// <summary>Strokes of a pen, few in red, more in green that cross them, and in blue so many that little paper is left.</summary>
    private static byte[] Strokes()
    {
        // Strokes that go a slanting way over the picture, whole times across and down so that they go on beside it.
        static float Layer(Vector2 at, int across, int down, float width, int seed)
        {
            var wobble = TiledNoise.Clouds(new(at * 3, seed), 3, 3) * 0.5f;
            var along = at.X * across + at.Y * down + wobble;
            var number = (int)MathF.Floor(along);
            var from = MathF.Abs(along - number - 0.5f) * 2;
            // A pen is pressed now more and now less, and lifted here and there.
            var pressed = 0.75f + TiledNoise.Clouds(new(at * 8, seed + 5), 8, 2) * 1.1f;
            return Smooth(width * pressed - 0.16f, width * pressed + 0.16f, from);
        }
        return Painted(512, 512, at =>
        {
            var (one, two, three) = (Layer(at, 13, 13, 0.24f, 1), Layer(at, -14, 14, 0.28f, 2), Layer(at, 3, 24, 0.42f, 3));
            return new(one, one * two, one * two * three, 1);
        });
    }

    /// <summary>A ball that shines like pearl, as it looks from the front: which way a surface faces is a place on it.</summary>
    private static byte[] Pearl() => Painted(256, 256, at =>
    {
        var across = new Vector2(at.X * 2 - 1, 1 - at.Y * 2);
        var from = MathF.Min(across.Length(), 1);
        var normal = Vector3.Normalize(new(across, MathF.Sqrt(MathF.Max(1 - from * from, 0.0001f))));
        var warm = MathF.Max(Vector3.Dot(normal, Vector3.Normalize(new(-0.55f, 0.75f, 0.45f))), 0);
        var cold = MathF.Max(Vector3.Dot(normal, Vector3.Normalize(new(0.8f, -0.45f, 0.1f))), 0);
        var film = from * 2.4f + normal.Y * 0.4f;
        var shimmer = new Vector3(MathF.Cos(film * MathF.Tau * 0.5f), MathF.Cos((film + 0.33f) * MathF.Tau * 0.5f), MathF.Cos((film + 0.67f) * MathF.Tau * 0.5f)) * 0.5f + new Vector3(0.5f);
        var color = Rgb(0x23264A) + Rgb(0xFFD9B0) * warm * 0.72f + Rgb(0x3E9CC0) * MathF.Pow(cold, 1.6f) * 0.9f + shimmer * 0.24f * from;
        // A window and a lamp that it mirrors.
        var window = Smooth(0.17f, 0.13f, MathF.Max(MathF.Abs(across.X + 0.36f + across.Y * 0.12f), MathF.Abs(across.Y - 0.44f)));
        var lamp = Smooth(0.1f, 0.04f, Vector2.Distance(across, new(0.5f, -0.5f)));
        return new(color + Rgb(0xFFF6E8) * (window * 0.75f + lamp * 0.5f), 1);
    });

    /// <summary>What the project wizard shows: one ball on its stand that is of another shader in each of its three parts.</summary>
    public static byte[] Preview()
    {
        const int side = 128;
        const float radius = 45, down = -13;
        var pixels = new byte[side * side * Channels];
        Shape Ball() => Moved(Circle(0, 0, radius), 0, down);
        // The parts meet along lines that lean a little.
        Shape Part(float from, float to) => Both(Ball(), point => point.X + point.Y * 0.22f > from && point.X + point.Y * 0.22f <= to);
        var ball = new Drawing(side, side)
            .Add(0x141C2B, Moved(Oval(0, 0, 56, 15), 0, 47)).Add(0x2FD0C4, Moved(Oval(0, 0, 54, 13), 0, 45)).Add(0x233145, Moved(Oval(0, 0, 52, 12), 0, 41)).Add(0x33455F, Moved(Oval(0, 0, 52, 12), 0, 36))
            .Add(0x1B2638, Moved(Oval(0, 0, 26, 5), 0, 35))
            // Snow over blue glaze.
            .Add(0x2A53A8, Part(-90, -18)).Add(0xF2F7FF, Both(Part(-90, -18), point => point.Y < down - 12 + 6 * MathF.Sin(point.X * 0.42f)))
            // Lines about joined shapes.
            .Add(0x0E1A33, Part(-18, 17));
        foreach (var size in (float[])[31, 24, 17])
            ball.Add(size is 24 ? 0x0E1A33u : size is 31 ? 0x1E93A6u : 0xF29B3Fu, Both(Part(-18, 17), Any(Moved(Circle(0, 0, size * 0.72f), 3, down - 11), Moved(Circle(0, 0, size * 0.52f), -3, down + 13))));
        ball.Add(0xE4572E, Part(17, 90))
            // Two steps of light.
            .Add(0x8E2A3C, Both(Part(17, 90), point => (point - new Vector2(-10, down - 12)).Length() > 46)).Add(0xFFC08A, Both(Part(17, 90), Turning(Oval(23, -40, 4.5f, 9), -0.08f)))
            .Add(0xF7E9CF, Both(Ball(), point => MathF.Abs(point.X + point.Y * 0.22f + 18) < 1.3f || MathF.Abs(point.X + point.Y * 0.22f - 17) < 1.3f));
        ball.Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }

    private static byte[] Flag()
    {
        const int width = 384, height = 256;
        var pixels = new byte[width * height * Channels];
        new Drawing(width, height).Add(0x1C7487, _ => true)
            .Add(0xF1E2C6, point => point.Y > 34 + 13 * MathF.Sin(point.X * MathF.Tau / 128)).Add(0x24503F, point => point.Y > 62 + 13 * MathF.Sin(point.X * MathF.Tau / 128 + 1.4f))
            .Add(0xF0B044, Moved(Any(Circle(0, 0, 38), Around(12, Corners(new(-9, -46), new(0, -70), new(9, -46)))), 0, -34))
            .Into(pixels, width, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }

    /// <summary>What the lamps of the screen show. The upper half is space, which goes by; below it stand two pictures of a rocket.</summary>
    private static byte[] Space()
    {
        const int width = 96, height = 64;
        string[] rocket =
        [
            "........rrr.............", "........rrrr............", ".....wwwwwwwwwww........", "...wwwwwwwwwwwwwww......",
            ".owwwwwwtttwwwwwwwrr....", "yowwwwwtTTTtwwwwwwrrr...", "yowwwwwtTTTtwwwwwwrrr...", ".owwwwwwtttwwwwwwwrr....",
            "...ggggggggggggggg......", ".....ggggggggggg........", "........rrrr............", "........rrr.............",
        ];
        const int rocketWidth = 24, rocketTop = 42;
        return Painted(width, height, at =>
        {
            var (x, y) = ((int)(at.X * width), (int)(at.Y * height));
            if (y < height / 2) return new(Sky(x, y), 1);
            var (frame, row, column) = (x / rocketWidth, y - rocketTop, x % rocketWidth);
            var mark = frame < 2 && row >= 0 && row < rocket.Length ? rocket[row][column] : '.';
            // The flame of the other picture is longer.
            if (frame == 1 && column < 2 && row is 4 or 5 or 6 or 7) mark = column == 1 ? 'y' : row is 5 or 6 ? 'o' : '.';
            Vector3? color = mark switch
            {
                'w' => Rgb(0xF6F4EE), 'g' => Rgb(0x9FA6B8), 'r' => Rgb(0xD0424F), 't' => Rgb(0x1D2A4A), 'T' => Rgb(0x6DDBE8), 'o' => Rgb(0xE9793A), 'y' => Rgb(0xFFD870), _ => null,
            };
            return color is { } shown ? new(shown, 1) : Vector4.Zero;
        });

        static Vector3 Sky(int x, int y)
        {
            var hill = 24 + (int)MathF.Round(3 * MathF.Sin(x * MathF.Tau / 48) + 2 * MathF.Sin(x * MathF.Tau / 19.2f));
            if (y >= hill + 3) return Rgb(0x2C1E4F);
            if (y >= hill) return Rgb(0x6B4BA0);
            var planet = new Vector2(x - 66, y - 11);
            if (MathF.Abs(planet.X * 0.25f + planet.Y) < 1.1f && MathF.Abs(planet.X) < 12 && (planet.Length() > 6 || planet.Y > 0)) return Rgb(0xF1E2C6);
            if (planet.Length() < 6.3f) return planet.Y + planet.X < -3 ? Rgb(0xF6A35C) : Rgb(0xD0594F);
            var star = TiledNoise.OfCell(x, y, 11);
            if (star > 0.985f) return star > 0.994f ? Rgb(0xF6F4EE) : Rgb(0x6E7FC0);
            return Vector3.Lerp(Rgb(0x070A20), Rgb(0x1B1748), y / 26f);
        }
    }
}
