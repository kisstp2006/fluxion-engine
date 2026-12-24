// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>A material in a file of its own, <c>.mat3d</c>: JSON whose pictures and shader are named by their ids, read
/// on any thread with its pictures, and shared by every mesh, scene and model's <c>.import</c> that names it.
/// <code>
/// { "shading": "openpbr", "albedo_color": [0.5, 0.5, 0.5, 1], "albedo_texture": "uid://…", "metallic": 1, "roughness": 0.3,
///   "normal_texture": "uid://…", "metallic_roughness_texture": "uid://…", "occlusion_texture": "uid://…",
///   "emission": [1, 0.6, 0.2], "emission_texture": "uid://…", "emission_luminance": 300,
///   "transparency": "scissor", "alpha_scissor_threshold": 0.5, "cull": "disabled", "uv_scale": [2, 2],
///   "clearcoat": 1, "clearcoat_roughness": 0.1, "transmission": 0.5, "thickness": 0.01, "anisotropy": 0.8, "anisotropy_rotation": 0.5,
///   "openpbr": { "coat_weight": 1, "coat_roughness": 0.1 },
///   "shader": "uid://…", "shader_values": { "glow": 40, "tint": [1, 0.9, 0.8, 1] } }
/// </code>
/// Colours are linear, <c>[r, g, b, a]</c> or <c>{ "r": …, "g": …, "b": …, "a": … }</c>; <c>emission_luminance</c> is how
/// many nits an emission of one gives. What it leaves out is as <see cref="Material"/> has it.</summary>
public sealed class MaterialFile
{
    public const string Extension = ".mat3d";
    /// <summary>The nits of an emission of one where the file does not say: a white page in a lit room.</summary>
    private const float UsualLuminance = 100;

    private static readonly Dictionary<string, OpenPbrInput> OpenMaps = Enum.GetValues<OpenPbrInput>()
        .ToDictionary(input => JsonNamingPolicy.SnakeCaseLower.ConvertName(input.ToString()) + "_texture", StringComparer.Ordinal);

    private readonly Material _material;
    private readonly List<(string Name, Picture Picture, Action<Material, Handle<Picture>> Give)> _pictures = [];

    private MaterialFile(Material material) => _material = material;

