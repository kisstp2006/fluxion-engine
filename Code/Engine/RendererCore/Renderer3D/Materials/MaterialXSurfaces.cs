// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer3D;

/// <summary>The kinds of surface a MaterialX document is read by, each input set where OpenPBR keeps it:
/// open_pbr_surface as it is; standard_surface by MaterialX's own translation of it
/// (<c>standard_surface_to_open_pbr_surface</c>); gltf_pbr and UsdPreviewSurface by what each of their inputs is in
/// OpenPBR's terms. Light is in nits throughout, as OpenPBR's emission luminance is.</summary>
internal static class MaterialXSurfaces
{
    /// <summary>Standard Surface turns its anisotropy in turns.</summary>
    private const float RadiansPerTurn = MathF.Tau;
    private const float MicrometresPerNanometre = 0.001f;
    /// <summary>MaterialX's translation of a sheen's roughness to a fuzz's, which it says was fitted by eye.</summary>
    private const float FuzzRoughnessPower = 0.4f;
    /// <summary>The IOR glTF's clear coat always has, as MaterialX's gltf_pbr draws it.</summary>
    private const float GltfCoatIor = 1.5f;
    /// <summary>What a UsdPreviewSurface's emissive colour is times: it is the light itself.</summary>
    private const float ColourAloneNits = 1;

    /// <summary>An input of a kind of surface: the name the document gives it; the OpenPBR input it sets, by the specification's name; and what the document's
    /// number is times. What it is where the document does not say stands with the node (<c>surfaces.fxs</c>).</summary>
    private sealed record Row(string Name, string Target, float Times = 1);

    private sealed record Kind(string Tag, Row[] Rows, Action<IReadOnlyDictionary<string, PlainValue>, MaterialXTranslation>? Finish = null);

    /// <summary>An OpenPBR input of the document's by its own name.</summary>
    private static Row Own(string name) => new(name, name);

    private static readonly Row[] OpenPbrRows =
    [
        Own("base_weight"),
        Own("base_color"),
        Own("base_diffuse_roughness"),
        Own("base_metalness"),
        Own("specular_weight"),
        Own("specular_color"),
        Own("specular_roughness"),
        Own("specular_ior"),
        Own("specular_roughness_anisotropy"),
        Own("transmission_weight"),
        Own("transmission_color"),
        Own("transmission_depth"),
        Own("transmission_scatter"),
        Own("transmission_scatter_anisotropy"),
        Own("transmission_dispersion_scale"),
        Own("transmission_dispersion_abbe_number"),
        Own("subsurface_weight"),
        Own("subsurface_color"),
        // The specification starts it at one scene unit, a metre here, which would blur a whole face: the node starts it at a millimetre.
        Own("subsurface_radius"),
        Own("subsurface_radius_scale"),
        Own("subsurface_scatter_anisotropy"),
        Own("fuzz_weight"),
        Own("fuzz_color"),
        Own("fuzz_roughness"),
        Own("coat_weight"),
        Own("coat_color"),
        Own("coat_roughness"),
        Own("coat_roughness_anisotropy"),
        Own("coat_ior"),
        Own("coat_darkening"),
        Own("thin_film_weight"),
        Own("thin_film_thickness"),
        Own("thin_film_ior"),
        Own("emission_luminance"),
        Own("emission_color"),
        Own("geometry_opacity"),
        Own("geometry_thin_walled"),
        Own("geometry_normal"),
        Own("geometry_coat_normal"),
        Own("geometry_tangent"),
        Own("geometry_coat_tangent"),
    ];

