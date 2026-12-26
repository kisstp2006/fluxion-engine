// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Fluxion.SceneText;

/// <summary>An attribute of an element, with where it stands in its text.</summary>
/// <param name="Value">As it is meant: <c>&amp;lt;</c> is read as <c>&lt;</c>.</param>
public readonly record struct MarkupAttribute(string Name, string Value)
{
    /// <summary>From its name to behind its closing quote, and its value alone, between the quotes.</summary>
    internal Range Whole { get; init; }
    internal Range Inside { get; init; }
}

/// <summary>An element of a <see cref="MarkupText"/>. It is of that one text: a changed text has others.</summary>
public sealed class MarkupElement
{
    internal MarkupElement(string name, MarkupElement? parent, int line, int start) => (Name, Parent, Line, Start) = (name, parent, line, start);

    public string Name { get; }
    public MarkupElement? Parent { get; }
    /// <summary>The line it begins on, from one.</summary>
    public int Line { get; }
    public ImmutableArray<MarkupAttribute> Attributes { get; internal set; } = [];
    public ImmutableArray<MarkupElement> Children { get; internal set; } = [];

    /// <summary>The value of an attribute; null where there is none of the name.</summary>
    public string? this[string attribute]
    {
        get
        {
            foreach (var its in Attributes)
                if (its.Name == attribute) return its.Value;
            return null;
        }
    }

    internal int Start { get; }
    /// <summary>Behind its last byte.</summary>
    internal int End { get; set; }
    /// <summary>Where its first tag ends, behind the <c>&gt;</c>, and where its last one starts; the same as <see cref="End"/> for one without.</summary>
    internal int Opened { get; set; }
    internal int Closes { get; set; }
    internal bool IsShort => Opened == End;
}

/// <summary>Any XML file as its text, for a tool that changes some of it and leaves every other byte: comments, order, quotes, layout, and what it does not know.
/// It never changes itself; <see cref="Edit"/> gives another, and what differs between two is kept for an undo. A prefix that nobody declared is no fault, as many
/// programs write such. What a document type would declare is not read.
/// <code>
/// var before = MarkupText.Read(File.ReadAllBytes(file), file);
/// var edit = before.Edit();
/// edit.Set(before.Root.Children[0], "value", "0.5");
/// edit.Add(before.Root, new("constant") { ["name"] = "half" });
/// var after = edit.Done();
/// </code></summary>
public sealed class MarkupText
{
    private readonly byte[] _text;
    /// <summary>Held by whoever works with it: a list of steps to take back has many texts, and needs none of their elements.</summary>
    private readonly WeakReference<MarkupElement> _root;
    private readonly KeptWords _words;

    private MarkupText(byte[] text, string name, KeptWords words)
    {
        (_text, Name, _words) = (text, name, words);
        _root = new(new MarkupReader(text, name, words).Read());
    }

    /// <summary>The path it was read from, or the name it was given.</summary>
    public string Name { get; }

    public ReadOnlyMemory<byte> Bytes => _text;

    public MarkupElement Root
    {
        get
        {
            if (!_root.TryGetTarget(out var root)) _root.SetTarget(root = new MarkupReader(_text, Name, _words).Read());
            return root;
        }
    }

    /// <exception cref="SceneTextException">It is no XML.</exception>
    public static MarkupText Read(byte[] text, string name) => new(text, name, new());

    /// <summary>Changes of this text, which are done together.</summary>
    public MarkupEdit Edit() => new(this, Root);

    /// <summary>The file's own text of an element.</summary>
    public string TextOf(MarkupElement element) => Encoding.UTF8.GetString(_text.AsSpan(element.Start..element.End));

    /// <summary>The same as it stands in the file.</summary>
    public ReadOnlySpan<byte> BytesOf(MarkupElement element) => _text.AsSpan(element.Start..element.End);

    /// <summary>What another text has in place of this one; null when they are the same.</summary>
    public JsonTextCut? CutTo(MarkupText other) => SceneTextCut.Between(Guid.Empty, _text, other._text) is { } cut ? new(cut.Place, cut.Before, cut.After) : null;

    public override string ToString() => Encoding.UTF8.GetString(_text);

    internal MarkupText Of(byte[] text) => text.AsSpan().SequenceEqual(_text) ? this : new(text, Name, _words);
}

