// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Plugins.Import;

/// <summary>How a model is brought in: <c>&lt;file&gt;.import</c> beside it, in JSON.
/// <code>
/// { "scale": 0.01, "loop_animations": true, "max_image_size": 2048,
///   "humanoid_animations": true, "humanoid_bones": { "hips": "mixamorig:Hips", "spine": "mixamorig:Spine" },
///   "materials": [{ "name": "M_Metal", "material": "uid://…" }], "cast_shadow": false }
/// </code></summary>
public sealed class ModelImportSettings
{
    public const string Extension = ".import";

    /// <summary>Multiplies every length, after the file's own unit is made metres.</summary>
    public float Scale { get; init; } = 1;

    /// <summary>Every clip goes round and round; without it only those whose name ends in <c>loop</c>.</summary>
    public bool LoopAnimations { get; init; }

    /// <summary>Its animations read as a person's: each of a person's bones keyed in a person's space, to play on any
    /// avatar. A <c>.vrma</c>'s always are.</summary>
    public bool HumanoidAnimations { get; init; }

    /// <summary>Which node is which of a person's bones, by VRM 1.0's names - <c>hips</c>, <c>leftUpperArm</c> - for
    /// a model that is no VRM.</summary>
    public IReadOnlyDictionary<string, string> HumanoidBones { get; init; } = new Dictionary<string, string>();

    /// <summary>The longest side a picture is kept at, halved until it fits; 0 keeps its own.</summary>
    public int MaxImageSize { get; init; }

    /// <summary>The material files its materials are drawn with instead of its own, by its materials' names: a set of
    /// models sharing their materials. The pictures only its own would show are not brought in.</summary>
    public IReadOnlyDictionary<string, string> Materials { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether its meshes keep light from what is behind them.</summary>
    public bool CastShadow { get; init; } = true;

    /// <summary>The settings a <c>.import</c> file's JSON gives; what it leaves out stays as it is by default.</summary>
    public static ModelImportSettings Parse(ReadOnlySpan<byte> json)
    {
        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        var bones = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty("humanoid_bones", out var listed) && listed.ValueKind == JsonValueKind.Object)
            foreach (var bone in listed.EnumerateObject())
                if (bone.Value.GetString() is { } node) bones[bone.Name] = node;
        var materials = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty("materials", out var given) && given.ValueKind == JsonValueKind.Array)
            foreach (var material in given.EnumerateArray())
                if (material.GetProperty("name").GetString() is { } name && material.GetProperty("material").GetString() is { Length: > 0 } file) materials[name] = file;
        return new ModelImportSettings
        {
            Scale = root.TryGetProperty("scale", out var scale) ? scale.GetSingle() : 1,
            LoopAnimations = root.TryGetProperty("loop_animations", out var loop) && loop.GetBoolean(),
            HumanoidAnimations = root.TryGetProperty("humanoid_animations", out var humanoid) && humanoid.GetBoolean(),
            HumanoidBones = bones,
            Materials = materials,
            CastShadow = !root.TryGetProperty("cast_shadow", out var shadow) || shadow.GetBoolean(),
            MaxImageSize = root.TryGetProperty("max_image_size", out var size) ? size.GetInt32() : 0,
        };
    }
}
