// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What is done with a component or a script that is kept as its text.</summary>
internal static class SceneText
{
    /// <summary>The object <paramref name="json"/> given over <paramref name="under"/>, field by field, as an instance's
    /// component is given over its own scene's.</summary>
    public static string Over(string under, string json)
    {
        using var below = JsonDocument.Parse(under, HandWrittenJson.Document);
        using var above = JsonDocument.Parse(json, HandWrittenJson.Document);
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            WriteOver(writer, below.RootElement, above.RootElement);
        return Encoding.UTF8.GetString(text.WrittenSpan);
    }

    /// <summary>The same JSON with each text in it that is one of these UUIDs made the other; all else is as it was, to the byte.</summary>
    public static string Renamed(string json, IReadOnlyDictionary<Uuid, Uuid> names)
    {
        var text = Encoding.UTF8.GetBytes(json);
        var renamed = new ArrayBufferWriter<byte>(text.Length);
        var copied = 0;
        var reader = new Utf8JsonReader(text, HandWrittenJson.Reader);
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.String || !Uuid.TryParse(reader.GetString(), out var uuid) || !names.TryGetValue(uuid, out var other)) continue;
            // Between its quotes.
            var start = (int)reader.TokenStartIndex + 1;
            renamed.Write(text.AsSpan(copied..start));
            Encoding.UTF8.GetBytes(other.ToString(), renamed);
            copied = start + reader.ValueSpan.Length;
        }
        if (copied == 0) return json;
        renamed.Write(text.AsSpan(copied));
        return Encoding.UTF8.GetString(renamed.WrittenSpan);
    }

    /// <summary>The type a script's text says, or null.</summary>

    public static string? TypeOf(string script)
    {
        using var parsed = JsonDocument.Parse(script, HandWrittenJson.Document);
        return parsed.RootElement.ValueKind == JsonValueKind.Object && parsed.RootElement.TryGetProperty(Scene.ScriptTypeKey, out var type)
            && type.ValueKind == JsonValueKind.String ? type.GetString() : null;
    }

    /// <summary>Whether a component is switched on in its text, as one is that does not say it.</summary>
    public static bool IsOn(string component)
    {
        using var parsed = JsonDocument.Parse(component, HandWrittenJson.Document);
        return parsed.RootElement.ValueKind != JsonValueKind.Object || !parsed.RootElement.TryGetProperty(Scene.EnabledKey, out var on) || on.ValueKind != JsonValueKind.False;
    }

    private static void WriteOver(Utf8JsonWriter writer, JsonElement below, JsonElement above)
    {
        if (below.ValueKind != JsonValueKind.Object || above.ValueKind != JsonValueKind.Object)
        {
            above.WriteTo(writer);
            return;
        }
        writer.WriteStartObject();
        foreach (var field in below.EnumerateObject())
        {
            writer.WritePropertyName(field.Name);
            if (above.TryGetProperty(field.Name, out var given)) WriteOver(writer, field.Value, given);
            else field.Value.WriteTo(writer);
        }
        foreach (var field in above.EnumerateObject())
            if (!below.TryGetProperty(field.Name, out _)) field.WriteTo(writer);
        writer.WriteEndObject();
    }
}
