// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText;

/// <summary>An element that is to be put into a <see cref="MarkupText"/>: <c>new("input") { ["name"] = "low", ["value"] = "0.5" }</c>.</summary>
public sealed class Markup(string name)
{
    private readonly List<(string Name, string Value)> _attributes = [];

    public string Name { get; } = name;
    public List<Markup> Children { get; } = [];
    /// <summary>All of them, in order.</summary>
    public IReadOnlyList<(string Name, string Value)> Attributes => _attributes;

    /// <summary>An attribute, which stands behind those that were set before it; null takes it away.</summary>
    public string? this[string attribute]
    {
        get => _attributes.Find(its => its.Name == attribute).Value;
        set
        {
            var at = _attributes.FindIndex(its => its.Name == attribute);
            if (value is null)
            {
                if (at >= 0) _attributes.RemoveAt(at);
            }
            else if (at >= 0) _attributes[at] = (attribute, value);
            else _attributes.Add((attribute, value));
        }
    }

    /// <summary>One like an element of a text, with all that is in it but the comments.</summary>
    public static Markup Like(MarkupElement element)
    {
        var made = new Markup(element.Name);
        foreach (var (name, value) in element.Attributes) made[name] = value;
        made.Children.AddRange(element.Children.Select(Like));
        return made;
    }

    /// <summary>As a text of its own, a line for each element.</summary>
    public override string ToString()
    {
        var text = new StringBuilder();
        Write(text, "", "  ", "\n");
        return text.ToString();
    }

    internal void Write(StringBuilder into, string indent, string step, string newLine)
    {
        into.Append('<').Append(Name);
        foreach (var (name, value) in _attributes) into.Append(' ').Append(name).Append("=\"").Append(Escaped(value, '"')).Append('"');
        if (Children.Count == 0)
        {
            into.Append("/>");
            return;
        }
        into.Append('>');
        foreach (var child in Children)
        {
            into.Append(newLine).Append(indent).Append(step);
            child.Write(into, indent + step, step, newLine);
        }
        into.Append(newLine).Append(indent).Append("</").Append(Name).Append('>');
    }

    /// <summary>A value as it stands between quotes.</summary>
    internal static string Escaped(string value, char quote) => value.AsSpan().IndexOfAny("&<\n\r\t\"'") < 0 ? value
        : value.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\n", "&#10;").Replace("\r", "&#13;").Replace("\t", "&#9;").Replace(quote.ToString(), quote == '"' ? "&quot;" : "&apos;");
}

/// <summary>Changes of one text that are done together: each speaks of the elements that the text had before all of them. What is new takes the layout of what
/// stands beside it.</summary>
public sealed class MarkupEdit
{
    private const string Blanks = " \t";

    private readonly MarkupText _text;
    /// <summary>Holds the elements for as long as they are spoken of.</summary>
    private readonly MarkupElement _root;
    private readonly Dictionary<(MarkupElement Element, string Attribute), string?> _set = [];
    /// <summary>What is new in an element, in order, each before a child it has or, for null, behind all of them.</summary>
    private readonly Dictionary<(MarkupElement Parent, MarkupElement? Before), List<Markup>> _added = [];
    private readonly HashSet<MarkupElement> _removed = [];

    internal MarkupEdit(MarkupText text, MarkupElement root) => (_text, _root) = (text, root);

    /// <summary>Gives an attribute another value, puts one behind the others that was not there, or takes it away where <paramref name="value"/> is null.</summary>
    public void Set(MarkupElement element, string attribute, string? value) => _set[(Own(element), attribute)] = value;

    /// <summary>An element knows where it stands in its own text: in another it would be put anywhere.</summary>
    private MarkupElement Own(MarkupElement element)
    {
        var top = element;
        while (top.Parent is { } above) top = above;
        return top == _root ? element : throw new ArgumentException($"<{element.Name}> on line {element.Line} is an element of another text");
    }

    /// <summary>What an attribute says once all that was set here is done.</summary>
    public string? ValueOf(MarkupElement element, string attribute) => _set.TryGetValue((element, attribute), out var value) ? value : element[attribute];

