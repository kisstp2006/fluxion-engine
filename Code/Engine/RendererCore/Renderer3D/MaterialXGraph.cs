// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Xml;

namespace Fluxion.Renderer3D;

/// <summary>An element of a MaterialX document: its tag, its attributes in their order, what it holds and what holds
/// it.</summary>
internal sealed class MaterialXElement
{
    public const string RootTag = "materialx";
    /// <summary>Deeper than any document is made: a document nested deeper is refused.</summary>
    private const int DeepestNesting = 64;
    /// <summary>What may come before a document's first tag: a byte order mark and blank space.</summary>
    private static readonly char[] Leading = ['\uFEFF', ' ', '\t', '\r', '\n'];

    private MaterialXElement(string tag, MaterialXElement? parent) => (Tag, Parent) = (tag, parent);

    public string Tag { get; }
    public MaterialXElement? Parent { get; }
    public List<(string Name, string Value)> Attributes { get; } = [];
    public List<MaterialXElement> Children { get; } = [];

    public string? Attribute(string name)
    {
        foreach (var (key, value) in Attributes)
            if (key == name) return value;
        return null;
    }

    /// <summary>A child <c>input</c> by its name.</summary>
    public MaterialXElement? Input(string name)
    {
        foreach (var child in Children)
            if (child.Tag == "input" && child.Attribute("name") == name) return child;
        return null;
    }

    /// <summary>A child of any kind by its name.</summary>
    public MaterialXElement? Named(string name)
    {
        foreach (var child in Children)
            if (child.Attribute("name") == name) return child;
        return null;
    }

    /// <summary>What this element or what holds it says of <paramref name="name"/>, the nearest first: a
    /// <c>fileprefix</c> or a <c>colorspace</c>.</summary>
    public string? Inherited(string name)
    {
        for (var at = this; at is not null; at = at.Parent)
            if (at.Attribute(name) is { } value) return value;
        return null;
    }

    /// <summary>The document's root element, with every element under it; none, and why in a note, for what is not
    /// XML.</summary>
    public static MaterialXElement? Parse(string text, List<string> notes)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true,
        };
        var open = new Stack<MaterialXElement>();
        MaterialXElement? root = null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text.TrimStart(Leading)), settings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    open.Pop();
                    continue;
                }
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (open.Count >= DeepestNesting)
                {
                    notes.Add($"it is nested deeper than {DeepestNesting} elements");
                    return null;
                }
                var element = new MaterialXElement(reader.Name, open.Count > 0 ? open.Peek() : null);
                for (var attribute = 0; attribute < reader.AttributeCount; attribute++)
                {
                    reader.MoveToAttribute(attribute);
                    element.Attributes.Add((reader.Name, reader.Value));
                }
                reader.MoveToElement();
                if (open.TryPeek(out var holder)) holder.Children.Add(element);
                else root = element;
                if (!reader.IsEmptyElement) open.Push(element);
            }
        }
        catch (XmlException problem)
        {
            notes.Add($"it is not XML: {problem.Message}");
            return null;
        }
        if (root is null) notes.Add("it has no element");
        return root;
    }
}

/// <summary>What an input of a MaterialX document comes to: a number or a colour, linear, times a picture where it has
/// one.</summary>
internal sealed record MaterialXSource
{
    public Vector3 Value { get; init; } = Vector3.One;
    /// <summary>The picture's path, resolved against the document's folder; none for a plain value.</summary>
    public string? Picture { get; init; }
    /// <summary>Which channel of the picture a number is read from: its first where none is said.</summary>
    public PictureChannel? Channel { get; init; }
    /// <summary>How the picture says its numbers are stored: empty where it says nothing.</summary>
    public string Colorspace { get; init; } = "";
    /// <summary>How many times the picture repeats across the surface, where it says.</summary>
    public Vector2? Tiling { get; init; }
    /// <summary>How far the picture is moved after it is tiled, as the renderer adds it, where it says.</summary>
    public Vector2? Offset { get; init; }
    public float NormalScale { get; init; } = 1;
}

