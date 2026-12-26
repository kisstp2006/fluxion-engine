// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;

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
/// coat GGX, the fuzz Zeltner's microfibres and the thin film Belcour and Barla's. A colour here is linear. In a file each input has its
/// picture beside it, <c>"coat_weight_texture": { "picture": "uid://…", "channel": "alpha" }</c>.</summary>
[AssetGroup]
public sealed class OpenPbrSurface : IReadsOwnKeys
{
    private const string BaseSection = "Base", GlossSection = "Gloss", ThroughSection = "Through", UnderSection = "Under the skin", CoatSection = "Coat", FuzzSection = "Fuzz",
        FilmSection = "Thin film", GeometrySection = "Geometry";

    /// <summary>How many inputs can have a picture.</summary>
    public const int MapCount = (int)OpenPbrInput.GeometryCoatTangent + 1;

    /// <summary>Times the base colour: the diffuse's albedo and the metal's reflectivity.</summary>
    [Category(BaseSection), Range(0, 1)] public float BaseWeight { get; set; } = 1;
    /// <summary>How rough the diffuse is: nought is Lambertian, more is flatter, as chalk and the moon are.</summary>
    [Category(BaseSection), Range(0, 1)] public float BaseDiffuseRoughness { get; set; }
    /// <summary>Times what the dielectric's Fresnel gives by its IOR, and the metal's reflectivity.</summary>
    [Category(GlossSection), Range(0, 1)] public float SpecularWeight { get; set; } = 1;
    /// <summary>Tints what the dielectric mirrors, and the metal's edge.</summary>
    [Category(GlossSection), LinearColor] public Vector3 SpecularColor { get; set; } = Vector3.One;
    /// <summary>How much the gloss is drawn out along the tangent.</summary>
    [Category(GlossSection), Range(0, 1)] public float SpecularRoughnessAnisotropy { get; set; }

    /// <summary>How much of the dielectric lets light through rather than scattering it.</summary>
    [Category(ThroughSection), Range(0, 1)] public float TransmissionWeight { get; set; }
    /// <summary>The colour light takes going through: at <see cref="TransmissionDepth"/> when it is more than nought,
    /// at the surface otherwise.</summary>
    [Category(ThroughSection), LinearColor] public Vector3 TransmissionColor { get; set; } = Vector3.One;
    /// <summary>How deep, in metres, the transmission colour is reached.</summary>
    [Category(ThroughSection), Usual(0, 1, IsCurved = true), Unit("m")] public float TransmissionDepth { get; set; }
    /// <summary>The colour of what scatters inside the medium, at the transmission depth.</summary>
    [Category(ThroughSection), LinearColor] public Vector3 TransmissionScatter { get; set; }
    /// <summary>Whether light scattered inside goes on forward, one, or back, minus one.</summary>
    [Category(ThroughSection), Range(-1, 1)] public float TransmissionScatterAnisotropy { get; set; }
    /// <summary>How much it splits light into colours going through, by its Abbe number.</summary>
    [Category(ThroughSection), Range(0, 1)] public float TransmissionDispersionScale { get; set; }
    /// <summary>The less it is, the more colours: 20 for the strongest glass, 60 for window glass.</summary>
    [Category(ThroughSection), Usual(9, 91)] public float TransmissionDispersionAbbeNumber { get; set; } = 20;

    /// <summary>How much of the dielectric scatters light under its surface.</summary>
    [Category(UnderSection), Range(0, 1)] public float SubsurfaceWeight { get; set; }
    /// <summary>The colour of the light that comes out.</summary>
    [Category(UnderSection), LinearColor] public Vector3 SubsurfaceColor { get; set; } = new(0.8f);
    /// <summary>How far light scatters under the surface, in metres, times <see cref="SubsurfaceRadiusScale"/> for
    /// red, green and blue.</summary>
    [Category(UnderSection), Usual(0, 0.1, IsCurved = true), Unit("m")] public float SubsurfaceRadius { get; set; } = 0.001f;
    /// <summary>How much further each of red, green and blue goes: red the furthest in skin.</summary>
    [Category(UnderSection)] public Vector3 SubsurfaceRadiusScale { get; set; } = new(1, 0.5f, 0.25f);
    /// <summary>Whether light under the surface goes on forward, one, or back, minus one.</summary>
    [Category(UnderSection), Range(-1, 1)] public float SubsurfaceScatterAnisotropy { get; set; }

