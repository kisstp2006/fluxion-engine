// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>What stands between two items of an object or a list: spaces, line breaks, comments and one comma. An item
/// is put in or taken out by writing the gap at its place anew, so that every comment about another item stays.</summary>
internal static class SceneGaps
{
    private static ReadOnlySpan<byte> Blanks => " \t\r\n"u8;
    private static ReadOnlySpan<byte> LineBreaks => "\r\n"u8;

    /// <summary>What a gap holds outside its comments: its first comma and line break, and where it ends. When the item
    /// behind it goes, the gap stays up to Stays: the end of the line before, or of the last comment that blank lines set
    /// apart. Notes is where the comments right above the item start. What is not there is -1.</summary>
    private readonly record struct Marks(int Comma, int LineBreak, bool HasComment, int Stays, int Notes, int End);

    private static Marks Read(ReadOnlySpan<byte> text)
    {
        var (comma, lineBreak, stays, line, commentEnd, notes, at) = (-1, -1, -1, -1, -1, -1, 0);
        var isBlankLine = false;
        for (; at < text.Length; at++)
        {
            var letter = text[at];
            if (LineBreaks.Contains(letter))
            {
                if (lineBreak < 0) lineBreak = stays = at;
                if (letter != '\n') continue;
                if (isBlankLine) (stays, notes) = (Math.Max(stays, commentEnd), -1);
                (isBlankLine, line) = (true, at + 1);
            }
            else if (letter == ',')
            {
                if (comma < 0) comma = at;
                isBlankLine = false;
            }
            else if (letter == '/')
            {
                var comment = text[at..];
                // A comment to the end of its line leaves the line break to the gap.
                var length = comment[1] == '*' ? comment.IndexOf("*/"u8) + "*/".Length : comment.IndexOfAny(LineBreaks);
                commentEnd = length < 0 ? text.Length : at + length;
                if (notes < 0) notes = line;
                isBlankLine = false;
                at = commentEnd - 1;
            }
            else if (!Blanks.Contains(letter)) break;
        }
        return new(comma, lineBreak, commentEnd >= 0, stays, notes, Math.Min(at, text.Length));
    }

    /// <summary>How long the gap a text starts with is.</summary>
    public static int LengthOf(ReadOnlySpan<byte> text) => Read(text).End;

    public static bool HasLineBreak(ReadOnlySpan<byte> gap) => Read(gap).LineBreak >= 0;

    public static bool HasComment(ReadOnlySpan<byte> gap) => Read(gap).HasComment;

    public static bool HasComma(ReadOnlySpan<byte> gap) => Read(gap).Comma >= 0;

    /// <summary>What stands before an item from the end of the line above it on, without a comma; all of the gap where both share a line.</summary>
    public static byte[] LeadOf(ReadOnlySpan<byte> gap) => WithCommas(gap[Math.Max(Read(gap).LineBreak, 0)..].ToArray(), 0);

    /// <summary>The comments above an item that blank lines set apart from it, with the end of the line above them; empty for none.</summary>
    public static byte[] HeadingsIn(ReadOnlySpan<byte> gap) => Read(gap) is { LineBreak: >= 0 and var line, Stays: var stays } && stays > line ? WithCommas(gap[line..stays].ToArray(), 0) : [];

    /// <summary>All comments, from the start of the gap to the end of the last; empty for none.</summary>
    public static ReadOnlySpan<byte> CommentsIn(ReadOnlySpan<byte> gap) => gap[..(gap.LastIndexOfAnyExcept(Blanks) + 1)];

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

    /// <summary>The comments right above an item, with the line break and indent behind them.</summary>
    public static byte[] NotesAbove(ReadOnlySpan<byte> before) =>
        Read(before).Notes is >= 0 and var notes ? WithCommas(before[notes..].TrimStart(Blanks).ToArray(), 0) : [];

    /// <summary>The comments behind an item on its line. When the next item is on that line too, none is surely its own.</summary>
    public static byte[] NotesBehind(ReadOnlySpan<byte> after) =>
        Read(after).LineBreak is >= 0 and var line && Read(after[..line]).HasComment ? WithCommas(after[..line].ToArray(), 0) : [];

    /// <summary>The gaps before and after an item put into <paramref name="gap"/>. On lines of their own, the new item
    /// comes after the line of the one before it, whose comment stays with it. An item with <paramref name="notes"/> to
    /// stand behind it on its line needs a separator with a line break.</summary>
    public static (byte[] Before, byte[] After) ForNewItem(ReadOnlySpan<byte> gap, ReadOnlySpan<byte> separator, bool hasPrevious, bool hasNext, ReadOnlySpan<byte> notes = default)
    {
        var marks = Read(gap);
        var place = marks.LineBreak >= 0 && HasLineBreak(separator) ? marks.LineBreak : 0;
        var commaIsBefore = marks.Comma >= 0 && marks.Comma < place;
        ReadOnlySpan<byte> commaBefore = hasPrevious && !commaIsBefore ? ","u8 : [];
        ReadOnlySpan<byte> commaAfter = commaIsBefore || hasNext && !hasPrevious ? ","u8 : [];
        byte[] after = [.. commaAfter, .. gap[place..]];
        if (!notes.IsEmpty)
        {
            // The comma comes before the notes, and what follows on a line of its own.
            commaAfter = Read(after).Comma >= 0 ? ","u8 : [];
            after = WithCommas(after, 0);
            if (after.AsSpan().IndexOfAny(LineBreaks) != 0) after = [.. separator, .. after.AsSpan().TrimStart(Blanks)];
            after = [.. commaAfter, .. notes, .. after];
        }
        return ([.. commaBefore, .. gap[..place], .. separator], after);
    }

    /// <summary>The one gap left where an item is taken out from between two. The comments right above it and behind it on
    /// its line go with it; one that a blank line sets apart, such as a heading, stays.</summary>
    public static byte[] WithoutItem(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, bool hasPrevious, bool hasNext)
    {
        var (marksBefore, marksAfter) = (Read(before), Read(after));
        if (!hasPrevious && !hasNext && !marksBefore.HasComment && !marksAfter.HasComment) return [];
        byte[] left;
        if (marksAfter.LineBreak >= 0)
        {
            var stays = marksBefore.LineBreak >= 0 ? before[..marksBefore.Stays] : before.TrimEnd(Blanks);
            var rest = after[marksAfter.LineBreak..];
            var nextLine = rest.IndexOf((byte)'\n') + 1;
            // Without a blank line between, what was set apart would become the next item's.
            var isTooNear = marksBefore.Stays > marksBefore.LineBreak && rest[nextLine..].TrimStart(" \t"u8).IndexOfAny(LineBreaks) != 0;
            left = [.. stays, .. isTooNear ? rest[..nextLine] : [], .. rest];
        }
        else if (hasNext || marksBefore.LineBreak >= 0)
        {
            // A comment that stood behind the item is all there is between the two then.
            if (marksAfter.HasComment && !marksBefore.HasComment && marksBefore.LineBreak < 0) return WithCommas(after.ToArray(), hasPrevious ? 1 : 0);
            var notes = marksBefore.Notes;
            var indentEnd = notes < 0 ? before.Length : notes + before[notes..].IndexOfAnyExcept(Blanks);
            left = [.. before[..indentEnd], .. marksAfter.HasComment ? after : []];
        }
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
