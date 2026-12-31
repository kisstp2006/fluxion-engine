// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.PlayJoin.Film;

/// <summary>A picture made small enough to be looked at on the way.</summary>
internal static class SmallPicture
{
    public const int BytesPerPixel = 4;
    private const int Widest = 1280;

    /// <summary>Whoever reads the file never finds half of it.</summary>
    public static void Save(string path, ReadOnlySpan<byte> pixels, int width, int height)
    {
        var part = (width + Widest - 1) / Widest;
        var png = part == 1 ? Image.Image.EncodePng(pixels, width, height) : Image.Image.EncodePng(Shrink(pixels, width, height, part), width / part, height / part);
        var beside = path + ".part";
        File.WriteAllBytes(beside, png);
        File.Move(beside, path, overwrite: true);
    }

    /// <summary>The middle of each square of <paramref name="part"/> times as many pixels.</summary>
    internal static byte[] Shrink(ReadOnlySpan<byte> pixels, int width, int height, int part)
    {
        var (across, down) = (width / part, height / part);
        var small = new byte[across * down * BytesPerPixel];
        for (var row = 0; row < down; row++)
            for (var column = 0; column < across; column++)
                for (var colour = 0; colour < BytesPerPixel; colour++)
                {
                    var sum = 0;
                    for (var y = 0; y < part; y++)
                        for (var x = 0; x < part; x++) sum += pixels[((row * part + y) * width + column * part + x) * BytesPerPixel + colour];
                    small[(row * across + column) * BytesPerPixel + colour] = (byte)(sum / (part * part));
                }
        return small;
    }
}
