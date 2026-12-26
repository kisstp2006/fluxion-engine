// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Threading;
using Fluxion.Image;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Pictures of light past white, as a real sky is: kept as BC6H, eight bits a texel, or uncompressed as half floats.</summary>
internal static class LightPictures
{
    private const int Channels = 4;

    /// <summary>A picture of what was decoded, with its smaller levels, each the average of the one before.</summary>
    /// <param name="maxSize">The longest side it is kept at; nought for as large as it is.</param>
    /// <param name="isCompressed">Whether it is kept as blocks, where its sides are whole ones.</param>
    public static (int Width, int Height, Format Format, byte[][] Levels) Made(DecodedFloatImage light, int maxSize, bool isCompressed)
    {
        var (width, height, texels) = (light.Width, light.Height, light.Pixels);
        while (maxSize > 0 && Math.Max(width, height) > maxSize) Halve(ref texels, ref width, ref height);
        var levels = new List<(float[] Texels, int Width, int Height)> { (texels, width, height) };
        var (levelWidth, levelHeight) = (width, height);
        while (levelWidth > 1 || levelHeight > 1)
        {
            Halve(ref texels, ref levelWidth, ref levelHeight);
            levels.Add((texels, levelWidth, levelHeight));
        }
        var kept = new byte[levels.Count][];
        Parallel.For(0, kept.Length, BackgroundWork.SharedAlike, level =>
        {
            var (from, across, down) = levels[level];
            kept[level] = isCompressed ? Blocks(from, across, down) : HalfFloats(from);
        });
        return (width, height, isCompressed ? Format.Bc6hRgbUfloat : Format.Rgba16Float, kept);
    }

    /// <summary>How bright a texel is at most: half floats end there.</summary>
    private const float Brightest = 65504;

    private static float Kept(float light) => light > 0 ? MathF.Min(light, Brightest) : 0;

    private static byte[] Blocks(float[] texels, int width, int height)
    {
        var limited = Array.ConvertAll(texels, Kept);
        var blocks = new byte[ImportedModel.CompressedSize(TextureFormat.Bc6h, width, height)];
        ImportedModel.Compress<float>(TextureFormat.Bc6h, limited, width, height, blocks);
        return blocks;
    }

    private static byte[] HalfFloats(float[] texels) => MemoryMarshal.AsBytes(Array.ConvertAll(texels, light => (Half)Kept(light)).AsSpan()).ToArray();

    /// <summary>Half as wide and as high, each texel the average of the ones under it.</summary>
    private static void Halve(ref float[] texels, ref int width, ref int height)
    {
        var (from, fromWidth, fromHeight) = (texels, width, height);
        var (toWidth, toHeight) = (Math.Max(width / 2, 1), Math.Max(height / 2, 1));
        var to = new float[toWidth * toHeight * Channels];
        Parallel.For(0, toHeight, BackgroundWork.SharedAlike, y =>
        {
            var (top, bottom) = (y * fromHeight / toHeight, (y + 1) * fromHeight / toHeight);
            for (var x = 0; x < toWidth; x++)
            {
                var (left, right) = (x * fromWidth / toWidth, (x + 1) * fromWidth / toWidth);
                var sum = Vector4.Zero;
                for (var row = top; row < bottom; row++)
                    for (var column = left; column < right; column++) sum += new Vector4(from.AsSpan((row * fromWidth + column) * Channels, Channels));
                (sum / ((bottom - top) * (right - left))).CopyTo(to.AsSpan((y * toWidth + x) * Channels, Channels));
            }
        });
        (texels, width, height) = (to, toWidth, toHeight);
    }
}