    /// <summary>Puts a new element into another, behind those that were put at the same place before.</summary>
    /// <param name="before">The child it stands before; behind the last where it is left out.</param>
    public void Add(MarkupElement parent, Markup element, MarkupElement? before = null)
    {
        if (!_added.TryGetValue((parent, before), out var list)) _added[(Own(parent), before)] = list = [];
        list.Add(element);
    }

    public void Remove(MarkupElement element)
    {
        if (element == _root) throw new ArgumentException("the element that holds all others stays");
        _removed.Add(Own(element));
    }

    /// <summary>The changed text; the same where nothing is other.</summary>
    public MarkupText Done()
    {
        if (_set.Count + _added.Count + _removed.Count == 0) return _text;
        var text = _text.Bytes.Span;
        List<TextPiece> pieces = [];
        foreach (var element in _removed)
            if (!IsGone(element.Parent)) pieces.Add(Without(element));
        foreach (var of in _set.GroupBy(static set => set.Key.Element))
            if (!IsGone(of.Key)) AddSet(pieces, of.Key, [.. of.Select(static set => (set.Key.Attribute, set.Value))]);
        foreach (var of in _added.GroupBy(static added => added.Key.Parent))
            if (!IsGone(of.Key)) AddNew(pieces, of.Key, of.ToDictionary(static added => added.Key.Before ?? added.Key.Parent, static added => added.Value));
        // What is put in at a place comes before what is taken away from there on.
        return _text.Of(TextPiece.Apply(text, [.. pieces.OrderBy(static piece => piece.Place).ThenBy(static piece => piece.Length)]));
    }

    private bool IsGone(MarkupElement? element)
    {
        for (; element is not null; element = element.Parent)
            if (_removed.Contains(element)) return true;
        return false;
    }

    // ---- Attributes

    private void AddSet(List<TextPiece> pieces, MarkupElement element, IReadOnlyList<(string Attribute, string? Value)> set)
    {
        var isNew = new StringBuilder();
        // Behind the last attribute that stays, or behind the name.
        var place = element.Start + 1 + Encoding.UTF8.GetByteCount(element.Name);
        foreach (var (attribute, value) in set)
        {
            if (element.Attributes.FirstOrDefault(its => its.Name == attribute) is not { Name: not null } there)
            {
                if (value is not null) isNew.Append(' ').Append(attribute).Append("=\"").Append(Markup.Escaped(value, '"')).Append('"');
            }
            else if (value is null) pieces.Add(Without(element, there));
            else if (value != there.Value) pieces.Add(new(there.Inside.Start.Value, Length(there.Inside), Encoding.UTF8.GetBytes(Markup.Escaped(value, (char)_text.Bytes.Span[there.Inside.Start.Value - 1]))));
        }
        if (isNew.Length == 0) return;
        if (element.Attributes is [.., var last]) place = last.Whole.End.Value;
        pieces.Add(new(place, 0, Encoding.UTF8.GetBytes(isNew.ToString())));
    }

    /// <summary>An attribute goes with the blanks before it.</summary>
    private static TextPiece Without(MarkupElement element, MarkupAttribute attribute)
    {
        var from = element.Start + 1 + Encoding.UTF8.GetByteCount(element.Name);
        foreach (var other in element.Attributes)
        {
            if (other.Name == attribute.Name) break;
            from = other.Whole.End.Value;
        }
        return new(from, attribute.Whole.End.Value - from, default);
    }

    private static int Length(Range range) => range.End.Value - range.Start.Value;

    // ---- Elements

    /// <summary>One that is alone on its lines goes with them, another with the blanks before it.</summary>
    private TextPiece Without(MarkupElement element)
    {
        var text = _text.Bytes.Span;
        var (start, end) = (element.Start, element.End);
        while (start > 0 && Blanks.Contains((char)text[start - 1])) start--;
        if (start == 0 || text[start - 1] == '\n')
        {
            var line = BehindComment(end);
            if (line < text.Length && text[line] == '\r') line++;
            if (line < text.Length && text[line] == '\n') end = line + 1;
        }
        return new(start, end - start, default);
    }

