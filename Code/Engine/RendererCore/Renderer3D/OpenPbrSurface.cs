// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>Which of a picture's channels a number is read from.</summary>
public enum PictureChannel : byte { Red, Green, Blue, Alpha }

/// <summary>An OpenPBR input that a picture can be laid on, each number times its picture across the surface: in the
/// order the material table keeps them.</summary>
public enum OpenPbrInput : byte
{
    BaseWeight,
    BaseMetalness,
    BaseDiffuseRoughness,
    SpecularWeight,
    SpecularRoughness,
    SpecularRoughnessAnisotropy,
    TransmissionWeight,
    SubsurfaceWeight,
    SubsurfaceRadius,
    CoatWeight,
    CoatRoughness,
    CoatRoughnessAnisotropy,
    CoatDarkening,
    FuzzWeight,
    FuzzRoughness,
    ThinFilmWeight,
    ThinFilmThickness,
    GeometryOpacity,
    /// <summary>The colours after the numbers: read as colours, through sRGB's curve.</summary>
    SpecularColor,
    TransmissionColor,
    SubsurfaceColor,
    CoatColor,
    FuzzColor,
    /// <summary>The coat's own normal map, and the ways the gloss and the coat are drawn out along, in red and green
    /// as a normal map's are.</summary>
    GeometryCoatNormal,
    GeometryTangent,
    GeometryCoatTangent,
}

/// <summary>A picture an OpenPBR number is times, and the channel it is read from.</summary>
public readonly record struct OpenPbrMap(Handle<Picture> Picture, PictureChannel Channel = PictureChannel.Red)
{
    public bool IsNone => Picture.IsNone;
}

/// <summary>OpenPBR Surface 1.1's layers past what every material has, by the specification's names. The slabs are
/// layered as it says: the fuzz over the coat over the substrate, which is the metal or the dielectric, whose light is
/// let through, scattered under the surface or scattered off it. Diffuse is EON, metal F82-tint, the gloss and the
/// coat GGX, the fuzz Zeltner's microfibres and the thin film Belcour and Barla's. A colour here is linear.</summary>
public sealed class OpenPbrSurface
{
    /// <summary>How many inputs can have a picture.</summary>
    public const int MapCount = (int)OpenPbrInput.GeometryCoatTangent + 1;

    /// <summary>Times the base colour: the diffuse's albedo and the metal's reflectivity.</summary>
    public float BaseWeight { get; set; } = 1;
    /// <summary>How rough the diffuse is: nought is Lambertian, more is flatter, as chalk and the moon are.</summary>
    public float BaseDiffuseRoughness { get; set; }
    /// <summary>Times what the dielectric's Fresnel gives by its IOR, and the metal's reflectivity.</summary>
    public float SpecularWeight { get; set; } = 1;
    /// <summary>Tints what the dielectric mirrors, and the metal's edge.</summary>
    public Vector3 SpecularColor { get; set; } = Vector3.One;
    /// <summary>How much the gloss is drawn out along the tangent.</summary>
    public float SpecularRoughnessAnisotropy { get; set; }

    /// <summary>How much of the dielectric lets light through rather than scattering it.</summary>
    public float TransmissionWeight { get; set; }
    /// <summary>The colour light takes going through: at <see cref="TransmissionDepth"/> when it is more than nought,
    /// at the surface otherwise.</summary>
    public Vector3 TransmissionColor { get; set; } = Vector3.One;
    /// <summary>How deep, in metres, the transmission colour is reached.</summary>
    public float TransmissionDepth { get; set; }
    /// <summary>The colour of what scatters inside the medium, at the transmission depth.</summary>
    public Vector3 TransmissionScatter { get; set; }
    public float TransmissionScatterAnisotropy { get; set; }
    /// <summary>How much it splits light into colours going through, by its Abbe number.</summary>
    public float TransmissionDispersionScale { get; set; }
    public float TransmissionDispersionAbbeNumber { get; set; } = 20;

    /// <summary>How much of the dielectric scatters light under its surface, and the colour that comes out.</summary>
    public float SubsurfaceWeight { get; set; }
    public Vector3 SubsurfaceColor { get; set; } = new(0.8f);
    /// <summary>How far light scatters under the surface, in metres, times <see cref="SubsurfaceRadiusScale"/> for
    /// red, green and blue.</summary>
    public float SubsurfaceRadius { get; set; } = 0.001f;
    public Vector3 SubsurfaceRadiusScale { get; set; } = new(1, 0.5f, 0.25f);
    public float SubsurfaceScatterAnisotropy { get; set; }

    /// <summary>How much of the surface a clear coat covers, its colour (what passes through it straight on), its
    /// roughness, anisotropy and IOR, and how much light bouncing inside it darkens what is under it.</summary>
    public float CoatWeight { get; set; }
    public Vector3 CoatColor { get; set; } = Vector3.One;
    public float CoatRoughness { get; set; }
    public float CoatRoughnessAnisotropy { get; set; }
    public float CoatIor { get; set; } = 1.6f;
    public float CoatDarkening { get; set; } = 1;

    /// <summary>How much of the surface fine hairs cover (cloth, peach skin), the colour they throw back and their
    /// roughness.</summary>
    public float FuzzWeight { get; set; }
    public Vector3 FuzzColor { get; set; } = Vector3.One;
    public float FuzzRoughness { get; set; } = 0.5f;

    /// <summary>How much of the surface a thin film covers (oil, soap, tempered steel), its thickness in micrometres
    /// and its IOR.</summary>
    public float ThinFilmWeight { get; set; }
    public float ThinFilmThickness { get; set; } = 0.5f;
    public float ThinFilmIor { get; set; } = 1.4f;

    /// <summary>A sheet with no inside: both its sides look alike, and what it lets through does not bend.</summary>
    public bool GeometryThinWalled { get; set; }
    /// <summary>How far, in radians, the way anisotropy goes is turned from the surface's tangent.</summary>
    public float GeometryTangentRotation { get; set; }

    /// <summary>The picture each input is times, by <see cref="OpenPbrInput"/>; none where it has none.</summary>
    public OpenPbrMap[] Maps { get; } = new OpenPbrMap[MapCount];

    public OpenPbrMap this[OpenPbrInput input]
    {
        get => Maps[(int)input];
        set => Maps[(int)input] = value;
    }

    /// <summary>The OpenPBR surface a glTF material with its extensions is: its clear coat, sheen, iridescence and
    /// anisotropy as the coat, the fuzz, the thin film and the gloss's anisotropy (KHR_materials_specular's weight
    /// moves the IOR instead, as it moves only what is not metal).</summary>
    public static OpenPbrSurface Of(Material material) => new()
    {
        CoatWeight = material.Clearcoat, CoatRoughness = material.ClearcoatRoughness, CoatIor = 1.5f,
        FuzzWeight = material.SheenColor == Vector3.Zero ? 0 : 1, FuzzColor = material.SheenColor, FuzzRoughness = material.SheenRoughness,
        ThinFilmWeight = material.Iridescence, ThinFilmIor = material.IridescenceIor,
        ThinFilmThickness = material.IridescenceThicknessMaximum * 0.001f,
        SpecularRoughnessAnisotropy = MathF.Abs(material.Anisotropy),
        GeometryTangentRotation = material.AnisotropyRotation + (material.Anisotropy < 0 ? MathF.PI / 2 : 0),
        TransmissionWeight = material.Transmission, TransmissionColor = material.AttenuationColor,
        TransmissionDepth = material.AttenuationDistance, SubsurfaceWeight = material.Subsurface,
    };
}