    /// <summary>The material of a file's JSON, its pictures read by <paramref name="pictures"/> and its shader from
    /// <paramref name="files"/>. A picture or a shader that cannot be had is said in the log and left out.</summary>
    public static MaterialFile Read(ReadOnlySpan<byte> json, string path, PictureFiles pictures, GameFiles files)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(files);
        using var document = JsonDocument.Parse(json.ToArray(), HandWrittenJson.Document);
        var root = document.RootElement;
        var file = new MaterialFile(new Material
        {
            Name = Path.GetFileNameWithoutExtension(path),
            SurfaceValues = root.TryGetProperty("shader_values", out var values)
                ? values.EnumerateObject().ToDictionary(value => value.Name, value => VectorOf(value.Value), StringComparer.Ordinal) : new(StringComparer.Ordinal),
        });
        var material = file._material;
        float? luminance = null;
        var filter = !root.TryGetProperty("texture_filter", out var said) ? PictureFilter.Project : said.GetString() == "nearest" ? PictureFilter.Nearest : PictureFilter.Linear;
        void Give(JsonElement value, PictureUse use, Action<Material, Handle<Picture>> give)
        {
            if (value.GetString() is not { Length: > 0 } asset) return;
            var named = files.Assets.PathOf(asset) ?? asset;
            try
            {
                file._pictures.Add((PictureFiles.NameOf(named, use, filter), pictures.Read(named, use, filter), give));
            }
            catch (Exception problem) when (problem is IOException or Fluxion.Image.ImageException or Fluxion.Vfs.VfsException)
            {
                Log.Warning($"{path}: its picture {named} is left out: {problem.Message}");
            }
        }
        foreach (var property in root.EnumerateObject())
        {
            var value = property.Value;
            switch (property.Name)
            {
                case "shading": material.OpenPbr ??= value.GetString() == "openpbr" ? new OpenPbrSurface() : null; break;
                case "albedo_color": material.Color = VectorOf(value); break;
                case "albedo_texture": Give(value, PictureUse.Colour, (made, picture) => made.Picture = picture); break;
                case "metallic": material.Metallic = value.GetSingle(); break;
                case "roughness": material.Roughness = value.GetSingle(); break;
                case "metallic_roughness_texture": Give(value, PictureUse.Data, (made, picture) => made.MetalRoughPicture = picture); break;
                case "normal_texture": Give(value, PictureUse.Normal, (made, picture) => made.NormalPicture = picture); break;
                case "normal_scale": material.NormalScale = value.GetSingle(); break;
                case "occlusion_texture": Give(value, PictureUse.Data, (made, picture) => made.OcclusionPicture = picture); break;
                case "occlusion_strength": material.OcclusionStrength = value.GetSingle(); break;
                case "emission": material.Emission = VectorOf(value).AsVector3(); break;
                case "emission_luminance": luminance = value.GetSingle(); break;
                case "emission_texture": Give(value, PictureUse.Colour, (made, picture) => made.EmissionPicture = picture); break;
                case "ior": material.Ior = value.GetSingle(); break;
                case "clearcoat": material.Clearcoat = value.GetSingle(); break;
                case "clearcoat_roughness": material.ClearcoatRoughness = value.GetSingle(); break;
                case "transmission": material.Transmission = value.GetSingle(); break;
                case "thickness": material.Thickness = value.GetSingle(); break;
                case "anisotropy": material.Anisotropy = value.GetSingle(); break;
                case "anisotropy_rotation": material.AnisotropyRotation = value.GetSingle(); break;
                case "transparency":
                    material.AlphaMode = value.GetString() switch { "alpha" => AlphaMode3D.Blend, "scissor" => AlphaMode3D.Mask, _ => AlphaMode3D.Opaque };
                    break;
                case "alpha_scissor_threshold": material.AlphaCutoff = value.GetSingle(); break;
                case "cull": material.DoubleSided = value.GetString() == "disabled"; break;
                case "unshaded": material.Unlit = value.GetBoolean(); break;
                case "uv_offset": material.PictureOffset = VectorOf(value).AsVector2(); break;
                case "uv_scale": material.PictureScale = VectorOf(value).AsVector2(); break;
                case "uv_rotation": material.PictureRotation = value.GetSingle(); break;
                case "reactive": material.Reactive = value.GetSingle(); break;
                case "openpbr":
                    material.OpenPbr ??= new OpenPbrSurface();
                    foreach (var layer in value.EnumerateObject())
                        if (OpenMaps.TryGetValue(layer.Name, out var input))
                            Give(layer.Value, input >= OpenPbrInput.GeometryCoatNormal ? PictureUse.Normal : input >= OpenPbrInput.SpecularColor ? PictureUse.Colour : PictureUse.Data,
                                (made, picture) => made.OpenPbr![input] = new OpenPbrMap(picture));
                        else SetLayer(material.OpenPbr, layer.Name, layer.Value, path);
                    break;
                case "shader": material.Surface = ShaderAt(value.GetString(), path, files); break;
                case "shader_values" or "texture_filter": break;
                default: Log.Warning($"{path}: a material has no \"{property.Name}\", and it is passed over"); break;
            }
        }
        material.Emission *= luminance ?? UsualLuminance;
        return file;
    }

    /// <summary>Whether a mesh drawn with it needs its tangents.</summary>
    internal bool NeedsTangents => _material.NeedsTangents;

    /// <summary>The material, its pictures kept in <paramref name="resources"/>: on the game's thread.</summary>
    public Material Make(ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        foreach (var (name, picture, give) in _pictures) give(_material, resources.Add(name, picture));
        return _material;
    }

    private static SurfaceShader3D? ShaderAt(string? asset, string path, GameFiles files)
    {
        if (string.IsNullOrEmpty(asset)) return null;
        var named = files.Assets.PathOf(asset) ?? asset;
        if (!files.TryReadBytes(named, out var text))
        {
            Log.Warning($"{path}: its shader {named} is not there, and it is drawn plain");
            return null;
        }
        var shader = SurfaceShader3D.Read(Path.GetFileNameWithoutExtension(named), System.Text.Encoding.UTF8.GetString(text));
        if (shader.Problem is { } problem) Log.Error($"{named}:{problem}");
        return shader;
    }

    /// <summary>One of OpenPBR's numbers or colours by its name in the specification.</summary>
    private static void SetLayer(OpenPbrSurface open, string name, JsonElement value, string path)
    {
        switch (name)
        {
            case "base_weight": open.BaseWeight = value.GetSingle(); break;
            case "base_diffuse_roughness": open.BaseDiffuseRoughness = value.GetSingle(); break;
            case "specular_weight": open.SpecularWeight = value.GetSingle(); break;
            case "specular_color": open.SpecularColor = VectorOf(value).AsVector3(); break;
            case "specular_roughness_anisotropy": open.SpecularRoughnessAnisotropy = value.GetSingle(); break;
            case "transmission_weight": open.TransmissionWeight = value.GetSingle(); break;
            case "transmission_color": open.TransmissionColor = VectorOf(value).AsVector3(); break;
            case "transmission_depth": open.TransmissionDepth = value.GetSingle(); break;
            case "transmission_scatter": open.TransmissionScatter = VectorOf(value).AsVector3(); break;
            case "transmission_scatter_anisotropy": open.TransmissionScatterAnisotropy = value.GetSingle(); break;
            case "transmission_dispersion_scale": open.TransmissionDispersionScale = value.GetSingle(); break;
            case "transmission_dispersion_abbe_number": open.TransmissionDispersionAbbeNumber = value.GetSingle(); break;
            case "subsurface_weight": open.SubsurfaceWeight = value.GetSingle(); break;
            case "subsurface_color": open.SubsurfaceColor = VectorOf(value).AsVector3(); break;
            case "subsurface_radius": open.SubsurfaceRadius = value.GetSingle(); break;
            case "subsurface_radius_scale": open.SubsurfaceRadiusScale = VectorOf(value).AsVector3(); break;
            case "subsurface_scatter_anisotropy": open.SubsurfaceScatterAnisotropy = value.GetSingle(); break;
            case "coat_weight": open.CoatWeight = value.GetSingle(); break;
            case "coat_color": open.CoatColor = VectorOf(value).AsVector3(); break;
            case "coat_roughness": open.CoatRoughness = value.GetSingle(); break;
            case "coat_roughness_anisotropy": open.CoatRoughnessAnisotropy = value.GetSingle(); break;
            case "coat_ior": open.CoatIor = value.GetSingle(); break;
            case "coat_darkening": open.CoatDarkening = value.GetSingle(); break;
            case "fuzz_weight": open.FuzzWeight = value.GetSingle(); break;
            case "fuzz_color": open.FuzzColor = VectorOf(value).AsVector3(); break;
            case "fuzz_roughness": open.FuzzRoughness = value.GetSingle(); break;
            case "thin_film_weight": open.ThinFilmWeight = value.GetSingle(); break;
            case "thin_film_thickness": open.ThinFilmThickness = value.GetSingle(); break;
            case "thin_film_ior": open.ThinFilmIor = value.GetSingle(); break;
            case "geometry_thin_walled": open.GeometryThinWalled = value.GetBoolean(); break;
            case "geometry_tangent_rotation": open.GeometryTangentRotation = value.GetSingle(); break;
            default: Log.Warning($"{path}: OpenPBR has no \"{name}\", and it is passed over"); break;
        }
    }

    /// <summary>A number, a list of up to four or a colour's or vector's object; a missing alpha is one.</summary>
    private static Vector4 VectorOf(JsonElement value)
    {
        var made = new Vector4(0, 0, 0, 1);
        var at = 0;
        switch (value.ValueKind)
        {
            case JsonValueKind.Number: return new Vector4(value.GetSingle(), 0, 0, 0);
            case JsonValueKind.Array:
                foreach (var number in value.EnumerateArray().Take(4)) made[at++] = number.GetSingle();
                return made;
            case JsonValueKind.Object:
                foreach (var member in value.EnumerateObject())
                    if (member.Name switch { "r" or "x" => 0, "g" or "y" => 1, "b" or "z" => 2, "a" or "w" => 3, _ => -1 } is var place and >= 0)
                        made[place] = member.Value.GetSingle();
                return made;
            default: throw new FormatException($"expected numbers, not {value.GetRawText()}");
        }
    }
}

/// <summary>Reads the material files a scene, a script or a model's import names.</summary>
internal sealed class MaterialLoader(PictureFiles pictures, GameFiles files, ResourceManager resources) : ResourceLoader<Material, MaterialFile>
{
    protected override MaterialFile Decode(byte[] bytes, string path) => MaterialFile.Read(bytes, path, pictures, files);

    protected override Material Create(MaterialFile decoded, string path) => decoded.Make(resources);
}
