// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A change of a text: at a place in it, the bytes that stood there and those that do now.</summary>
public readonly record struct JsonTextCut(int Place, ReadOnlyMemory<byte> Before, ReadOnlyMemory<byte> After)
{
    /// <summary>What takes the change back.</summary>
    public JsonTextCut Reversed => new(Place, After, Before);
}

/// <summary>Any JSON file as its text, for a tool that changes a value of it and leaves every other byte: comments, layout and what it
/// does not know. It never changes itself; a change gives another, and what differs between two is kept for an undo.
/// <code>
/// var before = JsonText.Read(File.ReadAllBytes(file), file);
/// var after = before.With("wrap", "\"repeat\"").With("max_size", null);
/// var step = before.CutTo(after);          // after.With(step.Value.Reversed) has the first bytes again
/// </code>
/// A path is keys and places in lists, <c>materials/2/name</c>; a slash in a key is <c>~1</c> and a tilde <c>~0</c>, which
/// <see cref="PathOf"/> writes.</summary>
public sealed partial class JsonText
{
    private readonly byte[] _text;
    /// <summary>Where its value starts, behind a mark and comments.</summary>
    private readonly int _start;
    private SceneItems? _items;
    private readonly SceneRewriter _rewriter;

    private JsonText(byte[] text, string name)
    {
        (_text, Name) = (text, name);
        var start = SceneSyntax.StartOf(text);
        if (SceneSyntax.IndexOfNoLetter(text) is >= 0 and var place) throw SceneTextException.At(name, text, start, place, "this is no letter in UTF-8, in which the file has to be saved");
        try
        {
            var json = new Utf8JsonReader(text.AsSpan(start), SceneSyntax.Reading);
            json.Read();
            _start = start + (int)json.TokenStartIndex;
            if (json.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) _items = SceneSyntax.ItemsOf(ref json, start);
            // Throws when anything but a comment follows.
            json.Read();
        }
        catch (JsonException wrong)
        {
            throw SceneTextException.Of(name, text, start, wrong);
        }
        _rewriter = new(SceneSyntax.NewLineOf(text), isOfEntity: false);
    }

    /// <summary>What was made of a sound text by putting its values and other sound ones in order: it is not gone over once more.</summary>
    private JsonText(byte[] text, JsonText of) => (_text, Name, _start, _rewriter) = (text, of.Name, of._start, of._rewriter);

    /// <summary>What it holds; null for a single value.</summary>
    private SceneItems? Items => _items ??= SoundText.ItemsAt(_text, _start);

    /// <summary>The path it was read from, or the name it was given.</summary>
    public string Name { get; }

    public ReadOnlyMemory<byte> Bytes => _text;

    /// <summary>The keys of its object, in the file's order; a list's places.</summary>
    public IReadOnlyList<string> Keys => Items is null ? [] : [.. Items.All.Select(item => item.Name).Distinct()];

    /// <exception cref="SceneTextException">It is no JSON.</exception>
    public static JsonText Read(byte[] text, string name) => new(text, name);

    /// <summary>A key as it stands in a path.</summary>
    public static string PathOf(string key) => SceneSyntax.PathOf(key);

    /// <summary>The value at a path as the file has it; null when it is not there.</summary>
    public string? Json(string path) =>
        TryFind(path, out var found) ? Encoding.UTF8.GetString(_text.AsSpan(found.ValueStart..found.ValueEnd)) : null;

    /// <summary>The line on which the key or the item at a path begins, from one; the first where it is not there.</summary>
    public int LineOf(string path) => TryFind(path, out var found) ? 1 + _text.AsSpan(..found.Start).Count((byte)'\n') : 1;

    /// <summary>The lines of many, as <see cref="LineOf"/> gives them, with the text gone over once for all.</summary>
    public int[] LinesOf(IReadOnlyList<string> paths)
    {
        int[] places = [.. paths.Select(path => TryFind(path, out var found, isKept: true) ? found.Start : 0)], lines = new int[places.Length];
        var (line, counted) = (1, 0);
        foreach (var index in Enumerable.Range(0, places.Length).OrderBy(index => places[index]))
        {
            line += _text.AsSpan(counted..places[index]).Count((byte)'\n');
            (counted, lines[index]) = (places[index], line);
        }
        return lines;
    }

