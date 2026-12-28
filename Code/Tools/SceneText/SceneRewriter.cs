// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>Changes one value in an entity's text, and leaves every byte it need not touch. What is added looks like
/// what stands beside it.</summary>
/// <param name="isOfEntity">Whether new parts are put where the engine writes them in an entity, rather than behind the last.</param>
internal readonly struct SceneRewriter(string newLine, bool isOfEntity = true)
{
    /// <summary>When more items than this come or go at once, a value is written anew as a whole: putting them in one by
    /// one would take long.</summary>
    private const int MostItemsMoved = 64;
    /// <summary>A value nested deeper could make a file too deep to be read again.</summary>
    private const int MostNesting = 32;
    private const char LineBreak = '\n', CarriageReturn = '\r';

    /// <summary>The order the engine writes an entity in, where a new part finds its place: the components stand together
    /// behind the last of these, and then the scripts and the changes inside an instance.</summary>
    private static readonly string[] FirstParts = [SceneSyntax.Uuid, SceneSyntax.Parent, SceneSyntax.Name, "icon", "enabled", "locked", "groups", SceneSyntax.Instance, SceneSyntax.Removed, SceneSyntax.RemovedGroups];
    private static readonly string[] LastParts = [SceneSyntax.Scripts, SceneSyntax.Changes];

    private readonly byte[] _newLine = Encoding.UTF8.GetBytes(newLine);

    public ReadOnlySpan<byte> NewLine => _newLine;

    /// <summary>The bytes of one JSON value, without what may stand around it.</summary>
    public static byte[] ValueOf(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            var reader = new Utf8JsonReader(bytes, SceneSyntax.Reading with { MaxDepth = MostNesting });
            reader.Read();
            var (start, end) = SceneSyntax.SkipValue(ref reader);
            // Throws when anything but a comment follows.
            reader.Read();
            return bytes[start..end];
        }
        catch (JsonException wrong)
        {
            throw new ArgumentException($"{json} is not a value in JSON, where a text has quotes: {SceneSyntax.ReasonOf(wrong)}", wrong);
        }
    }

    /// <summary>Gives the value at a path in the entity's object at <paramref name="start"/>. What is missing on the way is
    /// made; the number behind a list's last item adds one.</summary>
    public byte[] Set(byte[] text, int start, string path, byte[] value)
    {
        var names = SceneSyntax.Split(path);
        for (var depth = 0; ; depth++)
        {
            var name = names[depth];
            if (SceneSyntax.TryFindItem(text, start, name, out var there))
            {
                start = there.ValueStart;
                if (depth == names.Length - 1) return Replace(text, start, there.ValueEnd, value);
                continue;
            }
            var items = SceneSyntax.ItemsAt(text, start) ?? throw new ArgumentException($"{path}: {names[depth - 1]} is a single value, with nothing inside");
            if (items.IsList && name != $"{items.All.Count}") throw new ArgumentException($"{path}: the list has {items.All.Count} items, and no {name}");
            for (var inner = names.Length - 1; inner > depth; inner--)
            {
                if (int.TryParse(names[inner], out _)) throw new ArgumentException($"{path}: there is no list {names[inner - 1]} yet; give the whole list");
                value = [.. "{ "u8, .. Key(names[inner]), .. ": "u8, .. value, .. " }"u8];
            }
            return Add(text, items, name, value, isOfEntity && depth == 0 ? PlaceOfPart(items, name) : items.All.Count);
        }
    }

    /// <summary>Gives and takes away fields of the object at a path in one going over: a large tile map has thousands of chunks, of
    /// which a stroke changes a few. An object that is not there yet is made with each field on a line of its own, and one that is
    /// left with nothing goes.</summary>
    /// <param name="values">What each field is to be; null takes it away.</param>
    public byte[] SetWithin(byte[] text, int start, string path, IReadOnlyList<KeyValuePair<string, byte[]?>> values)
    {
        var items = SceneSyntax.TryFind(text, start, SceneSyntax.Split(path), out var holder) ? SceneSyntax.ItemsAt(text, holder.ValueStart) : null;
        var given = new Dictionary<string, byte[]>();
        foreach (var (name, value) in values)
            if (value is not null) given[name] = value;
        if (items is null or { IsList: true } or { All.Count: 0 }) return given.Count == 0 ? text : Set(text, start, path, Lines(given));
        var gone = values.Where(value => value.Value is null).Select(value => value.Key).ToHashSet();
        if (given.Count == 0 && items.All.All(item => gone.Contains(item.Name))) return Remove(text, start, path);

        for (var index = items.All.Count - 1; index >= 0; index--)
        {
            if (!gone.Contains(items.All[index].Name)) continue;
            var before = text.Length;
            text = RemoveAt(text, items, index);
            items = items.Without(index, before - text.Length);
        }
        var known = items.All.Select(item => item.Name).ToHashSet();
        var added = given.Where(value => !known.Contains(value.Key)).ToList();
        if (items.All.Count == 0) return Set(text, start, path, Lines(added));
        if (added.Count > 0) text = Add(text, items, added, items.All.Count);

        // What is new stands behind all that is replaced here.
        var written = new List<byte>(text.Length);
        var copied = 0;
        foreach (var item in items.All)
        {
            if (!given.TryGetValue(item.Name, out var value)) continue;
            written.AddRange(text.AsSpan(copied..item.ValueStart));
            written.AddRange(value);
            copied = item.ValueEnd;
        }
        written.AddRange(text.AsSpan(copied..));
        return [.. written];
    }

    /// <summary>What <see cref="SetWithin"/> does, as pieces of the text, for an object whose fields are known already: so the text is
    /// not gone over, and written once however many fields are given.</summary>
    /// <param name="items">What the object holds.</param>
    /// <returns>From the start of the text to its end; null for what is seldom, as when nothing is left, which is done the long way.</returns>
    public List<TextPiece>? PiecesWithin(ReadOnlySpan<byte> text, SceneItems items, IReadOnlyList<KeyValuePair<string, byte[]?>> values)
    {
        var given = new Dictionary<string, byte[]?>();
        foreach (var (name, value) in values)
            if (!given.TryAdd(name, value)) return null;
        const int Neighbours = 2;
        var pieces = new List<TextPiece>();
        var (count, left, known) = (items.All.Count, items.All.Count, new HashSet<string>());
        if (count == 0) return null;
        for (var index = 0; index < count; index++)
        {
            var item = items.All[index];
            if (!given.TryGetValue(item.Name, out var value)) continue;
            if (!known.Add(item.Name)) return null;
            if (value is not null)
            {
                if (!text[item.ValueStart..item.ValueEnd].SequenceEqual(value)) pieces.Add(new(item.ValueStart, item.ValueEnd - item.ValueStart, value));
                continue;
            }
            // Those that go side by side leave one gap, made from the last to the first.
            var last = index;
            while (last + 1 < count && given.TryGetValue(items.All[last + 1].Name, out var next) && next is null)
                if (!known.Add(items.All[++last].Name)) return null;
            var gap = text[items.All[last].ValueEnd..items.StartOf(last + 1)].ToArray();
            for (var gone = last; gone >= index; gone--) gap = SceneGaps.WithoutItem(text[items.EndBefore(gone)..items.All[gone].Start], gap, gone > 0, last + 1 < count);
            var start = items.EndBefore(index);
            pieces.Add(new(start, items.StartOf(last + 1) - start, gap));
            left -= last - index + 1;
            index = last;
        }
        if (left == 0) return null;
        var added = given.Where(value => value.Value is not null && !known.Contains(value.Key)).Select(value => new KeyValuePair<string, byte[]>(value.Key, value.Value!)).ToList();
        if (added.Count == 0) return pieces;
        // What comes stands as the last two do, so they have to stay.
        if (count - left > 0 && items.All.TakeLast(Neighbours).Any(item => given.TryGetValue(item.Name, out var value) && value is null)) return null;
        var (before, middle, after) = Added(text, items, added, count);
        pieces.Add(new(items.EndBefore(count), items.Close - items.EndBefore(count), (byte[])[.. before, .. middle, .. after]));
        return pieces;
    }

    private static byte[] Lines(IEnumerable<KeyValuePair<string, byte[]>> values)
    {
        var lines = new List<byte>("{"u8.ToArray());
        foreach (var (name, value) in values) lines.AddRange([.. lines.Count == 1 ? "\n  "u8 : ",\n  "u8, .. Key(name), .. ": "u8, .. value]);
        return [.. lines, .. "\n}"u8];
    }

    /// <summary>Takes away the field or item at a path; the text as it is when there is none. An object keeps its brackets,
    /// as an empty component is one with every field at its default.</summary>
    public static byte[] Remove(byte[] text, int start, string path)
    {
        var names = SceneSyntax.Split(path);
        if (names.Length > 1)
        {
            if (!SceneSyntax.TryFind(text, start, names.AsSpan(..^1), out var holder)) return text;
            start = holder.ValueStart;
        }
        while (SceneSyntax.ItemsAt(text, start) is { } items && items.IndexOf(names[^1]) is >= 0 and var index)
        {
            text = RemoveAt(text, items, index);
            // A key may be there twice, but the next item of a list only takes the number.
            if (items.IsList) break;
        }
        return text;
    }

    /// <summary>Puts an item of the list at a path to another place in it, with the comments about it; every other byte of the items
    /// stays.</summary>
    /// <param name="to">Its place afterwards.</param>
    public byte[] MoveItem(byte[] text, int start, string path, int from, int to)
    {
        if (!SceneSyntax.TryFind(text, start, SceneSyntax.Split(path), out var holder) || SceneSyntax.ItemsAt(text, holder.ValueStart) is not { IsList: true } items)
            throw new ArgumentException($"{path} is no list here");
        var count = items.All.Count;
        if (from < 0 || from >= count || to < 0 || to >= count) throw new ArgumentException($"{path}: the list has {count} items, and none goes from {from} to {to}");
        if (from == to) return text;
        var (first, last) = (Math.Min(from, to), Math.Max(from, to));
        if (!Enumerable.Range(first, last - first + 2).Any(gap => SceneGaps.HasComment(text.AsSpan(items.EndBefore(gap)..items.StartOf(gap)))))
        {
            // Without comments the gaps stay as they are, and only the items between them change places.
            var order = Enumerable.Range(first, last - first + 1).Where(index => index != from).ToList();
            order.Insert(to - first, from);
            var moved = new List<byte>(items.All[last].ValueEnd - items.All[first].Start);
            for (var place = first; place <= last; place++)
            {
                if (place > first) moved.AddRange(text.AsSpan(items.EndBefore(place)..items.All[place].Start));
                moved.AddRange(text.AsSpan(items.All[order[place - first]].Start..items.All[order[place - first]].ValueEnd));
            }
            return [.. text.AsSpan(..items.All[first].Start), .. moved, .. text.AsSpan(items.All[last].ValueEnd..)];
        }

        var item = items.All[from];
        ReadOnlySpan<byte> before = text.AsSpan(items.EndBefore(from)..item.Start), after = text.AsSpan(item.ValueEnd..items.StartOf(from + 1));
        var (above, behind, own) = (SceneGaps.NotesAbove(before), SceneGaps.NotesBehind(after), SceneGaps.SeparatorOf(before));
        byte[] body = [.. above, .. text.AsSpan(item.ValueStart..item.ValueEnd)];
        text = RemoveAt(text, items, from);
        items = SceneSyntax.ItemsAt(text, holder.ValueStart)!;
        count--;

        var gap = text.AsSpan(items.EndBefore(to)..items.StartOf(to));
        var separator = SeparatorAt(text, items, to);
        // A comment ends with its line, so where there is one the item comes on a line of its own.
        if ((above.Length > 0 || behind.Length > 0 || SceneGaps.NotesBehind(gap).Length > 0) && !SceneGaps.HasLineBreak(separator))
            separator = SceneGaps.HasLineBreak(own) ? own : [.. _newLine, .. IndentAt(text, holder.ValueStart)];
        var (gapBefore, gapAfter) = SceneGaps.ForNewItem(gap, separator, to > 0, to < count, behind);
        if (!own.AsSpan().SequenceEqual(separator)) body = Fit(body, SceneGaps.HasLineBreak(separator) ? SceneGaps.IndentOf(separator) : IndentAt(text, items.EndBefore(to)));
        return [.. text.AsSpan(..items.EndBefore(to)), .. gapBefore, .. body, .. gapAfter, .. text.AsSpan(items.StartOf(to)..)];
    }

    /// <summary>Gives the field at a path another key, in its place and with its value as it is; the text as it is when there is no
    /// such field.</summary>
    public static byte[] RenameKey(byte[] text, int start, string path, string newKey)
    {
        var names = SceneSyntax.Split(path);
        if (names.Length > 1)
        {
            if (!SceneSyntax.TryFind(text, start, names.AsSpan(..^1), out var holder)) return text;
            start = holder.ValueStart;
        }
        if (SceneSyntax.ItemsAt(text, start) is not { } items || items.IndexOf(names[^1]) < 0 || names[^1] == newKey) return text;
        if (items.IsList) throw new ArgumentException($"{path} is an item of a list, which has no key");
        if (items.IndexOf(newKey) >= 0) throw new ArgumentException($"{path} cannot be called {newKey}, as there is one already");
        // A key may be there twice. From the last, so that the places of those before stay right.
        foreach (var item in items.All.Where(item => item.Name == names[^1]).Reverse()) text = [.. text.AsSpan(..item.Start), .. Key(newKey), .. text.AsSpan(item.KeyEnd..)];
        return text;
    }

    /// <summary>Gives a value's lines the indent of the place they come to, and the file's line breaks.</summary>
    public byte[] Fit(byte[] value, ReadOnlySpan<byte> indent)
    {
        if (!value.Contains((byte)LineBreak)) return value;
        var lines = Encoding.UTF8.GetString(value).Split(LineBreak);
        // The last line, which only closes the value, says how far in it stood where it came from.
        var from = lines[^1][..^lines[^1].TrimStart().Length];
        var fitted = new List<byte>(Encoding.UTF8.GetBytes(lines[0].TrimEnd(CarriageReturn)));
        foreach (var line in lines.AsSpan(1))
        {
            fitted.AddRange(_newLine);
            fitted.AddRange(indent);
            fitted.AddRange(Encoding.UTF8.GetBytes((line.StartsWith(from, StringComparison.Ordinal) ? line[from.Length..] : line.TrimStart()).TrimEnd(CarriageReturn)));
        }
        return [.. fitted];
    }

    /// <summary>Puts a value in the place of another. Of two objects or lists only what differs is changed, so that a
    /// colour on four lines with a new red is one line changed.</summary>
    private byte[] Replace(byte[] text, int start, int end, byte[] value)
    {
        if (text.AsSpan(start..end).SequenceEqual(value)) return text;
        var (old, given) = (SceneSyntax.ItemsAt(text, start), SceneSyntax.ItemsAt(value, 0));
        if (old is null || given is null || old.IsList != given.IsList || !IsNear(old, given))
            return SceneSyntax.Same(text.AsMemory(start..end), value) ? text : [.. text[..start], .. Fit(value, IndentAt(text, start)), .. text[end..]];
        // From the last, so that the places of those before stay right.
        for (var index = old.All.Count - 1; index >= 0; index--)
        {
            var item = old.All[index];
            if (given.IndexOf(item.Name) is >= 0 and var same)
                text = Replace(text, item.ValueStart, item.ValueEnd, value[given.All[same].ValueStart..given.All[same].ValueEnd]);
            else text = RemoveAt(text, SceneSyntax.ItemsAt(text, start)!, index);
        }
        foreach (var item in given.All.Where(item => old.IndexOf(item.Name) < 0))
        {
            var items = SceneSyntax.ItemsAt(text, start)!;
            text = Add(text, items, item.Name, value[item.ValueStart..item.ValueEnd], items.All.Count);
        }
        return text;
    }

    /// <summary>Whether two objects or lists share something, and so little comes or goes that it is done one by one.</summary>
    private static bool IsNear(SceneItems old, SceneItems given)
    {
        // Mostly the two have the very same.
        if (old.All.Count > 0 && old.All.Count == given.All.Count && !old.All.Where((item, index) => item.Name != given.All[index].Name).Any()) return true;
        var names = old.All.Select(item => item.Name).ToHashSet();
        var shared = given.All.Count(item => names.Contains(item.Name));
        return shared > 0 && old.All.Count - shared + given.All.Count - shared <= MostItemsMoved;
    }

    private byte[] Add(byte[] text, SceneItems items, string name, byte[] value, int index) => Add(text, items, [new(name, value)], index);

    private byte[] Add(byte[] text, SceneItems items, IReadOnlyList<KeyValuePair<string, byte[]>> values, int index)
    {
        var (before, added, after) = Added(text, items, values, index);
        return [.. text[..items.EndBefore(index)], .. before, .. added, .. after, .. text[items.StartOf(index)..]];
    }

    /// <summary>What stands in the gap before the item at a place once others were put in there.</summary>
    private (byte[] Before, List<byte> Added, byte[] After) Added(ReadOnlySpan<byte> text, SceneItems items, IReadOnlyList<KeyValuePair<string, byte[]>> values, int index)
    {
        var (count, start) = (items.All.Count, items.EndBefore(index));
        var gap = text[start..items.StartOf(index)];
        var separator = SeparatorAt(text, items, index);
        // The comment at the end of a line stays with what it is about, and would go with a new item that came before it.
        if (!SceneGaps.HasLineBreak(separator) && SceneGaps.NotesBehind(gap).Length > 0) separator = [.. _newLine, .. IndentAt(text, start)];
        var (before, after) = SceneGaps.ForNewItem(gap, separator, index > 0, index < count);
        if (gap.IsEmpty && count == 0) after = [(byte)' '];
        var indent = SceneGaps.HasLineBreak(separator) ? SceneGaps.IndentOf(separator) : IndentAt(text, start);
        byte[] colon = [.. count == 0 ? ": "u8 : ColonOf(text, items.All[NeighbourOf(items, index)])];
        var added = new List<byte>();
        foreach (var (name, value) in values)
        {
            if (added.Count > 0) added.AddRange([(byte)',', .. separator]);
            if (!items.IsList) added.AddRange([.. Key(name), .. colon]);
            added.AddRange(Fit(value, indent));
        }
        return (before, added, after);
    }

    /// <summary>The item that shows how one put in at a place is written. The first may stand on the line of the bracket, so where there
    /// is another, that one shows the way.</summary>
    private static int NeighbourOf(SceneItems items, int index) => index > 1 || index == items.All.Count ? index - 1 : index;

    /// <summary>What sets an item put in at a place apart from the one before.</summary>
    private static byte[] SeparatorAt(ReadOnlySpan<byte> text, SceneItems items, int index)
    {
        if (items.All.Count == 0) return [(byte)' '];
        // Between two that share a line it stands on that line too.
        if (index > 0 && index < items.All.Count && text[items.EndBefore(index)..items.StartOf(index)] is var gap && !SceneGaps.HasLineBreak(gap)) return SceneGaps.SeparatorOf(gap);
        var neighbour = NeighbourOf(items, index);
        return SceneGaps.SeparatorOf(text[items.EndBefore(neighbour)..items.StartOf(neighbour)]);
    }

    private static byte[] RemoveAt(byte[] text, SceneItems items, int index)
    {
        var (start, end) = (items.EndBefore(index), items.StartOf(index + 1));
        var item = items.All[index];
        var gap = SceneGaps.WithoutItem(text.AsSpan(start..item.Start), text.AsSpan(item.ValueEnd..end), index > 0, index + 1 < items.All.Count);
        return [.. text[..start], .. gap, .. text[end..]];
    }

    /// <summary>Where a new part of an entity comes: behind the last of its kind, else behind what the engine writes before it.</summary>
    private static int PlaceOfPart(SceneItems items, string name)
    {
        var rank = RankOf(name);
        var same = items.All.FindLastIndex(item => RankOf(item.Name) == rank);
        return (same >= 0 ? same : items.All.FindLastIndex(item => RankOf(item.Name) < rank)) + 1;

        static int RankOf(string name)
        {
            var first = Array.IndexOf(FirstParts, name);
            return first >= 0 ? first : FirstParts.Length + 1 + Array.IndexOf(LastParts, name);
        }
    }

    private static byte[] Key(string name) => [(byte)'"', .. JsonEncodedText.Encode(name, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).EncodedUtf8Bytes, (byte)'"'];

    /// <summary>The colon as it is written beside, with the spaces about it.</summary>
    private static ReadOnlySpan<byte> ColonOf(ReadOnlySpan<byte> text, SceneItem item)
    {
        var colon = text[item.KeyEnd..item.ValueStart];
        return colon.IndexOfAnyExcept(" :"u8) < 0 ? colon : ": "u8;
    }

    /// <summary>The indent of the line a place is on.</summary>
    public static ReadOnlySpan<byte> IndentAt(ReadOnlySpan<byte> text, int place)
    {
        var line = text[(text[..place].LastIndexOf((byte)LineBreak) + 1)..];
        return line[..Math.Max(line.IndexOfAnyExcept(" \t"u8), 0)];
    }
}
