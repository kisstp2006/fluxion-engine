// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>How a picture is read: smooth or by the nearest texel, and repeated or clamped at its edges.</summary>
[Flags]
public enum PictureSampling : byte
{
    Smooth = 0,
    Nearest = 1,
    ClampU = 2,
    ClampV = 4,
}

/// <summary>A picture surfaces are drawn with: its levels, finest first, in RGBA8 or BC7 (sRGB for colours, linear for
/// numbers), BC5 (a normal map's x and y), or BC6H or half floats (light past white, linear).</summary>
public sealed class Picture
{
    public Picture(int width, int height, Format format, byte[][] levels)
    {
        (Width, Height, Format, Kept) = (width, height, format, new PictureLevels(levels));
    }

    /// <summary>A picture of levels that others may share.</summary>
    internal Picture(int width, int height, Format format, PictureLevels levels) => (Width, Height, Format, Kept) = (width, height, format, levels);

    public string Name { get; init; } = "picture";
    public int Width { get; }
    public int Height { get; }
    public Format Format { get; }
    /// <summary>Its levels' texels or blocks. Of one read from a file they are copied from the disk each time, unless the project keeps
    /// them in memory (<see cref="Core.Project.RenderingSettings.KeepPicturesInMemory"/>): the graphics card has them.</summary>
    public byte[][] Levels => Kept.ToArrays();
    internal PictureLevels Kept { get; }
    public PictureSampling Sampling { get; init; }
    /// <summary>The file it was read from (a PNG, a JPEG), where a device that cannot read its format needs texels.</summary>
    public byte[]? Source { get; internal set; }
    /// <summary>The view whose picture this is, as the graphics device's views hold it: a 2D world's, or a camera's
    /// that draws into a picture of its own; white until it has drawn. None for a picture of its own texels.</summary>
    public EntityId View { get; init; }

    /// <summary>Where each renderer keeps it on the GPU.</summary>
    internal GpuPlaces Places;
    /// <summary>It as a layer of the materials' picture array, where it was made ahead (<see cref="SceneRenderer3D.Ready"/>).</summary>
    internal byte[][]? Layer { get; set; }
    /// <summary>Whether it was read from a file of its own, which says how it is read between its texels.</summary>
    internal bool IsOfFile { get; init; }
    /// <summary>Told when the last who loaded it lets it go.</summary>
    internal event Action<Picture>? LetGo;
    internal void OnLetGo() => LetGo?.Invoke(this);

    /// <summary>The picture <paramref name="view"/> draws, each frame it draws, clamped at its edges.</summary>
    public static Picture OfView(EntityId view) =>
        new(1, 1, Format.Rgba8UnormSrgb, [[255, 255, 255, 255]]) { Name = "view", View = view, Sampling = PictureSampling.ClampU | PictureSampling.ClampV };

    /// <summary>A picture of one colour, a texel across.</summary>
    public static Picture Solid(byte red, byte green, byte blue, byte alpha = 255) =>
        new(1, 1, Format.Rgba8UnormSrgb, [[red, green, blue, alpha]]) { Name = "solid" };

    /// <summary>A picture from RGBA8 texels, sRGB or, for numbers, linear, its smaller levels averaged from it here.</summary>
    public static Picture FromRgba(int width, int height, byte[] texels, PictureSampling sampling = PictureSampling.Smooth, bool linear = false)
    {
        var levels = new List<byte[]> { texels };
        var (levelWidth, levelHeight) = (width, height);
        while (levelWidth > 1 || levelHeight > 1)
        {
            var (nextWidth, nextHeight) = (Math.Max(levelWidth / 2, 1), Math.Max(levelHeight / 2, 1));
            levels.Add(Shrunk(levels[^1], levelWidth, levelHeight, nextWidth, nextHeight));
            (levelWidth, levelHeight) = (nextWidth, nextHeight);
        }
        return new Picture(width, height, linear ? Format.Rgba8Unorm : Format.Rgba8UnormSrgb, [.. levels]) { Sampling = sampling };
    }

    /// <summary>It without the levels larger than <paramref name="side"/>, which is nought for all of them.</summary>
    internal Picture AtMost(int side)
    {
        var first = 0;
        while (side > 0 && first < Levels.Length - 1 && Math.Max(Width >> first, Height >> first) > side) first++;
        return first == 0 ? this : new Picture(Math.Max(Width >> first, 1), Math.Max(Height >> first, 1), Format, Levels[first..]) { Name = Name, Sampling = Sampling };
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
