// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.Platformer.Paints;

namespace Fluxion.SampleMaker.Platformer;

/// <summary>What is made of light and air in the platformer: the sky by day and in the evening, the sun, the clouds, the shadows, and the cover
/// that closes around the runner.</summary>
internal static class AirPictures
{
    /// <summary>The highest and the lowest place of the sky from the middle of the picture, in pixels of the game.</summary>
    private const float SkyTop = -3600, SkyBottom = 800;

    /// <summary>Blue above, and warm where the hills stand before it.</summary>
    public static byte[] Sky() => Sky((-3600, 0x3F7FC4), (-900, 0x5B9BD8), (-540, 0x74AEDF), (-390, 0xAFC6E6), (-280, 0xF0D3CC), (-150, 0xFFE4B8), (800, 0xFFE9BE));

    public static byte[] EveningSky() => Sky((-3600, 0x2B2F6E), (-900, 0x4B4A93), (-560, 0x8263A8), (-400, 0xD9799F), (-270, 0xFF9E7C), (-150, 0xFFC27A), (800, 0xFFD08A));

    /// <summary>The same all across, so that it may be narrow and drawn wide.</summary>
    private static byte[] Sky(params (float At, uint Color)[] stops)
    {
        const int Width = 8, Height = 1100;
        var canvas = new Canvas(Width, Height);
        canvas.Whole.Fill(Figure.Everything(Width, Height), point =>
        {
            var at = SkyTop + (SkyBottom - SkyTop) * point.Y / Height;
            var next = Math.Max(Array.FindIndex(stops, stop => stop.At >= at), 1);
            var (from, to) = (stops[next - 1], stops[next]);
            return Vector4.Lerp(Color(from.Color), Color(to.Color), Smooth((at - from.At) / (to.At - from.At)));
        });
        return canvas.ToPng();
    }

    public static byte[] Sun()
    {
        const int Side = 640;
        const float Radius = 58;
        var canvas = new Canvas(Side, Side);
        var cell = canvas.In(0, 0, Side, Side, Side / 2f, Side / 2f);
        cell.Fill(Figure.Ball(0, 0, Side / 2f), point =>
        {
            var far = point.Length() / (Side / 2f);
            // It fades to nothing before the edge of the picture.
            return Color(0xFFE9B0, 0.62f * MathF.Exp(-far * 4.2f) * (1 - Smooth(far)));
        });
        cell.Fill(Figure.Ball(0, 0, Radius + 9), 0xFFF3C4, 0.55f).Fill(Figure.Ball(0, 0, Radius), Down(-Radius, 0xFFFFF4, Radius, 0xFFF0B8));
        return canvas.ToPng();
    }

    /// <summary>Clouds on two heights. The upper ones are seen only in a high window.</summary>
    public static byte[] Clouds()
    {
        const int Height = 560;
        var canvas = new Canvas(SceneryPictures.Wide, Height);
        foreach (var (x, y, size, isLong) in ((float, float, float, bool)[])[(300, 462, 1, true), (860, 420, 0.62f, false), (1290, 476, 0.8f, false), (1760, 430, 1.05f, true), (560, 190, 1.2f, false), (1450, 130, 1.35f, true)])
            foreach (var place in SceneryPictures.Around(canvas.Whole, x, y)) Cloud(place.Sized(size), isLong);
        return canvas.ToPng();
    }

    /// <summary>Round heads over a flat belly, each lit from above, and the small ones in front.</summary>
    private static void Cloud(Cell cell, bool isLong)
    {
        (float X, float Y, float Size)[] heads = isLong
            ? [(-4, -26, 44), (-58, -12, 34), (52, -14, 34), (100, -2, 26), (-104, 2, 22), (138, 10, 16), (24, -2, 26), (-30, 2, 24)]
            : [(6, -34, 44), (-38, -14, 34), (46, -10, 32), (-74, 4, 21), (80, 4, 20), (-8, 0, 26), (22, 2, 22)];
        var half = heads.Max(head => MathF.Abs(head.X) + head.Size) - 6;
        cell.Fill(Figure.Box(4, 12, half, 14, 14), Down(-2, 0xFFEDDD, 26, 0xEFC3BA), 3);
        foreach (var (x, y, size) in heads)
            cell.Fill(Figure.Ball(x, y, size).Above(22), Between(new(x - size * 0.4f, y - size), 0xFFFFFA, new(x + size * 0.3f, y + size), 0xF9D8CB), 3);
    }

    /// <summary>What lies deep in the ground gets less light: nothing above, and dark below.</summary>
    public static byte[] Depth()
    {
        const int Width = 8, Height = 128;
        var canvas = new Canvas(Width, Height);
        canvas.Whole.Fill(Figure.Everything(Width, Height), Between(Vector2.Zero, 0x2B1B33, new(0, Height), 0x2B1B33, 0, 0.42f));
        return canvas.ToPng();
    }

    /// <summary>The shadow that lies below the runner.</summary>
    public static byte[] Shadow()
    {
        const int Width = 104, Height = 28;
        var canvas = new Canvas(Width, Height);
        canvas.In(0, 0, Width, Height, Width / 2f, Height / 2f).Fill(Figure.Egg(0, 0, 44, 9), Cell.Ink, 0.75f, 7);
        return canvas.ToPng();
    }

    /// <summary>A cover with a round hole in its middle, whose radius is four tenths of its width.</summary>
    public static byte[] Iris()
    {
        const int Side = 512;
        var canvas = new Canvas(Side, Side);
        var cell = canvas.In(0, 0, Side, Side, Side / 2f, Side / 2f);
        cell.Fill(Figure.Everything(Side, Side).Without(Figure.Ball(0, 0, Side * 0.4f)), 0x2B1B33);
        return canvas.ToPng();
    }
}