/// <summary>Follows the inputs of one surface of a MaterialX document to what they come to: values in the document's
/// colour spaces made linear, connections through nodes and nodegraphs, and pictures' paths resolved beside the
/// document. What it cannot follow is said in its notes, and the input keeps its default.</summary>
internal sealed class MaterialXGraph
{
    /// <summary>How many connections are followed from a surface's input before the rest are taken as a loop.</summary>
    private const int DeepestConnection = 32;
    private const string DocumentColourSpace = "lin_rec709";
    private const string SchemeMark = "://";
    private const char Slash = '/';
    private const char DriveMark = ':';
    /// <summary>A drive's letter and its colon.</summary>
    private const int DriveLength = 2;
    private const float SrgbLinearEdge = 0.04045f, SrgbLinearSlope = 12.92f, SrgbOffset = 0.055f, SrgbExponent = 2.4f;
    private const float GammaExponent = 2.2f;
    private static readonly char[] Separators = [',', ' ', '\t', '\r', '\n'];
    private static readonly string[] AsGiven = [DocumentColourSpace, "lin_rec709_scene", "none", "raw", ""];
    private static readonly string[] SrgbSpaces = ["srgb_texture"];
    private static readonly string[] GammaSpaces = ["g22_rec709", "gamma22"];
    private static readonly string[] Ap1Spaces = ["acescg", "lin_ap1", "lin_ap1_scene"];
    /// <summary>ACEScg's primaries to Rec. 709's, a row for each of red, green and blue.</summary>
    private static readonly Vector3 Ap1ToRed = new(1.70505f, -0.62179f, -0.08326f);
    private static readonly Vector3 Ap1ToGreen = new(-0.13026f, 1.14080f, -0.01055f);
    private static readonly Vector3 Ap1ToBlue = new(-0.02400f, -0.12897f, 1.15297f);
    private static readonly string[] ImageNodes = ["image", "tiledimage", "gltf_image", "gltf_colorimage"];
    private static readonly string[] TilingInputs = ["uvtiling", "uv_scale"];

    private readonly MaterialXElement _root;
    private readonly string _folder;
    private readonly List<string> _notes;

    public MaterialXGraph(MaterialXElement root, string folder, List<string> notes) => (_root, _folder, _notes) = (root, folder, notes);

    /// <summary>The numbers of a value: one, or three of a colour, a value with one having it three times. A colour is
    /// made linear from the colour space said over <paramref name="holder"/>.</summary>
    public Vector3 Numbers(MaterialXElement holder, string text, bool colour)
    {
        Span<float> numbers = stackalloc float[3];
        var count = 0;
        foreach (var part in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (count == numbers.Length) break;
            // A boolean is one number, as far as a number is asked of it.
            numbers[count++] = part == "true" ? 1 : float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0;
        }
        var result = count == 1 ? new Vector3(numbers[0]) : new Vector3(numbers[0], numbers[1], numbers[2]);
        return colour ? ToLinear(result, holder.Inherited("colorspace") ?? DocumentColourSpace) : result;
    }

    private Vector3 ToLinear(Vector3 colour, string space)
    {
        if (AsGiven.Contains(space)) return colour;
        if (SrgbSpaces.Contains(space)) return new Vector3(FromSrgb(colour.X), FromSrgb(colour.Y), FromSrgb(colour.Z));
        // MaterialX's own colour management takes these as a plain power of 2.2.
        if (GammaSpaces.Contains(space)) return new Vector3(FromGamma(colour.X), FromGamma(colour.Y), FromGamma(colour.Z));
        if (Ap1Spaces.Contains(space)) return new Vector3(Vector3.Dot(Ap1ToRed, colour), Vector3.Dot(Ap1ToGreen, colour), Vector3.Dot(Ap1ToBlue, colour));
        _notes.Add($"a colour in {space} is read as linear, as that space is not known here");
        return colour;

        static float FromSrgb(float encoded) =>
            encoded <= SrgbLinearEdge ? encoded / SrgbLinearSlope : MathF.Pow((encoded + SrgbOffset) / (1 + SrgbOffset), SrgbExponent);

        static float FromGamma(float encoded) => MathF.Pow(MathF.Max(encoded, 0), GammaExponent);
    }

