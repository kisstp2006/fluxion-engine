// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A field of an object or an item of a list: where its key and its value stand in the text. An item of a
/// list is named by its number, and has no key.</summary>
internal readonly record struct SceneItem(string Name, int Start, int KeyEnd, int ValueStart, int ValueEnd)
{
    public SceneItem Moved(int by) => new(Name, Start + by, KeyEnd + by, ValueStart + by, ValueEnd + by);
}

/// <summary>What an object or a list holds, and where it opens and closes: <see cref="Open"/> is behind its first
/// bracket and <see cref="Close"/> at its last.</summary>
internal sealed record SceneItems(bool IsList, int Open, int Close, List<SceneItem> All)
{
    /// <summary>Of a key written twice the last one counts, as it does for the engine.</summary>
    public int IndexOf(string name) =>
        !IsList ? All.FindLastIndex(item => item.Name == name) : int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var place) && place < All.Count && All[place].Name == name ? place : -1;

    public int EndBefore(int index) => index == 0 ? Open : All[index - 1].ValueEnd;
    public int StartOf(int index) => index == All.Count ? Close : All[index].Start;

    /// <summary>What is left after an item was taken out of the text, which is shorter by so much from there on.</summary>
    public SceneItems Without(int index, int shorter) => this with
    {
        Close = Close - shorter,
        All = [.. All[..index], .. All[(index + 1)..].Select(item => item.Moved(-shorter))],
    };
}

/// <summary>Finds things in a scene's text, which may have comments and trailing commas, as the engine reads it.</summary>
internal static class SceneSyntax
{
    public const string Header = "fluxion_scene", Entities = "entities";
    public const string Uuid = "uuid", Parent = "parent", Name = "name", Instance = "instance", Locked = "locked";
    public const string Removed = "removed", RemovedGroups = "removed_groups", Scripts = "scripts", Changes = "changes";
    public const string Path = "path", Deleted = "deleted", Type = "type";
    public const int Version = 3;
    private const int Quotes = 2;
    private const int UuidLength = 36, UuidLengthBare = 32, UuidLengthInBraces = 38;

    public static readonly JsonReaderOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    public static readonly JsonDocumentOptions ReadingValues = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>Where a file's text starts, behind the mark some editors put before it.</summary>
    public static int StartOf(ReadOnlySpan<byte> text) => text.StartsWith(ByteOrderMark) ? ByteOrderMark.Length : 0;

    /// <summary>How a text ends its lines.</summary>
    public static string NewLineOf(ReadOnlySpan<byte> text) => text.IndexOf((byte)'\n') is > 0 and var end && text[end - 1] == '\r' ? "\r\n" : "\n";

    /// <summary>The first place where a text is not UTF-8; -1 for none.</summary>
    public static int IndexOfNoLetter(byte[] text)
    {
        try
        {
            StrictUtf8.GetCharCount(text);
            return -1;
        }
        catch (DecoderFallbackException wrong)
        {
            return wrong.Index;
        }
    }

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>As many as most things have, so that the list of them is made once.</summary>
    private const int UsualItems = 8;

    /// <summary>What the object or list at <paramref name="start"/> holds; null when neither starts there.</summary>
    public static SceneItems? ItemsAt(ReadOnlySpan<byte> text, int start)
    {
        if (text[start] is not ((byte)'{' or (byte)'[')) return null;
        var json = new Utf8JsonReader(text[start..], Reading);
        json.Read();
        return ItemsOf(ref json, start);
    }

