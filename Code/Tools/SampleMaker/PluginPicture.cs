// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>What the project wizard shows of the starter that is a plugin: a plug over the window that it goes into.</summary>
internal static class PluginPicture
{
    private const int Side = 128, Channels = 4;
    private const float Apart = 14, PinWidth = 8, CableWidth = 7;
    private const uint Window = 0x2C3440, Head = 0x2FBFB0, Slot = 0x11151B, Plug = 0xFFC64A, PlugLight = 0xFFE3A0, Metal = 0xD5DEEA, Cable = 0x7F8DA3;

    public static byte[] Preview()
    {
        var drawing = new Drawing(Side, Side)
            .Add(Cable, Line(new(0, -60), new(0, -40), CableWidth))
            .Add(Metal, Any(Pin(-Apart), Pin(Apart)))
            .Add(Plug, Moved(Box(30, 15, 8), 0, -28)).Add(PlugLight, Moved(Box(22, 4, 4), 0, -35))
            .Add(Window, Below).Add(Head, Both(Below, point => point.Y < 24))
            .Add(Slot, Any(Hole(-Apart), Hole(Apart)));
        var pixels = new byte[Side * Side * Channels];
        drawing.Into(pixels, Side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, Side, Side, new PngOptions { KeepAlpha = true });
    }

    private static Shape Below => Moved(Box(46, 25, 7), 0, 35);
    private static Shape Pin(float x) => Line(new(x, -14), new(x, 1), PinWidth);
    private static Shape Hole(float x) => Line(new(x, 32), new(x, 46), PinWidth);
}
