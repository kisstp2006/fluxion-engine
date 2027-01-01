// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a surface is lit by.</summary>
public enum Shading3D : byte
{
    /// <summary>glTF 2.0's metal and roughness, with the layers of its extensions.</summary>
    Standard,
    /// <summary>OpenPBR 1.1 (<see cref="Material.OpenPbr"/>).</summary>
    Openpbr,
    /// <summary>MToon 1.0 and the toon extras (<see cref="Material.Toon"/>).</summary>
    Toon,
    /// <summary>Nothing: its colour is shown as it is.</summary>
    Unlit,
}

/// <summary>Which of its two sides a surface does not show.</summary>
public enum Cull3D : byte
{
    Back,
    /// <summary>For the inside of a room or a hull round a thing.</summary>
    Front,
    /// <summary>Neither: both are seen, each lit from its own side.</summary>
    Disabled,
}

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

/// <summary>How a surface is seen through, as a material's file says it in one word.</summary>
internal enum SeeThrough3D : byte
{
    Disabled,
    /// <summary>By its alpha, sorted.</summary>
    Alpha,
    /// <summary>Cut out where its alpha is less than the threshold.</summary>
    Scissor,
    /// <summary>Cut out with an edge that is as soft as its alpha (<see cref="Material.SoftEdges"/>).</summary>
    SoftScissor,
    /// <summary>By its alpha, in no order: for many that lie over each other.</summary>
    Weighted,
}

/// <summary>What a picture of a material is read as.</summary>
public sealed class UsedAsAttribute(PictureUse use) : FieldHintAttribute
{
    public PictureUse Use { get; } = use;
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
/// before it is lit. With a <see cref="Toon"/> it is drawn by MToon 1.0 instead.
/// <code>
/// var gold = resources.Add("gold", new Material { Color = new(1, 0.77f, 0.34f, 1), Metallic = 1, Roughness = 0.2f });
/// var crate = resources.Load&lt;Material&gt;("uid://…");   // a .mat3d file: <see cref="MaterialFile"/>
/// resources.Get(crate)!.Roughness = 0.9f;
/// resources.Get(crate)!.Changed();
/// </code></summary>
[AssetFields("material3d", MaterialFile.Extension)]
public sealed class Material : IReadsOwnKeys
{
    /// <summary>What a file calls the channel of a picture that a number is read from.</summary>
    internal const string ChannelKey = "channel";
    /// <summary>What a file calls the numbers it gives its shader.</summary>
    internal const string ShaderValuesKey = "shader_values";
    /// <summary>The nits of an emission of one where nothing says: a white page in a lit room.</summary>
    private const float UsualLuminance = 100;
    private const string SurfaceSection = "Surface", GlowSection = "Glow", TransparencySection = "Transparency", CoatSection = "Coat", SheenSection = "Sheen",
        ThroughSection = "Through", FilmSection = "Thin film", UnderSection = "Under the skin", GrainSection = "Grain", PlacingSection = "Placing",
        ShaderSection = "Shader";
    private const string Standard = nameof(Shading3D.Standard), OpenPbrDrawn = nameof(Shading3D.Openpbr), ToonDrawn = nameof(Shading3D.Toon);

    [NotInFiles] public string Name { get; init; } = "material";

    /// <summary>What it is lit by. What only another shading has is kept, and counts again with that one.</summary>
    [Category(SurfaceSection)] public Shading3D Shading { get; set; }

