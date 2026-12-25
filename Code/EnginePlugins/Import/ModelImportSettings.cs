// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>How a model is brought in: <c>&lt;file&gt;.import</c> beside it (<see cref="ImportFile"/>).
/// <code>
/// { "scale": 0.01, "loop_animations": true, "max_image_size": 2048, "shading": "toon",
///   "humanoid": "mixamo", "humanoid_animations": true, "cast_shadow": false,
///   "materials": [{ "name": "M_Metal", "material": "uid://…" }], "textures": [{ "name": "Paint", "texture": "uid://…" }] }
/// </code></summary>
[ImportSettings("model", ".glb", ".gltf", ".vrm", ".vrma", ".fbx")]
public sealed class ModelImportSettings
{
    /// <summary>Multiplies every length, after the file's own unit is made metres.</summary>
    [Range(0.0001, 10000)] public float Scale = 1;

    /// <summary>What light does with its materials. An avatar's own MToon is kept unless another is named.</summary>
    public ModelShading Shading;

    /// <summary>The material files its materials are drawn with instead of its own, by its materials' names: a set of
    /// models sharing their materials. The pictures only its own would show are not brought in.</summary>
    public NamedMaterial[] Materials = [];

    /// <summary>The picture files drawn instead of its own pictures, by their names; one without a name is
    /// <c>Image 0</c>, by its place among them.</summary>
    public NamedPicture[] Textures = [];

    /// <summary>Whether the graphics card keeps its pictures compressed, in a quarter of the memory.</summary>
    public PictureCompression TextureCompression;

    /// <summary>The longest side a picture is kept at, halved until it fits: nought for the project's.</summary>
    [Unit("px"), Range(0, 16384), FormerName("TextureMaxSize")] public int MaxImageSize;

    /// <summary>Whether its meshes keep light from what is behind them.</summary>
    public bool CastShadow = true;

    /// <summary>How fine the distance fields of its meshes are that the light from everywhere is found with. Raise it for a whole building in
    /// one mesh, through whose thin walls light leaks: twice as fine takes eight times the memory and the time to make them.</summary>
    [Range(Mesh3D.LeastFieldDetail, Mesh3D.MostFieldDetail)] public float DistanceFieldDetail = 1;

    /// <summary>How many times as far as it stands at rest its animations reach: an animator that is culled off screen goes on while any
    /// of that is on it. More for one that jumps or stretches far, less for one that stays in its place.</summary>
    [Usual(1, 10)] public float CullMargin = ModelBounds3D.UsualCullMargin;

    /// <summary>The <c>.anim</c> file its root plays instead of its own animations; none for its own.</summary>
    [AssetFilter(".anim")] public string Animations = "";

    /// <summary>Every clip goes round and round; without it only those whose name ends in <c>loop</c>.</summary>
    public bool LoopAnimations;

    /// <summary>Its animations read as a person's: each of a person's bones keyed in a person's space, to play on any
    /// avatar. A <c>.vrma</c>'s always are.</summary>
    public bool HumanoidAnimations;

    /// <summary>How it is told which of its nodes are a person's bones, for a model that is no VRM.</summary>
    public ModelHumanoid Humanoid = ModelHumanoid.Listed;

    /// <summary>Which node is which of a person's bones, by VRM 1.0's names - <c>hips</c>, <c>leftUpperArm</c>.</summary>
    public HumanBoneNodes HumanoidBones = new();

    /// <summary>The render layer, 1 to 32, for the meshes an avatar's wearer alone sees. Kept for an editor: the XR body puts
    /// them on layers of its own.</summary>
    [Range(0, 32)] public int FirstPersonLayer;

    /// <summary>The render layer, 1 to 32, for the meshes everyone but an avatar's wearer sees. Kept as
    /// <see cref="FirstPersonLayer"/> is.</summary>
    [Range(0, 32)] public int ThirdPersonLayer;

    /// <summary>Whether it asked for UVs for a lightmap. Kept for older projects: the baker works out what a mesh lacks.</summary>
    public bool LightmapUvs;

    /// <summary>What a person accepted of an avatar's licence before it came into the project.</summary>
    public AcceptedLicence Vrm = new();

    internal string? MaterialFor(string name) => Array.Find(Materials, given => given.Name == name).File is { Length: > 0 } file ? file : null;

    /// <summary>The file drawn in place of a picture called <paramref name="name"/>, the <paramref name="index"/>th; null for its own.</summary>
    internal string? PictureFor(string name, int index)
    {
        if (name.Length == 0) name = $"Image {index}";
        return Array.Find(Textures, given => given.Name == name).File is { Length: > 0 } file ? file : null;
    }
}

/// <summary>How a model's nodes are told to be a person's bones.</summary>
public enum ModelHumanoid : byte
{
    None,
    /// <summary>By the names Mixamo gives them.</summary>
    Mixamo,
    /// <summary>As the bones are listed; no person where none are.</summary>
    Listed,
}

/// <summary>A model's material by its name, and the <c>.mat3d</c> drawn instead of it.</summary>
public readonly record struct NamedMaterial(string Name, string File) : ISettingValue<NamedMaterial>
{
    static bool ISettingValue<NamedMaterial>.TryReadSetting(JsonElement value, out NamedMaterial read)
    {
        var isRead = Named.TryRead(value, "material", out var name, out var file);
        read = new(name, file);
        return isRead;
    }

    static void ISettingValue<NamedMaterial>.WriteSetting(Utf8JsonWriter writer, NamedMaterial value) => Named.Write(writer, "material", value.Name, value.File);
}

