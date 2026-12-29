// SPDX-License-Identifier: MIT OR Apache-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Fluxion.Core.Generators;

/// <summary>Just enough JSON for the files whose names go into code, as the engine reads them: objects, arrays, strings, numbers, flags and
/// null, with comments and trailing commas allowed. What is no JSON throws <see cref="FormatException"/>.</summary>
internal sealed class SmallJson(string text)
{
    /// <summary>A file that is one object; null for one that is none, or no JSON.</summary>
    public static Dictionary<string, object?>? TryRead(string text)
    {
        try
        {
            return new SmallJson(text).Read() as Dictionary<string, object?>;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string? Text(Dictionary<string, object?> json, string key) => json.TryGetValue(key, out var value) ? value as string : null;

    public static List<object?> Items(Dictionary<string, object?> json, string key) =>
        json.TryGetValue(key, out var value) && value is List<object?> items ? items : [];

    /// <summary>The objects of a list.</summary>
    public static IEnumerable<Dictionary<string, object?>> Objects(Dictionary<string, object?> json, string key) => Items(json, key).OfType<Dictionary<string, object?>>();

    private int _at;

    public object? Read()
    {
        var value = Value();
        Space();
        if (_at < text.Length) throw new FormatException("more after the value");
        return value;
    }

    private object? Value()
    {
        Space();
        if (_at >= text.Length) throw new FormatException("ends early");
        switch (text[_at])
        {
            case '{':
                return Object();
            case '[':
                return Array();
            case '"':
                return String();
            case 't':
                Word("true");
                return true;
            case 'f':
                Word("false");
                return false;
            case 'n':
                Word("null");
                return null;
            default:
                return Number();
        }
    }

    private Dictionary<string, object?> Object()
    {
        var made = new Dictionary<string, object?>(StringComparer.Ordinal);
        _at++;
        while (true)
        {
            Space();
            if (Take('}')) return made;
            var key = String();
            Space();
            if (!Take(':')) throw new FormatException("no colon");
            made[key] = Value();
            Space();
            if (Take(',')) continue;
            if (Take('}')) return made;
            throw new FormatException("no comma");
        }
    }

    private List<object?> Array()
    {
        var made = new List<object?>();
        _at++;
        while (true)
        {
            Space();
            if (Take(']')) return made;
            made.Add(Value());
            Space();
            if (Take(',')) continue;
            if (Take(']')) return made;
            throw new FormatException("no comma");
        }
    }

    private string String()
    {
        if (!Take('"')) throw new FormatException("no string");
        var built = new StringBuilder();
        while (_at < text.Length)
        {
            var letter = text[_at++];
            if (letter == '"') return built.ToString();
            if (letter != '\\')
            {
                built.Append(letter);
                continue;
            }
            if (_at >= text.Length) break;
            var escaped = text[_at++];
            switch (escaped)
            {
                case 'n':
                    built.Append('\n');
                    break;
                case 't':
                    built.Append('\t');
                    break;
                case 'r':
                    built.Append('\r');
                    break;
                case 'b':
                    built.Append('\b');
                    break;
                case 'f':
                    built.Append('\f');
                    break;
                case 'u' when _at + 4 <= text.Length:
                    built.Append((char)int.Parse(text.Substring(_at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    _at += 4;
                    break;
                default:
                    built.Append(escaped);
                    break;
            }
        }
        throw new FormatException("a string never ends");
    }

    private double Number()
    {
        var start = _at;
        while (_at < text.Length && "+-0123456789.eE".IndexOf(text[_at]) >= 0) _at++;
        if (start == _at || !double.TryParse(text.Substring(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            throw new FormatException("no number");
        return number;
    }

    private void Word(string word)
    {
        if (string.CompareOrdinal(text, _at, word, 0, word.Length) != 0) throw new FormatException("no " + word);
        _at += word.Length;
    }

    private bool Take(char wanted)
    {
        if (_at >= text.Length || text[_at] != wanted) return false;
        _at++;
        return true;
    }

    /// <summary>Past white space and comments.</summary>
    private void Space()
    {
        while (_at < text.Length)
        {
            if (char.IsWhiteSpace(text[_at])) _at++;
            else if (text[_at] == '/' && _at + 1 < text.Length && text[_at + 1] == '/')
                while (_at < text.Length && text[_at] != '\n') _at++;
            else if (text[_at] == '/' && _at + 1 < text.Length && text[_at + 1] == '*')
            {
                var end = text.IndexOf("*/", _at + 2, StringComparison.Ordinal);
                _at = end < 0 ? text.Length : end + 2;
            }
            else return;
        }
    }
}
