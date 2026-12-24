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
}