/// <summary>A model's picture by its name, and the picture file drawn instead of it.</summary>
public readonly record struct NamedPicture(string Name, string File) : ISettingValue<NamedPicture>
{
    static bool ISettingValue<NamedPicture>.TryReadSetting(JsonElement value, out NamedPicture read)
    {
        var isRead = Named.TryRead(value, "texture", out var name, out var file);
        read = new(name, file);
        return isRead;
    }

    static void ISettingValue<NamedPicture>.WriteSetting(Utf8JsonWriter writer, NamedPicture value) => Named.Write(writer, "texture", value.Name, value.File);
}

/// <summary>Two texts of an object, as a list of names and files has them.</summary>
internal static class Named
{
    public static bool TryRead(JsonElement value, string fileKey, out string name, out string file, string nameKey = "name")
    {
        name = TextOf(value, nameKey) ?? "";
        file = TextOf(value, fileKey) ?? "";
        return TextOf(value, nameKey) is not null && TextOf(value, fileKey) is not null;
    }

    public static string? TextOf(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    public static void Write(Utf8JsonWriter writer, string fileKey, string name, string file, string nameKey = "name")
    {
        writer.WriteStartObject();
        writer.WriteString(nameKey, name);
        writer.WriteString(fileKey, file);
        writer.WriteEndObject();
    }
}

/// <summary>A person's bone, by VRM 1.0's name, and the node that is it.</summary>
public readonly record struct HumanBoneNode(string Bone, string Node);

/// <summary>Which nodes are a person's bones: <c>[{ "bone": "hips", "node": "Pelvis" }]</c>, or <c>{ "hips": "Pelvis" }</c>.</summary>
public sealed class HumanBoneNodes(params HumanBoneNode[] nodes) : ISettingValue<HumanBoneNodes>
{
    public IReadOnlyList<HumanBoneNode> Nodes { get; } = nodes;

    static bool ISettingValue<HumanBoneNodes>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out HumanBoneNodes? read)
    {
        read = null;
        var nodes = new List<HumanBoneNode>();
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var bone in value.EnumerateObject())
            {
                if (bone.Value.ValueKind != JsonValueKind.String) return false;
                nodes.Add(new(bone.Name, bone.Value.GetString()!));
            }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var given in value.EnumerateArray())
            {
                if (!Named.TryRead(given, "node", out var bone, out var node, "bone")) return false;
                nodes.Add(new(bone, node));
            }
        else return false;
        read = new HumanBoneNodes([.. nodes]);
        return true;
    }

    static void ISettingValue<HumanBoneNodes>.WriteSetting(Utf8JsonWriter writer, HumanBoneNodes value)
    {
        writer.WriteStartArray();
        foreach (var (bone, node) in value.Nodes) Named.Write(writer, "node", bone, node, "bone");
        writer.WriteEndArray();
    }
}

/// <summary>What was accepted of an avatar's licence, and what it is credited with. The engine keeps it and asks nothing of it.</summary>
public sealed class AcceptedLicence : ISettingValue<AcceptedLicence>
{
    /// <summary>The licence as the file has it, as a number: another one is asked about again.</summary>
    public string MetaHash { get; init; } = "";
    /// <summary>When, in UTC: <c>2026-01-02T10:30:00Z</c>.</summary>
    public string At { get; init; } = "";
    /// <summary>What it keeps from being done, as <c>allow_redistribution:false</c>.</summary>
    public IReadOnlyList<string> Restrictions { get; init; } = [];
    public string Name { get; init; } = "";
    public IReadOnlyList<string> Authors { get; init; } = [];
    public string License { get; init; } = "";
    /// <summary>Whether its authors are to be named where it is used.</summary>
    public bool Credit { get; init; } = true;

    static bool ISettingValue<AcceptedLicence>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out AcceptedLicence? read)
    {
        read = value.ValueKind == JsonValueKind.Null ? new() : value.ValueKind != JsonValueKind.Object ? null : new()
        {
            MetaHash = Named.TextOf(value, "meta_hash") ?? "", At = Named.TextOf(value, "at") ?? "", Restrictions = TextsOf(value, "restrictions"),
            Name = Named.TextOf(value, "name") ?? "", Authors = TextsOf(value, "authors"), License = Named.TextOf(value, "license") ?? "",
            Credit = !value.TryGetProperty("credit", out var credit) || credit.ValueKind != JsonValueKind.False,
        };
        return read is not null;
    }

    private static string[] TextsOf(JsonElement value, string key) =>
        value.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array
            ? [.. list.EnumerateArray().Where(text => text.ValueKind == JsonValueKind.String).Select(text => text.GetString()!)] : [];

    static void ISettingValue<AcceptedLicence>.WriteSetting(Utf8JsonWriter writer, AcceptedLicence value)
    {
        if (value.MetaHash.Length == 0)
        {
            writer.WriteNullValue();
            return;
        }
        writer.WriteStartObject();
        writer.WriteString("meta_hash", value.MetaHash);
        writer.WriteString("at", value.At);
        WriteTexts("restrictions", value.Restrictions);
        writer.WriteString("name", value.Name);
        WriteTexts("authors", value.Authors);
        writer.WriteString("license", value.License);
        writer.WriteBoolean("credit", value.Credit);
        writer.WriteEndObject();

        void WriteTexts(string key, IReadOnlyList<string> texts)
        {
            writer.WriteStartArray(key);
            foreach (var text in texts) writer.WriteStringValue(text);
            writer.WriteEndArray();
        }
    }
}