    /// <summary>By MaterialX's standard_surface_to_open_pbr_surface, input by input; what it works out from more than
    /// one is in <see cref="FinishStandard"/>.</summary>
    private static readonly Row[] StandardRows =
    [
        new("base", "base_weight"),
        new("base_color", "base_color"),
        new("diffuse_roughness", "base_diffuse_roughness"),
        new("metalness", "base_metalness"),
        new("specular", "specular_weight"),
        new("specular_color", "specular_color"),
        new("specular_roughness", "specular_roughness"),
        new("specular_IOR", "specular_ior"),
        new("specular_anisotropy", "specular_roughness_anisotropy"),
        new("specular_rotation", "geometry_tangent_rotation", RadiansPerTurn),
        new("transmission", "transmission_weight"),
        new("transmission_color", "transmission_color"),
        new("transmission_depth", "transmission_depth"),
        new("transmission_scatter", "transmission_scatter"),
        new("transmission_scatter_anisotropy", "transmission_scatter_anisotropy"),
        new("transmission_dispersion", "transmission_dispersion_scale"),
        new("subsurface", "subsurface_weight"),
        new("subsurface_color", "subsurface_color"),
        new("subsurface_radius", "subsurface_radius_scale"),
        // A length in scene units, as OpenPBR's radius is.
        new("subsurface_scale", "subsurface_radius"),
        new("subsurface_anisotropy", "subsurface_scatter_anisotropy"),
        new("sheen", "fuzz_weight"),
        new("sheen_color", "fuzz_color"),
        new("sheen_roughness", "fuzz_roughness"),
        new("coat", "coat_weight"),
        new("coat_color", "coat_color"),
        new("coat_roughness", "coat_roughness"),
        new("coat_anisotropy", "coat_roughness_anisotropy"),
        new("coat_IOR", "coat_ior"),
        // MaterialX's translation passes how much the coat roughens what is under it on as how much it darkens it,
        // though the two are not one thing; it is followed here as it is.
        new("coat_affect_roughness", "coat_darkening"),
        new("thin_film_thickness", "thin_film_thickness", MicrometresPerNanometre),
        new("thin_film_IOR", "thin_film_ior"),
        // An emission of one is a nit, as MaterialX's translation makes it the luminance.
        new("emission", "emission_luminance"),
        new("emission_color", "emission_color"),
        new("opacity", "geometry_opacity"),
        new("thin_walled", "geometry_thin_walled"),
        new("normal", "geometry_normal"),
        new("coat_normal", "geometry_coat_normal"),
        new("tangent", "geometry_tangent"),
    ];

    private static readonly Row[] GltfRows =
    [
        new("base_color", "base_color"),
        new("metallic", "base_metalness"),
        new("roughness", "specular_roughness"),
        new("normal", "geometry_normal"),
        new("occlusion", "occlusion"),
        new("transmission", "transmission_weight"),
        new("specular", "specular_weight"),
        new("specular_color", "specular_color"),
        new("ior", "specular_ior"),
        new("alpha", "geometry_opacity"),
        new("iridescence", "thin_film_weight"),
        new("iridescence_ior", "thin_film_ior"),
        new("iridescence_thickness", "thin_film_thickness", MicrometresPerNanometre),
        new("sheen_color", "fuzz_color"),
        new("sheen_roughness", "fuzz_roughness"),
        new("clearcoat", "coat_weight"),
        new("clearcoat_roughness", "coat_roughness"),
        new("clearcoat_normal", "geometry_coat_normal"),
        new("emissive", "emission_color"),
        // In nits, as an imported glTF model's emission is.
        new("emissive_strength", "emission_luminance"),
        new("attenuation_distance", "transmission_depth"),
        new("attenuation_color", "transmission_color"),
        new("anisotropy_strength", "specular_roughness_anisotropy"),
        new("anisotropy_rotation", "geometry_tangent_rotation"),
    ];

    private static readonly Row[] UsdRows =
    [
        new("diffuseColor", "base_color"),
        new("emissiveColor", "emission_color"),
        new("metallic", "base_metalness"),
        new("roughness", "specular_roughness"),
        new("clearcoat", "coat_weight"),
        new("clearcoatRoughness", "coat_roughness"),
        new("opacity", "geometry_opacity"),
        new("ior", "specular_ior"),
        new("normal", "geometry_normal"),
        new("occlusion", "occlusion"),
    ];

    private static readonly Kind[] Kinds =
    [
        new("open_pbr_surface", OpenPbrRows),
        new("standard_surface", StandardRows, FinishStandard),
        new("gltf_pbr", GltfRows, FinishGltf),
        new("UsdPreviewSurface", UsdRows, FinishUsd),
    ];

