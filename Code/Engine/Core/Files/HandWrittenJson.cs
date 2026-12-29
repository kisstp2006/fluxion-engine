// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Files;

/// <summary>How the JSON of files that people write is read: comments are passed over, and a comma may follow the last of a list
/// or an object.</summary>
public static class HandWrittenJson
{
    /// <summary>For a <see cref="JsonDocument"/>, or a <see cref="System.Text.Json.Nodes.JsonNode"/>.</summary>
    public static readonly JsonDocumentOptions Document = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>For a <see cref="Utf8JsonReader"/>.</summary>
    public static readonly JsonReaderOptions Reader = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>The text that a value is; null for one that is none, also where it has half of a letter that takes two, <c>"\ud800"</c>.</summary>
    public static string? TextOf(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String) return null;
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The number that a value is; null for one that is none, and for one that is greater than any number here, <c>1e999</c>.</summary>
    public static float? NumberOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var number) && float.IsFinite(number) ? number : null;
}
