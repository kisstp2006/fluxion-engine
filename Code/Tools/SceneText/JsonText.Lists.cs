// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Collections.Concurrent;
using System.Text;

namespace Fluxion.SceneText;

/// <summary>An item of a list as it is to be, for <see cref="JsonText.WithLists"/>.</summary>
/// <param name="From">The place it has in the list by now; <see cref="New"/> for one that comes.</param>
/// <param name="Json">All of one that comes.</param>
/// <param name="Fields">Of one that is there, what becomes another in it by the keys of its object; null takes a field away.</param>
/// <param name="Key">Where the items are the fields of an object, the key of one that comes.</param>
public readonly record struct JsonItem(int From, string? Json = null, IReadOnlyList<KeyValuePair<string, string?>>? Fields = null, string? Key = null)
{
    public const int New = -1;
}

public sealed partial class JsonText
{
    /// <summary>The text with lists as they are given: items change places, come, go and become others, in however many lists, all in one going over. So a
    /// thousand keys of an animation are moved as quickly as one. An item keeps its bytes, its line and the comments about it; one that is not given goes with
    /// them. The fields of an object are put in order in the same way. What a list does not have yet at its path is made, with a line for each item.
    /// <code>text.WithLists([new("keys", [new(1, Fields: [new("time", "2")]), new(0), new(JsonItem.New, "{ \"time\": 3 }")])])</code></summary>
    /// <param name="lists">By their paths, none of which lies in another. Of a list each item is named once at most.</param>
    /// <exception cref="ArgumentException">A path leads to no list or object, an item is not there, or what is given is no JSON.</exception>
    public JsonText WithLists(IReadOnlyList<KeyValuePair<string, IReadOnlyList<JsonItem>>> lists)
    {
        if (lists.Count == 0) return this;
        var places = new int[lists.Count];
        Array.Fill(places, NotThere);
        if (Items is not null) Locate(Items, [.. lists.Select((list, index) => (SceneSyntax.Split(list.Key), index))], 0, places);
        // The last one that was put together leaves what it was put together in: a drag makes one of hundreds of kilobytes with every frame.
        var written = Interlocked.Exchange(ref _spare, null) ?? new(_text.Length + 1);
        written.ResetWrittenCount();
        var end = 0;
        var changed = new List<(int Open, int Close, int Longer)>();
        foreach (var index in Enumerable.Range(0, places.Length).Where(index => places[index] != NotThere).OrderBy(index => places[index]))
        {
            if (ItemsFrom(places[index]) is not { } items) throw new ArgumentException($"{lists[index].Key} is no list here, and no object");
            written.Write(_text.AsSpan(end..items.Open));
            var before = written.WrittenCount;
            SceneLists.Write(written, _text, places[index], items, lists[index].Value, _rewriter);
            changed.Add((items.Open, items.Close, written.WrittenCount - before - (items.Close - items.Open)));
            end = items.Close;
        }
        written.Write(_text.AsSpan(end..));
        var now = written.WrittenSpan.SequenceEqual(_text) ? _text : written.WrittenSpan.ToArray();
        if (written.Capacity <= MostKept) _spare = written;
        var text = ReferenceEquals(now, _text) ? this : new JsonText(now, this);
        if (text != this) HandOn(text, changed);
        // One that is made anew looks as one that was empty does once it is given items.
        for (var index = 0; index < places.Length; index++)
            if (places[index] == NotThere && lists[index].Value.Count > 0) text = text.With(lists[index].Key, lists[index].Value[0].Key is null ? "[]" : "{}").WithLists([lists[index]]);
        return text;
    }

    private const int NotThere = -1;

    private static ArrayBufferWriter<byte>? _spare;
    /// <summary>Of a larger one nothing is kept.</summary>
    private const int MostKept = 4 << 20;

    /// <summary>The lists that were given and what leads to them, by where each starts: a drag asks for the same at each of its steps.</summary>
    private ConcurrentDictionary<int, SceneItems?>? _asked;

    private SceneItems? ItemsFrom(int start) => (_asked ??= []).GetOrAdd(start, static (from, text) => SoundText.ItemsAt(text, from), _text);

    /// <summary>What was found outside of the lists stands in the new text too, further along by as much as the lists before it became longer: the next act looks through what this
    /// one changed, and not through the whole text again.</summary>
    private void HandOn(JsonText text, List<(int Open, int Close, int Longer)> changed)
    {
        int Now(int place)
        {
            var now = place;
            foreach (var (open, _, longer) in changed)
                if (place >= open) now += longer;
            return now;
        }
        SceneItems Moved(SceneItems items) => new(items.IsList, Now(items.Open), Now(items.Close), [.. items.All.Select(item => item with { Start = Now(item.Start), KeyEnd = Now(item.KeyEnd), ValueStart = Now(item.ValueStart), ValueEnd = Now(item.ValueEnd) })]);
        bool IsKept(SceneItems items) => !changed.Exists(list => items.Open >= list.Open && items.Close <= list.Close);

        if (_items is { } all && IsKept(all)) text._items = Moved(all);
        foreach (var (start, items) in _asked ?? [])
            if (items is not null && IsKept(items)) (text._asked ??= [])[Now(start)] = Moved(items);
    }

