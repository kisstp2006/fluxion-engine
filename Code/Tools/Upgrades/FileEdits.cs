// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Upgrades;

/// <summary>A piece of a file, in bytes, and what comes in its place.</summary>
internal readonly record struct FileEdit(int Place, int Length, byte[] After)
{
    public FileEdit(int place, int length, string after) : this(place, length, Encoding.UTF8.GetBytes(after)) { }
    public int End => Place + Length;
}

/// <summary>Several edits of one file, and the lines that show them.</summary>
internal static class FileEdits
{
    private const byte LineEnd = (byte)'\n';
    /// <summary>How many lines are shown around a changed one.</summary>
    private const int Around = 1;

    public static byte[] Apply(byte[] bytes, IReadOnlyList<FileEdit> edits)
    {
        var made = new MemoryStream(bytes.Length);
        var at = 0;
        foreach (var edit in edits)
        {
            made.Write(bytes, at, edit.Place - at);
            made.Write(edit.After);
            at = edit.End;
        }
        made.Write(bytes, at, bytes.Length - at);
        return made.ToArray();
    }

    /// <summary>An edit of a file that was changed already, as one of the file before that.</summary>
    /// <param name="edits">What changed it, in the order of their places.</param>
    public static FileEdit Before(FileEdit edit, IReadOnlyList<FileEdit> edits)
    {
        var place = edit.Place;
        foreach (var earlier in edits)
            if (earlier.Place < place) place -= earlier.After.Length - earlier.Length;
        return edit with { Place = place };
    }

    /// <summary>The changed lines as they are and as they will be, with those beside them; one group for each place of the file.</summary>
    /// <param name="edits">In the order of their places.</param>
    public static IReadOnlyList<IReadOnlyList<ShownLine>> Show(byte[] bytes, IReadOnlyList<FileEdit> edits)
    {
        var starts = new List<int> { 0 };
        for (var at = 0; at < bytes.Length; at++)
            if (bytes[at] == LineEnd) starts.Add(at + 1);
        int LineAt(int place)
        {
            var found = starts.BinarySearch(place);
            return found >= 0 ? found : ~found - 1;
        }
        int EndOf(int line) => line + 1 < starts.Count ? starts[line + 1] : bytes.Length;
        string[] LinesOf(byte[] text) => [.. Encoding.UTF8.GetString(text).TrimEnd('\n').Split('\n').Select(static line => line.TrimEnd('\r').TrimStart('\uFEFF'))];

        // Edits whose lines touch each other are shown as one change.
        var changes = new List<(int First, int Last, List<FileEdit> Edits)>();
        foreach (var edit in edits)
        {
            var (first, last) = (LineAt(edit.Place), LineAt(Math.Max(edit.Place, edit.End - 1)));
            if (changes.Count > 0 && first <= changes[^1].Last) changes[^1] = (changes[^1].First, Math.Max(last, changes[^1].Last), [.. changes[^1].Edits, edit]);
            else changes.Add((first, last, [edit]));
        }
        var groups = new List<List<ShownLine>>();
        var (shown, longer) = (-1, 0);
        foreach (var (at, (first, last, own)) in changes.Index())
        {
            if (groups.Count == 0 || first - Around > shown + 1) groups.Add([]);
            void Same(int from, int to)
            {
                for (var line = Math.Max(from, shown + 1); line <= Math.Min(to, starts.Count - 1); line++)
                {
                    if (starts[line] < bytes.Length) groups[^1].Add(new(line + longer + 1, LineSort.Both, LinesOf(bytes[starts[line]..EndOf(line)])[0]));
                    shown = line;
                }
            }
            Same(first - Around, first - 1);
            var start = starts[first];
            byte[] before = bytes[start..EndOf(last)], after = Apply(before, [.. own.Select(edit => edit with { Place = edit.Place - start })]);
            string[] old = LinesOf(before), made = after.Length == 0 ? [] : LinesOf(after);
            groups[^1].AddRange(old.Select((text, number) => new ShownLine(first + number + 1, LineSort.Before, text)));
            groups[^1].AddRange(made.Select((text, number) => new ShownLine(first + longer + number + 1, LineSort.After, text)));
            (shown, longer) = (last, longer + made.Length - old.Length);
            Same(last + 1, Math.Min(last + Around, at + 1 < changes.Count ? changes[at + 1].First - 1 : int.MaxValue));
        }
        return groups;
    }
}
