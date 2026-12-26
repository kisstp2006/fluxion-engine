// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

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

    /// <summary>An input of a kind of surface: the name the document gives it; the OpenPBR input it sets, by the
    /// specification's name; what it is where the document does not say (none: the renderer's own is kept); what the
    /// document's number is times; and whether it is a colour, read in the document's colour space.</summary>
    private sealed record Row(string Name, string Target, string? Default, float Times = 1, bool Colour = false);

    private sealed record Kind(string Tag, Row[] Rows, Action<Said, MaterialXTranslation>? Finish = null);

    /// <summary>What each of a kind's inputs came to, for what is worked out from more than one.</summary>
    private readonly struct Said(Row[] rows, MaterialXSource[] sources)
    {
        public MaterialXSource Of(string name)
        {
            for (var at = 0; at < rows.Length; at++)
                if (rows[at].Name == name) return sources[at];
            return new MaterialXSource();
        }
    }

    /// <summary>An OpenPBR input of the document's by its own name.</summary>
    private static Row Own(string name, string? unsaid, bool colour = false) => new(name, name, unsaid, Colour: colour);

    private static readonly Row[] OpenPbrRows =
    [
        Own("base_weight", "1"),
        Own("base_color", "0.8, 0.8, 0.8", colour: true),
        Own("base_diffuse_roughness", "0"),
        Own("base_metalness", "0"),
        Own("specular_weight", "1"),
        Own("specular_color", "1, 1, 1", colour: true),
        Own("specular_roughness", "0.3"),
        Own("specular_ior", "1.5"),
        Own("specular_roughness_anisotropy", "0"),
        Own("transmission_weight", "0"),
        Own("transmission_color", "1, 1, 1", colour: true),
        Own("transmission_depth", "0"),
        Own("transmission_scatter", "0, 0, 0", colour: true),
        Own("transmission_scatter_anisotropy", "0"),
        Own("transmission_dispersion_scale", "0"),
        Own("transmission_dispersion_abbe_number", "20"),
        Own("subsurface_weight", "0"),
        Own("subsurface_color", "0.8, 0.8, 0.8", colour: true),
        // The specification starts it at one scene unit, a metre here, which would blur a whole face: where the document
        // says nothing of it, the renderer's own millimetre is kept.
        Own("subsurface_radius", null),
        Own("subsurface_radius_scale", "1, 0.5, 0.25", colour: true),
        Own("subsurface_scatter_anisotropy", "0"),
        Own("fuzz_weight", "0"),
        Own("fuzz_color", "1, 1, 1", colour: true),
        Own("fuzz_roughness", "0.5"),
        Own("coat_weight", "0"),
        Own("coat_color", "1, 1, 1", colour: true),
        Own("coat_roughness", "0"),
        Own("coat_roughness_anisotropy", "0"),
        Own("coat_ior", "1.6"),
        Own("coat_darkening", "1"),
        Own("thin_film_weight", "0"),
        Own("thin_film_thickness", "0.5"),
        Own("thin_film_ior", "1.4"),
        Own("emission_luminance", "0"),
        Own("emission_color", "1, 1, 1", colour: true),
        Own("geometry_opacity", "1"),
        Own("geometry_thin_walled", "false"),
        Own("geometry_normal", null),
        Own("geometry_coat_normal", null),
        Own("geometry_tangent", null),
        Own("geometry_coat_tangent", null),
    ];

    /// <summary>By MaterialX's standard_surface_to_open_pbr_surface, input by input; what it works out from more than
    /// one is in <see cref="FinishStandard"/>.</summary>
    private static readonly Row[] StandardRows =
    [
        new("base", "base_weight", "1"),
        new("base_color", "base_color", "0.8, 0.8, 0.8", Colour: true),
        new("diffuse_roughness", "base_diffuse_roughness", "0"),
        new("metalness", "base_metalness", "0"),
        new("specular", "specular_weight", "1"),
        new("specular_color", "specular_color", "1, 1, 1", Colour: true),
        new("specular_roughness", "specular_roughness", "0.2"),
        new("specular_IOR", "specular_ior", "1.5"),
        new("specular_anisotropy", "specular_roughness_anisotropy", "0"),
        new("specular_rotation", "geometry_tangent_rotation", "0", RadiansPerTurn),
        new("transmission", "transmission_weight", "0"),
        new("transmission_color", "transmission_color", "1, 1, 1", Colour: true),
        new("transmission_depth", "transmission_depth", "0"),
        new("transmission_scatter", "transmission_scatter", "0, 0, 0", Colour: true),
        new("transmission_scatter_anisotropy", "transmission_scatter_anisotropy", "0"),
        new("transmission_dispersion", "transmission_dispersion_scale", "0"),
        new("subsurface", "subsurface_weight", "0"),
        new("subsurface_color", "subsurface_color", "1, 1, 1", Colour: true),
        new("subsurface_radius", "subsurface_radius_scale", "1, 1, 1", Colour: true),
        // A length in scene units, as OpenPBR's radius is: where the document says nothing of it, the renderer's own is
        // kept.
        new("subsurface_scale", "subsurface_radius", null),
        new("subsurface_anisotropy", "subsurface_scatter_anisotropy", "0"),
        new("sheen", "fuzz_weight", "0"),
        new("sheen_color", "fuzz_color", "1, 1, 1", Colour: true),
        new("sheen_roughness", "fuzz_roughness", "0.3"),
        new("coat", "coat_weight", "0"),
        new("coat_color", "coat_color", "1, 1, 1", Colour: true),
        new("coat_roughness", "coat_roughness", "0.1"),
        new("coat_anisotropy", "coat_roughness_anisotropy", "0"),
        new("coat_IOR", "coat_ior", "1.5"),
        // MaterialX's translation passes how much the coat roughens what is under it on as how much it darkens it,
        // though the two are not one thing; it is followed here as it is.
        new("coat_affect_roughness", "coat_darkening", "0"),
        new("thin_film_thickness", "thin_film_thickness", "0", MicrometresPerNanometre),
        new("thin_film_IOR", "thin_film_ior", "1.5"),
        // An emission of one is a nit, as MaterialX's translation makes it the luminance.
        new("emission", "emission_luminance", "0"),
        new("emission_color", "emission_color", "1, 1, 1", Colour: true),
        new("opacity", "geometry_opacity", "1"),
        new("thin_walled", "geometry_thin_walled", "false"),
        new("normal", "geometry_normal", null),
        new("coat_normal", "geometry_coat_normal", null),
        new("tangent", "geometry_tangent", null),
    ];

    private static readonly Row[] GltfRows =
    [
        new("base_color", "base_color", "1, 1, 1", Colour: true),
        new("metallic", "base_metalness", "1"),
        new("roughness", "specular_roughness", "1"),
        new("normal", "geometry_normal", null),
        new("occlusion", "occlusion", null),
        new("transmission", "transmission_weight", "0"),
        new("specular", "specular_weight", "1"),
        new("specular_color", "specular_color", "1, 1, 1", Colour: true),
        new("ior", "specular_ior", "1.5"),
        new("alpha", "geometry_opacity", "1"),
        new("iridescence", "thin_film_weight", "0"),
        new("iridescence_ior", "thin_film_ior", "1.3"),
        new("iridescence_thickness", "thin_film_thickness", "100", MicrometresPerNanometre),
        new("sheen_color", "fuzz_color", "0, 0, 0", Colour: true),
        new("sheen_roughness", "fuzz_roughness", "0"),
        new("clearcoat", "coat_weight", "0"),
        new("clearcoat_roughness", "coat_roughness", "0"),
        new("clearcoat_normal", "geometry_coat_normal", null),
        new("emissive", "emission_color", "0, 0, 0", Colour: true),
        // In nits, as an imported glTF model's emission is.
        new("emissive_strength", "emission_luminance", "1"),
        new("attenuation_distance", "transmission_depth", "0"),
        new("attenuation_color", "transmission_color", "1, 1, 1", Colour: true),
        new("anisotropy_strength", "specular_roughness_anisotropy", "0"),
        new("anisotropy_rotation", "geometry_tangent_rotation", "0"),
    ];

    private static readonly Row[] UsdRows =
    [
        new("diffuseColor", "base_color", "0.18, 0.18, 0.18", Colour: true),
        new("emissiveColor", "emission_color", "0, 0, 0", Colour: true),
        new("metallic", "base_metalness", "0"),
        new("roughness", "specular_roughness", "0.5"),
        new("clearcoat", "coat_weight", "0"),
        new("clearcoatRoughness", "coat_roughness", "0.01"),
        new("opacity", "geometry_opacity", "1"),
        new("ior", "specular_ior", "1.5"),
        new("normal", "geometry_normal", null),
        new("occlusion", "occlusion", null),
    ];

    private static readonly Kind[] Kinds =
    [
        new("open_pbr_surface", OpenPbrRows),
        new("standard_surface", StandardRows, FinishStandard),
        new("gltf_pbr", GltfRows, FinishGltf),
        new("UsdPreviewSurface", UsdRows, FinishUsd),
    ];

    /// <summary>The material <paramref name="node"/> is, named <paramref name="name"/>, and what could not be read of
    /// it; none where it is not a surface of a kind read here.</summary>
    public static MaterialXSurface? Read(MaterialXElement root, MaterialXElement node, string name, string folder,
                                         Func<string, PictureUse, Handle<Picture>> pictures)
    {
        var kind = Array.Find(Kinds, one => one.Tag == node.Tag);
        if (kind is null) return null;
        var notes = new List<string>();
        var graph = new MaterialXGraph(root, folder, notes);
        var translation = new MaterialXTranslation(name, pictures, notes);
        var sources = new MaterialXSource[kind.Rows.Length];
        for (var at = 0; at < kind.Rows.Length; at++)
        {
            var row = kind.Rows[at];
            var input = node.Input(row.Name);
            if (input is null && row.Default is null)
            {
                sources[at] = new MaterialXSource { Value = Vector3.Zero };
                continue;
            }
            sources[at] = input is not null
                ? graph.SourceOf(input, row.Colour)
                : new MaterialXSource { Value = graph.Numbers(root, row.Default!, colour: false) };
            translation.Set(row.Target, sources[at], row.Times);
        }
        foreach (var child in node.Children)
            if (child.Tag == "input" && child.Attribute("name") is { } said && !Array.Exists(kind.Rows, row => row.Name == said))
                notes.Add($"{kind.Tag}'s {said} has no place here");
        kind.Finish?.Invoke(new Said(kind.Rows, sources), translation);
        return translation.Finished();
    }

    /// <summary>What MaterialX's translation of a standard_surface works out from more than one input.</summary>
    private static void FinishStandard(Said said, MaterialXTranslation translation)
    {
        var (material, open) = (translation.Material, translation.Open);
        var (coat, metal, specularColour) = (said.Of("coat"), said.Of("metalness"), said.Of("specular_color"));
        // OpenPBR's specular weight scales the metal's reflectivity too, and Standard Surface's specular does not.
        if (metal.Picture is null && metal.Value.X > 0) open.SpecularWeight = 1;
        if (specularColour.Picture is null && specularColour.Value.X + specularColour.Value.Y + specularColour.Value.Z == 0) open.SpecularColor = Vector3.One;
        // Standard Surface tints what is under its coat by the coat's colour, as much as there is of the coat.
        var coatColour = said.Of("coat_color");
        if (coatColour.Picture is null && coat.Picture is null)
            material.Color = new Vector4(said.Of("base_color").Value * Vector3.Lerp(Vector3.One, coatColour.Value, coat.Value.X), material.Color.W);
        // MaterialX's translation leaves out a coat over metal, its tint being in the base colour already: how artists
        // make coloured metals in Standard Surface.
        if (coat.Picture is null && metal.Picture is null && coat.Value.X * metal.Value.X > 0) open.CoatWeight = 0;
        var sheenRoughness = said.Of("sheen_roughness");
        if (sheenRoughness.Picture is null) open.FuzzRoughness = MathF.Pow(sheenRoughness.Value.X, FuzzRoughnessPower);
        var film = said.Of("thin_film_thickness");
        open.ThinFilmWeight = film.Picture is not null || film.Value.X > 0 ? 1 : 0;
    }

    private static void FinishGltf(Said said, MaterialXTranslation translation)
    {
        var sheen = said.Of("sheen_color");
        translation.Open.FuzzWeight = sheen.Picture is not null || sheen.Value.X + sheen.Value.Y + sheen.Value.Z > 0 ? 1 : 0;
        translation.Open.CoatIor = GltfCoatIor;
    }

    private static void FinishUsd(Said said, MaterialXTranslation translation)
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

    /// <summary>The material, its emission worked out, and the notes of the whole surface.</summary>
    public MaterialXSurface Finished()
    {
        (Material.EmissionColor, Material.EmissionLuminance) = (EmissionColour, EmissionLuminance);
        return new MaterialXSurface(Material, _notes);
    }

    /// <summary>The OpenPBR input <paramref name="target"/>, by the specification's name, set to what a source came
    /// to, its number times <paramref name="times"/>.</summary>
    public void Set(string target, MaterialXSource source, float times)
    {
        var (material, open) = (Material, Open);
        var value = source.Value.X * times;
        var colour = source.Value;
        var pictured = source.Picture is not null;
        switch (target)
        {
            case "base_weight": open.BaseWeight = value; NumberMap(OpenPbrInput.BaseWeight, source); break;
            case "base_color":
                material.Color = new Vector4(colour, material.Color.W);
                material.Picture = ColourPicture(source, target);
                break;
            case "base_diffuse_roughness": open.BaseDiffuseRoughness = value; NumberMap(OpenPbrInput.BaseDiffuseRoughness, source); break;
            case "base_metalness": material.Metallic = value; NumberMap(OpenPbrInput.BaseMetalness, source); break;
            case "specular_weight": open.SpecularWeight = value; NumberMap(OpenPbrInput.SpecularWeight, source); break;
            case "specular_color": open.SpecularColor = colour; ColourMap(OpenPbrInput.SpecularColor, source, target); break;
            case "specular_roughness": material.Roughness = value; NumberMap(OpenPbrInput.SpecularRoughness, source); break;
            case "specular_ior":
                material.Ior = value;
                if (pictured) _notes.Add("an IOR's picture is not read");
                break;
            case "specular_roughness_anisotropy":
                open.SpecularRoughnessAnisotropy = value;
                NumberMap(OpenPbrInput.SpecularRoughnessAnisotropy, source);
                break;
            case "transmission_weight": open.TransmissionWeight = value; NumberMap(OpenPbrInput.TransmissionWeight, source); break;
            case "transmission_color": open.TransmissionColor = colour; ColourMap(OpenPbrInput.TransmissionColor, source, target); break;
            case "transmission_depth": open.TransmissionDepth = value; Unpictured(source, target); break;
            case "transmission_scatter": open.TransmissionScatter = colour; Unpictured(source, target); break;
            case "transmission_scatter_anisotropy": open.TransmissionScatterAnisotropy = value; Unpictured(source, target); break;
            case "transmission_dispersion_scale": open.TransmissionDispersionScale = value; Unpictured(source, target); break;
            case "transmission_dispersion_abbe_number": open.TransmissionDispersionAbbeNumber = value; Unpictured(source, target); break;
            case "subsurface_weight": open.SubsurfaceWeight = value; NumberMap(OpenPbrInput.SubsurfaceWeight, source); break;
            case "subsurface_color": open.SubsurfaceColor = colour; ColourMap(OpenPbrInput.SubsurfaceColor, source, target); break;
            case "subsurface_radius": open.SubsurfaceRadius = value; NumberMap(OpenPbrInput.SubsurfaceRadius, source); break;
            case "subsurface_radius_scale": open.SubsurfaceRadiusScale = colour; Unpictured(source, target); break;
            case "subsurface_scatter_anisotropy": open.SubsurfaceScatterAnisotropy = value; Unpictured(source, target); break;
            case "fuzz_weight": open.FuzzWeight = value; NumberMap(OpenPbrInput.FuzzWeight, source); break;
            case "fuzz_color": open.FuzzColor = colour; ColourMap(OpenPbrInput.FuzzColor, source, target); break;
            case "fuzz_roughness": open.FuzzRoughness = value; NumberMap(OpenPbrInput.FuzzRoughness, source); break;
            case "coat_weight": open.CoatWeight = value; NumberMap(OpenPbrInput.CoatWeight, source); break;
            case "coat_color": open.CoatColor = colour; ColourMap(OpenPbrInput.CoatColor, source, target); break;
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
                material.EmissionPicture = ColourPicture(source, target);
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
                _notes.Add($"{target} has no place here");
                break;
        }
    }

    /// <summary>A number's picture, read from the channel the source says, or its first.</summary>
    private void NumberMap(OpenPbrInput input, MaterialXSource source)
    {
        if (source.Picture is not null) Open[input] = new OpenPbrMap(Load(source, PictureUse.Data), source.Channel ?? PictureChannel.Red);
    }

    private void ColourMap(OpenPbrInput input, MaterialXSource source, string target)
    {
        if (source.Picture is not null) Open[input] = new OpenPbrMap(ColourPicture(source, target));
    }

    /// <summary>A colour's picture, read as sRGB whatever it says it is stored as: one said to be stored otherwise is
    /// told of.</summary>
    private Handle<Picture> ColourPicture(MaterialXSource source, string target)
    {
        if (source.Picture is null) return default;
        var space = source.Colorspace;
        if (space.StartsWith("lin_", StringComparison.Ordinal) || space is "raw" or "acescg")
            _notes.Add($"{target}'s picture is stored as {space}, and is read as sRGB");
        return Load(source, PictureUse.Colour);
    }

    /// <summary>An input the renderer has no picture for: a picture given it is told of.</summary>
    private void Unpictured(MaterialXSource source, string target)
    {
        if (source.Picture is not null) _notes.Add($"{target} has no picture here");
    }

    /// <summary>The source's picture as the caller keeps it for <paramref name="use"/>: one not there is told of. The
    /// first picture placed on the surface places them all.</summary>
    private Handle<Picture> Load(MaterialXSource source, PictureUse use)
    {
        var path = source.Picture!;
        var picture = _pictures(path, use);
        if (picture.IsNone) _notes.Add($"the picture {path} is not there");
        if (source.Tiling is null && source.Offset is null) return picture;
        var placing = (Tiling: source.Tiling ?? Vector2.One, Offset: source.Offset ?? Vector2.Zero);
        if (_placed is not { } placed)
        {
            _placed = placing;
            (Material.PictureScale, Material.PictureOffset) = placing;
        }
        else if (placed != placing) _notes.Add($"{path} is laid otherwise than the material's first picture, and is laid as that");
        return picture;
    }
}