    /// <summary>How much of the surface a clear coat covers.</summary>
    [Category(CoatSection), Range(0, 1)] public float CoatWeight { get; set; }
    /// <summary>What passes through the coat straight on.</summary>
    [Category(CoatSection), LinearColor] public Vector3 CoatColor { get; set; } = Vector3.One;
    /// <summary>How rough the coat is: nought is a mirror.</summary>
    [Category(CoatSection), Range(0, 1)] public float CoatRoughness { get; set; }
    /// <summary>How much the coat's gloss is drawn out along the tangent.</summary>
    [Category(CoatSection), Range(0, 1)] public float CoatRoughnessAnisotropy { get; set; }
    /// <summary>How much light bends going into the coat, and how much of it the coat mirrors.</summary>
    [Category(CoatSection), Usual(1, 2.5)] public float CoatIor { get; set; } = 1.6f;
    /// <summary>How much light bouncing inside the coat darkens what is under it.</summary>
    [Category(CoatSection), Range(0, 1)] public float CoatDarkening { get; set; } = 1;

    /// <summary>How much of the surface fine hairs cover (cloth, peach skin).</summary>
    [Category(FuzzSection), Range(0, 1)] public float FuzzWeight { get; set; }
    /// <summary>The colour the hairs throw back.</summary>
    [Category(FuzzSection), LinearColor] public Vector3 FuzzColor { get; set; } = Vector3.One;
    /// <summary>How far the hairs' gloss spreads: nought only at the very edge.</summary>
    [Category(FuzzSection), Range(0, 1)] public float FuzzRoughness { get; set; } = 0.5f;

    /// <summary>How much of the surface a thin film covers (oil, soap, tempered steel).</summary>
    [Category(FilmSection), Range(0, 1)] public float ThinFilmWeight { get; set; }
    /// <summary>How thick the film is, which says its colours.</summary>
    [Category(FilmSection), Usual(0, 1.2), Unit("µm")] public float ThinFilmThickness { get; set; } = 0.5f;
    /// <summary>How much light bends going into the film.</summary>
    [Category(FilmSection), Usual(1, 2.5)] public float ThinFilmIor { get; set; } = 1.4f;

    /// <summary>A sheet with no inside: both its sides look alike, and what it lets through does not bend.</summary>
    [Category(GeometrySection)] public bool GeometryThinWalled { get; set; }
    /// <summary>How far, in radians, the way anisotropy goes is turned from the surface's tangent.</summary>
    [Category(GeometrySection), Usual(0, Math.PI), Unit("°")] public float GeometryTangentRotation { get; set; }

    /// <summary>The picture each input is times, by <see cref="OpenPbrInput"/>; none where it has none.</summary>
    public OpenPbrMap[] Maps { get; } = new OpenPbrMap[MapCount];

    /// <summary>What a file says of a picture beside its name.</summary>
    private const string ChannelKey = Material.ChannelKey, PictureKey = "picture";

    /// <summary>The keys of the pictures, in the order of <see cref="OpenPbrInput"/>.</summary>
    private static readonly AssetField[] MapFields = [.. Enum.GetValues<OpenPbrInput>().Select(FieldOf)];

