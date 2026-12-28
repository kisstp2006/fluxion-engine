// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The keys of a track as values of the kind that its field holds, each read as a scene writes one: a vector and a rotation as
/// <c>{ "x": 1, "y": 2 }</c> with all of their numbers, or as the list of them, and a colour as a list too or as <c>#ffcc66</c>.</summary>
internal static class KeyValues
{
    private const int MostNumbers = 4;
    private static readonly string[] Members = ["x", "y", "z", "w"];

    /// <summary>The track's keys to be sampled; null where one is no value of the kind, said in <paramref name="wrong"/>.</summary>
    public static AnimationTrack? Of(PropertyTrack track, ValueKind kind, out string wrong)
    {
        var made = new AnimationTrack("", track.Field) { Bone = track.Bone, Morph = track.Morph, Humanoid = track.Humanoid, Expression = track.Expression };
        return TryRead(track, kind, made, out wrong) ? made : null;
    }

    /// <summary>Puts a track's keys in <paramref name="into"/>: false where one is no value of the kind.</summary>
    public static bool TryRead(KeyedTrack track, ValueKind kind, AnimationTrack into, out string wrong)
    {
        wrong = "";
        into.Update = track.Steps ? TrackUpdate.Discrete : TrackUpdate.Continuous;
        into.Keys.Capacity = track.Keys.Count;
        foreach (var key in track.Keys)
        {
            if (ValueOf(key.Value, kind) is not { } value)
            {
                wrong = $"the key at {TimelineText.Of(key.Time)} s holds {key.Value}, which is not {NameOf(kind)}";
                return false;
            }
            into.Keys.Add(new AnimationKey(key.Time, value, key.Ease));
        }
        return true;
    }

    /// <summary>A value in a scene's JSON as one of a kind; null where it is none.</summary>
    public static TrackValue? ValueOf(string json, ValueKind kind)
    {
        using var document = JsonDocument.Parse(json);
        var given = document.RootElement;
        if (kind == ValueKind.Flag)
            return given.ValueKind is JsonValueKind.True or JsonValueKind.False ? TrackValue.Of(given.GetBoolean()) : null;
        if (kind == ValueKind.Number) return given.ValueKind == JsonValueKind.Number ? TrackValue.Of(given.GetSingle()) : null;
        if (kind == ValueKind.Color && given.ValueKind == JsonValueKind.String) return AnimationFile.TryColor(given.GetString()!, out var color) ? TrackValue.OfColor(color) : null;
        var numbers = kind == ValueKind.Color ? Vector4.One : Vector4.Zero;
        return TryNumbers(given, ref numbers) is var count && Takes(kind, count) ? TrackValue.Raw(kind, numbers) : null;
    }

    private static bool Takes(ValueKind kind, int count) => kind switch
    {
        ValueKind.Vector2 => count == 2,
        ValueKind.Vector3 => count == 3,
        ValueKind.Color => count is 3 or 4,
        ValueKind.Rotation or ValueKind.Vector4 => count == 4,
        _ => false,
    };

    /// <summary>How many numbers a list or an object of x, y, z and w holds; nought for what is neither.</summary>
    private static int TryNumbers(JsonElement given, ref Vector4 numbers)
    {
        if (given.ValueKind == JsonValueKind.Object) return TryMembers(given, ref numbers);
        if (given.ValueKind != JsonValueKind.Array || given.GetArrayLength() > MostNumbers) return 0;
        var count = 0;
        foreach (var part in given.EnumerateArray())
        {
            if (part.ValueKind != JsonValueKind.Number) return 0;
            numbers[count++] = part.GetSingle();
        }
        return count;
    }

    private static int TryMembers(JsonElement given, ref Vector4 numbers)
    {
        var count = 0;
        foreach (var part in given.EnumerateObject())
        {
            var at = Array.IndexOf(Members, part.Name);
            if (at < 0 || part.Value.ValueKind != JsonValueKind.Number) return 0;
            numbers[at] = part.Value.GetSingle();
            count++;
        }
        // One left out is not known to be nought: a size's is one.
        return count > 0 && given.TryGetProperty(Members[count - 1], out _) ? count : 0;
    }

    private static string NameOf(ValueKind kind) => kind switch
    {
        ValueKind.Number => "a number",
        ValueKind.Vector2 => "two numbers",
        ValueKind.Vector3 => "three numbers",
        ValueKind.Rotation => "a rotation, four numbers",
        ValueKind.Vector4 => "four numbers",
        ValueKind.Color => "a colour",
        ValueKind.Flag => "true or false",
        _ => "what the field holds",
    };
}
