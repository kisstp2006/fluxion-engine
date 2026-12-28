// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>What the project wizard shows of the tour of the immediate interface: its window with the list, a page and the page's code.</summary>
internal static class ImmediateTourPictures
{
    private const int Side = 128, Channels = 4;
    private const uint Edge = 0x2F6FC4, Window = 0x5AA2F0, Panel = 0x1E2B45, Chosen = 0xFFC65C, Quiet = 0x6C7FA6, Bright = 0xE8F1FF;

    public static byte[] Preview()
    {
        var drawing = new Drawing(Side, Side)
            .Add(Edge, Moved(Box(54, 48, 13), 0, 4)).Add(Window, Moved(Box(54, 46, 13), 0, -2))
            .Add(Panel, Any(Panels(-31, -2, 15, 37), Panels(17, -21, 28, 18), Panels(17, 18, 28, 17)))
            // The list, of which the first is chosen.
            .Add(Chosen, Bar(-39, -29, 16)).Add(Quiet, Any(Bar(-39, -16, 13), Bar(-39, -3, 16), Bar(-39, 10, 11)))
            // The page: a slider and a button.
            .Add(Quiet, Bar(-4, -28, 42)).Add(Bright, Circle(22, -28, 6)).Add(Chosen, Moved(Box(12, 5, 4), 8, -13))
            // Its code.
            .Add(Quiet, Any(Bar(-4, 9, 22), Bar(4, 27, 18))).Add(Bright, Bar(4, 18, 30));
        var pixels = new byte[Side * Side * Channels];
        drawing.Into(pixels, Side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new PngOptions { KeepAlpha = true });
    }

    private static Shape Panels(float x, float y, float halfWidth, float halfHeight) => Moved(Box(halfWidth, halfHeight, 5), x, y);

    private static Shape Bar(float x, float y, float width) => Line(new(x, y), new(x + width, y), 5);
}
