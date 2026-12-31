// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Json;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;

namespace Fluxion.Animation.Clips;

/// <summary>
/// An <c>.anim</c> file: JSON of clips, blend spaces and masks.
/// <code>
/// { "fluxion_animation": 1,
///   "animations": [ { "name": "open", "length": 0.3, "tracks": [
///     { "target": "Panel", "property": "Sprite.tint.a", "keys": [ { "time": 0, "value": 0 }, { "time": 0.3, "value": 1, "ease": "quad_out" } ] } ],
///     "events": [ { "time": 0.3, "name": "opened", "number": 1, "text": "door" } ] } ],
///   "blend_spaces": [ { "name": "move", "axes": 2, "points": [ { "animation": "idle", "at": [0, 0] }, { "animation": "run", "at": [0, 4] } ] } ],
///   "masks": [ { "name": "upper_body", "humanoid": ["spine"] } ] }
/// </code>
/// A key's value is a number, <c>[x, y]</c>, <c>[x, y, z]</c>, a colour as <c>[r, g, b, a]</c> or <c>"#rrggbbaa"</c>,
/// a rotation as <c>{ "x", "y", "z", "w" }</c>, true or false, or a name. Where the track's field says what it holds, four numbers are
/// what it holds however they are written, and a text is a name for a member and a colour for a colour. What makes no sense is passed
/// over and said in the log; what holds its default is not written.
/// A key may have free handles, <c>"in": [-0.1, -0.5]</c> and <c>"out": [0.1, 0.5]</c>: how many seconds from the key, then how much more than its value, a
/// number for each of its parts (a colour's four), and for a rotation one, how much more of the way between the two keys. Between two keys with either, the later one's <c>"ease"</c> does not count.
/// With <c>"ease": "hold"</c> the value of the key before stays until the key. A rotation's track with <c>"angles": true</c> has as values pitch, yaw and roll in degrees, <c>[0, 540, 0]</c>, each with a curve
/// of its own.
/// </summary>
public static class AnimationFile
{
    public const string Extension = ".anim";
    public const string Header = "fluxion_animation";
    public const int Version = 1;

    private static readonly string[] LoopNames = ["none", "repeat", "ping_pong"];
    private static readonly string[] UpdateNames = ["continuous", "discrete"];
    private static readonly string[] Quarters = ["x", "y", "z", "w"];
    private static readonly string[] ColorParts = ["r", "g", "b", "a"];
    private const int TwoAxes = 2;
    private const int HexPairs = 2, ShortHexDigits = 3, ShortHexWithAlpha = 4, LongHexDigits = 6, LongHexWithAlpha = 8;
    private const float ByteScale = 1f / 255;
    private const int NibbleToByte = 17;

