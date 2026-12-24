// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>What stands between two items of an object or a list: spaces, line breaks, comments and one comma. An item
/// is put in or taken out by writing the gap at its place anew, so that every comment about another item stays.</summary>
internal static class SceneGaps
{
    private static ReadOnlySpan<byte> Blanks => " \t\r\n"u8;
    private static ReadOnlySpan<byte> LineBreaks => "\r\n"u8;

    /// <summary>What a gap holds outside its comments: its first comma and line break, -1 for none, and where it ends.</summary>
    private readonly record struct Marks(int Comma, int LineBreak, bool HasComment, int End);

    private static Marks Read(ReadOnlySpan<byte> text)
    {
        var (comma, lineBreak, hasComment, at) = (-1, -1, false, 0);
        for (; at < text.Length; at++)
        {
            var letter = text[at];
            if (letter == ',')
            {
                if (comma < 0) comma = at;
            }
            else if (LineBreaks.Contains(letter))
            {
                if (lineBreak < 0) lineBreak = at;
            }
            else if (letter == '/')
            {
                hasComment = true;
                var comment = text[at..];
                // A comment to the end of its line leaves the line break to the gap.
                var length = comment[1] == '*' ? comment.IndexOf("*/"u8) + "*/".Length : comment.IndexOfAny(LineBreaks);
                at = length < 0 ? text.Length : at + length - 1;
            }
            else if (!Blanks.Contains(letter)) break;
        }
        return new(comma, lineBreak, hasComment, Math.Min(at, text.Length));
    }

    /// <summary>How long the gap a text starts with is.</summary>
    public static int LengthOf(ReadOnlySpan<byte> text) => Read(text).End;

    public static bool HasLineBreak(ReadOnlySpan<byte> gap) => Read(gap).LineBreak >= 0;

    /// <summary>What sets an item apart from the one before: the line break and indent, or the spaces, right before it.</summary>
    public static byte[] SeparatorOf(ReadOnlySpan<byte> gap)
    {
        var blanks = gap[(gap.LastIndexOfAnyExcept(Blanks) + 1)..];
        var line = blanks.LastIndexOf((byte)'\n');
        if (line > 0 && blanks[line - 1] == '\r') line--;
        return line < 0 ? blanks.ToArray() : blanks[line..].ToArray();
    }

    /// <summary>The indent a separator ends with; empty when it has no line break.</summary>
    public static byte[] IndentOf(ReadOnlySpan<byte> separator) =>
        separator.LastIndexOfAny(LineBreaks) is >= 0 and var line ? separator[(line + 1)..].ToArray() : [];

    /// <summary>The gaps before and after an item put into <paramref name="gap"/>. On lines of their own, the new item
    /// comes after the line of the one before it, whose comment stays with it.</summary>
    public static (byte[] Before, byte[] After) ForNewItem(ReadOnlySpan<byte> gap, ReadOnlySpan<byte> separator, bool hasPrevious, bool hasNext)
    {
        var marks = Read(gap);
        var place = marks.LineBreak >= 0 && HasLineBreak(separator) ? marks.LineBreak : 0;
        var commaIsBefore = marks.Comma >= 0 && marks.Comma < place;
        ReadOnlySpan<byte> commaBefore = hasPrevious && !commaIsBefore ? ","u8 : [];
        ReadOnlySpan<byte> commaAfter = commaIsBefore || hasNext && !hasPrevious ? ","u8 : [];
        return ([.. commaBefore, .. gap[..place], .. separator], [.. commaAfter, .. gap[place..]]);
    }

    /// <summary>The one gap left where an item is taken out from between two. The comments above it and behind it on
    /// its line go with it.</summary>
    public static byte[] WithoutItem(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, bool hasPrevious, bool hasNext)
    {
        var (marksBefore, marksAfter) = (Read(before), Read(after));
        if (!hasPrevious && !hasNext && !marksBefore.HasComment && !marksAfter.HasComment) return [];
        byte[] left;
        if (marksAfter.LineBreak >= 0)
        {
            var endOfLineBefore = marksBefore.LineBreak >= 0 ? before[..marksBefore.LineBreak] : before.TrimEnd(Blanks);
            left = [.. endOfLineBefore, .. after[marksAfter.LineBreak..]];
        }
        else if (hasNext || marksBefore.LineBreak >= 0) left = [.. before, .. marksAfter.HasComment ? after : []];
        else left = [.. before.TrimEnd(Blanks), .. after];
        var trailingComma = !hasNext && marksAfter.Comma >= 0;
        return WithCommas(left, hasPrevious && (hasNext || trailingComma) ? 1 : 0);
    }

    /// <summary>The gap with just so many commas, none or one.</summary>
    private static byte[] WithCommas(byte[] gap, int wanted)
    {
        var (from, kept) = (0, 0);
        while (Read(gap.AsSpan(from)).Comma is >= 0 and var comma)
        {
            comma += from;
            if (kept == wanted) gap = [.. gap[..comma], .. gap[(comma + 1)..]];
            else (kept, from) = (kept + 1, comma + 1);
        }
        return kept == wanted ? gap : [(byte)',', .. gap];
    }
}
