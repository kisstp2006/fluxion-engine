// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Plugins.Kernel;

/// <summary>A plugin's files, read without its serializer, which would remember the types it was used with and so hold a
/// plugin's code in memory. People write such files too, so comments and a last comma are taken.</summary>
internal static class JsonFile
{
    private static readonly JsonDocumentOptions AsPeopleWrite = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static T Read<T>(string file, Func<JsonElement, T> take)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file), AsPeopleWrite);
            return take(document.RootElement);
        }
        catch (JsonException error)
        {
            // Its own message ends with the line counted from 0.
            var message = error.Message.Split(" LineNumber:")[0];
            throw new PluginCardException(file, error.LineNumber is { } line ? $"line {line + 1}: {message}" : message);
        }
        // The second is what .NET throws for a text with half a character in it, as "\ud800".
        catch (Exception error) when (error is FormatException and not PluginCardException or InvalidOperationException)
        {
            throw new PluginCardException(file, error.Message);
        }
    }

    /// <summary>The object an element must be, by its name in the file.</summary>
    public static JsonElement.ObjectEnumerator Members(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object ? element.EnumerateObject() : throw new FormatException($"{name} is to be an object, in {{ }}");

    public static JsonElement.ArrayEnumerator Items(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : throw new FormatException($"{name} is to be a list, in [ ]");

    public static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.String ? element.GetString()! : throw new FormatException($"{name} is to be a text, in quotes");
}