    /// <summary>The library <paramref name="bytes"/> say; throws <see cref="InvalidDataException"/> for what is no
    /// library, or one of a newer version.</summary>
    public static AnimationLibrary Read(ReadOnlySpan<byte> bytes, string source)
    {
        using var document = Parse(bytes, source);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(Header, out var version))
            throw new InvalidDataException($"{source} is not an animation library: \"{Header}\" is missing");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number)) throw new InvalidDataException($"{source}: \"{Header}\" is not a version number");
        if (number > Version) throw new InvalidDataException($"{source} is of a newer version, {number}, than {Version}");
        var library = new AnimationLibrary(source);
        foreach (var given in Items(root, "animations")) ReadClip(library, given);
        foreach (var given in Items(root, "blend_spaces")) ReadSpace(library, given);
        foreach (var given in Items(root, "masks")) ReadMask(library, given);
        return library;
    }

    private static JsonDocument Parse(ReadOnlySpan<byte> bytes, string source)
    {
        try
        {
            return JsonDocument.Parse(bytes.ToArray(), HandWrittenJson.Document);
        }
        catch (JsonException wrong)
        {
            throw new InvalidDataException($"{source} is not valid JSON: {wrong.Message}", wrong);
        }
    }

    public static AnimationLibrary Read(string text, string source) => Read(Encoding.UTF8.GetBytes(text), source);

    private static void ReadClip(AnimationLibrary library, JsonElement given)
    {
        if (Text(given, "name") is not { } name) return;
        var clip = new AnimationClip(name)
        {
            Length = MathF.Max(Number(given, "length") ?? 1, 0),
            Loop = (LoopMode)Math.Max(Array.IndexOf(LoopNames, Text(given, "loop") ?? ""), 0),
        };
        foreach (var trackJson in Items(given, "tracks"))
        {
            if (Text(trackJson, "property") is not { } property) continue;
            var track = new AnimationTrack(Text(trackJson, "target") ?? "", property)
            {
                Bone = Text(trackJson, "bone") ?? "",
                Morph = Text(trackJson, "morph") ?? "",
                Humanoid = Text(trackJson, "humanoid") ?? "",
                Expression = Text(trackJson, "expression") ?? "",
                Update = (TrackUpdate)Math.Max(Array.IndexOf(UpdateNames, Text(trackJson, "update") ?? ""), 0),
                Angles = Field(trackJson, "angles").ValueKind == JsonValueKind.True,
            };
            var kind = KindOf(track, out var field);
            if (track.Angles && kind is not (ValueKind.Rotation or ValueKind.None))
            {
                track.Angles = false;
                Log.Warning($"{library.Source}: '{property}' in animation '{name}' is not a rotation. \"angles\" is ignored.");
            }
            if (track.Angles) (kind, field) = (ValueKind.Vector3, null);
            var isToldOf = false;
            foreach (var keyJson in Items(trackJson, "keys"))
            {
                if (KeyValueOf(Field(keyJson, "value"), kind) is not { } value)
                {
                    Log.Warning($"{library.Source}: A key of '{property}' in animation '{name}' has no valid value. The key is ignored.");
                    continue;
                }
                if (kind != ValueKind.None && !isToldOf && !(field?.Takes(value.Kind) ?? value.Kind == kind))
                {
                    isToldOf = true;
                    Log.Warning($"{library.Source}: A key of '{property}' in animation '{name}' is of type {value.Kind} instead of {kind} and has no effect.");
                }
                track.Keys.Add(new AnimationKey(Number(keyJson, "time") ?? 0, value, Easing.Parse(Text(keyJson, "ease"))));
                track.SetHandles(track.Keys.Count - 1, new KeyHandles(HandleOf(keyJson, "in", value.Kind, track, library), HandleOf(keyJson, "out", value.Kind, track, library)));
            }
            track.SortKeys();
            clip.Tracks.Add(track);
        }
        foreach (var eventJson in Items(given, "events"))
        {
            if (Text(eventJson, "name") is not { } eventName) continue;
            clip.Events.Add(ClipEvent.Of(Number(eventJson, "time") ?? 0, eventName, Number(eventJson, "number") ?? 0, Text(eventJson, "text") ?? ""));
        }
        clip.Events.Sort((first, second) => first.Time.CompareTo(second.Time));
        library.Clips.Add(clip);
    }

    /// <summary>A key's handle as a file writes it; null where the key has none, and for one that is none, which is said.</summary>
    private static KeyHandle? HandleOf(JsonElement key, string side, ValueKind kind, AnimationTrack track, AnimationLibrary library)
    {
        if (!key.TryGetProperty(side, out var given)) return null;
        var parts = HandlePartsOf(kind);
        var count = given.ValueKind == JsonValueKind.Array ? given.GetArrayLength() - 1 : 0;
        // A colour's of three numbers leaves how solid it is alone.
        var isWhole = count == parts || (kind == ValueKind.Color && count == PartsOf(ValueKind.Vector3));
        if (parts > 0 && isWhole && given.EnumerateArray().All(static part => HandWrittenJson.NumberOf(part) is not null))
        {
            var value = Vector4.Zero;
            for (var at = 0; at < count; at++) value[at] = given[1 + at].GetSingle();
            return new KeyHandle(given[0].GetSingle(), value);
        }
        Log.Warning($"{library.Source}: Handle '{side}' of a key of '{track.Property}' is ignored: " + (parts == 0 ? $"a value of type {kind} has no curve between keys." : $"expected an array with the time from the key in seconds, then {parts} number{(parts == 1 ? "" : "s")}."));
        return null;
    }

    /// <summary>How many numbers a handle of a key of <paramref name="kind"/> has beside its time: one for a rotation, and none where there is no way between two values.</summary>
    private static int HandlePartsOf(ValueKind kind) => kind switch
    {
        ValueKind.Number or ValueKind.Rotation => 1,
        ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color => PartsOf(kind),
        _ => 0,
    };

    /// <summary>The kind of value what the track moves holds; none where no component that is loaded has it.</summary>
    /// <param name="field">The component's field, for one that moves one.</param>
    private static ValueKind KindOf(AnimationTrack track, out PropertyField? field)
    {
        field = null;
        if (track.Morph.Length > 0 || track.Expression.Length > 0) return ValueKind.Number;
        if (track.Bone.Length > 0 || track.Humanoid.Length > 0) return track.Property == TrackProperties.Rotation ? ValueKind.Rotation : ValueKind.Vector3;
        field = PropertyField.Resolve(track.Property);
        return field?.Kind ?? ValueKind.None;
    }

    private static void ReadSpace(AnimationLibrary library, JsonElement given)
    {
        if (Text(given, "name") is not { } name) return;
        var loop = Array.IndexOf(LoopNames, Text(given, "loop") ?? "");
        var space = new BlendSpace(name)
        {
            Axes = Number(given, "axes") >= TwoAxes ? TwoAxes : 1,
            Loop = loop < 0 ? LoopMode.Repeat : (LoopMode)loop,
        };
        foreach (var point in Items(given, "points"))
        {
            if (Text(point, "animation") is not { } played) continue;
            var at = Vector2.Zero;
            var index = 0;
            foreach (var part in Items(point, "at"))
            {
                if (index == TwoAxes) break;
                at[index++] = HandWrittenJson.NumberOf(part) ?? 0;
            }
            if (index == 0) at.X = Number(point, "at") ?? 0;
            space.Points.Add(new BlendPoint(played, at));
        }
        if (space.Points.Count > BlendSpace.MaxPoints)
            Log.Warning($"{library.Source}: Blend space '{name}' has {space.Points.Count} points. Only the first {BlendSpace.MaxPoints} are used.");
        library.BlendSpaces.Add(space);
    }

    private static void ReadMask(AnimationLibrary library, JsonElement given)
    {
        if (MaskOf(given) is { } mask) library.Masks.Add(mask);
    }

    /// <summary>A mask that stands by itself in another file, as a library has it but for the name, which it needs none of.</summary>
    public static AnimationMask ReadMask(string json)
    {
        using var document = JsonDocument.Parse(json, HandWrittenJson.Document);
        return MaskOf(document.RootElement, Text(document.RootElement, "name") ?? "");
    }


    /// <summary>A mask as a file writes it, or null for one with no name: what an animator controller's masks are
    /// read with too.</summary>
    internal static AnimationMask? MaskOf(JsonElement given) => Text(given, "name") is { } name ? MaskOf(given, name) : null;

    private static AnimationMask MaskOf(JsonElement given, string name)
    {
        var mask = new AnimationMask(name) { Below = !given.TryGetProperty("below", out var below) || below.ValueKind != JsonValueKind.False };
        foreach (var bone in Items(given, "humanoid"))
            if (HandWrittenJson.TextOf(bone) is { } known) mask.Humanoid.Add(known);
        foreach (var target in Items(given, "targets"))
            if (HandWrittenJson.TextOf(target) is { } path) mask.Targets.Add(path);
        foreach (var bone in Items(given, "bones"))
            if (Text(bone, "bone") is { } boneName) mask.Bones.Add(new MaskBone(Text(bone, "target") ?? "", boneName));
        return mask;
    }

    /// <summary>A key's value as <see cref="ValueOf"/> reads it, but a colour of three numbers is a solid one, as it is in a scene.</summary>
    public static TrackValue? KeyValueOf(JsonElement given, ValueKind kind)
    {
        var value = ValueOf(given, kind);
        return kind == ValueKind.Color && value is { Kind: ValueKind.Vector3 } color ? TrackValue.Raw(kind, color.Data with { W = 1 }) : value;
    }

    /// <summary>A key's value as a file writes it, for a field that holds <paramref name="kind"/>: four numbers, in a list or by the names of their parts, are a rotation, a colour or a
    /// vector as the field is, and a text is a member's name or a colour: a scene's value of the field is one as it stands there. For no field that is known, a list of four is a colour, x, y, z and w a rotation, and a text a colour
    /// when it starts with <c>#</c>, as another may be a name. What does not fit the field is kept as it is written. Null for what is no value.</summary>
    public static TrackValue? ValueOf(JsonElement given, ValueKind kind = ValueKind.None)
    {
        switch (given.ValueKind)
        {
            case JsonValueKind.Number:
                return HandWrittenJson.NumberOf(given) is { } single ? TrackValue.Of(single) : null;
            case JsonValueKind.True:
            case JsonValueKind.False:
                return TrackValue.Of(given.ValueKind == JsonValueKind.True);
            case JsonValueKind.String:
                if (HandWrittenJson.TextOf(given) is not { } text) return null;
                var mayBeColor = kind is ValueKind.Color or ValueKind.Vector4 || (kind != ValueKind.Name && text.StartsWith('#'));
                return mayBeColor && TryColor(text, out var color) ? TrackValue.OfColor(color) : TrackValue.OfName(text);
            case JsonValueKind.Array:
                var count = given.GetArrayLength();
                if (count is < 2 or > 4) return null;
                var numbers = Vector4.Zero;
                var index = 0;
                foreach (var part in given.EnumerateArray())
                {
                    if (HandWrittenJson.NumberOf(part) is not { } number) return null;
                    numbers[index++] = number;
                }
                return count switch
                {
                    2 => TrackValue.Of(new Vector2(numbers.X, numbers.Y)),
                    3 => TrackValue.Of(new Vector3(numbers.X, numbers.Y, numbers.Z)),
                    _ => TrackValue.Raw(kind is ValueKind.Rotation or ValueKind.Vector4 ? kind : ValueKind.Color, numbers),
                };
            case JsonValueKind.Object:
                // As a scene has a component's vectors and colours too, its parts spelt as code does or in small letters.
                var isVector = kind is ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color;
                var names = kind == ValueKind.Color ? ColorParts : Quarters;
                var parts = Vector4.Zero;
                for (var at = 0; at < (isVector ? PartsOf(kind) : names.Length); at++)
                {
                    if (!given.TryGetProperty(names[at], out var part) && !given.TryGetProperty(names[at].ToUpperInvariant(), out part) || HandWrittenJson.NumberOf(part) is not { } number) return null;
                    parts[at] = number;
                }
                return TrackValue.Raw(isVector ? kind : ValueKind.Rotation, parts);
            default:
                return null;
        }
    }

    /// <summary>A colour as <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c> or <c>#rrggbbaa</c>, the <c>#</c> left out or
    /// not; each channel its byte over 255.</summary>
    public static bool TryColor(string text, out Vector4 color)
    {
        var digits = text.AsSpan().Trim(' ').TrimStart('#');
        Span<byte> bytes = [0, 0, 0, byte.MaxValue];
        color = default;
        switch (digits.Length)
        {
            case ShortHexDigits:
            case ShortHexWithAlpha:
                for (var at = 0; at < digits.Length; at++)
                {
                    if (!byte.TryParse(digits.Slice(at, 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var nibble)) return false;
                    bytes[at] = (byte)(nibble * NibbleToByte);
                }
                break;
            case LongHexDigits:
            case LongHexWithAlpha:
                for (var at = 0; at < digits.Length / HexPairs; at++)
                    if (!byte.TryParse(digits.Slice(at * HexPairs, HexPairs), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[at])) return false;
                break;
            default:
                return false;
        }
        color = new Vector4(bytes[0], bytes[1], bytes[2], bytes[3]) * ByteScale;
        return true;
    }

    /// <summary>The library as its file's text.</summary>
    public static string Write(AnimationLibrary library)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber(Header, Version);
            json.WriteStartArray("animations");
            foreach (var clip in library.Clips) WriteClip(json, clip);
            json.WriteEndArray();
            if (library.BlendSpaces.Count > 0)
            {
                json.WriteStartArray("blend_spaces");
                foreach (var space in library.BlendSpaces) WriteSpace(json, space);
                json.WriteEndArray();
            }
            if (library.Masks.Count > 0)
            {
                json.WriteStartArray("masks");
                foreach (var mask in library.Masks) WriteMask(json, mask);
                json.WriteEndArray();
            }
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static void WriteClip(Utf8JsonWriter json, AnimationClip clip)
    {
        json.WriteStartObject();
        json.WriteString("name", clip.Name);
        json.WriteNumber("length", clip.Length);
        if (clip.Loop != LoopMode.None) json.WriteString("loop", LoopNames[(int)clip.Loop]);
        json.WriteStartArray("tracks");
        foreach (var track in clip.Tracks)
        {
            json.WriteStartObject();
            json.WriteString("target", track.Target);
            if (track.Bone.Length > 0) json.WriteString("bone", track.Bone);
            if (track.Morph.Length > 0) json.WriteString("morph", track.Morph);
            if (track.Humanoid.Length > 0) json.WriteString("humanoid", track.Humanoid);
            if (track.Expression.Length > 0) json.WriteString("expression", track.Expression);
            json.WriteString("property", track.Property);
            if (track.Update != TrackUpdate.Continuous) json.WriteString("update", UpdateNames[(int)track.Update]);
            if (track.Angles) json.WriteBoolean("angles", true);
            json.WriteStartArray("keys");
            foreach (var key in track.Keys)
            {
                json.WriteStartObject();
                json.WriteNumber("time", key.Time);
                json.WritePropertyName("value");
                WriteValue(json, key.Value);
                if (key.Ease != Ease.Linear) json.WriteString("ease", Easing.NameOf(key.Ease));
                var handles = track.HandlesOf(key);
                WriteHandle(json, "in", handles.In, key.Value.Kind);
                WriteHandle(json, "out", handles.Out, key.Value.Kind);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        json.WriteEndArray();
        if (clip.Events.Count > 0)
        {
            json.WriteStartArray("events");
            foreach (var passed in clip.Events)
            {
                json.WriteStartObject();
                json.WriteNumber("time", passed.Time);
                json.WriteString("name", passed.NameText);
                if (passed.Number != 0) json.WriteNumber("number", passed.Number);
                if (passed.Text != 0) json.WriteString("text", passed.TextValue);
                json.WriteEndObject();
            }
            json.WriteEndArray();
        }
        json.WriteEndObject();
    }

    private static void WriteHandle(Utf8JsonWriter json, string side, KeyHandle? handle, ValueKind kind)
    {
        if (handle is not { } given || HandlePartsOf(kind) is not (> 0 and var parts)) return;
        json.WriteStartArray(side);
        json.WriteNumberValue(given.Time);
        for (var at = 0; at < parts; at++) json.WriteNumberValue(given.Value[at]);
        json.WriteEndArray();
    }

    /// <summary>How many numbers a value of <paramref name="kind"/> is written as.</summary>
    private static int PartsOf(ValueKind kind) => kind switch { ValueKind.Vector2 => 2, ValueKind.Vector3 => 3, _ => 4 };

    /// <summary>A value as <see cref="ValueOf"/> reads it back.</summary>
    public static void WriteValue(Utf8JsonWriter json, in TrackValue value)
    {
        switch (value.Kind)
        {
            case ValueKind.Number:
                json.WriteNumberValue(value.Number);
                break;
            case ValueKind.Flag:
                json.WriteBooleanValue(value.Flag);
                break;
            case ValueKind.Name:
                json.WriteStringValue(value.Name);
                break;
            case ValueKind.Rotation:
                json.WriteStartObject();
                for (var at = 0; at < Quarters.Length; at++) json.WriteNumber(Quarters[at], value.Data[at]);
                json.WriteEndObject();
                break;
            default:
                json.WriteStartArray();
                for (var at = 0; at < PartsOf(value.Kind); at++) json.WriteNumberValue(value.Data[at]);
                json.WriteEndArray();
                break;
        }
    }

    private static void WriteSpace(Utf8JsonWriter json, BlendSpace space)
    {
        json.WriteStartObject();
        json.WriteString("name", space.Name);
        if (space.Axes >= TwoAxes) json.WriteNumber("axes", TwoAxes);
        if (space.Loop != LoopMode.Repeat) json.WriteString("loop", LoopNames[(int)space.Loop]);
        json.WriteStartArray("points");
        foreach (var point in space.Points)
        {
            json.WriteStartObject();
            json.WriteString("animation", point.Animation);
            if (space.Axes >= TwoAxes)
            {
                json.WriteStartArray("at");
                json.WriteNumberValue(point.At.X);
                json.WriteNumberValue(point.At.Y);
                json.WriteEndArray();
            }
            else json.WriteNumber("at", point.At.X);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteMask(Utf8JsonWriter json, AnimationMask mask)
    {
        json.WriteStartObject();
        if (mask.Name.Length > 0) json.WriteString("name", mask.Name);
        WriteNames(json, "humanoid", mask.Humanoid);
        if (mask.Bones.Count > 0)
        {
            json.WriteStartArray("bones");
            foreach (var bone in mask.Bones)
            {
                json.WriteStartObject();
                json.WriteString("target", bone.Target);
                json.WriteString("bone", bone.Bone);
                json.WriteEndObject();
            }
            json.WriteEndArray();
        }
        WriteNames(json, "targets", mask.Targets);
        if (!mask.Below) json.WriteBoolean("below", false);
        json.WriteEndObject();
    }

    private static void WriteNames(Utf8JsonWriter json, string key, List<string> names)
    {
        if (names.Count == 0) return;
        json.WriteStartArray(key);
        foreach (var name in names) json.WriteStringValue(name);
        json.WriteEndArray();
    }

    /// <summary>What stands under a name; nothing, which is of no kind, where that is not there.</summary>
    private static JsonElement Field(JsonElement owner, string key) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(key, out var value) ? value : default;

    private static JsonElement.ArrayEnumerator Items(JsonElement owner, string key) =>
        Field(owner, key) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : default;

    private static string? Text(JsonElement owner, string key) => HandWrittenJson.TextOf(Field(owner, key));

    private static float? Number(JsonElement owner, string key) => HandWrittenJson.NumberOf(Field(owner, key));
}
