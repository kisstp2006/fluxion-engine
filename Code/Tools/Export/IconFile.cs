// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Image;

namespace Fluxion.Export;

/// <summary>A picture as the <c>.ico</c> file a Windows program has: the sizes a window's icon has, each a PNG.</summary>
internal static class IconFile
{
    private const ushort IconKind = 1, Planes = 1, BitsPerPixel = 32;
    private const int HeaderBytes = 6, EntryBytes = 16;

    public static byte[] Of(DecodedImage picture)
    {
        var sizes = GameWindow.IconOf(picture);
        var pictures = Array.ConvertAll(sizes, size => Image.Image.EncodePng(size.Pixels, (int)size.Width, (int)size.Height));
        var made = new MemoryStream();
        using var file = new BinaryWriter(made);
        file.Write((ushort)0);
        file.Write(IconKind);
        file.Write((ushort)sizes.Length);
        var place = HeaderBytes + EntryBytes * sizes.Length;
        foreach (var (size, png) in sizes.Zip(pictures))
        {
            // One byte a side: 256 is written as nought.
            file.Write((byte)size.Width);
            file.Write((byte)size.Height);
            // No palette, and a byte that is always nought.
            file.Write((ushort)0);
            file.Write(Planes);
            file.Write(BitsPerPixel);
            file.Write(png.Length);
            file.Write(place);
            place += png.Length;
        }
        foreach (var png in pictures) file.Write(png);
        return made.ToArray();
    }
}
