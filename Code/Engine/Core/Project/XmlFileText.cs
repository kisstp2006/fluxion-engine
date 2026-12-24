// SPDX-License-Identifier: MIT OR Apache-2.0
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

    /// <exception cref="InvalidDataException">It is no XML.</exception>
    public XmlFileText(string path)
    {
        (Path, Bytes) = (path, File.ReadAllBytes(path));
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