    /// <summary>Its colour, times its picture; its alpha is how much of what is behind it is hidden, where it is seen through. Linear.</summary>
    [Category(SurfaceSection), SavedAs("albedo_color"), LinearColor] public Vector4 Color { get; set; } = Vector4.One;
    /// <summary>Its colour across the surface, and in alpha how much of what is behind it is hidden.</summary>
    [Category(SurfaceSection), SavedAs("albedo_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(Color))] public Handle<Picture> Picture { get; set; }

    /// <summary>How metal it is: nought is any other stuff, one bare metal.</summary>
    [Category(SurfaceSection), Range(0, 1), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float Metallic { get; set; }
    /// <summary>How rough it is: nought is a mirror, one chalk.</summary>
    [Category(SurfaceSection), Range(0, 1), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float Roughness { get; set; } = 0.5f;
    /// <summary>Roughness in green and metal in blue of one picture, as glTF keeps them. The pictures below go before it.</summary>
    [Category(SurfaceSection), SavedAs("metallic_roughness_texture"), UsedAs(PictureUse.Data), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> MetalRoughPicture { get; set; }
    /// <summary>Times how metal it is, where that has a picture of its own.</summary>
    [Category(SurfaceSection), SavedAs("metallic_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Metallic)), SavedWith(ChannelKey, nameof(MetallicChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> MetallicPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel MetallicChannel { get; set; }
    /// <summary>Times how rough it is, where that has a picture of its own.</summary>
    [Category(SurfaceSection), SavedAs("roughness_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Roughness)), SavedWith(ChannelKey, nameof(RoughnessChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> RoughnessPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel RoughnessChannel { get; set; }
    /// <summary>How the surface leans at each place, its up in green.</summary>
    [Category(SurfaceSection), SavedAs("normal_texture"), UsedAs(PictureUse.Normal), Multiplies(nameof(NormalScale)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn, ToonDrawn)]
    public Handle<Picture> NormalPicture { get; set; }
    /// <summary>How much the normal map leans it.</summary>
    [Category(SurfaceSection), Usual(0, 2), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn, ToonDrawn)] public float NormalScale { get; set; } = 1;
    /// <summary>How high the surface stands at each place: white at the mesh, black as deep under it as the relief is. What stands up hides and shades what is
    /// beside it, though the mesh stays as flat as it is and keeps its outline. A custom surface shader reads its pictures where it says itself.</summary>
    [Category(SurfaceSection), SavedAs("height_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(ReliefDepth)), SavedWith(ChannelKey, nameof(HeightChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> HeightPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel HeightChannel { get; set; }
    /// <summary>How deep the height picture's black is under its white.</summary>
    [Category(SurfaceSection), Usual(0, 0.1), Unit("m"), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float ReliefDepth { get; set; } = 0.02f;
    /// <summary>Light from everywhere kept out of creases.</summary>
    [Category(SurfaceSection), SavedAs("occlusion_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(OcclusionStrength)), SavedWith(ChannelKey, nameof(OcclusionChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn, ToonDrawn)]
    public Handle<Picture> OcclusionPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel OcclusionChannel { get; set; }
    /// <summary>How much of that is kept out.</summary>
    [Category(SurfaceSection), Range(0, 1), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn, ToonDrawn)] public float OcclusionStrength { get; set; } = 1;
    /// <summary>Normals bent toward where light from everywhere comes in from, for the gloss's occlusion.</summary>
    [Category(SurfaceSection), SavedAs("bent_normal_texture"), UsedAs(PictureUse.Normal), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> BentNormalPicture { get; set; }
    /// <summary>How much light bends going in, which is also how much of it what is not metal mirrors: 1.33 for water, 1.5 for glass
    /// and most else, 2.4 for diamond.</summary>
    [Category(SurfaceSection), Usual(1, 2.5), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float Ior { get; set; } = 1.5f;
    /// <summary>KHR_materials_specular: how strong the gloss of what is not metal is, and its colour.</summary>
    [Category(SurfaceSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float Specular { get; set; } = 1;
    /// <summary>Tints the gloss of what is not metal, seen straight on. Linear.</summary>
    [Category(SurfaceSection), LinearColor, UsedWhen(nameof(Shading), Standard)] public Vector3 SpecularColor { get; set; } = Vector3.One;
    /// <summary>Times the gloss's strength.</summary>
    [Category(SurfaceSection), SavedAs("specular_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Specular)), SavedWith(ChannelKey, nameof(SpecularChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> SpecularPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel SpecularChannel { get; set; } = PictureChannel.Alpha;
    /// <summary>Times the gloss's colour.</summary>
    [Category(SurfaceSection), SavedAs("specular_color_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(SpecularColor)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> SpecularColorPicture { get; set; }

    /// <summary>Light the surface gives out itself, in nits, linear.</summary>
    [NotInFiles] public Vector3 Emission
    {
        get => EmissionColor * EmissionLuminance;
        set => (EmissionColor, EmissionLuminance) = (value, 1);
    }
    /// <summary>The colour of the light it gives out itself. Linear.</summary>
    [Category(GlowSection), SavedAs("emission"), LinearColor] internal Vector3 EmissionColor { get; set; }
    /// <summary>How bright that light is where its colour is one: a white page in a lit room is 100, a screen 300, a lamp's glass
    /// many thousands.</summary>
    [Category(GlowSection), SavedAs("emission_luminance"), Usual(0, 20_000, IsCurved = true), Unit("cd/m²")] internal float EmissionLuminance { get; set; } = UsualLuminance;
    /// <summary>Times the light it gives out itself.</summary>
    [Category(GlowSection), SavedAs("emission_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(EmissionColor))] public Handle<Picture> EmissionPicture { get; set; }

    [NotInFiles] public AlphaMode3D AlphaMode { get; set; }
    /// <summary>Whether a <see cref="AlphaMode3D.Mask"/> material's edges are soft: as much of them is drawn as their alpha says, in pixels that change from
    /// frame to frame, which temporal antialiasing smooths. Leaves, hair and fences keep as much of themselves far away as near.</summary>
    [NotInFiles] public bool SoftEdges { get; set; }
    /// <summary>How a <see cref="AlphaMode3D.Blend"/> material is laid over what is behind it.</summary>
    [NotInFiles] public Transparency3D Transparency { get; set; }
    /// <summary>Whether it is seen through, and how.</summary>
    [Category(TransparencySection), SavedAs("transparency")] internal SeeThrough3D SeeThrough
    {
        get => (AlphaMode, Transparency) switch
        {
            (AlphaMode3D.Mask, _) => SoftEdges ? SeeThrough3D.SoftScissor : SeeThrough3D.Scissor,
            (AlphaMode3D.Blend, Transparency3D.WeightedBlended) => SeeThrough3D.Weighted,
            (AlphaMode3D.Blend, _) => SeeThrough3D.Alpha,
            _ => SeeThrough3D.Disabled,
        };
        set
        {
            AlphaMode = value switch { SeeThrough3D.Disabled => AlphaMode3D.Opaque, SeeThrough3D.Scissor or SeeThrough3D.SoftScissor => AlphaMode3D.Mask, _ => AlphaMode3D.Blend };
            SoftEdges = value == SeeThrough3D.SoftScissor;
            if (AlphaMode == AlphaMode3D.Blend) Transparency = value == SeeThrough3D.Weighted ? Transparency3D.WeightedBlended : Transparency3D.Sorted;
        }
    }
    /// <summary>The alpha from which on it is there, where it is cut out.</summary>
    [Category(TransparencySection), SavedAs("alpha_scissor_threshold"), Range(0, 1), UsedWhen(nameof(SeeThrough), nameof(SeeThrough3D.Scissor), nameof(SeeThrough3D.SoftScissor))]
    public float AlphaCutoff { get; set; } = 0.5f;
    /// <summary>Which of its sides is not shown.</summary>
    [Category(TransparencySection)] public Cull3D Cull { get; set; }
    /// <summary>Whether both of its sides are seen.</summary>
    [NotInFiles] public bool DoubleSided
    {
        get => Cull == Cull3D.Disabled;
        set => Cull = value ? Cull3D.Disabled : Cull3D.Back;
    }
    internal bool ShowsFront => Cull != Cull3D.Front;
    internal bool ShowsBack => Cull != Cull3D.Back;

    /// <summary>KHR_materials_clearcoat: how much of it a coat of lacquer covers.</summary>
    [Category(CoatSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float Clearcoat { get; set; }
    /// <summary>How rough the coat is: nought is a mirror.</summary>
    [Category(CoatSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float ClearcoatRoughness { get; set; }
    /// <summary>Times how much of the coat there is.</summary>
    [Category(CoatSection), SavedAs("clearcoat_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Clearcoat)), SavedWith(ChannelKey, nameof(ClearcoatChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> ClearcoatPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel ClearcoatChannel { get; set; }
    /// <summary>Times the coat's roughness.</summary>
    [Category(CoatSection), SavedAs("clearcoat_roughness_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(ClearcoatRoughness)), SavedWith(ChannelKey, nameof(ClearcoatRoughnessChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> ClearcoatRoughnessPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel ClearcoatRoughnessChannel { get; set; } = PictureChannel.Green;
    /// <summary>The coat's own normal map: it is smooth without one, whatever is under it.</summary>
    [Category(CoatSection), SavedAs("clearcoat_normal_texture"), UsedAs(PictureUse.Normal), Multiplies(nameof(ClearcoatNormalScale)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> ClearcoatNormalPicture { get; set; }
    /// <summary>How much the coat's normal map leans it.</summary>
    [Category(CoatSection), Usual(0, 2), UsedWhen(nameof(Shading), Standard)] public float ClearcoatNormalScale { get; set; } = 1;

    /// <summary>KHR_materials_sheen: cloth's soft gloss at a glance, linear; black for none.</summary>
    [Category(SheenSection), LinearColor, UsedWhen(nameof(Shading), Standard)] public Vector3 SheenColor { get; set; }
    /// <summary>How far the sheen spreads: nought only at the very edge.</summary>
    [Category(SheenSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float SheenRoughness { get; set; }
    /// <summary>Times the sheen's colour.</summary>
    [Category(SheenSection), SavedAs("sheen_color_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(SheenColor)), UsedWhen(nameof(Shading), Standard)] public Handle<Picture> SheenColorPicture { get; set; }
    /// <summary>Times the sheen's roughness.</summary>
    [Category(SheenSection), SavedAs("sheen_roughness_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(SheenRoughness)), SavedWith(ChannelKey, nameof(SheenRoughnessChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> SheenRoughnessPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel SheenRoughnessChannel { get; set; } = PictureChannel.Alpha;

    /// <summary>KHR_materials_transmission: how much light goes through it, as through glass.</summary>
    [Category(ThroughSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float Transmission { get; set; }
    /// <summary>Times how much goes through.</summary>
    [Category(ThroughSection), SavedAs("transmission_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Transmission)), SavedWith(ChannelKey, nameof(TransmissionChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> TransmissionPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel TransmissionChannel { get; set; }
    /// <summary>KHR_materials_volume: how thick what light goes through is. Nought is a thin sheet, which does not bend it.</summary>
    [Category(ThroughSection), Usual(0, 1, IsCurved = true), Unit("m"), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float Thickness { get; set; }
    /// <summary>Times how thick it is.</summary>
    [Category(ThroughSection), SavedAs("thickness_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Thickness)), SavedWith(ChannelKey, nameof(ThicknessChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> ThicknessPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel ThicknessChannel { get; set; } = PictureChannel.Green;
    /// <summary>The colour white light has after the distance below, going through it.</summary>
    [Category(ThroughSection), LinearColor, UsedWhen(nameof(Shading), Standard)] public Vector3 AttenuationColor { get; set; } = Vector3.One;
    /// <summary>How deep that colour is reached; nought: never.</summary>
    [Category(ThroughSection), Usual(0, 1, IsCurved = true), Unit("m"), UsedWhen(nameof(Shading), Standard)] public float AttenuationDistance { get; set; }
    /// <summary>KHR_materials_dispersion: how much refraction splits light into its colours, as 20 over the Abbe
    /// number.</summary>
    [Category(ThroughSection), Usual(0, 1), UsedWhen(nameof(Shading), Standard)] public float Dispersion { get; set; }
    /// <summary>KHR_materials_diffuse_transmission: how much of the diffuse light goes through a thin surface and out
    /// of its other side (leaves, paper, a lampshade), and the colour it takes, times their pictures. With <see cref="Subsurface"/> and a <see cref="Thickness"/>, light from behind comes through as far as
    /// the scattering lets it, as through an ear.</summary>
    [Category(ThroughSection), Range(0, 1), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)] public float DiffuseTransmission { get; set; }
    /// <summary>The colour that light has when it comes out. Linear.</summary>
    [Category(ThroughSection), LinearColor, UsedWhen(nameof(Shading), Standard)] public Vector3 DiffuseTransmissionColor { get; set; } = Vector3.One;
    /// <summary>Times how much of it goes through.</summary>
    [Category(ThroughSection), SavedAs("diffuse_transmission_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(DiffuseTransmission)), SavedWith(ChannelKey, nameof(DiffuseTransmissionChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> DiffuseTransmissionPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel DiffuseTransmissionChannel { get; set; } = PictureChannel.Alpha;
    /// <summary>Times the colour of what comes through.</summary>
    [Category(ThroughSection), SavedAs("diffuse_transmission_color_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(DiffuseTransmissionColor)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> DiffuseTransmissionColorPicture { get; set; }

    /// <summary>KHR_materials_iridescence: how much of a thin film there is over the surface, as on a soap bubble or oil. It is between
    /// the thicknesses below.</summary>
    [Category(FilmSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float Iridescence { get; set; }
    /// <summary>How much light bends going into the film.</summary>
    [Category(FilmSection), Usual(1, 2.5), UsedWhen(nameof(Shading), Standard)] public float IridescenceIor { get; set; } = 1.3f;
    /// <summary>How thick the film is where its picture is black.</summary>
    [Category(FilmSection), SavedAs("iridescence_thickness_min"), Usual(0, 1200), Unit("nm"), UsedWhen(nameof(Shading), Standard)]
    public float IridescenceThicknessMinimum { get; set; } = 100;
    /// <summary>How thick the film is where its picture is white, or everywhere without one.</summary>
    [Category(FilmSection), SavedAs("iridescence_thickness_max"), Usual(0, 1200), Unit("nm"), UsedWhen(nameof(Shading), Standard)]
    public float IridescenceThicknessMaximum { get; set; } = 400;
    /// <summary>Times how much of the film there is.</summary>
    [Category(FilmSection), SavedAs("iridescence_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Iridescence)), SavedWith(ChannelKey, nameof(IridescenceChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> IridescencePicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel IridescenceChannel { get; set; }
    /// <summary>How thick the film is, from the one thickness to the other.</summary>
    [Category(FilmSection), SavedAs("iridescence_thickness_texture"), UsedAs(PictureUse.Data), SavedWith(ChannelKey, nameof(IridescenceThicknessChannel)), UsedWhen(nameof(Shading), Standard)]
    public Handle<Picture> IridescenceThicknessPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel IridescenceThicknessChannel { get; set; } = PictureChannel.Green;

    /// <summary>How much of the diffuse light goes under the surface and comes out further round it (skin, wax,
    /// marble), from nought to one, times <see cref="SubsurfacePicture"/>. It comes out the base colour,
    /// or an OpenPBR material's subsurface colour.</summary>
    [Category(UnderSection), Range(0, 1), UsedWhen(nameof(Shading), Standard)] public float Subsurface { get; set; }
    /// <summary>How far light goes under the surface before it comes out, for red, green and blue: the mean
    /// free path of Burley's normalized diffusion. Skin's by default.</summary>
    [Category(UnderSection), Unit("m"), UsedWhen(nameof(Shading), Standard)] public Vector3 SubsurfaceRadius { get; set; } = SkinRadius;
    /// <summary>Times how much of the light goes under.</summary>
    [Category(UnderSection), SavedAs("subsurface_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Subsurface)), SavedWith(ChannelKey, nameof(SubsurfaceChannel)), UsedWhen(nameof(Shading), Standard, OpenPbrDrawn)]
    public Handle<Picture> SubsurfacePicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel SubsurfaceChannel { get; set; }

    /// <summary>KHR_materials_anisotropy: how much the gloss is drawn out along a grain, as on brushed metal and hair.</summary>
    [Category(GrainSection), Range(-1, 1), UsedWhen(nameof(Shading), Standard)] public float Anisotropy { get; set; }
    /// <summary>Which way the grain runs, turned from the pictures' u.</summary>
    [Category(GrainSection), Usual(0, Math.PI), Unit("°"), UsedWhen(nameof(Shading), Standard)] public float AnisotropyRotation { get; set; }
    /// <summary>The grain's way in red and green, as a normal map's, and how strong it is in blue.</summary>
    [Category(GrainSection), SavedAs("anisotropy_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(Anisotropy)), UsedWhen(nameof(Shading), Standard)] public Handle<Picture> AnisotropyPicture { get; set; }

    /// <summary>The layers of OpenPBR 1.1 past the common ones, where it is drawn by it; given, it is.</summary>
    [NotInFiles] public OpenPbrSurface? OpenPbr
    {
        get => Shading == Shading3D.Openpbr ? OpenPbrKept : null;
        set
        {
            if (value is null) LeaveShading(Shading3D.Openpbr);
            else (_openPbr, Shading) = (value, Shading3D.Openpbr);
        }
    }
    /// <summary>OpenPBR's layers, kept also while it is drawn otherwise.</summary>
    [SavedAs("openpbr"), UsedWhen(nameof(Shading), OpenPbrDrawn)] internal OpenPbrSurface OpenPbrKept => _openPbr ??= new();
    private OpenPbrSurface? _openPbr;

    /// <summary>Drawn by MToon 1.0 and the toon extras instead of either physical model, where it has one: its colour,
    /// picture, normal map, emission and alpha are MToon's base colour, normal and emission.</summary>
    [NotInFiles] public ToonSurface? Toon
    {
        get => Shading == Shading3D.Toon ? ToonKept : null;
        set
        {
            if (value is null) LeaveShading(Shading3D.Toon);
            else (_toon, Shading) = (value, Shading3D.Toon);
        }
    }
    /// <summary>What it is as a toon surface, kept also while it is drawn otherwise.</summary>
    [SavedAs("toon"), UsedWhen(nameof(Shading), ToonDrawn)] internal ToonSurface ToonKept => _toon ??= new();
    private ToonSurface? _toon;

    /// <summary>Whether its colour is shown as it is, lit by nothing.</summary>
    [NotInFiles] public bool Unlit
    {
        get => Shading == Shading3D.Unlit;
        set
        {
            if (value) Shading = Shading3D.Unlit;
            else LeaveShading(Shading3D.Unlit);
        }
    }

    private void LeaveShading(Shading3D shading)
    {
        if (Shading == shading) Shading = Shading3D.Standard;
    }

    /// <summary>A custom surface shader, a <c>.shader3d</c> file, run on what the rest says, before it is lit; drawn plain where it has a
    /// <see cref="SurfaceShader3D.Problem"/>.</summary>
    [Category(ShaderSection), SavedAs("shader")] public Handle<SurfaceShader3D> Surface { get; set; }
    /// <summary>The surface shader's own numbers this material gives, by name, over the shader's defaults: a number in
    /// x, a vector in as many as it has.</summary>
    [NotInFiles] public Dictionary<string, Vector4> SurfaceValues { get; init; } = new(StringComparer.Ordinal);
    /// <summary>The surface shader's own pictures this material gives, by name; the rest are as the shader says they stand without one.</summary>
    [NotInFiles] public Dictionary<string, Handle<Picture>> SurfacePictures { get; init; } = new(StringComparer.Ordinal);

    /// <summary>How its pictures are read between their texels, where that is not as each picture's own file says.</summary>
    [Category(PlacingSection), SavedAs("texture_filter")] internal PictureFilter TextureFilter { get; set; }
    /// <summary>How far its pictures are moved, in shares of one.</summary>
    [Category(PlacingSection), SavedAs("uv_offset")] public Vector2 PictureOffset { get; set; }
    /// <summary>How many times its pictures are across and down.</summary>
    [Category(PlacingSection), SavedAs("uv_scale")] public Vector2 PictureScale { get; set; } = Vector2.One;
    /// <summary>How far its pictures are turned round their first corner.</summary>
    [Category(PlacingSection), SavedAs("uv_rotation"), Unit("°")] public float PictureRotation { get; set; }
    /// <summary>How much temporal antialiasing should trust each new frame of it over the ones before: one for what
    /// changes too fast or is too thin to gather (hair cards, leaves in wind).</summary>
    [Category(PlacingSection), Range(0, 1)] public float Reactive { get; set; }

    /// <summary>The pictures and the shader held for it, where it was read from a file.</summary>
    internal HeldResources Assets { get; set; } = new();
    /// <summary>The files it is made of besides its own (<see cref="MaterialFile.MadeOf"/>).</summary>
    internal IReadOnlyList<string> MadeOf { get; set; } = [];

    /// <summary>Where each renderer keeps it on the GPU.</summary>
    internal GpuPlaces Places;
    /// <summary>Counts up with each change, for the table to write it again.</summary>
    internal int Revision { get; private set; }

    /// <summary>A copy to change apart from this one, kept nowhere on the GPU yet.</summary>
    internal Material Copy()
    {
        var copy = new Material { Name = Name };
        copy.Become(this);
        return copy;
    }

    /// <summary>Takes over all that <paramref name="other"/> says but its name: whoever has this one then sees the other's surface.</summary>
    internal void Become(Material other)
    {
        Fields.Copy(other, this);
        Changed();
    }

    /// <summary>What its files have keys for.</summary>
    internal static AssetFieldsDescriptor Fields { get; } = AssetFieldsCatalog.Find(typeof(Material))!;

    static IReadOnlyList<AssetField> IReadsOwnKeys.OwnFields =>
        [new(ShaderValuesKey, nameof(SurfaceValues), typeof(Dictionary<string, Vector4>), new FieldHints("What it gives its shader, by the names the shader has: numbers, and pictures by their ids.", new CategoryAttribute(ShaderSection)))];

    bool IReadsOwnKeys.TryRead(string key, JsonElement value, string path, AssetFieldsReader reader)
    {
        if (key != ShaderValuesKey) return false;
        if (value.ValueKind != JsonValueKind.Object)
        {
            reader.PassedOver(path, value);
            return true;
        }
        foreach (var given in value.EnumerateObject())
            // None is as the shader has it, whatever a base says.
            if (given.Value.ValueKind == JsonValueKind.Null)
            {
                SurfaceValues.Remove(given.Name);
                reader.Take(PathOf(given.Name), given.Value, PictureOf(given.Name));
            }
            else if (given.Value.ValueKind == JsonValueKind.String) reader.Take(PathOf(given.Name), given.Value, PictureOf(given.Name));
            else if (SettingsValues.TryReadAny(given.Value, out var numbers)) SurfaceValues[given.Name] = numbers;
            else reader.PassedOver(PathOf(given.Name), given.Value);
        return true;

        string PathOf(string name) => $"{path}/{name}";
    }

    /// <summary>Takes one of its shader's own pictures, or none.</summary>
    private Action<Handle<Picture>> PictureOf(string name) => picture =>
    {
        if (picture.IsNone) SurfacePictures.Remove(name);
        else SurfacePictures[name] = picture;
    };

    void IReadsOwnKeys.CopyOwn(object from)
    {
        var other = (Material)from;
        Transparency = other.Transparency;
        SurfaceValues.Clear();
        foreach (var (name, value) in other.SurfaceValues) SurfaceValues[name] = value;
        SurfacePictures.Clear();
        foreach (var (name, picture) in other.SurfacePictures) SurfacePictures[name] = picture;
    }

    /// <summary>Its new colour, picture or flags are written to the GPU before the next frame.</summary>
    public void Changed() => Revision++;

    /// <summary>Skin's mean free path in metres for red, green and blue (Christensen and Burley 2015, from Jensen et
    /// al.'s measured skin).</summary>
    public static readonly Vector3 SkinRadius = new(0.00367f, 0.00137f, 0.00068f);

    /// <summary>Whether its highlights are stretched along the mesh, or may be.</summary>
    internal bool NeedsTangents => Shading switch
    {
        Shading3D.Standard => Anisotropy != 0,
        var shading => shading != Shading3D.Unlit,
    };

    /// <summary>Whether it lets light through and bends it.</summary>
    internal bool Refracts => Shading switch
    {
        Shading3D.Standard => Transmission > 0,
        Shading3D.Openpbr => OpenPbrKept.TransmissionWeight > 0,
        _ => false,
    };

    /// <summary>Whether it is drawn after the solid surfaces, over the picture of them: blended, or letting light
    /// through and bending it.</summary>
    internal bool DrawnAfter => AlphaMode == AlphaMode3D.Blend || Refracts;

    internal MaterialLayout Layout => new(AlphaMode, Transparency, Cull, Refracts, NeedsTangents, Toon is not null, Toon is { Outlined: true }, Toon?.Part ?? default);

    internal MaterialHoles Holes => AlphaMode == AlphaMode3D.Mask ? new(AlphaCutoff, SoftEdges, Color.W, Picture, PictureOffset, PictureScale, PictureRotation) : default;
}

/// <summary>What a mesh is laid out by on the GPU for a material: which passes draw it, from which sides, and what it needs of the mesh. It is
/// laid out again when one of these changes.</summary>
internal readonly record struct MaterialLayout(AlphaMode3D Alpha, Transparency3D Transparency, Cull3D Cull, bool Refracts, bool Tangents, bool IsToon, bool Outlined, ToonPart3D Part)
{
    public bool DrawnAfter => Alpha == AlphaMode3D.Blend || Refracts;
    public bool Weighted => Alpha == AlphaMode3D.Blend && Transparency == Transparency3D.WeightedBlended;
    public bool ShowsFront => Cull != Cull3D.Front;
    public bool ShowsBack => Cull != Cull3D.Back;
    public bool IsFace => Part is ToonPart3D.Face or ToonPart3D.FaceDetail;

    /// <summary>What of it a mesh is laid out by for things that wear the material over the mesh's own: that it has holes or two sides, each of
    /// them says itself.</summary>
    public MaterialLayout Worn => new(Alpha == AlphaMode3D.Blend ? Alpha : AlphaMode3D.Opaque, Weighted ? Transparency : default, default, Refracts, Tangents, IsToon, Outlined,
        IsFace ? ToonPart3D.Face : default);
}

/// <summary>Where a cut-out surface has its holes: what is still casts another shadow when one of these changes.</summary>
internal readonly record struct MaterialHoles(float Cutoff, bool SoftEdges, float Alpha, Handle<Picture> Picture, Vector2 Offset, Vector2 Scale, float Rotation);
