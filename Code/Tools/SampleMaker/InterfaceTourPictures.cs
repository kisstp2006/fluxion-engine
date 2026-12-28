// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>The pictures of the starter "ui-tour".</summary>
internal static class InterfaceTourPictures
{
    public static IEnumerable<(string File, byte[] Bytes)> All() => [("Assets/Landscape.png", Landscape()), ("template.png", Preview())];

    /// <summary>Hills, a sun and a house: something round and something upright, which show how a picture is stretched.
    /// The house stands left of the middle, where it is still seen when a narrow frame cuts off the right side.</summary>
    private static byte[] Landscape() => Png(480, 320, new Drawing(480, 320)
        .Add(0xCFE6F5, _ => true)
        .Add(0xFFD27A, Circle(72, -78, 38))
        .Add(0xFFFFFF, Any(Moved(Box(44, 11, 11), -116, -96), Circle(-104, -108, 17), Circle(-130, -104, 13)))
        .Add(0xA9CDB4, Any(Oval(150, 150, 240, 170), Oval(-170, 160, 220, 190)))
        .Add(0x74AD8C, Oval(-60, 240, 330, 190))
        .Add(0xF7F1E6, Moved(Box(30, 24, 2), -54, 52)).Add(0xD2562B, Corners(new(-94, 32), new(-54, -4), new(-14, 32)))
        .Add(0x5B6878, Moved(Box(8, 14, 2), -54, 62))
        .Add(0x4A8A6E, Oval(190, 230, 250, 150)));

    /// <summary>A window with a list of pages and the one that is open.</summary>
    private static byte[] Preview()
    {
        const uint accent = 0x2F6FDE, paper = 0xF3F5F8, pale = 0xA5C5FA, soft = 0xD9E6FC;
        var window = Box(60, 50, 13);
        return Png(128, 128, new Drawing(128, 128).Within(window)
            .Add(paper, _ => true).Add(accent, point => point.X < -22)
            .Add(0xFFFFFF, Moved(Box(13, 4, 4), -41, -30)).Add(pale, Any(Moved(Box(13, 4, 4), -41, -14), Moved(Box(13, 4, 4), -41, 2), Moved(Box(13, 4, 4), -41, 18)))
            .Add(soft, Any(Moved(Box(15, 13, 4), 2, -23), Moved(Box(15, 13, 4), 37, -23)))
            .Add(0xD2DAE5, Moved(Box(32, 4, 4), 19, 6)).Add(accent, Any(Moved(Box(19, 4, 4), 6, 6), Circle(25, 6, 8)))
            .Add(accent, Moved(Box(15, 7, 4), 2, 29)));
    }

    private static byte[] Png(int width, int height, Drawing drawing)
    {
        var pixels = new byte[width * height * 4];
        drawing.Into(pixels, width, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, width, height, new PngOptions { KeepAlpha = true });
    }
}