    /// <summary>The text with a value at a path, or without it where <paramref name="json"/> is null. What is missing on the way is made,
    /// and the number behind a list's last item adds one. The same text when it says so already.</summary>
    /// <exception cref="ArgumentException">The path or the JSON is wrong.</exception>
    public JsonText With(string path, string? json)
    {
        if (json is null) return Of(SceneRewriter.Remove(_text, _start, path));
        var value = SceneRewriter.ValueOf(json);
        if (Items is null) throw new ArgumentException($"{Name} is a single value, with nothing inside");
        var text = _rewriter.Set(_text, _start, path, value);
        return Of(Items.All.Count == 0 ? OnALineOfItsOwn(text) : text);
    }

    /// <summary>The text with an item of a list at another place in it, the comments about it with it.</summary>
    public JsonText WithMoved(string path, int from, int to) => Of(_rewriter.MoveItem(_text, _start, path, from, to));

    /// <summary>The text with another key for the field at a path; the same when there is no such field.</summary>
    /// <exception cref="ArgumentException">There is a field of the new key already, or it is an item of a list.</exception>
    public JsonText WithKey(string path, string newKey) => Of(SceneRewriter.RenameKey(_text, _start, path, newKey));

    /// <summary>What another text has in place of this one; null when they are the same.</summary>
    public JsonTextCut? CutTo(JsonText other) =>
        SceneTextCut.Between(Guid.Empty, _text, other._text) is { } cut ? new(cut.Place, cut.Before, cut.After) : null;

    /// <summary>The text with a change done to it.</summary>
    /// <exception cref="ArgumentException">Something else stands there than did when the change was made.</exception>
    public JsonText With(JsonTextCut cut)
    {
        if (cut.Place < 0 || cut.Place + cut.Before.Length > _text.Length || !_text.AsSpan(cut.Place, cut.Before.Length).SequenceEqual(cut.Before.Span))
            throw new ArgumentException($"{Name} is another by now, and the change is not of it");
        return Of(TextPiece.Apply(_text, [new(cut.Place, cut.Before.Length, cut.After)]));
    }

    public override string ToString() => Encoding.UTF8.GetString(_text);

    /// <summary>Finds the value at a path, through what was found here before as far as that goes.</summary>
    /// <param name="isKept">What leads to it is kept: more is asked that stands beside it.</param>
    private bool TryFind(string path, out SceneItem found, bool isKept = false)
    {
        found = default;
        var (start, names) = (_start, SceneSyntax.Split(path));
        foreach (var name in names)
        {
            if ((start == _start ? Items : isKept ? ItemsFrom(start) : _asked?.GetValueOrDefault(start)) is { } items)
            {
                if (items.IndexOf(name) is not (>= 0 and var index)) return false;
                found = items.All[index];
            }
            else if (!SoundText.TryFindItem(_text, start, name, out found)) return false;
            start = found.ValueStart;
        }
        return true;
    }

    private JsonText Of(byte[] text) => text.AsSpan().SequenceEqual(_text) ? this : new(text, Name);

    /// <summary>The first field of an empty file, laid out as those a tool writes are.</summary>
    private byte[] OnALineOfItsOwn(byte[] text)
    {
        var items = SceneSyntax.ItemsAt(text, _start)!;
        if (items.All.Count != 1 || text.AsSpan(items.Open..items.All[0].Start).IndexOfAnyExcept((byte)' ') >= 0 || text.AsSpan(items.All[0].ValueEnd..items.Close).IndexOfAnyExcept((byte)' ') >= 0) return text;
        var newLine = SceneSyntax.NewLineOf(text);
        return [.. text.AsSpan(..items.Open), .. Encoding.UTF8.GetBytes(newLine + "  "), .. text.AsSpan(items.All[0].Start..items.All[0].ValueEnd), .. Encoding.UTF8.GetBytes(newLine), .. text.AsSpan(items.Close..)];
    }
}