    /// <summary>What <paramref name="input"/> comes to: what it is connected to, or else its value, or else one.</summary>
    public MaterialXSource SourceOf(MaterialXElement input, bool colour, int depth = 0)
    {
        if (depth > DeepestConnection) return new MaterialXSource();
        var scope = input.Parent ?? _root;
        if (input.Attribute("nodename") is { } nodeName)
        {
            // A node's own input is connected within what holds the node; a nodegraph's output within the nodegraph.
            var holder = scope.Tag == "nodegraph" ? scope : scope.Parent ?? _root;
            if ((holder.Named(nodeName) ?? _root.Named(nodeName)) is not { } node)
            {
                _notes.Add($"the node {nodeName} is not in the document");
                return new MaterialXSource();
            }
            return NodeSource(node, input.Attribute("output"), colour, depth + 1);
        }
        if (input.Attribute("nodegraph") is { } graphName)
        {
            if (_root.Named(graphName) is not { } graph)
            {
                _notes.Add($"the nodegraph {graphName} is not in the document");
                return new MaterialXSource();
            }
            return GraphSource(graph, input.Attribute("output"), colour, depth + 1);
        }
        return input.Attribute("value") is { } text ? new MaterialXSource { Value = Numbers(input, text, colour) } : new MaterialXSource();
    }

    /// <summary>The output of <paramref name="graph"/> named <paramref name="output"/>, or its first where none is
    /// named.</summary>
    private MaterialXSource GraphSource(MaterialXElement graph, string? output, bool colour, int depth)
    {
        foreach (var child in graph.Children)
            if (child.Tag == "output" && (output is null || child.Attribute("name") == output)) return SourceOf(child, colour, depth + 1);
        _notes.Add($"the nodegraph {graph.Attribute("name") ?? "?"} has no output {output ?? ""}");
        return new MaterialXSource();
    }

    /// <summary>What <paramref name="node"/>'s input <paramref name="name"/> comes to; none where it has no such input.</summary>
    private MaterialXSource? NodeInput(MaterialXElement node, string name, bool colour, int depth) =>
        node.Input(name) is { } input ? SourceOf(input, colour, depth + 1) : null;

    private MaterialXSource NodeSource(MaterialXElement node, string? output, bool colour, int depth)
    {
        var tag = node.Tag;
        if (ImageNodes.Contains(tag)) return ImageSource(node, colour);
        switch (tag)
        {
            case "dot" or "convert":
                return NodeInput(node, "in", colour, depth) ?? new MaterialXSource();
            case "constant":
                return NodeInput(node, "value", colour, depth) ?? new MaterialXSource();
            case "normalmap":
            {
                var source = NodeInput(node, "in", colour: false, depth) ?? new MaterialXSource();
                if (node.Input("scale") is not { } scale) return source;
                return source with { NormalScale = Numbers(scale, scale.Attribute("value") ?? "1", colour: false).X };
            }
            case "extract":
            {
                var source = NodeInput(node, "in", colour, depth) ?? new MaterialXSource();
                var given = node.Input("index")?.Attribute("value");
                return ChannelOf(source, byte.TryParse(given, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) ? index : 0);
            }
            case "multiply":
            {
                var first = NodeInput(node, "in1", colour, depth) ?? new MaterialXSource();
                var second = NodeInput(node, "in2", colour, depth) ?? new MaterialXSource();
                if (first.Picture is not null && second.Picture is not null)
                    _notes.Add($"{node.Attribute("name") ?? "a node"} multiplies two pictures, and the first is read");
                return (first.Picture is not null ? first : second) with { Value = first.Value * second.Value };
            }
        }
        if (tag.StartsWith("separate", StringComparison.Ordinal))
        {
            var source = NodeInput(node, "in", colour, depth) ?? new MaterialXSource();
            var last = output is { Length: > 0 } ? output[^1] : 'x';
            return ChannelOf(source, last switch
            {
                'x' or 'r' => (int)PictureChannel.Red,
                'y' or 'g' => (int)PictureChannel.Green,
                'z' or 'b' => (int)PictureChannel.Blue,
                _ => (int)PictureChannel.Alpha,
            });
        }
        _notes.Add($"{node.Attribute("name") ?? "a node"}, a {tag}, is not read: its input keeps its default");
        return new MaterialXSource();
    }