    /// <summary>The material that a surface is by its table; one that says nothing yet for a surface that has none, whose words are those of a material's
    /// file.</summary>
    /// <param name="notes">Told what has no place here.</param>
    public static Material Read(GraphMaterial material, WrittenMaterial written, Func<string, PictureUse, Handle<Picture>> pictures, List<string> notes)
    {
        if (Array.Find(Kinds, one => one.Tag == material.Surface?.Kind?.Name) is not { } kind) return new Material { Name = material.Name };
        var translation = new MaterialXTranslation(material.Name, pictures, notes);
        foreach (var row in kind.Rows)
            if (written.Plain.TryGetValue(row.Name, out var plain)) translation.Set(row.Target, plain, row.Times);
        kind.Finish?.Invoke(written.Plain, translation);
        return translation.Finished();
    }

    /// <summary>A number or a colour that an input is, where it is one and neither a picture nor worked out.</summary>
    private static Vector3? Number(IReadOnlyDictionary<string, PlainValue> said, string name) => said.TryGetValue(name, out var plain) && plain.Picture is null ? plain.Value.AsVector3() : null;

    /// <summary>What MaterialX's translation of a standard_surface works out from more than one input.</summary>
    private static void FinishStandard(IReadOnlyDictionary<string, PlainValue> said, MaterialXTranslation translation)
    {
        var (material, open) = (translation.Material, translation.Open);
        var (coat, metal) = (Number(said, "coat"), Number(said, "metalness"));
        // OpenPBR's specular weight scales the metal's reflectivity too, and Standard Surface's specular does not.
        if (metal?.X > 0) open.SpecularWeight = 1;
        if (Number(said, "specular_color") == Vector3.Zero) open.SpecularColor = Vector3.One;
        // Standard Surface tints what is under its coat by the coat's colour, as much as there is of the coat.
        if (coat is { } amount && Number(said, "coat_color") is { } tint) material.Color *= new Vector4(Vector3.Lerp(Vector3.One, tint, amount.X), 1);
        // MaterialX's translation leaves out a coat over metal, its tint being in the base colour already: how artists
        // make coloured metals in Standard Surface.
        if (coat?.X * metal?.X > 0) open.CoatWeight = 0;
        if (Number(said, "sheen_roughness") is { } sheen) open.FuzzRoughness = MathF.Pow(sheen.X, FuzzRoughnessPower);
        open.ThinFilmWeight = Number(said, "thin_film_thickness")?.X == 0 ? 0 : 1;
    }

    private static void FinishGltf(IReadOnlyDictionary<string, PlainValue> said, MaterialXTranslation translation)
    {
        translation.Open.FuzzWeight = Number(said, "sheen_color") == Vector3.Zero ? 0 : 1;
        translation.Open.CoatIor = GltfCoatIor;
    }

    private static void FinishUsd(IReadOnlyDictionary<string, PlainValue> said, MaterialXTranslation translation)
    {
        translation.EmissionLuminance = ColourAloneNits;
        // MaterialX's UsdPreviewSurface reflects off its clear coat by the surface's own IOR.
        translation.Open.CoatIor = translation.Material.Ior;
    }
}

/// <summary>A material being made from what a surface's inputs came to: each set where OpenPBR keeps it, each picture
/// loaded for the use it has, and the first picture's placing kept for all of them, a picture placed otherwise being
/// said.</summary>
internal sealed class MaterialXTranslation
{
    private readonly Func<string, PictureUse, Handle<Picture>> _pictures;
    private readonly List<string> _notes;
    private (Vector2 Tiling, Vector2 Offset)? _placed;

    public MaterialXTranslation(string name, Func<string, PictureUse, Handle<Picture>> pictures, List<string> notes)
    {
        (_pictures, _notes) = (pictures, notes);
        Open = new OpenPbrSurface();
        Material = new Material { Name = name, OpenPbr = Open };
    }

    public Material Material { get; }
    public OpenPbrSurface Open { get; }
    /// <summary>The emission's colour, linear, and its luminance in nits: the material's emission once both are read.</summary>
    public Vector3 EmissionColour { get; set; } = Vector3.One;
    public float EmissionLuminance { get; set; }

