// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Core.Files;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The keys of a track as values of the kind that its field holds, each read as a scene writes one: a vector and a rotation as
/// <c>{ "x": 1, "y": 2 }</c> with all of their numbers, or as the list of them, and a colour as a list too or as <c>#ffcc66</c>.</summary>
internal static class KeyValues
{
    private const int MostNumbers = 4;

    /// <summary>The JSON of a value that nothing is known of.</summary>
    public const string None = "null";

    /// <summary>Whether a value of the kind is numbers that can be multiplied and added to.</summary>
    public static bool HasNumbers(ValueKind kind) => kind is ValueKind.Number or ValueKind.Vector2 or ValueKind.Vector3 or ValueKind.Vector4 or ValueKind.Color;

    /// <summary>Puts the keys that a track plays in <paramref name="into"/>: false where one is no value of the kind that its field holds.</summary>
    public static bool TryRead(ValueTrack track, ValueKind kind, AnimationTrack into, out string wrong)
    {
        into.Angles = kind == ValueKind.Rotation && track.Angles;
        if (into.Angles) kind = ValueKind.Vector3;
        var shape = KeyShape.Of(track, kind, out wrong);
        if (wrong.Length > 0) return false;
        var held = shape?.KindOfKeys(kind) ?? kind;
        var values = new TrackValue[track.Keys.Count];
        for (var at = 0; at < values.Length; at++)
        {
            if (ValueOf(track.Keys[at].Value, held) is not { } value)
            {
                wrong = WhyNot(track.Keys[at], held);
                return false;
            }
            values[at] = value;
        }
        wrong = Fill(into, track, values, shape, kind) ?? "";
        return wrong.Length == 0;
    }

    /// <summary>Gives a track its keys and their handles; what is wrong with the first handle that is none.</summary>
    /// <param name="shape">What becomes of them on the way; null for nothing.</param>
    /// <param name="kind">The kind that they are of then.</param>
    private static string? Fill(AnimationTrack into, KeyedTrack track, TrackValue[] values, KeyShape? shape = null, ValueKind kind = default)
    {
        into.Update = track.Steps ? TrackUpdate.Discrete : TrackUpdate.Continuous;
        into.Keys.Capacity = values.Length;
        for (var at = 0; at < values.Length; at++) into.Keys.Add(new AnimationKey(track.Keys[at].Time, shape?.Of(values[at], kind) ?? values[at], track.Keys[at].Ease));
        string? wrong = null;
        for (var at = 0; at < values.Length; at++)
        {
            var key = track.Keys[at];
            if (key.In is null && key.Out is null) continue;
            var (comes, leaves) = (HandleOf(key, key.In, values[at].Kind, ref wrong), HandleOf(key, key.Out, values[at].Kind, ref wrong));
            into.SetHandles(at, shape is { } its ? new KeyHandles(its.Of(comes), its.Of(leaves)) : new KeyHandles(comes, leaves));
        }
        return wrong;
    }

    /// <summary>A handle in the shape of what its key holds: each part of it, and one number, the share of the way, for a rotation. Null for none, and beside a value that has no
    /// way to another.</summary>
    private static KeyHandle? HandleOf(in TimelineKey key, TimelineHandle? handle, ValueKind kind, ref string? wrong)
    {
        if (handle is not { } given || kind is ValueKind.None or ValueKind.Flag or ValueKind.Name) return null;
        var held = kind == ValueKind.Rotation ? ValueKind.Number : kind;
        using var document = Parse(given.Value);
        // A colour's of three numbers leaves how solid it is alone.
        if (AnimationFile.ValueOf(document.RootElement, held) is { } value && (value.Kind == held || (held == ValueKind.Color && value.Kind == ValueKind.Vector3)))
            return new KeyHandle(given.Time, value.Data);
        wrong ??= $"the handle [{TimelineText.Of(given.Time)}, {given.Value}] of the key at {TimelineText.Of(key.Time)} s is invalid. Expected its time in seconds and {(kind == ValueKind.Rotation ? "one number from 0 to 1" : NameOf(kind))}";
        return null;
    }