    /// <summary>One channel of a source: its number that channel of its value, read from that channel of its picture.</summary>
    private static MaterialXSource ChannelOf(MaterialXSource source, int index)
    {
        var value = index switch
        {
            (int)PictureChannel.Red => source.Value.X,
            (int)PictureChannel.Green => source.Value.Y,
            _ => source.Value.Z,
        };
        return source with { Value = new Vector3(value), Channel = (PictureChannel)Math.Min(index, (int)PictureChannel.Alpha) };
    }

    private MaterialXSource ImageSource(MaterialXElement node, bool colour)
    {
        if (node.Input("file") is not { } file)
        {
            _notes.Add($"{node.Attribute("name") ?? "an image"} names no file");
            return new MaterialXSource();
        }
        var source = new MaterialXSource { Picture = PicturePath(file, file.Attribute("value") ?? ""), Colorspace = file.Inherited("colorspace") ?? "" };
        if (node.Input("factor") is { } factor) source = source with { Value = Numbers(factor, factor.Attribute("value") ?? "1", colour) };
        foreach (var name in TilingInputs)
            if (node.Input(name) is { } tiling) source = source with { Tiling = Pair(tiling, "1") };
        // A tiledimage's offset is taken from where it reads, as MaterialX's own graph of it does; a glTF image's is
        // added, as the renderer adds it.
        if (node.Input("uvoffset") is { } taken) source = source with { Offset = -Pair(taken, "0") };
        if (node.Input("uv_offset") is { } added) source = source with { Offset = Pair(added, "0") };
        return source;

        Vector2 Pair(MaterialXElement input, string unsaid)
        {
            var numbers = Numbers(input, input.Attribute("value") ?? unsaid, colour: false);
            return new Vector2(numbers.X, numbers.Y);
        }
    }

    /// <summary>A picture's path beside the document, under the <c>fileprefix</c> said over it; none, said in a note, for
    /// one in tiles or one outside the document's project.</summary>
    private string? PicturePath(MaterialXElement file, string given)
    {
        if (given.Length == 0) return null;
        var path = ((file.Inherited("fileprefix") ?? "") + given).Replace('\\', Slash);
        if (path.Contains("<UDIM>", StringComparison.Ordinal) || path.Contains("<UVTILE>", StringComparison.Ordinal))
        {
            _notes.Add($"{given} is a picture in tiles, which are not read");
            return null;
        }
        if (path[0] == Slash || path.Contains(SchemeMark, StringComparison.Ordinal) || (path.Length >= DriveLength && path[DriveLength - 1] == DriveMark))
        {
            _notes.Add($"{given} is outside the project, and is not read");
            return null;
        }
        var folder = _folder.Replace('\\', Slash);
        var rootLength = RootLength(folder);
        var root = folder[..rootLength];
        if (root.EndsWith(DriveMark)) root += Slash;
        var parts = new List<string>(folder[rootLength..].Split(Slash, StringSplitOptions.RemoveEmptyEntries));
        foreach (var part in path.Split(Slash))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part != "..")
            {
                parts.Add(part);
                continue;
            }
            if (parts.Count == 0)
            {
                _notes.Add($"{given} is outside the project, and is not read");
                return null;
            }
            parts.RemoveAt(parts.Count - 1);
        }
        return root + string.Join(Slash, parts);
    }

    /// <summary>How much of a folder no path beside it can climb above: a scheme's <c>res://</c>, a drive's
    /// <c>C:/</c>, or the slashes a path from the top starts with.</summary>
    private static int RootLength(string folder)
    {
        var scheme = folder.IndexOf(SchemeMark, StringComparison.Ordinal);
        if (scheme >= 0) return scheme + SchemeMark.Length;
        if (folder.Length >= DriveLength && folder[DriveLength - 1] == DriveMark)
            return folder.Length > DriveLength && folder[DriveLength] == Slash ? DriveLength + 1 : DriveLength;
        var length = 0;
        while (length < folder.Length && folder[length] == Slash) length++;
        return length;
    }
}
