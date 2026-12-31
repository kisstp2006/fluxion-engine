// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline;

/// <summary>An object of a <c>.timeline</c> file, as a kind of track reads it: a field that is missing or wrong is told with the file, the line and
/// its place in it.</summary>
public sealed class TimelineObject
{
    private readonly TimelineSource _source;
    private readonly JsonElement _json;
    /// <summary>The keys and the places in lists that lead to it, <c>tracks/t3k9/keys/2</c>.</summary>
    private readonly string _place;

    internal TimelineObject(TimelineSource source, JsonElement json, string place)
    {
        (_source, _json, _place) = (source, json, place);
        if (json.ValueKind != JsonValueKind.Object) throw source.Wrong(place, "must be an object");
    }

    /// <summary>What the file is called in what is said of it.</summary>
    public string Source => _source.Name;

    internal string AllJson => _json.GetRawText();

    public bool Has(string field) => _json.TryGetProperty(field, out _);

    /// <summary>A text; empty where there is none.</summary>
    public string Text(string field)
    {
        if (!_json.TryGetProperty(field, out var value)) return "";
        return HandWrittenJson.TextOf(value) ?? throw Wrong(field, "must be a text");
    }

    /// <summary>A text that has to be there.</summary>
    public string Name(string field) => Text(field) is { Length: > 0 } name ? name : throw Wrong(field, "is missing");

    /// <summary>An asset that has to be there, as <c>uid://…</c>, with the part of it behind a <c>#</c> where it names one.</summary>
    public string Asset(string field)
    {
        var name = Name(field);
        return name.StartsWith(AssetId.Scheme, StringComparison.Ordinal) && AssetId.TryParse(AssetDatabase.FileOf(name), out _)
            ? name : throw Wrong(field, $"must be an asset ID, {AssetId.Scheme}…");
    }

    /// <summary>A number; <paramref name="usual"/> where there is none.</summary>
    public float Number(string field, float usual = 0)
    {
        if (!_json.TryGetProperty(field, out var value)) return usual;
        return HandWrittenJson.NumberOf(value) ?? throw Wrong(field, "must be a number");
    }

    /// <summary>Seconds, never less than nought; nought where there are none.</summary>
    public float Seconds(string field)
    {
        var seconds = Number(field);
        return seconds >= 0 ? seconds : throw Wrong(field, "must be a time in seconds, 0 or greater");
    }

    /// <summary>Seconds that have to be there.</summary>
    public float Time(string field) => Has(field) ? Seconds(field) : throw Wrong(field, "is missing");

    public bool Flag(string field)
    {
        if (!_json.TryGetProperty(field, out var value)) return false;
        return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw Wrong(field, "must be true or false");
    }

    /// <summary>A colour as <c>#ffcc66</c>; empty where there is none.</summary>
    public string Color(string field)
    {
        var color = Text(field);
        return color.Length == 0 || KeyValues.ValueOf(TimelineText.Quoted(color), ValueKind.Color) is not null ? color : throw Wrong(field, "must be a color such as #ffcc66");
    }

    /// <summary>An object that has to be there.</summary>
    public TimelineObject Object(string field) => _json.TryGetProperty(field, out var value) ? new(_source, value, Place(field)) : throw Wrong(field, "is missing");

    /// <summary>A place, <c>[0, 1.5, 0]</c>; nought where there is none.</summary>
    public Vector3 Vector(string field)
    {
        if (!_json.TryGetProperty(field, out var value)) return Vector3.Zero;
        if (KeyValues.ValueOf(value.GetRawText(), ValueKind.Vector3) is { } found) return found.Vector3;
        throw Wrong(field, "must be a list of three numbers, [x, y, z]");
    }