    public static string WhyNot(in TimelineKey key, ValueKind kind) => $"the key at {TimelineText.Of(key.Time)} s contains {key.Value}. Expected {NameOf(kind)}";

    /// <summary>A value in a scene's JSON as one of a kind; null where it is none.</summary>
    public static TrackValue? ValueOf(string json, ValueKind kind)
    {
        using var document = Parse(json);
        return AnimationFile.KeyValueOf(document.RootElement, kind) is { } value && value.Kind == kind ? value : null;
    }

    /// <summary>The kind of value that all keys of a track are by themselves, where nothing says what its field holds; none where they are of several, or have no way
    /// between them.</summary>
    public static ValueKind KindOf(KeyedTrack track)
    {
        var kinds = track.Keys.Select(static key => KindOf(key.Value)).Distinct().Take(2).ToArray();
        return kinds.Length == 1 ? kinds[0] : ValueKind.None;
    }

    private static ValueKind KindOf(string json)
    {
        using var document = Parse(json);
        var given = document.RootElement;
        var kind = given.ValueKind != JsonValueKind.Object ? ValueKind.None : given.EnumerateObject().Count() switch { 2 => ValueKind.Vector2, 3 => ValueKind.Vector3, _ => ValueKind.None };
        return AnimationFile.ValueOf(given, kind)?.Kind ?? ValueKind.None;
    }

    /// <summary>A value as the text that a scene would have.</summary>
    /// <param name="like">A key's JSON, for one that is written as that is: with names for its parts, or as a list.</param>
    /// <param name="isWhole">Whether the field holds whole numbers only.</param>
    public static string TextOf(in TrackValue value, string like, bool isWhole = false)
    {
        if (value.Kind == ValueKind.Number) return TimelineText.Of(isWhole ? MathF.Round(value.Number) : value.Number);
        var (numbers, count) = (value.Data, PartsOf(value.Kind));
        using var document = Parse(like);
        var given = document.RootElement;
        if (given.ValueKind == JsonValueKind.Object && given.EnumerateObject().Count() == count)
            return $"{{{string.Join(", ", given.EnumerateObject().Select(part => $"\"{part.Name}\": {TimelineText.Of(numbers[PlaceOf(part.Name)])}"))}}}";
        // A colour that was given without how solid it is stays so.
        if (value.Kind == ValueKind.Color && given.ValueKind == JsonValueKind.Array) count = given.GetArrayLength();
        return $"[{string.Join(", ", Enumerable.Range(0, count).Select(at => TimelineText.Of(numbers[at])))}]";
    }

    /// <summary>Whether a track has just what its keys say at each time.</summary>
    public static bool IsAsKeyed(ValueTrack track) => track.Steps && track is { Changes: null, Angles: false, Over: TrackOver.Set };

    private static int PartsOf(ValueKind kind) => kind switch { ValueKind.Vector2 => 2, ValueKind.Vector3 => 3, _ => MostNumbers };

    /// <summary>Which of a value's numbers a scene calls by the name of a vector's part or a colour's.</summary>
    private static int PlaceOf(string part) => Math.Max("xyzw".IndexOf(part, StringComparison.OrdinalIgnoreCase), "rgba".IndexOf(part, StringComparison.OrdinalIgnoreCase));

    /// <summary>A value as the JSON of the object that holds it under a name.</summary>
    public static string Around(string name, string json) => new StringBuilder("{\"").Append(JsonEncodedText.Encode(name)).Append("\":").Append(json).Append('}').ToString();

    /// <summary>Reads what stands in a file as a person wrote it, with the comments that it has.</summary>
    private static JsonDocument Parse(string json) => JsonDocument.Parse(json, HandWrittenJson.Document);

    public static string NameOf(ValueKind kind) => kind switch
    {
        ValueKind.Number => "a number",
        ValueKind.Vector2 => "two numbers",
        ValueKind.Vector3 => "three numbers",
        ValueKind.Rotation => "a rotation of four numbers",
        ValueKind.Vector4 => "four numbers",
        ValueKind.Color => "a colour",
        ValueKind.Flag => "true or false",
        _ => "a value of the field's type",
    };
}
