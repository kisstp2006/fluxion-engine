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

    /// <summary>The track's keys to be sampled; null where one is no value of the kind, said in <paramref name="wrong"/>.</summary>
    public static AnimationTrack? Of(PropertyTrack track, ValueKind kind, out string wrong)
    {
        var made = new AnimationTrack("", track.Field) { Bone = track.Bone, Morph = track.Morph, Humanoid = track.Humanoid, Expression = track.Expression };
        return TryRead(track, kind, made, out wrong) ? made : null;
    }

    /// <summary>Puts a track's keys in <paramref name="into"/>: false where one is no value of the kind.</summary>
    public static bool TryRead(KeyedTrack track, ValueKind kind, AnimationTrack into, out string wrong)
    {
        var values = new TrackValue[track.Keys.Count];
        for (var at = 0; at < values.Length; at++)
        {
            if (ValueOf(track.Keys[at].Value, kind) is not { } value)
            {
                wrong = WhyNot(track.Keys[at], kind);
                return false;
            }
            values[at] = value;
        }
        wrong = Fill(into, track, values) ?? "";
        return wrong.Length == 0;
    }

    /// <summary>The way from each of a track's keys to the next, of values that were read already. A handle that is none is left out.</summary>
    public static AnimationTrack WayOf(KeyedTrack track, Func<int, TrackValue> valueAt)
    {
        var made = new AnimationTrack("", "");
        Fill(made, track, [.. Enumerable.Range(0, track.Keys.Count).Select(valueAt)]);
        return made;
    }

    /// <summary>Gives a track its keys and their handles; what is wrong with the first handle that is none.</summary>
    private static string? Fill(AnimationTrack into, KeyedTrack track, TrackValue[] values)
    {
        into.Update = track.Steps ? TrackUpdate.Discrete : TrackUpdate.Continuous;
        into.Keys.Capacity = values.Length;
        for (var at = 0; at < values.Length; at++) into.Keys.Add(new AnimationKey(track.Keys[at].Time, values[at], track.Keys[at].Ease));
        string? wrong = null;
        for (var at = 0; at < values.Length; at++)
        {
            var key = track.Keys[at];
            if (key.In is null && key.Out is null) continue;
            into.SetHandles(at, new KeyHandles(HandleOf(key, key.In, values[at].Kind, ref wrong), HandleOf(key, key.Out, values[at].Kind, ref wrong)));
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

    /// <summary>What a track has at a time as the text that a scene would have, written as its keys are.</summary>
    /// <param name="way">Its keys on their way to each other; null where each is held until the next.</param>
    /// <param name="isWhole">Whether the field holds whole numbers only.</param>
    public static string TextAt(KeyedTrack track, AnimationTrack? way, float time, bool isWhole = false)
    {
        var key = track.Keys[track.IndexAt(time)].Value;
        if (way is null || track.Steps) return key;
        var value = way.Sample(time);
        if (value.Kind == ValueKind.Number) return TimelineText.Of(isWhole ? MathF.Round(value.Number) : value.Number);
        using var document = Parse(key);
        var given = document.RootElement;
        if (given.ValueKind == JsonValueKind.Object)
            return $"{{{string.Join(", ", given.EnumerateObject().Select(part => $"\"{part.Name}\": {TimelineText.Of(value.Data[PlaceOf(part.Name)])}"))}}}";
        // A colour's letters say nothing of how many numbers there are to be.
        var count = given.ValueKind == JsonValueKind.Array ? given.GetArrayLength() : MostNumbers;
        return $"[{string.Join(", ", Enumerable.Range(0, count).Select(at => TimelineText.Of(value.Data[at])))}]";
    }

    /// <summary>Which of a value's numbers a scene calls by the name of a vector's part or a colour's.</summary>
    private static int PlaceOf(string part) => Math.Max("xyzw".IndexOf(part, StringComparison.OrdinalIgnoreCase), "rgba".IndexOf(part, StringComparison.OrdinalIgnoreCase));

    /// <summary>A value as the JSON of the object that holds it under a name.</summary>
    public static string Around(string name, string json) => new StringBuilder("{\"").Append(JsonEncodedText.Encode(name)).Append("\":").Append(json).Append('}').ToString();

    /// <summary>Reads what stands in a file as a person wrote it, with the comments that it has.</summary>
    private static JsonDocument Parse(string json) => JsonDocument.Parse(json, HandWrittenJson.Document);

    private static string NameOf(ValueKind kind) => kind switch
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
