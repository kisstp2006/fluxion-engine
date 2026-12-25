// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

public enum AlphaMode3D : byte
{
    Opaque,
    /// <summary>Drawn where its alpha is at least <see cref="Material.AlphaCutoff"/>, and not at all elsewhere.</summary>
    Mask,
    /// <summary>Laid over what is behind it by its alpha, after the solid surfaces are drawn, as
    /// <see cref="Material.Transparency"/> says.</summary>
    Blend,
}

/// <summary>How the surfaces of blended materials are put together where they lie over each other.</summary>
public enum Transparency3D : byte
{
    /// <summary>One after another from the farthest to the nearest, each mesh's back faces before its front ones.</summary>
    Sorted,
    /// <summary>Weighted blended order-independent transparency (McGuire and Bavoil 2013): in no order, so nothing
    /// pops as the view turns, at the cost of an average where many lie over each other. For particles and foliage
    /// cards.</summary>
    WeightedBlended,
}

/// <summary>How a surface looks, as glTF 2.0's metal and roughness and its Khronos extensions say: its colour and its
/// picture, how metal and how rough it is, its normal map, occlusion and emission, and a clear coat, sheen,
/// transmission and volume, specular, iridescence and anisotropy where it has them; whether it is alpha-tested, shows
/// both faces or is drawn unlit. Each picture after the first is read at the same place, moved, turned and scaled as
/// <see cref="PictureOffset"/>, <see cref="PictureRotation"/> and <see cref="PictureScale"/> say; a picture of numbers
/// (roughness, normals) is kept linear. What an extension needs is drawn only while some material uses it. With an
/// <see cref="OpenPbr"/> it is drawn by OpenPBR 1.1 instead, its colour, metalness, roughness, index of refraction,
/// normal map, emission and alpha being OpenPBR's base colour, base metalness, specular roughness, specular IOR,
/// geometry normal, emission and geometry opacity. Light under the surface (<see cref="Subsurface"/>) is scattered on
/// the screen by Burley's normalized diffusion in either model. Blended, transmitting and refracting surfaces are drawn
/// after the solid ones, over a blurred picture of them. A <see cref="Surface"/> shader changes what the rest says
/// before it is lit. With a <see cref="Toon"/> it is drawn by MToon 1.0 instead.</summary>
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
    /// <summary>KHR_materials_dispersion: how much refraction splits light into its colours, as 20 over the Abbe
    /// number.</summary>
    public float Dispersion { get; set; }

    /// <summary>How a <see cref="AlphaMode3D.Blend"/> material is laid over what is behind it.</summary>
    public Transparency3D Transparency { get; set; }

    /// <summary>How much of the diffuse light goes under the surface and comes out further round it (skin, wax,
    /// marble), from nought to one, times the red of <see cref="SubsurfacePicture"/>. It comes out the base colour,
    /// or an OpenPBR material's subsurface colour.</summary>
    public float Subsurface { get; set; }
    /// <summary>How far light goes under the surface before it comes out, in metres, for red, green and blue: the mean
    /// free path of Burley's normalized diffusion. Skin's by default.</summary>
    public Vector3 SubsurfaceRadius { get; set; } = SkinRadius;
    public Handle<Picture> SubsurfacePicture { get; set; }

    /// <summary>KHR_materials_diffuse_transmission: how much of the diffuse light goes through a thin surface and out
    /// of its other side (leaves, paper, a lampshade), and the colour it takes, times their pictures' alpha and
    /// colour. With <see cref="Subsurface"/> and a <see cref="Thickness"/>, light from behind comes through as far as
    /// the scattering lets it, as through an ear.</summary>
    public float DiffuseTransmission { get; set; }
    public Vector3 DiffuseTransmissionColor { get; set; } = Vector3.One;
    public Handle<Picture> DiffuseTransmissionPicture { get; set; }
    public Handle<Picture> DiffuseTransmissionColorPicture { get; set; }

    /// <summary>The layers of OpenPBR 1.1 past the common ones; none for glTF's metal and roughness.</summary>
    public OpenPbrSurface? OpenPbr { get; set; }

    /// <summary>Drawn by MToon 1.0 and the toon extras instead of either physical model, where it has one: its colour,
    /// picture, normal map, emission and alpha are MToon's base colour, normal and emission.</summary>
    public ToonSurface? Toon { get; set; }

    /// <summary>A custom surface shader run on what the rest says, before it is lit; drawn plain where it has a
    /// <see cref="SurfaceShader3D.Problem"/>.</summary>
    public SurfaceShader3D? Surface { get; set; }
    /// <summary>The surface shader's own numbers this material gives, by name, over the shader's defaults: a number in
    /// x, a vector in as many as it has.</summary>
    public Dictionary<string, Vector4> SurfaceValues { get; init; } = new(StringComparer.Ordinal);

    public Vector2 PictureOffset { get; set; }
    public Vector2 PictureScale { get; set; } = Vector2.One;
    public float PictureRotation { get; set; }
    /// <summary>How much temporal antialiasing should trust each new frame of it over the ones before: one for what
    /// changes too fast or is too thin to gather (hair cards, leaves in wind).</summary>
    public float Reactive { get; set; }

    /// <summary>Where each renderer keeps it on the GPU.</summary>
    internal GpuPlaces Places;
    /// <summary>Counts up with each change, for the table to write it again.</summary>
    internal int Revision { get; private set; }

    /// <summary>A copy to change apart from this one, kept nowhere on the GPU yet.</summary>
    internal Material Copy()
    {
        var copy = (Material)MemberwiseClone();
        copy.Places = default;
        return copy;
    }

    /// <summary>Its new colour, picture or flags are written to the GPU before the next frame.</summary>
    public void Changed() => Revision++;

    /// <summary>Skin's mean free path in metres for red, green and blue (Christensen and Burley 2015, from Jensen et
    /// al.'s measured skin).</summary>
    public static readonly Vector3 SkinRadius = new(0.00367f, 0.00137f, 0.00068f);

    /// <summary>Whether its highlights are stretched along the mesh, or may be.</summary>
    internal bool NeedsTangents => OpenPbr is not null || Anisotropy != 0 || Toon is not null;

    /// <summary>Whether it is drawn after the solid surfaces, over the picture of them: blended, or letting light
    /// through and bending it.</summary>
    internal bool DrawnAfter => AlphaMode == AlphaMode3D.Blend || Transmission > 0 || OpenPbr is { TransmissionWeight: > 0 };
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
    /// <summary>What read it from its file, kept as long as it is (<see cref="PictureFiles"/>).</summary>
    internal object? Reading { get; set; }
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