    /// <summary>The handle of a key, <c>[-0.4, 0]</c>; null where there is none.</summary>
    public TimelineHandle? Handle(string field)
    {
        if (!_json.TryGetProperty(field, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2 && HandWrittenJson.NumberOf(value[0]) is { } seconds)
            return new TimelineHandle(seconds, value[1].GetRawText());
        throw Wrong(field, "must be a list with the time and the value from the key, [seconds, value]");
    }

    /// <summary>Any value that has to be there, as its JSON.</summary>
    public string Json(string field) => _json.TryGetProperty(field, out var value) ? value.GetRawText() : throw Wrong(field, "is missing");

    /// <summary>The objects of a list; none where there is no such field.</summary>
    public IEnumerable<TimelineObject> List(string field)
    {
        if (!_json.TryGetProperty(field, out var list)) yield break;
        if (list.ValueKind != JsonValueKind.Array) throw Wrong(field, "must be a list");
        var at = 0;
        foreach (var item in list.EnumerateArray()) yield return new TimelineObject(_source, item, $"{Place(field)}/{at++}");
    }

    /// <summary>The objects of an object by their names, in the file's order; none where there is no such field.</summary>
    public IEnumerable<(string Name, TimelineObject Object)> Named(string field)
    {
        if (!_json.TryGetProperty(field, out var all)) yield break;
        if (all.ValueKind != JsonValueKind.Object) throw Wrong(field, "must be an object with a name for each item");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in all.EnumerateObject())
        {
            var name = NameOf(item, field);
            var place = $"{Place(field)}/{name}";
            if (!names.Add(name)) throw _source.Wrong(place, "is defined twice");
            yield return (name, new TimelineObject(_source, item.Value, place));
        }
    }

    /// <summary>Texts by their names, in the file's order; none where there is no such field.</summary>
    public IEnumerable<(string Name, string Text)> Texts(string field)
    {
        if (!_json.TryGetProperty(field, out var all)) yield break;
        if (all.ValueKind != JsonValueKind.Object) throw Wrong(field, "must be an object with names");
        var texts = new TimelineObject(_source, all, Place(field));
        foreach (var item in all.EnumerateObject())
        {
            var name = NameOf(item, field);
            yield return (name, texts.Text(name));
        }
    }

    private string NameOf(JsonProperty item, string field)
    {
        try
        {
            return item.Name;
        }
        catch (InvalidOperationException)
        {
            throw Wrong(field, "has a name with half of a letter that takes two");
        }
    }

    /// <summary>What to throw of a field that holds what it cannot.</summary>
    public InvalidDataException Wrong(string field, string what) => _source.Wrong(Place(field), what);

    private string Place(string field) => _place.Length == 0 ? field : $"{_place}/{field}";
}

/// <summary>The file that is read, for the line of a fault.</summary>
internal sealed class TimelineSource(ReadOnlyMemory<byte> bytes, string name)
{
    public string Name { get; } = name;

    public InvalidDataException Wrong(string place, string what) => new($"{Name}, line {LineOf(place)}: {place} {what}");

    /// <summary>The line on which the value at a place begins, from one; that of the nearest around it that is there.</summary>
    private int LineOf(string place)
    {
        var json = new Utf8JsonReader(bytes.Span, HandWrittenJson.Reader);
        json.Read();
        var start = json.TokenStartIndex;
        foreach (var step in place.Split('/'))
        {
            if (!TryEnter(ref json, step)) break;
            start = json.TokenStartIndex;
        }
        return 1 + bytes.Span[..(int)start].Count((byte)'\n');
    }

    /// <summary>From the start of an object or a list to the value of a key or at a place in it: false, and anywhere, where there is none.</summary>
    private static bool TryEnter(ref Utf8JsonReader json, string step)
    {
        var isList = json.TokenType == JsonTokenType.StartArray;
        if (!isList && json.TokenType != JsonTokenType.StartObject) return false;
        for (var at = 0; json.Read() && json.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray); at++)
        {
            var isIt = isList ? at.ToString(System.Globalization.CultureInfo.InvariantCulture) == step : json.ValueTextEquals(Encoding.UTF8.GetBytes(step));
            if (!isList) json.Read();
            if (isIt) return true;
            json.Skip();
        }
        return false;
    }
}