    /// <summary>Finds many values in one going over, by the paths that lead to them from here.</summary>
    private void Locate(SceneItems items, IReadOnlyList<(string[] Path, int Index)> wanted, int depth, int[] places)
    {
        foreach (var way in wanted.GroupBy(want => want.Path[depth]))
        {
            if (items.IndexOf(way.Key) is not (>= 0 and var at)) continue;
            var start = items.All[at].ValueStart;
            var further = new List<(string[], int)>();
            foreach (var want in way)
                if (want.Path.Length == depth + 1) places[want.Index] = start;
                else further.Add(want);
            if (further.Count > 0 && ItemsFrom(start) is { } inner) Locate(inner, further, depth + 1, places);
        }
    }
}

/// <summary>Writes the inside of a list anew from its items in whichever order: each comes with its line and what stands there about it.</summary>
internal readonly ref struct SceneLists
{
    /// <summary>What stands for no item, as before the first and behind one that came.</summary>
    private const int None = -1;

    private readonly byte[] _text;
    private readonly SceneItems _items;
    private readonly SceneRewriter _rewriter;
    /// <summary>By their places as they were.</summary>
    private readonly bool[] _isKept;
    /// <summary>What sets one that comes apart from the one before it, as those that are there are, and a line of its own.</summary>
    private readonly byte[] _separator, _line;

    private SceneLists(byte[] text, int start, SceneItems items, IReadOnlyList<JsonItem> wanted, SceneRewriter rewriter)
    {
        (_text, _items, _rewriter, _isKept) = (text, items, rewriter, new bool[items.All.Count]);
        foreach (var item in wanted)
        {
            if (item.From == JsonItem.New) continue;
            if (item.From < 0 || item.From >= _isKept.Length || _isKept[item.From]) throw new ArgumentException($"the list has {_isKept.Length} items, and not one more of the place {item.From}");
            _isKept[item.From] = true;
        }
        _line = [.. rewriter.NewLine, .. SceneRewriter.IndentAt(text, start), .. "  "u8];
        _separator = _isKept.Length switch { 0 => _line, 1 => SceneGaps.SeparatorOf(Gap(0)), _ => SceneGaps.SeparatorOf(Gap(1)) };
    }

    /// <summary>Writes what stands between its brackets.</summary>
    /// <param name="start">Where the list opens.</param>
    public static void Write(ArrayBufferWriter<byte> written, byte[] text, int start, SceneItems items, IReadOnlyList<JsonItem> wanted, SceneRewriter rewriter) => new SceneLists(text, start, items, wanted, rewriter).Write(written, start, wanted);

    private void Write(ArrayBufferWriter<byte> written, int start, IReadOnlyList<JsonItem> wanted)
    {
        var (count, previous) = (_isKept.Length, None);
        for (var place = 0; place < wanted.Count; place++)
        {
            var (from, json, fields, key) = wanted[place];
            // Two that stood together still do, whatever stands between them.
            if (from != JsonItem.New && from == previous + 1 && (place == 0 || previous != None)) written.Write(Gap(from));
            else
            {
                if (place > 0) written.Write(","u8);
                if (from != JsonItem.New) Join(written, [.. NotesOf(previous), .. HeadingsBefore(from)], LeadOf(from));
                else if (place == 0) Join(written, count > 0 ? [] : SceneGaps.CommentsIn(Gap(0)), count > 0 ? SceneGaps.SeparatorOf(Gap(0)) : _separator);
                else Join(written, NotesOf(previous), _separator);
            }
            if (from != JsonItem.New && fields is null)
            {
                // All that goes on behind it as it did is taken over in one piece.
                var last = from;
                for (; place + 1 < wanted.Count && wanted[place + 1] is { Fields: null } next && next.From == last + 1; place++) last++;
                written.Write(_text.AsSpan(_items.All[from].Start.._items.All[last].ValueEnd));
                previous = last;
                continue;
            }
            if (from != JsonItem.New) WriteChanged(written, _items.All[from], fields!);
            else
            {
                WriteKey(written, key);
                written.Write(_rewriter.Fit(SceneRewriter.ValueOf(json ?? throw new ArgumentException("an item that comes has no JSON")), SceneGaps.HasLineBreak(_separator) ? SceneGaps.IndentOf(_separator) : SceneRewriter.IndentAt(_text, start)));
            }
            previous = from == JsonItem.New ? None : from;
        }
        var end = Gap(count);
        if (count == 0 && wanted.Count > 0) written.Write((byte[])[.. _rewriter.NewLine, .. SceneRewriter.IndentAt(_text, start)]);
        // The end stays as it is, with a comma behind the last where there was one.
        else if (previous == count - 1) written.Write(end);
        else
        {
            if (wanted.Count > 0 && SceneGaps.HasComma(end)) written.Write(","u8);
            byte[] notes = [.. NotesOf(previous), .. HeadingsBefore(count)], last = SceneGaps.LeadOf(end);
            if (wanted.Count > 0 || notes.Length > 0 || SceneGaps.HasComment(last)) Join(written, notes, last);
        }
    }

    /// <summary>What a new item begins with where it is a field.</summary>
    private void WriteKey(ArrayBufferWriter<byte> written, string? key)
    {
        if (_items.IsList != key is null) throw new ArgumentException(key is null ? "a field that comes has no key" : $"{key} is to be an item of a list, which has no keys");
        if (key is null) return;
        for (var index = 0; index < _isKept.Length; index++)
            if (_isKept[index] && _items.All[index].Name == key) throw new ArgumentException($"{key} is there already");
        written.Write(SceneRewriter.Key(key));
        written.Write(": "u8);
    }

    /// <summary>What stands between an item and the one before it, or the bracket.</summary>
    private ReadOnlySpan<byte> Gap(int index) => _text.AsSpan(_items.EndBefore(index).._items.StartOf(index));

    private byte[] NotesOf(int index) => index == None ? [] : SceneGaps.NotesBehind(Gap(index + 1));

    /// <summary>What stands before an item from the end of the line above it on.</summary>
    private byte[] LeadOf(int index)
    {
        var gap = Gap(index);
        // The first may share a line with the bracket where the others have lines of their own.
        return index > 0 || SceneGaps.HasLineBreak(gap) || SceneGaps.HasComment(gap) ? SceneGaps.LeadOf(gap) : _separator;
    }

    /// <summary>The comments that blank lines set apart from the items that go right before one: they are headings, and stay.</summary>
    private byte[] HeadingsBefore(int index)
    {
        var first = index;
        while (first > 0 && !_isKept[first - 1]) first--;
        var headings = new List<byte>();
        for (; first < index; first++) headings.AddRange(SceneGaps.HeadingsIn(Gap(first)));
        return [.. headings];
    }

    /// <summary>Writes comments and what comes behind them, which is on another line: one of them may go to the end of its own.</summary>
    private void Join(ArrayBufferWriter<byte> written, ReadOnlySpan<byte> notes, ReadOnlySpan<byte> lead)
    {
        written.Write(notes);
        if (notes.Length > 0 && !SceneGaps.HasLineBreak(lead)) written.Write(_line);
        written.Write(lead);
    }

    private void WriteChanged(ArrayBufferWriter<byte> written, SceneItem item, IReadOnlyList<KeyValuePair<string, string?>> fields)
    {
        // The key of a field, where it is one.
        written.Write(_text.AsSpan(item.Start..item.ValueStart));
        // A drag gives another number to each of thousands of items.
        if (fields is [{ Value: { } number } only] && SceneSyntax.IsPlainNumber(number) && SceneSyntax.TryFindItem(_text, item.ValueStart, only.Key, out var field) && SceneSyntax.IsPlainNumber(_text.AsSpan(field.ValueStart..field.ValueEnd)))
        {
            Span<byte> given = stackalloc byte[MostDigits];
            ReadOnlySpan<byte> now = _text.AsSpan(field.ValueStart..field.ValueEnd), bytes = Encoding.UTF8.TryGetBytes(number, given, out var length) ? given[..length] : Encoding.UTF8.GetBytes(number);
            // Such digits may still be no number, as 1.2.3 and 01.
            if (!SceneSyntax.IsNumber(bytes)) throw new ArgumentException($"{number} is no number in JSON");
            written.Write(_text.AsSpan(item.ValueStart..field.ValueStart));
            written.Write(SceneSyntax.IsSameNumber(now, bytes) ? now : bytes);
            written.Write(_text.AsSpan(field.ValueEnd..item.ValueEnd));
        }
        else written.Write(Changed(item, fields));
    }

    private const int MostDigits = 32;

    private ReadOnlySpan<byte> Changed(SceneItem item, IReadOnlyList<KeyValuePair<string, string?>> fields)
    {
        // With the indent of its line, for what is put on a line of its own in it.
        var line = _text.AsSpan(..item.ValueStart).LastIndexOf((byte)'\n') + 1;
        var (own, start) = (_text[line..item.ValueEnd], item.ValueStart - line);
        foreach (var (key, json) in fields)
        {
            var path = SceneSyntax.PathOf(key);
            own = json is null ? SceneRewriter.Remove(own, start, path) : _rewriter.Set(own, start, path, SceneRewriter.ValueOf(json));
        }
        return own.AsSpan(start);
    }
}