    /// <summary>The material, its emission worked out.</summary>
    public Material Finished()
    {
        (Material.EmissionColor, Material.EmissionLuminance) = (EmissionColour, EmissionLuminance);
        return Material;
    }

    /// <summary>The OpenPBR input <paramref name="target"/>, by the specification's name, set to what a source came
    /// to, its number times <paramref name="times"/>.</summary>
    public void Set(string target, PlainValue source, float times)
    {
        var (material, open) = (Material, Open);
        var value = source.Value.X * times;
        var colour = source.Value.AsVector3();
        var pictured = source.Picture is not null;
        switch (target)
        {
            case "base_weight": open.BaseWeight = value; NumberMap(OpenPbrInput.BaseWeight, source); break;
            case "base_color":
                material.Color = new Vector4(colour, material.Color.W);
                material.Picture = ColourPicture(source);
                break;
            case "base_diffuse_roughness": open.BaseDiffuseRoughness = value; NumberMap(OpenPbrInput.BaseDiffuseRoughness, source); break;
            case "base_metalness": material.Metallic = value; NumberMap(OpenPbrInput.BaseMetalness, source); break;
            case "specular_weight": open.SpecularWeight = value; NumberMap(OpenPbrInput.SpecularWeight, source); break;
            case "specular_color": open.SpecularColor = colour; ColourMap(OpenPbrInput.SpecularColor, source); break;
            case "specular_roughness": material.Roughness = value; NumberMap(OpenPbrInput.SpecularRoughness, source); break;
            case "specular_ior":
                material.Ior = value;
                if (pictured) _notes.Add("Textures are not supported for the IOR.");
                break;
            case "specular_roughness_anisotropy":
                open.SpecularRoughnessAnisotropy = value;
                NumberMap(OpenPbrInput.SpecularRoughnessAnisotropy, source);
                break;
            case "transmission_weight": open.TransmissionWeight = value; NumberMap(OpenPbrInput.TransmissionWeight, source); break;
            case "transmission_color": open.TransmissionColor = colour; ColourMap(OpenPbrInput.TransmissionColor, source); break;
            case "transmission_depth": open.TransmissionDepth = value; Unpictured(source, target); break;
            case "transmission_scatter": open.TransmissionScatter = colour; Unpictured(source, target); break;
            case "transmission_scatter_anisotropy": open.TransmissionScatterAnisotropy = value; Unpictured(source, target); break;
            case "transmission_dispersion_scale": open.TransmissionDispersionScale = value; Unpictured(source, target); break;
            case "transmission_dispersion_abbe_number": open.TransmissionDispersionAbbeNumber = value; Unpictured(source, target); break;
            case "subsurface_weight": open.SubsurfaceWeight = value; NumberMap(OpenPbrInput.SubsurfaceWeight, source); break;
            case "subsurface_color": open.SubsurfaceColor = colour; ColourMap(OpenPbrInput.SubsurfaceColor, source); break;
            case "subsurface_radius": open.SubsurfaceRadius = value; NumberMap(OpenPbrInput.SubsurfaceRadius, source); break;
            case "subsurface_radius_scale": open.SubsurfaceRadiusScale = colour; Unpictured(source, target); break;
            case "subsurface_scatter_anisotropy": open.SubsurfaceScatterAnisotropy = value; Unpictured(source, target); break;
            case "fuzz_weight": open.FuzzWeight = value; NumberMap(OpenPbrInput.FuzzWeight, source); break;
            case "fuzz_color": open.FuzzColor = colour; ColourMap(OpenPbrInput.FuzzColor, source); break;
            case "fuzz_roughness": open.FuzzRoughness = value; NumberMap(OpenPbrInput.FuzzRoughness, source); break;
            case "coat_weight": open.CoatWeight = value; NumberMap(OpenPbrInput.CoatWeight, source); break;
            case "coat_color": open.CoatColor = colour; ColourMap(OpenPbrInput.CoatColor, source); break;
            case "coat_roughness": open.CoatRoughness = value; NumberMap(OpenPbrInput.CoatRoughness, source); break;
            case "coat_roughness_anisotropy": open.CoatRoughnessAnisotropy = value; NumberMap(OpenPbrInput.CoatRoughnessAnisotropy, source); break;
            case "coat_ior": open.CoatIor = value; Unpictured(source, target); break;
            case "coat_darkening": open.CoatDarkening = value; NumberMap(OpenPbrInput.CoatDarkening, source); break;
            case "thin_film_weight": open.ThinFilmWeight = value; NumberMap(OpenPbrInput.ThinFilmWeight, source); break;
            case "thin_film_thickness": open.ThinFilmThickness = value; NumberMap(OpenPbrInput.ThinFilmThickness, source); break;
            case "thin_film_ior": open.ThinFilmIor = value; Unpictured(source, target); break;
            case "emission_luminance": EmissionLuminance = value; Unpictured(source, target); break;
            case "emission_color":
                EmissionColour = colour;
                material.EmissionPicture = ColourPicture(source);
                break;
            case "geometry_opacity":
                material.Color = material.Color with { W = value };
                NumberMap(OpenPbrInput.GeometryOpacity, source);
                if (value < 1 || pictured) material.AlphaMode = AlphaMode3D.Blend;
                break;
            case "geometry_thin_walled": open.GeometryThinWalled = value != 0; break;
            case "geometry_tangent_rotation": open.GeometryTangentRotation = value; Unpictured(source, target); break;
            case "geometry_normal":
                if (!pictured) break;
                material.NormalPicture = Load(source, PictureUse.Normal);
                material.NormalScale = source.NormalScale;
                break;
            case "geometry_coat_normal":
                if (pictured) open[OpenPbrInput.GeometryCoatNormal] = new OpenPbrMap(Load(source, PictureUse.Normal));
                break;
            case "geometry_tangent":
                if (pictured) open[OpenPbrInput.GeometryTangent] = new OpenPbrMap(Load(source, PictureUse.Data));
                break;
            case "geometry_coat_tangent":
                if (pictured) open[OpenPbrInput.GeometryCoatTangent] = new OpenPbrMap(Load(source, PictureUse.Data));
                break;
            case "occlusion":
                if (pictured) material.OcclusionPicture = Load(source, PictureUse.Data);
                break;
            default:
                _notes.Add($"'{target}' is not supported.");
                break;
        }
    }

