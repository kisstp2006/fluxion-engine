// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>An XML file of a project, as a solution, read to be given lines: all else in it stays as it is, byte for byte.</summary>
internal sealed class XmlFileText
{
    public const string Indent = "  ";

    private readonly int _start;
    private readonly string _text;

    public string Path { get; }
    public byte[] Bytes { get; }
    public XElement Root { get; }
    public string NewLine => _text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    /// <param name="bytes">What is to be in it, where it was changed and not written yet.</param>
    /// <exception cref="InvalidDataException">It is no XML.</exception>
    public XmlFileText(string path, byte[]? bytes = null)
    {
        (Path, Bytes) = (path, bytes ?? File.ReadAllBytes(path));
        _start = Bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        try
        {
            _text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Bytes, _start, Bytes.Length - _start);
            Root = XDocument.Parse(_text, LoadOptions.SetLineInfo).Root!;
        }
        catch (Exception wrong) when (wrong is XmlException or DecoderFallbackException)
        {
            throw new InvalidDataException($"{path} cannot be read and is left as it is: {wrong.Message}", wrong);
        }
    }

    /// <summary>The file with lines more, right behind the start of an element of it, which is the one place that each has.</summary>
    /// <param name="lines">Without their indent, which is one more than the element's.</param>
    public byte[] With(XElement into, params IEnumerable<string> lines)
    {
        var outer = into == Root ? "" : IndentOf(into);
        var added = string.Concat(lines.Select(line => NewLine + outer + Indent + line));
        var at = EndOfTag(into);
        var changed = _text[at - 1] == '/'
            ? $"{_text[..(at - 1)].TrimEnd()}>{added}{NewLine}{outer}</{into.Name.LocalName}>{_text[(at + 1)..]}"
            : _text[..(at + 1)] + added + _text[(at + 1)..];
        return [.. Bytes.AsSpan(0, _start), .. Encoding.UTF8.GetBytes(changed)];
    }

    /// <summary>The file, a C# project, with items more: in the group that has such already, in an empty one or in a new one. A group with a condition is let be.</summary>
    /// <param name="lines">Without their indent.</param>
    public byte[] WithItems(string kind, params string[] lines)
    {
        var groups = Root.Elements("ItemGroup").Where(group => group.Attribute("Condition") is null).ToArray();
        var group = groups.FirstOrDefault(group => group.Elements(kind).Any()) ?? groups.FirstOrDefault(group => !group.HasElements);
        return group is not null ? With(group, lines) : With(Root, ["<ItemGroup>", .. lines.Select(line => Indent + line), "</ItemGroup>"]);
    }

    /// <summary>The file with other values of attributes, or of elements that hold nothing but one.</summary>
    public byte[] WithValues(IEnumerable<(XObject Of, string Value)> values)
    {
        var changed = _text;
        foreach (var (of, value) in values.OrderByDescending(each => OffsetOf(each.Of)))
        {
            var (start, end) = PlaceOfValue(of);
            changed = changed.Remove(start, end - start).Insert(start, SecurityElement.Escape(value));
        }
        return [.. Bytes.AsSpan(0, _start), .. Encoding.UTF8.GetBytes(changed)];
    }

    private (int Start, int End) PlaceOfValue(XObject of)
    {
        if (of is XElement element) return (EndOfTag(element) + 1, _text.IndexOf("</", EndOfTag(element), StringComparison.Ordinal));
        var quote = _text.IndexOfAny(['"', '\''], OffsetOf(of));
        return (quote + 1, _text.IndexOf(_text[quote], quote + 1));
    }

    /// <summary>The file without elements of it, each with its line where it has that to itself.</summary>
    public byte[] Without(IEnumerable<XElement> elements)
    {
        var changed = _text;
        foreach (var element in elements.OrderByDescending(OffsetOf))
        {
            // Before the "<", which is before the name.
            var (start, end) = (OffsetOf(element) - 1, EndOf(element));
            var (before, after) = (start, end);
            while (before > 0 && changed[before - 1] is ' ' or '\t') before--;
            while (after < changed.Length && changed[after] is ' ' or '\t') after++;
            if (before > 0 && changed[before - 1] is '\n' or '\r' && changed.AsSpan(after).IndexOfAny('\r', '\n') == 0)
                (start, end) = (before, after + (changed.AsSpan(after).StartsWith("\r\n") ? 2 : 1));
            changed = changed.Remove(start, end - start);
        }
        return [.. Bytes.AsSpan(0, _start), .. Encoding.UTF8.GetBytes(changed)];
    }

    /// <summary>The file is the old one or the new one, whatever happens meanwhile.</summary>
    public static void Replace(string file, byte[] bytes)
    {
        var written = file + ".new";
        File.WriteAllBytes(written, bytes);
        File.Move(written, file, overwrite: true);
    }

    /// <summary>Where the start tag of an element ends: at its <c>&gt;</c>.</summary>
    private int EndOfTag(XElement element)
    {
        var at = OffsetOf(element);
        for (char? quote = null; ; at++)
        {
            if (quote is null && _text[at] == '>') return at;
            if (quote is null && _text[at] is '"' or '\'') quote = _text[at];
            else if (_text[at] == quote) quote = null;
        }
    }

    /// <summary>Behind all of an element.</summary>
    private int EndOf(XElement element)
    {
        var end = EndOfTag(element) + 1;
        if (_text[end - 2] == '/') return end;
        // The last of what is in it tells from where the end tag is to be looked for: a comment may have one too.
        foreach (var node in element.Nodes())
            end = node switch
            {
                XElement inner => EndOf(inner),
                XComment comment => _text.IndexOf("-->", OffsetOf(comment), StringComparison.Ordinal) + 3,
                XCData data => _text.IndexOf("]]>", OffsetOf(data), StringComparison.Ordinal) + 3,
                _ => end,
            };
        return _text.IndexOf('>', _text.IndexOf("</", end, StringComparison.Ordinal)) + 1;
    }

    private string IndentOf(XElement element)
    {
        // Before the "<", which is before the name.
        var end = OffsetOf(element) - 1;
        var start = end;
        while (start > 0 && _text[start - 1] is ' ' or '\t') start--;
        return start == 0 || _text[start - 1] is '\n' or '\r' ? _text[start..end] : Indent;
    }

    /// <summary>Where the name of an element is in the text, by the line and column its reader noted.</summary>
    private int OffsetOf(IXmlLineInfo element)
    {
        var at = 0;
        for (var line = 1; line < element.LineNumber; line++)
        {
            at = _text.IndexOfAny(['\r', '\n'], at);
            at += _text.AsSpan(at).StartsWith("\r\n") ? 2 : 1;
        }
        return at + element.LinePosition - 1;
    }
}