    /// <summary>The same for the object or list that a reader has come to, which goes on to where that ends.</summary>
    /// <param name="start">Where the text of the reader begins.</param>
    public static SceneItems ItemsOf(ref Utf8JsonReader json, int start)
    {
        var isList = json.TokenType == JsonTokenType.StartArray;
        var open = start + (int)json.TokenStartIndex + 1;
        var items = new List<SceneItem>(UsualItems);
        while (json.Read() && json.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray))
        {
            var itemStart = start + (int)json.TokenStartIndex;
            var (name, keyEnd) = (items.Count.ToString(CultureInfo.InvariantCulture), itemStart);
            if (!isList)
            {
                (name, keyEnd) = (TextOf(ref json), itemStart + json.ValueSpan.Length + Quotes);
                json.Read();
            }
            var (valueStart, valueEnd) = SkipValue(ref json);
            items.Add(new(name, itemStart, keyEnd, start + valueStart, start + valueEnd));
        }
        return new(isList, open, start + (int)json.TokenStartIndex, items);
    }

    /// <summary>One of what <see cref="ItemsAt"/> would give, by its name, without the others: of ten thousand picked things each is asked for many.</summary>
    public static bool TryFindItem(ReadOnlySpan<byte> text, int start, string name, out SceneItem found)
    {
        found = default;
        if (text[start] is not ((byte)'{' or (byte)'[')) return false;
        var isList = text[start] == '[';
        const int None = -1;
        var wanted = isList && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == name ? number : None;
        if (isList && wanted == None) return false;
        var json = new Utf8JsonReader(text[start..], Reading);
        json.Read();
        var isFound = false;
        for (var place = 0; json.Read() && json.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray); place++)
        {
            var itemStart = start + (int)json.TokenStartIndex;
            var (isWanted, keyEnd) = (place == wanted, itemStart);
            if (!isList)
            {
                (isWanted, keyEnd) = (IsText(ref json, name), itemStart + json.ValueSpan.Length + Quotes);
                json.Read();
            }
            var (valueStart, valueEnd) = SkipValue(ref json);
            if (!isWanted) continue;
            (found, isFound) = (new(name, itemStart, keyEnd, start + valueStart, start + valueEnd), true);
            if (isList) return true;
        }
        return isFound;
    }

    /// <summary>Passes over the value the reader is at, and says where it starts and ends.</summary>
    public static (int Start, int End) SkipValue(ref Utf8JsonReader json)
    {
        var start = (int)json.TokenStartIndex;
        if (json.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
        {
            json.Skip();
            return (start, (int)json.TokenStartIndex + 1);
        }
        return (start, start + json.ValueSpan.Length + (json.TokenType == JsonTokenType.String ? Quotes : 0));
    }

    /// <summary>Finds the value at a path in the object or list at <paramref name="start"/>.</summary>
    public static bool TryFind(ReadOnlySpan<byte> text, int start, ReadOnlySpan<string> path, out SceneItem found)
    {
        found = default;
        foreach (var name in path)
        {
            if (!TryFindItem(text, start, name, out found)) return false;
            start = found.ValueStart;
        }
        return true;
    }

    /// <summary>A path's parts: <c>scripts/0/Health</c> is three. A key with a slash in it is <c>Body~1Skin</c>, and one with a
    /// tilde <c>~0</c>.</summary>
    public static string[] Split(string path)
    {
        var names = path.Split('/');
        if (names.Contains("")) throw new ArgumentException($"\"{path}\" is no path of a value, such as Sprite/color");
        if (path.Contains('~'))
            for (var at = 0; at < names.Length; at++) names[at] = names[at].Replace("~1", "/").Replace("~0", "~");
        return names;
    }

    /// <summary>A key as it stands in a path.</summary>
    public static string PathOf(string key) => key.Contains('~') || key.Contains('/') ? key.Replace("~", "~0").Replace("/", "~1") : key;

    /// <summary>Whether two values mean the same, however they are written: 1 is 1.0. Those with half a letter in an escape are
    /// not compared.</summary>
    public static bool Same(ReadOnlyMemory<byte> first, ReadOnlyMemory<byte> second)
    {
        if (first.Span.SequenceEqual(second.Span)) return true;
        if (IsPlainNumber(first.Span) && IsPlainNumber(second.Span)) return IsSameNumber(first.Span, second.Span);
        using var one = JsonDocument.Parse(first, ReadingValues);
        using var other = JsonDocument.Parse(second, ReadingValues);
        try
        {
            return JsonElement.DeepEquals(one.RootElement, other.RootElement);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Whether a number has no exponent and is no nought below nought: such two are the same when their digits are, without what adds nothing.</summary>
    public static bool IsPlainNumber(ReadOnlySpan<byte> value) => value.IndexOfAnyExcept("-0123456789."u8) < 0 && value.IndexOfAnyExcept("-0."u8) >= 0;
    public static bool IsPlainNumber(ReadOnlySpan<char> value) => value.IndexOfAnyExcept("-0123456789.") < 0 && value.IndexOfAnyExcept("-0.") >= 0;

    /// <summary>Whether so many bytes are a number of JSON.</summary>
    public static bool IsNumber(ReadOnlySpan<byte> value)
    {
        try
        {
            var json = new Utf8JsonReader(value);
            return json.Read() && json.TokenType == JsonTokenType.Number && json.BytesConsumed == value.Length;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Whether two plain numbers are one.</summary>
    public static bool IsSameNumber(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) => WithoutEnd(first).SequenceEqual(WithoutEnd(second));

    private static ReadOnlySpan<byte> WithoutEnd(ReadOnlySpan<byte> number) => number.Contains((byte)'.') ? number.TrimEnd((byte)'0').TrimEnd((byte)'.') : number;

    /// <summary>The text the reader is at. One with half a letter in an escape, as <c>\ud83d</c>, is valid JSON but no text,
    /// and is given as it is written.</summary>
    public static string TextOf(ref Utf8JsonReader json)
    {
        try
        {
            return json.GetString()!;
        }
        catch (InvalidOperationException)
        {
            return Encoding.UTF8.GetString(json.ValueSpan);
        }
    }

    public static bool IsText(ref Utf8JsonReader json, string text) => json.ValueIsEscaped ? TextOf(ref json) == text : json.ValueTextEquals(text);

    /// <summary>The UUID a value is, or null: the nil one names nothing.</summary>
    public static Guid? UuidOf(ref Utf8JsonReader json)
    {
        // Every text of a scene may come here, and only one as long as a UUID is worth a closer look.
        if (json.TokenType != JsonTokenType.String || !json.ValueIsEscaped && json.ValueSpan.Length is not (UuidLength or UuidLengthBare or UuidLengthInBraces)) return null;
        return Guid.TryParse(TextOf(ref json), out var uuid) && uuid != Guid.Empty ? uuid : null;
    }

    /// <summary>What a JSON reader says is wrong, without the place it adds, which counts from 0.</summary>
    public static string ReasonOf(JsonException wrong)
    {
        var place = wrong.Message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        return place < 0 ? wrong.Message : wrong.Message[..place];
    }
}
