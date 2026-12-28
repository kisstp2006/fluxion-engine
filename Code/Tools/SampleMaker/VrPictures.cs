// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using static Fluxion.SampleMaker.Shapes;

namespace Fluxion.SampleMaker;

/// <summary>The pictures of the starter "vr".</summary>
internal static class VrPictures
{
    private const int Channels = 4;

    /// <summary>Four squares of the floor, each a metre wide, two of them a little darker, with a joint round each.</summary>
    public static byte[] Floor()
    {
        const int side = 512, square = side / 2;
        const float joint = 1.5f;
        Shape Square(int across, int down) => Moved(Box(square / 2f - joint, square / 2f - joint, 1), (across - 0.5f) * square, (down - 0.5f) * square);
        var pixels = new byte[side * side * Channels];
        new Drawing(side, side).Add(0x8A8C8E, _ => true)
            .Add(0xBDBEBF, Any(Square(0, 0), Square(1, 1))).Add(0xB0B2B4, Any(Square(1, 0), Square(0, 1)))
            .Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions());
    }

    /// <summary>What the project wizard shows: a headset, and a cube to pick up.</summary>
    public static byte[] Preview()
    {
        const int side = 128;
        const uint blue = 0x1D4E5C, floor = 0x2C6E7E, white = 0xF3EFE6, shade = 0xCFCABF, dark = 0x12262E, shine = 0x4FA9B8, orange = 0xF0713A, orangeSide = 0xC44E1F, orangeTop = 0xFF9A66;
        var pixels = new byte[side * side * Channels];
        var tile = Box(62, 62, 26);
        new Drawing(side, side).Add(blue, tile).Add(floor, Both(tile, point => point.Y > 26))
            // The band over the head, the headset and its dark front.
            .Add(shade, Without(Oval(0, -18, 37, 32), Oval(0, -18, 29, 24)))
            .Add(shade, Moved(Box(46, 23, 14), 0, 2)).Add(white, Moved(Box(46, 22, 14), 0, -1)).Add(dark, Moved(Box(38, 15, 10), 0, -1))
            .Add(shine, Both(Moved(Box(38, 15, 10), 0, -1), point => point.X + point.Y * 0.6f is > -26 and < -14 or > -9 and < -5))
            // The cube.
            .Add(orange, Corners(new(8, 34), new(24, 40), new(24, 58), new(8, 51))).Add(orangeSide, Corners(new(40, 34), new(24, 40), new(24, 58), new(40, 51)))
            .Add(orangeTop, Corners(new(8, 34), new(24, 28), new(40, 34), new(24, 40)))
            .Into(pixels, side, 0, 0);
        return Fluxion.Image.Image.EncodePng(pixels, side, side, new PngOptions { KeepAlpha = true });
    }
}
