// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Core.Scenes;

/// <summary>What is done with a component or a script that is kept as its text.</summary>
internal static class SceneText
{
    private static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>The object <paramref name="json"/> given over <paramref name="under"/>, field by field, as an instance's
    /// component is given over its own scene's.</summary>
    public static string Over(string under, string json)
    {
        using var below = JsonDocument.Parse(under, Options);
        using var above = JsonDocument.Parse(json, Options);
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            WriteOver(writer, below.RootElement, above.RootElement);
        return Encoding.UTF8.GetString(text.WrittenSpan);
    }

    /// <summary>The type a script's text says, or null.</summary>
    public static string? TypeOf(string script)
    {
        using var parsed = JsonDocument.Parse(script, Options);
        return parsed.RootElement.ValueKind == JsonValueKind.Object && parsed.RootElement.TryGetProperty(Scene.ScriptTypeKey, out var type)
            && type.ValueKind == JsonValueKind.String ? type.GetString() : null;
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
