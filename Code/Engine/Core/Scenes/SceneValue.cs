// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>A value that a scene gives something whose type is known only later, as a graph's variable is: as it is written there, and which things and
/// files its names are in that scene.</summary>
public sealed class SceneValue
{
    private readonly Dictionary<string, EntityId>? _things;
    private readonly Dictionary<string, AssetId>? _files;

    private SceneValue(string json, SceneValue? before, Dictionary<string, EntityId>? things, Dictionary<string, AssetId>? files) =>
        (Json, Before, _things, _files) = (json, before, things, files);

    public string Json { get; }

    public JsonDocument Parsed() => JsonDocument.Parse(Json, HandWrittenJson.Document);

    /// <summary>What the same was given first, as by the scene that this one has an instance of, where this may be some of its fields alone.</summary>
    public SceneValue? Before { get; }

    /// <summary>The value that <paramref name="json"/> is at, passed over.</summary>
    public static SceneValue Read(SceneReader scene, string key, ref Utf8JsonReader json, SceneValue? before = null)
    {
        Dictionary<string, EntityId>? things = null;
        Dictionary<string, AssetId>? files = null;
        var isFields = json.TokenType == JsonTokenType.StartObject;
        var hasMore = isFields || json.TokenType == JsonTokenType.StartArray;
        var depth = json.CurrentDepth;
        var at = json;
        do
        {
            if (at.TokenType != JsonTokenType.String) continue;
            var text = at.GetString()!;
            if (Uuid.TryParse(text, out _)) (things ??= [])[text] = scene.Entity(ref at, key);
            else if (scene.HasFile(text)) (files ??= [])[text] = scene.Asset(ref at, key);
        }
        while (hasMore && at.Read() && at.CurrentDepth > depth);
        return new(scene.RawText(ref json), isFields ? before : null, things, files);
    }

    /// <summary>Whether a text in the value is the UUID of a thing, and which: none for one that is not there.</summary>
    internal bool IsThing(JsonElement text, out EntityId thing)
    {
        thing = default;
        return text.ValueKind == JsonValueKind.String && _things?.TryGetValue(text.GetString()!, out thing) == true;
    }

    /// <summary>Whether a text in the value names a file, and which.</summary>
    internal bool IsFile(JsonElement text, out AssetId file)
    {
        file = default;
        return text.ValueKind == JsonValueKind.String && _files?.TryGetValue(text.GetString()!, out file) == true;
    }

    /// <summary>Writes it into another scene as it was read, each thing by its UUID there.</summary>
    public void Write(SceneWriter scene)
    {
        if (_things is null && Before is null) scene.Json.WriteRawValue(Json, skipInputValidation: true);
        else if (NodeIn(scene) is { } node) node.WriteTo(scene.Json);
        else scene.Json.WriteNullValue();
    }

    private JsonNode? NodeIn(SceneWriter scene)
    {
        var node = Named(JsonNode.Parse(Json, documentOptions: HandWrittenJson.Document), scene);
        if (node is not JsonObject fields || Before?.NodeIn(scene) is not JsonObject all) return node;
        Lay(fields, all);
        return all;
    }

    private JsonNode? Named(JsonNode? node, SceneWriter scene)
    {
        switch (node)
        {
            case JsonObject fields:
                foreach (var (name, value) in fields.ToList()) if (Named(value, scene) is var named && named != value) fields[name] = named;
                return fields;
            case JsonArray items:
                for (var at = 0; at < items.Count; at++) if (Named(items[at], scene) is var named && named != items[at]) items[at] = named;
                return items;
            case JsonValue text when text.TryGetValue<string>(out var said) && _things?.TryGetValue(said, out var thing) == true && scene.World.Entities.IsAlive(thing):
                return JsonValue.Create(scene.UuidInFile(thing).ToString());
            default:
                return node;
        }
    }

    private static void Lay(JsonObject fields, JsonObject over)
    {
        foreach (var (name, value) in fields)
            if (value is JsonObject inner && over[name] is JsonObject before) Lay(inner, before);
            else over[name] = value?.DeepClone();
    }
}
