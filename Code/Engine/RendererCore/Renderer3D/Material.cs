// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

public enum AlphaMode3D : byte
{
    Opaque,
    /// <summary>Drawn where its alpha is at least <see cref="Material.AlphaCutoff"/>, and not at all elsewhere.</summary>
    Mask,
}

/// <summary>How a surface looks: its colour and its picture, whether it is alpha-tested and shows both faces. Without
/// light yet, it is drawn as its colour times its picture's.</summary>
public sealed class Material
{
    public string Name { get; init; } = "material";
    /// <summary>Linear.</summary>
    public Vector4 Color { get; set; } = Vector4.One;
    public Handle<Picture> Picture { get; set; }
    public AlphaMode3D AlphaMode { get; set; }
    public float AlphaCutoff { get; set; } = 0.5f;
    public bool DoubleSided { get; set; }
    public bool Unlit { get; set; }

    /// <summary>Where it is kept on the GPU; -1 until it is.</summary>
    internal int GpuIndex { get; set; } = -1;
    /// <summary>Counts up with each change, for the table to write it again.</summary>
    internal int Revision { get; private set; }

    /// <summary>Its new colour, picture or flags are written to the GPU before the next frame.</summary>
    public void Changed() => Revision++;
}

/// <summary>How a picture is read: smooth or by the nearest texel, and repeated or clamped at its edges.</summary>
[Flags]
public enum PictureSampling : byte
{
    Smooth = 0,
    Nearest = 1,
    ClampU = 2,
    ClampV = 4,
}

/// <summary>A picture surfaces are drawn with: its levels, finest first, in an RGBA8 sRGB or BC7 sRGB format.</summary>
public sealed class Picture
{
    public Picture(int width, int height, Format format, byte[][] levels)
    {
        (Width, Height, Format, Levels) = (width, height, format, levels);
    }

    public string Name { get; init; } = "picture";
    public int Width { get; }
    public int Height { get; }
    public Format Format { get; }
    public byte[][] Levels { get; }
    public PictureSampling Sampling { get; init; }
    /// <summary>The file it was read from (a PNG, a JPEG), where a device that cannot read its format needs texels.</summary>
    public byte[]? Source { get; init; }

    /// <summary>Where it is kept on the GPU; -1 until it is.</summary>
    internal int GpuIndex { get; set; } = -1;

    /// <summary>A picture of one colour, a texel across.</summary>
    public static Picture Solid(byte red, byte green, byte blue, byte alpha = 255) =>
        new(1, 1, Format.Rgba8UnormSrgb, [[red, green, blue, alpha]]) { Name = "solid" };

    /// <summary>A picture from RGBA8 sRGB texels, its smaller levels averaged from it here.</summary>
    public static Picture FromRgba(int width, int height, byte[] texels, PictureSampling sampling = PictureSampling.Smooth)
    {
        var levels = new List<byte[]> { texels };
        var (levelWidth, levelHeight) = (width, height);
        while (levelWidth > 1 || levelHeight > 1)
        {
            var (nextWidth, nextHeight) = (Math.Max(levelWidth / 2, 1), Math.Max(levelHeight / 2, 1));
            levels.Add(Shrunk(levels[^1], levelWidth, levelHeight, nextWidth, nextHeight));
            (levelWidth, levelHeight) = (nextWidth, nextHeight);
        }
        return new Picture(width, height, Format.Rgba8UnormSrgb, [.. levels]) { Sampling = sampling };
    }

    /// <summary>RGBA8 texels <paramref name="width"/> by <paramref name="height"/> as <paramref name="toWidth"/> by
    /// <paramref name="toHeight"/>, each the average of the texels under it.</summary>
    internal static byte[] Shrunk(ReadOnlySpan<byte> texels, int width, int height, int toWidth, int toHeight)
    {
        const int Channels = 4;
        var result = new byte[toWidth * toHeight * Channels];
        Span<int> sum = stackalloc int[Channels];
        for (var y = 0; y < toHeight; y++)
        {
            var (top, bottom) = (y * height / toHeight, Math.Max((y + 1) * height / toHeight, y * height / toHeight + 1));
            for (var x = 0; x < toWidth; x++)
            {
                var (left, right) = (x * width / toWidth, Math.Max((x + 1) * width / toWidth, x * width / toWidth + 1));
                sum.Clear();
                for (var row = top; row < bottom; row++)
                    for (var column = left; column < right; column++)
                        for (var channel = 0; channel < Channels; channel++) sum[channel] += texels[(row * width + column) * Channels + channel];
                var count = (bottom - top) * (right - left);
                for (var channel = 0; channel < Channels; channel++) result[(y * toWidth + x) * Channels + channel] = (byte)(sum[channel] / count);
            }
        }
        return result;
    }
}