    /// <summary>The end of the line that an element ends on, where nothing but a comment on it follows; else the place itself.</summary>
    private int BehindComment(int place)
    {
        var text = _text.Bytes.Span;
        var end = place;
        while (end < text.Length && Blanks.Contains((char)text[end])) end++;
        if (text[end..].StartsWith("<!--"u8) && text[end..].IndexOf("-->"u8) is >= 0 and var length && text.Slice(end, length).IndexOf((byte)'\n') < 0) end += length + 3;
        while (end < text.Length && Blanks.Contains((char)text[end])) end++;
        return end == text.Length || text[end] is (byte)'\r' or (byte)'\n' ? end : place;
    }

    /// <param name="added">By the child they stand before; those behind all of them by the parent itself.</param>
    private void AddNew(List<TextPiece> pieces, MarkupElement parent, Dictionary<MarkupElement, List<Markup>> added)
    {
        var text = _text.Bytes.Span;
        var newLine = SceneSyntax.NewLineOf(text);
        var step = StepOf(text);
        var outer = IndentOf(parent.Start) ?? "";
        var (indent, areOnLines) = parent.Children.Length == 0 ? (outer + step, true) : (IndentOf(parent.Children[0].Start) ?? outer + step, parent.Children.Any(child => IndentOf(child.Start) is not null));
        var last = new StringBuilder();
        foreach (var (index, elements) in added.Select(each => (Index: IndexOf(each.Key), each.Value)).OrderBy(static each => each.Index))
        {
            var made = new StringBuilder();
            foreach (var element in elements)
            {
                made.Append(areOnLines ? newLine + indent : " ");
                element.Write(made, areOnLines ? indent : outer, step, newLine);
            }
            // Behind the one before, so that what is said above the next stays above it.
            var previous = index - 1;
            while (previous >= 0 && _removed.Contains(parent.Children[previous])) previous--;
            if (previous >= 0) pieces.Add(new(BehindComment(parent.Children[previous].End), 0, Encoding.UTF8.GetBytes(made.ToString())));
            else if (!parent.IsShort)
            {
                if (parent.Children.Length == 0 && text[parent.Opened..parent.Closes].IndexOf((byte)'\n') < 0) made.Append(newLine).Append(outer);
                pieces.Add(new(parent.Opened, 0, Encoding.UTF8.GetBytes(made.ToString())));
            }
            else last.Append(made);
        }
        if (last.Length == 0) return;
        // One that ended at once has now something in it.
        var slash = parent.End - 2;
        while (Blanks.Contains((char)text[slash - 1])) slash--;
        pieces.Add(new(slash, parent.End - slash, Encoding.UTF8.GetBytes($">{last}{newLine}{outer}</{parent.Name}>")));

        int IndexOf(MarkupElement before) => before == parent ? parent.Children.Length
            : parent.Children.IndexOf(before) is >= 0 and var index ? index : throw new ArgumentException($"<{before.Name}> stands in another element than <{parent.Name}>");
    }

    /// <summary>The blanks before what is the first on its line; null for what is not.</summary>
    private string? IndentOf(int place)
    {
        var text = _text.Bytes.Span[..place];
        var line = text.LastIndexOf((byte)'\n') + 1;
        return text[line..].IndexOfAnyExcept((byte)' ', (byte)'\t') < 0 ? Encoding.UTF8.GetString(text[line..]) : null;
    }

    /// <summary>What an element stands further in than the one it is in.</summary>
    private string StepOf(ReadOnlySpan<byte> text)
    {
        const string Usual = "  ";
        return _root.Children.Length > 0 && IndentOf(_root.Children[0].Start) is { Length: > 0 } indent && IndentOf(_root.Start) is { } outer && indent.StartsWith(outer, StringComparison.Ordinal) && indent.Length > outer.Length
            ? indent[outer.Length..] : Usual;
    }
}
