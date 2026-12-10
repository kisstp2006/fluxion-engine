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

/// <summary>How a surface looks, as glTF 2.0's metal and roughness and its Khronos extensions say: its colour and its
/// picture, how metal and how rough it is, its normal map, occlusion and emission, and a clear coat, sheen,
/// transmission and volume, specular, iridescence and anisotropy where it has them; whether it is alpha-tested, shows
/// both faces or is drawn unlit. Each picture after the first is read at the same place, moved, turned and scaled as
/// <see cref="PictureOffset"/>, <see cref="PictureRotation"/> and <see cref="PictureScale"/> say; a picture of numbers
/// (roughness, normals) is kept linear. What an extension needs is drawn only while some material uses it.</summary>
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

    public float Metallic { get; set; }
    public float Roughness { get; set; } = 0.5f;
    /// <summary>Roughness in green and metal in blue, as glTF keeps them.</summary>
    public Handle<Picture> MetalRoughPicture { get; set; }
    public Handle<Picture> NormalPicture { get; set; }
    public float NormalScale { get; set; } = 1;
    /// <summary>Light from everywhere kept out of creases, in red.</summary>
    public Handle<Picture> OcclusionPicture { get; set; }
    public float OcclusionStrength { get; set; } = 1;
    /// <summary>Normals bent toward where light from everywhere comes in from, for the gloss's occlusion.</summary>
    public Handle<Picture> BentNormalPicture { get; set; }
    /// <summary>Light the surface gives out itself, in nits, linear.</summary>
    public Vector3 Emission { get; set; }
    public Handle<Picture> EmissionPicture { get; set; }
    public float Ior { get; set; } = 1.5f;

    /// <summary>KHR_materials_specular: how strong the gloss of what is not metal is, and its colour.</summary>
    public float Specular { get; set; } = 1;
    public Vector3 SpecularColor { get; set; } = Vector3.One;
    public Handle<Picture> SpecularPicture { get; set; }
    public Handle<Picture> SpecularColorPicture { get; set; }

    /// <summary>KHR_materials_clearcoat: a coat of lacquer over the surface.</summary>
    public float Clearcoat { get; set; }
    public float ClearcoatRoughness { get; set; }
    public Handle<Picture> ClearcoatPicture { get; set; }
    public Handle<Picture> ClearcoatRoughnessPicture { get; set; }
    public Handle<Picture> ClearcoatNormalPicture { get; set; }
    public float ClearcoatNormalScale { get; set; } = 1;

    /// <summary>KHR_materials_sheen: cloth's soft gloss at a glance, linear.</summary>
    public Vector3 SheenColor { get; set; }
    public float SheenRoughness { get; set; }
    public Handle<Picture> SheenColorPicture { get; set; }
    public Handle<Picture> SheenRoughnessPicture { get; set; }

    /// <summary>KHR_materials_transmission: how much light goes through, without bending yet.</summary>
    public float Transmission { get; set; }
    public Handle<Picture> TransmissionPicture { get; set; }
    /// <summary>KHR_materials_volume: how thick what light goes through is, and how its colour is taken over a
    /// distance (nought: never).</summary>
    public float Thickness { get; set; }
    public Handle<Picture> ThicknessPicture { get; set; }
    public Vector3 AttenuationColor { get; set; } = Vector3.One;
    public float AttenuationDistance { get; set; }

    /// <summary>KHR_materials_iridescence: a thin film over the surface, between the thicknesses given in
    /// nanometres.</summary>
    public float Iridescence { get; set; }
    public float IridescenceIor { get; set; } = 1.3f;
    public float IridescenceThicknessMinimum { get; set; } = 100;
    public float IridescenceThicknessMaximum { get; set; } = 400;
    public Handle<Picture> IridescencePicture { get; set; }
    public Handle<Picture> IridescenceThicknessPicture { get; set; }

    /// <summary>KHR_materials_anisotropy: a gloss drawn out along a grain, turned by the rotation in radians.</summary>
    public float Anisotropy { get; set; }
    public float AnisotropyRotation { get; set; }
    public Handle<Picture> AnisotropyPicture { get; set; }
    /// <summary>KHR_materials_dispersion, kept for refraction to come.</summary>
    public float Dispersion { get; set; }

    public Vector2 PictureOffset { get; set; }
    public Vector2 PictureScale { get; set; } = Vector2.One;
    public float PictureRotation { get; set; }
    /// <summary>How much temporal antialiasing should trust each new frame of it over the ones before: one for what
    /// changes too fast or is too thin to gather (hair cards, leaves in wind).</summary>
    public float Reactive { get; set; }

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

/// <summary>A picture surfaces are drawn with: its levels, finest first, in RGBA8 or BC7 (sRGB for colours, linear for
/// numbers) or BC5 (a normal map's x and y).</summary>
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
