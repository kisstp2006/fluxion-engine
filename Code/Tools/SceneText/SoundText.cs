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
        while (text[at] is not ((byte)'}' or (byte)']'))
        {
            var (itemStart, keyEnd) = (at, at);
            string name;
            if (isList) name = items.Count.ToString(CultureInfo.InvariantCulture);
            else
            {
                keyEnd = EndOfText(text, at);
                name = NameOf(text[at..keyEnd]);
                at = NextFrom(text, keyEnd);
            }
            var end = EndOfValue(text, at);
            items.Add(new(name, itemStart, keyEnd, at, end));
            at = NextFrom(text, end);
        }
        return new(isList, start + 1, at, items);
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