    /// <summary>A number's picture, read from the channel the source says, or its first.</summary>
    private void NumberMap(OpenPbrInput input, PlainValue source)
    {
        if (source.Picture is not null) Open[input] = new OpenPbrMap(Load(source, PictureUse.Data), (PictureChannel)(source.Channel ?? 0));
    }

    private void ColourMap(OpenPbrInput input, PlainValue source)
    {
        if (source.Picture is not null) Open[input] = new OpenPbrMap(ColourPicture(source));
    }

    private Handle<Picture> ColourPicture(PlainValue source) => source.Picture is null ? default : Load(source, PictureUse.Colour);

    /// <summary>An input the renderer has no picture for: a picture given it is told of.</summary>
    private void Unpictured(PlainValue source, string target)
    {
        if (source.Picture is not null) _notes.Add($"Textures are not supported for '{target}'.");
    }

    /// <summary>The source's picture as the caller keeps it for <paramref name="use"/>: one not there is told of. The
    /// first picture placed on the surface places them all.</summary>
    private Handle<Picture> Load(PlainValue source, PictureUse use)
    {
        var path = source.Picture!;
        var picture = _pictures(path, use);
        if (picture.IsNone) _notes.Add($"Texture '{path}' does not exist.");
        if (source.Tiling is null && source.Offset is null) return picture;
        var placing = (Tiling: source.Tiling ?? Vector2.One, Offset: source.Offset ?? Vector2.Zero);
        if (_placed is not { } placed)
        {
            _placed = placing;
            (Material.PictureScale, Material.PictureOffset) = placing;
        }
        else if (placed != placing) _notes.Add($"Texture '{path}' has a different UV placement than the material's first texture. The placement of the first texture is used.");
        return picture;
    }
}
