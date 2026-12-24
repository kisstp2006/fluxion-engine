// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;

namespace Fluxion.Renderer2D;

/// <summary>A sprite's animations in a <c>.frames</c> file, which an <see cref="AnimatedSprite2D"/> in a scene names.
/// <code>
/// { "fluxion_frames": 2, "animations": [
///   { "name": "walk", "speed": 8, "frames": [
///     { "texture": "uid://…", "region": [0, 0, 32, 32] },
///     { "texture": "uid://…", "region": [32, 0, 32, 32], "duration": 2 } ] },
///   { "name": "hit", "speed": 12, "loop": "none", "frames": [ { "texture": "uid://…", "filter": "nearest" } ] } ] }
/// </code>
/// A speed is in frames a second; a region is in texels, the whole picture without one; a frame shows for
/// <c>duration</c> frames of its animation's speed. <c>"foot": [16, 32]</c> is the point of the region that stays in its place while
/// frames of uneven sizes follow each other (<see cref="SpriteFrame.Foot"/>). An older file names its pictures by <c>res://</c>
/// paths.</summary>
public static class SpriteFramesFile
{
    public const string Extension = ".frames";
    public const int Version = 2;

    private const string VersionKey = "fluxion_frames";
    private const int RegionNumbers = 4, FootNumbers = 2;
    private static readonly JsonDocumentOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    private static readonly JsonWriterOptions Writing = new() { Indented = true, IndentSize = 2, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The animations a file holds, their pictures loaded into <paramref name="textures"/>. What makes no sense
    /// is said in the log and left out; a file that is no such file throws.</summary>
    public static SpriteFrames Read(ReadOnlySpan<byte> bytes, string source, Textures2D textures)
    {
        using var document = Parse(bytes, source);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(VersionKey, out var version) || !version.TryGetInt32(out var number))
            throw new FormatException($"{source} holds no sprite frames");
        if (number > Version) throw new FormatException($"{source} is of version {number}, newer than the {Version} this reads");
        var made = new SpriteFrames(source);
        foreach (var given in ItemsOf(root, "animations"))
        {
            if (TextOf(given, "name") is not { } name)
            {
                Log.Warning($"{source}: an animation with no name is left out");
                continue;
            }
            if (made.IndexOf(name) >= 0)
            {
                Log.Warning($"{source}: a second animation called {name} is left out");
                continue;
            }
            var animation = new SpriteAnimation(name, NumberOf(given, "speed", SpriteAnimation.DefaultSpeed), LoopOf(given, name, source));
            foreach (var frame in ItemsOf(given, "frames")) animation.Frames.Add(FrameOf(frame, source, textures));
            made.Animations.Add(animation);
        }
        return made;
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes, string source)
    {
        try
        {
            return JsonDocument.Parse(bytes.ToArray(), Reading);
        }
        catch (JsonException failed)
        {
            throw new FormatException($"{source}: {failed.Message}", failed);
        }
    }

    private static SpriteFrame FrameOf(JsonElement given, string source, Textures2D textures)
    {
        var texture = TextureId.None;
        if (TextOf(given, "texture") is { } picture)
        {
            var filter = SaidOf<TextureFilter>(given, "filter", source);
            var wrap = SaidOf<TextureWrap>(given, "wrap", source);
            if (textures.IdOf(picture) is { IsNone: false } asset) texture = textures.LoadNamed(asset, filter, wrap);
            else Log.Warning($"{source}: the picture {picture} has no id, as no .uid file is beside it, and is left out");
        }
        var duration = NumberOf(given, "duration", 1);
        Vector2? foot = NumbersOf(given, "foot", FootNumbers) is { } point ? new Vector2(point[0].GetSingle(), point[1].GetSingle()) : null;
        if (NumbersOf(given, "region", RegionNumbers) is not { } region) return new SpriteFrame(texture, 0, 0, 0, 0, duration) { Foot = foot };
        return new SpriteFrame(texture, region[0].GetSingle(), region[1].GetSingle(), region[2].GetSingle(), region[3].GetSingle(), duration) { Foot = foot };
    }

    /// <summary>A list of so many numbers; null for anything else.</summary>
    private static JsonElement? NumbersOf(JsonElement owner, string key, int count) =>
        owner.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() == count && list.EnumerateArray().All(number => number.ValueKind == JsonValueKind.Number) ? list : null;

    private static JsonElement.ArrayEnumerator ItemsOf(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : default;

    private static string? TextOf(JsonElement owner, string key) =>
        owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static float NumberOf(JsonElement owner, string key, float otherwise) =>
        owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : otherwise;

    private static T NamedOf<T>(JsonElement owner, string key, T otherwise, string source) where T : struct, Enum => SaidOf<T>(owner, key, source) ?? otherwise;

    /// <summary>The member a key names; null where it is not there, or names none.</summary>
    private static T? SaidOf<T>(JsonElement owner, string key, string source) where T : struct, Enum
    {
        if (TextOf(owner, key) is not { } text) return null;
        if (Enum.TryParse<T>(text, ignoreCase: true, out var named)) return named;
        Log.Warning($"{source}: {key} is {text}, which is none of {string.Join(", ", Enum.GetNames<T>()).ToLowerInvariant()}");
        return null;
    }

    private static AnimationLoop LoopOf(JsonElement animation, string name, string source) =>
        NamedOf(animation, "loop", AnimationLoop.Linear, $"{source}: {name}");

    /// <summary>The file of <paramref name="frames"/>. A frame of a texture made in code is written with no picture, as
    /// nothing names one.</summary>
    public static byte[] Write(SpriteFrames frames, Textures2D textures)
    {
        var bytes = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(bytes, Writing))
        {
            json.WriteStartObject();
            json.WriteNumber(VersionKey, Version);
            json.WriteStartArray("animations");
            foreach (var animation in frames.Animations) WriteAnimation(json, animation, textures);
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return bytes.WrittenSpan.ToArray();
    }

    private static void WriteAnimation(Utf8JsonWriter json, SpriteAnimation animation, Textures2D textures)
    {
        json.WriteStartObject();
        json.WriteString("name", animation.Name);
        json.WriteNumber("speed", animation.Speed);
        if (animation.Loop != AnimationLoop.Linear) json.WriteString("loop", NameOf(animation.Loop));
        json.WriteStartArray("frames");
        foreach (var frame in animation.Frames)
        {
            json.WriteStartObject();
            if (textures.AssetOf(frame.Texture) is { IsNone: false } asset)
            {
                var (filter, wrap) = textures.SaidOf(frame.Texture);
                json.WriteString("texture", asset.ToString());
                if (filter is { } read) json.WriteString("filter", NameOf(read));
                if (wrap is { } edge) json.WriteString("wrap", NameOf(edge));
            }
            if (frame.Width > 0 && frame.Height > 0)
            {
                json.WriteStartArray("region");
                foreach (var number in (ReadOnlySpan<float>)[frame.X, frame.Y, frame.Width, frame.Height]) json.WriteNumberValue(number);
                json.WriteEndArray();
            }
            if (frame.Foot is { } foot)
            {
                json.WriteStartArray("foot");
                json.WriteNumberValue(foot.X);
                json.WriteNumberValue(foot.Y);
                json.WriteEndArray();
            }
            if (frame.Length != 1) json.WriteNumber("duration", frame.Length);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static string NameOf<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
}
