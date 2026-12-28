// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;

namespace Fluxion.SampleMaker.Showcase;

/// <summary>The colours painted things have, in the order they stand on the <see cref="Palette"/>.</summary>
internal enum Paint
{
    White, Cream, Paper, Gold, Brass, Orange, Red, DarkRed,
    Pink, Lilac, Navy, Ink, Teal, LightTeal, Fir, LightFir,
    Leaf, Earth, Bark, DarkWood, Wood, LightWood, Stone, DarkStone,
}

/// <summary>A small picture of plain colours. Every corner of a painted thing points at the middle of one of them, so that one material paints
/// everything.</summary>
internal static class Palette
{
    private const int Across = 8, Down = 4, Side = 16, Channels = 4;

    private static readonly uint[] Colors =
    [
        0xF6F4EE, 0xF1E2C6, 0xE9E1D0, 0xF0B044, 0xBE8F45, 0xE9793A, 0xD0424F, 0x8F2438,
        0xE79AA2, 0x8A78BC, 0x1D2A4A, 0x14161E, 0x1C7487, 0x6DBBC0, 0x24503F, 0x47795A,
        0x7DB455, 0x5E4A3C, 0x47322A, 0x5A3A28, 0x96643E, 0xC79B6B, 0x8B8E95, 0x4E525B,
    ];

    public static Vector2 PlaceOf(Paint paint) => new(((int)paint % Across + 0.5f) / Across, ((int)paint / Across + 0.5f) / Down);

    public static byte[] Picture()
    {
        var pixels = new byte[Across * Side * Down * Side * Channels];
        for (var at = 0; at < pixels.Length / Channels; at++)
        {
            var color = Colors.ElementAtOrDefault(at / (Across * Side) / Side * Across + at % (Across * Side) / Side);
            (pixels[at * Channels], pixels[at * Channels + 1], pixels[at * Channels + 2], pixels[at * Channels + 3]) = ((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
        }
        return Fluxion.Image.Image.EncodePng(pixels, Across * Side, Down * Side, new PngOptions { KeepAlpha = true });
    }
}