/// <summary>The words that a file says again and again, each made once: also for the texts that are made of it, which say nearly the same. Any thread asks.</summary>
internal sealed class KeptWords
{
    private const int Places = 4096, Longest = 48;
    private readonly string?[] _words = new string?[Places];

    public string Of(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > Longest) return Encoding.UTF8.GetString(bytes);
        ref var kept = ref _words[PlaceOf(bytes)];
        if (kept is { } word && Ascii.Equals(bytes, word)) return word;
        return kept = Encoding.UTF8.GetString(bytes);
    }

    private static int PlaceOf(ReadOnlySpan<byte> bytes)
    {
        const ulong Mixing = 0x9E3779B97F4A7C15;
        const int UpperBits = 32;
        var mixed = (ulong)bytes.Length;
        for (; bytes.Length >= sizeof(ulong); bytes = bytes[sizeof(ulong)..]) mixed = (mixed ^ BinaryPrimitives.ReadUInt64LittleEndian(bytes)) * Mixing;
        foreach (var letter in bytes) mixed = (mixed ^ letter) * Mixing;
        return (int)((mixed >> UpperBits) % Places);
    }
}

/// <summary>Reads XML into elements that know where they stand.</summary>
internal ref struct MarkupReader(byte[] text, string name, KeptWords words)
{
    private const string Endless = "this has no end";

    private static readonly SearchValues<byte> EndsOfNames = SearchValues.Create(" \t\r\n/>=<\"'"u8);

    private readonly ReadOnlySpan<byte> _text = text;
    /// <summary>A file has the same few names and types thousands of times: each word by where it stood last, at a place that its letters give.</summary>
    private readonly List<MarkupAttribute> _attributes = [];
    /// <summary>What was found so far in each element that has not ended, by how deep it stands.</summary>
    private readonly List<List<MarkupElement>> _found = [];
    private int _depth;
    private readonly int _start = SceneSyntax.StartOf(text);
    private int _at = SceneSyntax.StartOf(text);
    private int _line = 1;

    public MarkupElement Read()
    {
        if (SceneSyntax.IndexOfNoLetter(text) is >= 0 and var place) throw Wrong(place, "this is no letter in UTF-8, in which the file has to be saved");
        MarkupElement? root = null, inside = null;
        while (true)
        {
            var tag = _text[_at..].IndexOf((byte)'<');
            if (root is null || inside is null)
            {
                var between = tag < 0 ? _text[_at..] : _text.Slice(_at, tag);
                if (between.IndexOfAnyExcept(" \t\r\n"u8) is >= 0 and var stray) throw Wrong(_at + stray, root is null ? "this is no XML: it does not begin with an element" : "a file has one element that holds all others");
            }
            if (tag < 0) break;
            MoveTo(_at + tag);
            var rest = _text[_at..];
            if (rest.StartsWith("<!--"u8)) Skip("-->"u8);
            else if (rest.StartsWith("<?"u8)) Skip("?>"u8);
            else if (rest.StartsWith("<![CDATA["u8)) Skip("]]>"u8);
            else if (rest.StartsWith("<!"u8)) Skip(">"u8);
            else if (rest.StartsWith("</"u8))
            {
                if (inside is null) throw Wrong(_at, "this ends what was not begun");
                (inside.Closes, _at) = (_at, _at + 2);
                if (NameHere() is var ended && ended != inside.Name) throw Wrong(inside.Closes, $"</{ended}> ends no <{ended}>: the last that began is <{inside.Name}>, on line {inside.Line}");
                SkipBlanks();
                if (_at >= _text.Length || _text[_at] != '>') throw Wrong(_at, "a > is missing here");
                inside.End = ++_at;
                var found = _found[--_depth];
                inside.Children = [.. found];
                found.Clear();
                inside = inside.Parent;
            }
            else
            {
                var element = Element(inside);
                if (inside is not null) _found[_depth - 1].Add(element);
                else if (root is null) root = element;
                else throw Wrong(element.Start, "a file has one element that holds all others");
                if (element.IsShort) continue;
                inside = element;
                if (_found.Count == _depth++) _found.Add([]);
            }
        }
        if (inside is not null) throw Wrong(inside.Start, $"<{inside.Name}> has no end");
        return root ?? throw Wrong(_start, "this is no XML: there is no element in it");
    }

    private MarkupElement Element(MarkupElement? parent)
    {
        var (start, line) = (_at++, _line);
        var element = new MarkupElement(NameHere(), parent, line, start);
        _attributes.Clear();
        while (true)
        {
            SkipBlanks();
            if (_at >= _text.Length) throw Wrong(start, $"<{element.Name}> has no end");
            var isShort = _text[_at..].StartsWith("/>"u8);
            if (isShort || _text[_at] == '>')
            {
                _at += isShort ? 2 : 1;
                (element.Opened, element.Attributes) = (_at, [.. _attributes]);
                element.End = element.Closes = isShort ? _at : 0;
                return element;
            }
            var attribute = Attribute();
            foreach (var other in _attributes)
                if (other.Name == attribute.Name) throw Wrong(attribute.Whole.Start.Value, $"{attribute.Name} is said twice");
            _attributes.Add(attribute);
        }
    }

    private MarkupAttribute Attribute()
    {
        var start = _at;
        var its = NameHere();
        SkipBlanks();
        if (_at >= _text.Length || _text[_at] != '=') throw Wrong(start, $"{its} says no value");
        _at++;
        SkipBlanks();
        if (_at >= _text.Length || _text[_at] is not ((byte)'"' or (byte)'\'')) throw Wrong(_at, $"the value of {its} has to stand between quotes");
        var quote = _text[_at++];
        var length = _text[_at..].IndexOf(quote);
        if (length < 0) throw Wrong(start, $"the value of {its} has no closing quote");
        var inside = new Range(_at, _at + length);
        var value = Value(inside);
        MoveTo(inside.End.Value + 1);
        return new(its, value) { Whole = new(start, _at), Inside = inside };
    }

    private string Value(Range inside)
    {
        var bytes = _text[inside];
        if (bytes.IndexOfAny((byte)'&', (byte)'<') < 0) return words.Of(bytes);
        var made = new StringBuilder();
        for (var at = 0; at < bytes.Length;)
        {
            var next = bytes[at..].IndexOfAny((byte)'&', (byte)'<');
            if (next < 0) next = bytes.Length - at;
            made.Append(Encoding.UTF8.GetString(bytes.Slice(at, next)));
            at += next;
            if (at >= bytes.Length) break;
            var place = inside.Start.Value + at;
            var end = bytes[at] == '&' ? bytes[at..].IndexOf((byte)';') : -1;
            if (end < 0) throw Wrong(place, bytes[at] == '&' ? "a & stands for itself as &amp;" : "a < stands in a value as &lt;");
            made.Append(Entity(Encoding.UTF8.GetString(bytes[(at + 1)..(at + end)])) ?? throw Wrong(place, $"{Encoding.UTF8.GetString(bytes.Slice(at, end + 1))} stands for nothing that is known"));
            at += end + 1;
        }
        return made.ToString();
    }

    private static string? Entity(string its) => its switch
    {
        "lt" => "<", "gt" => ">", "amp" => "&", "quot" => "\"", "apos" => "'",
        ['#', 'x', .. var hex] when int.TryParse(hex, NumberStyles.AllowHexSpecifier, null, out var letter) && Rune.IsValid(letter) => new Rune(letter).ToString(),
        ['#', .. var number] when int.TryParse(number, NumberStyles.None, null, out var letter) && Rune.IsValid(letter) => new Rune(letter).ToString(),
        _ => null,
    };

    private string NameHere()
    {
        var length = _text[_at..].IndexOfAny(EndsOfNames);
        if (length < 0) length = _text.Length - _at;
        if (length == 0) throw Wrong(_at, "a name is missing here");
        var its = words.Of(_text.Slice(_at, length));
        _at += length;
        return its;
    }

    private void Skip(ReadOnlySpan<byte> end)
    {
        var at = _text[_at..].IndexOf(end);
        if (at < 0) throw Wrong(_at, Endless);
        MoveTo(_at + at + end.Length);
    }

    private void SkipBlanks()
    {
        var length = _text[_at..].IndexOfAnyExcept(" \t\r\n"u8);
        MoveTo(length < 0 ? _text.Length : _at + length);
    }

    private void MoveTo(int place)
    {
        _line += _text[_at..place].Count((byte)'\n');
        _at = place;
    }

    private readonly SceneTextException Wrong(int place, string message) => SceneTextException.At(name, _text, _start, place, message);
}