    private static AssetField FieldOf(OpenPbrInput input)
    {
        var name = input.ToString();
        var use = input >= OpenPbrInput.GeometryCoatNormal ? PictureUse.Normal : input >= OpenPbrInput.SpecularColor ? PictureUse.Colour : PictureUse.Data;
        // Those numbers are the material's own.
        var isElsewhere = input is OpenPbrInput.BaseMetalness or OpenPbrInput.SpecularRoughness or OpenPbrInput.GeometryOpacity or >= OpenPbrInput.GeometryCoatNormal;
        Attribute[] hints = [new UsedAsAttribute(use), new CategoryAttribute(SectionOf(name)), .. isElsewhere ? [] : (ReadOnlySpan<Attribute>)[new MultipliesAttribute(name)]];
        var field = new AssetField(JsonNamingPolicy.SnakeCaseLower.ConvertName(name) + "_texture", name + "Picture", typeof(Handle<Picture>), new FieldHints(WhatIs(input, name), hints));
        return use != PictureUse.Data ? field
            : field with { Fields = [new(ChannelKey, name + "Channel", typeof(PictureChannel), new FieldHints("Which of the picture's channels the number is read from."))] };
    }

    private static string WhatIs(OpenPbrInput input, string name) => input switch
    {
        OpenPbrInput.GeometryCoatNormal => "How the coat leans at each place, its up in green: it is smooth without one, whatever is under it.",
        OpenPbrInput.GeometryTangent => "Which way the gloss is drawn out at each place, in red and green.",
        OpenPbrInput.GeometryCoatTangent => "Which way the coat's gloss is drawn out at each place, in red and green.",
        _ => $"Times {JsonNamingPolicy.SnakeCaseLower.ConvertName(name)} across the surface.",
    };

    /// <summary>An input's section, by the word of the specification it begins with.</summary>
    private static string SectionOf(string input) =>
        input.StartsWith("Specular", StringComparison.Ordinal) ? GlossSection
        : input.StartsWith("Transmission", StringComparison.Ordinal) ? ThroughSection
        : input.StartsWith("Subsurface", StringComparison.Ordinal) ? UnderSection
        : input.StartsWith("ThinFilm", StringComparison.Ordinal) ? FilmSection
        : new[] { BaseSection, CoatSection, FuzzSection, GeometrySection }.First(section => input.StartsWith(section, StringComparison.Ordinal));

    static IReadOnlyList<AssetField> IReadsOwnKeys.OwnFields => MapFields;

    bool IReadsOwnKeys.TryRead(string key, JsonElement value, string path, AssetFieldsReader reader)
    {
        var input = Array.FindIndex(MapFields, field => field.Key == key);
        if (input < 0) return false;
        var channel = PictureChannel.Red;
        if (!AssetFieldsReader.TrySplit(value, PictureKey, ChannelKey, out var picture, out var said) || MapFields[input].Fields.Count == 0 && said is not null) reader.PassedOver(path, value);
        else
        {
            if (said is { } named && !(named.ValueKind == JsonValueKind.String && Enum.TryParse(named.GetString(), ignoreCase: true, out channel) && Enum.IsDefined(channel)))
                reader.PassedOver($"{path}/{ChannelKey}", named);
            reader.Take<Picture>(path, picture, made => Maps[input] = new OpenPbrMap(made, channel));
        }
        return true;
    }

    void IReadsOwnKeys.WriteOwn(Utf8JsonWriter writer, AssetNames names)
    {
        for (var input = 0; input < MapFields.Length; input++)
        {
            var (key, map) = (MapFields[input].Key, Maps[input]);
            var name = names.NameOf(map.Picture);
            if (name is null || map.Channel == PictureChannel.Red || MapFields[input].Fields.Count == 0) writer.WriteString(key, name);
            else
            {
                writer.WriteStartObject(key);
                writer.WriteString(PictureKey, name);
                writer.WriteString(ChannelKey, JsonNamingPolicy.SnakeCaseLower.ConvertName(map.Channel.ToString()));
                writer.WriteEndObject();
            }
        }
    }

    void IReadsOwnKeys.CopyOwn(object from) => ((OpenPbrSurface)from).Maps.CopyTo(Maps, 0);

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
