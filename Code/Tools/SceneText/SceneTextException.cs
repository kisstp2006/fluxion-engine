// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A file that cannot be read as a scene, or as JSON: what is wrong, and the line and column, counted from 1, where it is.</summary>
public sealed class SceneTextException(string file, int line, int column, string message)
    : FormatException($"{file}({line},{column}): {message}")
{
    public string File { get; } = file;
    public int Line { get; } = line;
    public int Column { get; } = column;
    /// <summary>What is wrong, without the place: for one who says that in words of its own.</summary>
    public string What { get; } = message;

    /// <summary>What is wrong at a place in a text.</summary>
    /// <param name="start">Where the text starts, behind its byte order mark.</param>
    internal static SceneTextException At(string file, ReadOnlySpan<byte> text, int start, int place, string message)
    {
        var before = text[..Math.Min(place, text.Length)];
        var line = before.LastIndexOf((byte)'\n') + 1;
        if (line == 0) line = Math.Min(start, before.Length);
        return new(file, before.Count((byte)'\n') + 1, Encoding.UTF8.GetCharCount(before[line..]) + 1, message);
    }

    /// <summary>As the JSON reader says it of the text from <paramref name="start"/> on.</summary>
    internal static SceneTextException Of(string file, ReadOnlySpan<byte> text, int start, JsonException wrong)
    {
        var line = 0;
        for (var before = wrong.LineNumber ?? 0; before > 0; before--) line += text[line..].IndexOf((byte)'\n') + 1;
        return At(file, text, start, line + (line == 0 ? start : 0) + (int)(wrong.BytePositionInLine ?? 0), SceneSyntax.ReasonOf(wrong));
    }
}
