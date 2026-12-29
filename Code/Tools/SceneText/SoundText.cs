// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>Finds what a list or an object holds in a text that was read before, and is known to be whole: what lies in a value is passed over from bracket to bracket, which is
/// several times as fast as to read it. An act on a list of thousands asks for it, with every frame of a drag.</summary>
internal static class SoundText
{
    private static readonly SearchValues<byte> Brackets = SearchValues.Create("{}[]\"/"u8), TextEnds = SearchValues.Create("\"\\"u8), LineEnds = SearchValues.Create("\r\n"u8);
    /// <summary>What ends a number, a truth or a null; and what stands between two things.</summary>
    private static readonly SearchValues<byte> WordEnds = SearchValues.Create(" \t\r\n,:]}/"u8), Between = SearchValues.Create(" \t\r\n,:"u8);
    private const int UsualItems = 8;

    /// <summary>The same as <see cref="SceneSyntax.ItemsAt"/> gives.</summary>
    public static SceneItems? ItemsAt(ReadOnlySpan<byte> text, int start)
    {
        if (text[start] is not ((byte)'{' or (byte)'[')) return null;
        var isList = text[start] == '[';
        var items = new List<SceneItem>(UsualItems);
        var at = NextFrom(text, start + 1);
        while (Passed(text, ref at, isList) is { } item)
            items.Add(item with { Name = isList ? items.Count.ToString(CultureInfo.InvariantCulture) : NameOf(text[item.Start..item.KeyEnd]) });
        return new(isList, start + 1, at, items);
    }

    /// <summary>The same as <see cref="SceneSyntax.TryFindItem"/> gives: one item without the others.</summary>
    public static bool TryFindItem(ReadOnlySpan<byte> text, int start, string name, out SceneItem found)
    {
        found = default;
        if (text[start] is not ((byte)'{' or (byte)'[')) return false;
        var (isList, isFound) = (text[start] == '[', false);
        var wanted = isList && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == name ? number : -1;
        if (isList && wanted < 0) return false;
        var at = NextFrom(text, start + 1);
        for (var place = 0; Passed(text, ref at, isList) is { } item; place++)
        {
            if (isList ? place != wanted : NameOf(text[item.Start..item.KeyEnd]) != name) continue;
            (found, isFound) = (item with { Name = name }, true);
            // Of a key written twice the last one counts.
            if (isList) return true;
        }
        return isFound;
    }

    /// <summary>Passes over one item, whose name is still to be read; null at the end of all.</summary>
    private static SceneItem? Passed(ReadOnlySpan<byte> text, ref int at, bool isList)
    {
        if (text[at] is (byte)'}' or (byte)']') return null;
        var (start, keyEnd) = (at, at);
        if (!isList)
        {
            keyEnd = EndOfText(text, at);
            at = NextFrom(text, keyEnd);
        }
        var valueStart = at;
        var end = EndOfValue(text, at);
        at = NextFrom(text, end);
        return new("", start, keyEnd, valueStart, end);
    }

    /// <summary>Passes over spaces, commas, colons and comments.</summary>
    private static int NextFrom(ReadOnlySpan<byte> text, int at)
    {
        while (true)
        {
            at += text[at..].IndexOfAnyExcept(Between);
            if (text[at] != '/') return at;
            at = EndOfComment(text, at);
        }
    }

    private static int EndOfComment(ReadOnlySpan<byte> text, int at)
    {
        const int Mark = 2;
        var isLine = text[at + 1] == '/';
        var length = isLine ? text[at..].IndexOfAny(LineEnds) : text[(at + Mark)..].IndexOf("*/"u8);
        return length < 0 ? text.Length : isLine ? at + length : at + Mark + length + Mark;
    }

    /// <param name="at">Where its first quote stands.</param>
    /// <returns>The place behind its last one.</returns>
    private static int EndOfText(ReadOnlySpan<byte> text, int at)
    {
        const int Escape = 2;
        at++;
        while (true)
        {
            at += text[at..].IndexOfAny(TextEnds);
            if (text[at] == '"') return at + 1;
            at += Escape;
        }
    }

    private static int EndOfValue(ReadOnlySpan<byte> text, int at)
    {
        if (text[at] == '"') return EndOfText(text, at);
        if (text[at] is not ((byte)'{' or (byte)'[')) return text[at..].IndexOfAny(WordEnds) is >= 0 and var length ? at + length : text.Length;
        for (var depth = 0; ;)
        {
            at += text[at..].IndexOfAny(Brackets);
            switch (text[at])
            {
                case (byte)'"': at = EndOfText(text, at); break;
                case (byte)'/': at = EndOfComment(text, at); break;
                case (byte)'{' or (byte)'[':
                    (at, depth) = (at + 1, depth + 1);
                    break;
                default:
                    at++;
                    if (--depth == 0) return at;
                    break;
            }
        }
    }

    /// <param name="key">With its quotes.</param>
    private static string NameOf(ReadOnlySpan<byte> key)
    {
        if (!key.Contains((byte)'\\')) return Encoding.UTF8.GetString(key[1..^1]);
        var json = new Utf8JsonReader(key);
        json.Read();
        return SceneSyntax.TextOf(ref json);
    }
}
