// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Plugins.Timeline;

/// <summary>Values as the JSON of a <c>.timeline</c> file.</summary>
internal static class TimelineText
{
    public static string Of(float number) => number.ToString("R", CultureInfo.InvariantCulture);

    public static string Of(Vector2 pair) => $"[{Of(pair.X)}, {Of(pair.Y)}]";

    /// <summary>Letters stay letters: only what JSON cannot hold is written another way.</summary>
    public static string Quoted(string text) => $"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}

/// <summary>Writes one object of a <c>.timeline</c> file on a line, and a list in it with each item on a line of its own: what a kind of track writes
/// itself with. What holds its usual value is left out.</summary>
public sealed class TimelineWriter
{
    private readonly StringBuilder _text;
    private readonly string _indent;
    private bool _isFirst = true;

    internal TimelineWriter(StringBuilder text, string indent) => (_text, _indent) = (text, indent);

    /// <summary>A field whose value is JSON already.</summary>
    public void Json(string field, string value)
    {
        _text.Append(_isFirst ? " " : ", ").Append(TimelineText.Quoted(field)).Append(": ").Append(value);
        _isFirst = false;
    }

    /// <summary>A text, left out where it is empty.</summary>
    public void Text(string field, string value)
    {
        if (value.Length > 0) Json(field, TimelineText.Quoted(value));
    }

    /// <summary>Several texts, left out where there are none.</summary>
    public void Texts(string field, IReadOnlyList<string> values)
    {
        if (values.Count > 0) Json(field, $"[{string.Join(", ", values.Select(TimelineText.Quoted))}]");
    }

    /// <summary>A number, left out where it is <paramref name="usual"/>.</summary>
    public void Number(string field, float value, float usual = 0)
    {
        if (value != usual) Json(field, TimelineText.Of(value));
    }

    /// <summary>Written only where it is so.</summary>
    public void Flag(string field, bool value)
    {
        if (value) Json(field, "true");
    }

    /// <summary>A place, left out where it is nought.</summary>
    public void Vector(string field, Vector3 value)
    {
        if (value != Vector3.Zero) Json(field, $"[{TimelineText.Of(value.X)}, {TimelineText.Of(value.Y)}, {TimelineText.Of(value.Z)}]");
    }

    /// <summary>The handle of a key, left out where there is none.</summary>
    public void Handle(string field, TimelineHandle? value)
    {
        if (value is { } handle) Json(field, $"[{TimelineText.Of(handle.Time)}, {handle.Value}]");
    }

    /// <summary>An object inside this one, on the same line.</summary>
    public void Object(string field, Action<TimelineWriter> write)
    {
        Json(field, "");
        OnOneLine(_text, _indent, write);
    }

    /// <summary>A list of objects, each on a line of its own.</summary>
    public void List<T>(string field, IReadOnlyList<T> items, Action<TimelineWriter, T> write)
    {
        Json(field, items.Count == 0 ? "[]" : "[");
        if (items.Count == 0) return;
        var inside = _indent + "  ";
        for (var at = 0; at < items.Count; at++)
        {
            _text.Append(at == 0 ? "\n" : ",\n").Append(inside);
            var item = items[at];
            OnOneLine(_text, inside, to => write(to, item));
        }
        _text.Append('\n').Append(_indent).Append(']');
    }

    internal static void OnOneLine(StringBuilder text, string indent, Action<TimelineWriter> write)
    {
        var inside = new TimelineWriter(text.Append('{'), indent);
        write(inside);
        text.Append(inside._isFirst ? "}" : " }");
    }
}
