// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Upgrades;

/// <summary>A key or a text in a JSON file, with where it stands.</summary>
/// <param name="Path">The keys that lead to it, itself included where it is a key; <see cref="JsonPlaces.Item"/> for an item of a list.</param>
/// <param name="Text">The key, or the text.</param>
/// <param name="Start">The first byte of the token, with its quotes.</param>
/// <param name="ValueStart">Of a key: the first byte of its value.</param>
internal readonly record struct JsonPlace(string[] Path, string Text, bool IsKey, int Start, int Length, int ValueStart = 0, int ValueEnd = 0);

/// <summary>Walks through a JSON file and tells where each key and each text stands, so that they can be changed without writing the rest anew.</summary>
internal static class JsonPlaces
{
    public const string Item = "*";
    private const byte Opens = (byte)'{';
    private static readonly JsonReaderOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    private static ReadOnlySpan<byte> Mark => [0xEF, 0xBB, 0xBF];

    /// <summary>Whether a file seems to be one: it begins with an object.</summary>
    public static bool IsJson(ReadOnlySpan<byte> bytes) => bytes[StartOf(bytes)..].TrimStart(" \t\r\n"u8) is [Opens, ..];

    /// <summary>All keys and texts in the order they stand. None for a file that is broken: what is wrong with it is told where it is used.</summary>
    public static IReadOnlyList<JsonPlace> In(byte[] bytes)
    {
        var found = new List<JsonPlace>();
        var start = StartOf(bytes);
        var json = new Utf8JsonReader(bytes.AsSpan(start), Reading);
        try
        {
            if (json.Read()) Walk(ref json, [], start, found);
            return found;
        }
        catch (JsonException) { return []; }
    }

    private static int StartOf(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Mark) ? Mark.Length : 0;

    private static void Walk(ref Utf8JsonReader json, string[] path, int start, List<JsonPlace> found)
    {
        switch (json.TokenType)
        {
            case JsonTokenType.String:
                found.Add(new(path, json.GetString()!, IsKey: false, start + (int)json.TokenStartIndex, (int)(json.BytesConsumed - json.TokenStartIndex)));
                break;
            case JsonTokenType.StartObject:
                while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
                {
                    var (key, at, length) = (json.GetString()!, start + (int)json.TokenStartIndex, json.ValueSpan.Length + "\"\"".Length);
                    string[] own = [.. path, key];
                    var place = found.Count;
                    json.Read();
                    var value = start + (int)json.TokenStartIndex;
                    found.Add(default);
                    Walk(ref json, own, start, found);
                    found[place] = new(own, key, IsKey: true, at, length, value, start + (int)json.BytesConsumed);
                }
                break;
            case JsonTokenType.StartArray:
                string[] item = [.. path, Item];
                while (json.Read() && json.TokenType != JsonTokenType.EndArray) Walk(ref json, item, start, found);
                break;
        }
    }
}
