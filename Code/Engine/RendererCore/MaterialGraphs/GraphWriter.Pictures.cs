// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Graphics;

namespace Fluxion.MaterialGraphs;

/// <summary>The small pictures of nodes: each node is worked out once for a pixel, whichever cell it is in, and the cell takes what its own node gives.</summary>
public sealed partial class GraphWriter
{
    /// <summary>How many pictures there are in a sheet at most, and how many nodes may be worked out for them: what is more costs too much to compile while
    /// somebody waits for it.</summary>
    public const int MostPictures = 64, MostWorkedOut = 300;

    private const string PicturesShader = "node-pictures.fxs", TimeWord = "TIME", Place = "sheet_place", Shown = "sheet_shown";

    private static readonly string PicturesPart = GraphicsDevice.ReadShader(typeof(GraphWriter).Assembly, $"{typeof(GraphWriter).Namespace}.Shaders.{PicturesShader}");
    private static readonly HashSet<string> PicturesNames = [.. GraphTarget.NamesOf(PicturesPart), Shown];

    /// <summary>What the engine's words are on the flat thing that a small picture shows, as many parts of it as the word has. What is not here is nought.</summary>
    private static readonly Dictionary<string, string[]> OnTheSheet = new(StringComparer.Ordinal)
    {
        ["UV"] = [Place + ".x", Place + ".y"], ["BOX_UV"] = [Place + ".x", Place + ".y"], ["SCREEN_UV"] = [Place + ".x", Place + ".y"], ["VIEW_UV"] = [Place + ".x", Place + ".y"],
        ["REGION"] = ["0.0", "0.0", "1.0", "1.0"], ["COLOR"] = ["1.0", "1.0", "1.0", "1.0"], [TimeWord] = ["sheet_seconds"],
        ["WORLD_POSITION"] = [Place + ".x", $"1.0 - {Place}.y", "0.0"], ["CAMERA_POSITION"] = ["0.5", "0.5", "1.0"],
        ["WORLD_NORMAL"] = ["0.0", "0.0", "1.0"], ["NORMAL"] = ["0.0", "0.0", "1.0"], ["WORLD_TANGENT"] = ["1.0", "0.0", "0.0"], ["WORLD_BITANGENT"] = ["0.0", "-1.0", "0.0"],
        // A ground that goes away from who looks at it.
        ["DISTANCE"] = [$"10.0 - 8.0 * {Place}.y"], ["DEPTH"] = [$"0.1 / (10.0 - 8.0 * {Place}.y)"], ["SCREEN_PIXEL_SIZE"] = ["1.0 / 1920.0", "1.0 / 1080.0"],
    };

    /// <summary>Writes what draws the pictures of some nodes of a graph, those that have one; null where none has. A node that cannot be shown beside the
    /// others is left out.</summary>
    public static WrittenPictures? WritePictures(MaterialGraph graph, IEnumerable<GraphNode> nodes, WriteOptions? options = null)
    {
        var writer = new GraphWriter(graph, (options ?? new()) with { IsBeingEdited = true }, name => graph.Target.IsTaken(name) || PicturesNames.Contains(name)) { _isForPictures = true };
        return writer.WritePictures(nodes);
    }

    private bool _isForPictures;

    private WrittenPictures? WritePictures(IEnumerable<GraphNode> nodes)
    {
        _isEncoded = _target.IsEncoded(_graph.Materials.FirstOrDefault()?.Surface);
        var (shown, needed) = (new List<GraphNode>(), new HashSet<GraphNode>());
        foreach (var node in nodes)
            if (shown.Count < MostPictures && node.Kind is { IsEnd: false, Outputs.Count: > 0 } kind && (kind.HasPicture || _options.IsForFiles) && TakeWhatMakes(node, needed)) shown.Add(node);
        if (shown.Count == 0) return null;
        ShaderNames.Ask(needed.Select(static node => node.Element[GraphWords.Name] ?? node.Name));
        var stage = StageFor(_target.Shader.Stages.First(static stage => stage.Word == Fragment));
        var cells = new StringBuilder();
        for (var cell = 0; cell < shown.Count; cell++)
        {
            var wire = new GraphWire(shown[cell], shown[cell].Kind!.Outputs[0]);
            // Beside each other and not one in the other: compilers take only so many of those.
            cells.Append($"{Indent}if (abs(sheet_cell - {cell}.0) < 0.5) {{ {Shown} = {Seen(ResultOf(wire, null, stage), wire)}; }}\n");
        }
        return new()
        {
            Shader = PicturesText(stage, cells.ToString()), Nodes = [.. shown.Select(static node => node.Name)], Numbers = [.. _slots.Select(static slot => slot.Numbers)],
            Pictures = [.. _pictures.Select(picture => new ReadPicture(picture.Name, picture.File, picture.Reading == ColourReading && !_isEncoded))], Moves = stage.Lines.Exists(static line => HasWord(line.Text, TimeWord)),
        };
    }

    /// <summary>Adds a node and all it is made of to those that are worked out, or nothing where that would be too many.</summary>
    private static bool TakeWhatMakes(GraphNode node, HashSet<GraphNode> needed)
    {
        var (more, open) = (new HashSet<GraphNode>(), new Stack<GraphNode>([node]));
        while (open.TryPop(out var at))
        {
            if (at.Kind is null || needed.Contains(at) || !more.Add(at)) continue;
            if (needed.Count + more.Count > MostWorkedOut) return false;
            foreach (var input in at.Inputs)
                if (input.From is { } wire) open.Push(wire.Node);
            foreach (var its in at.Kind.Made?.Nodes ?? [])
                if (!its.IsEnd) open.Push(its);
        }
        needed.UnionWith(more);
        return true;
    }

    /// <summary>What a node gives as a colour for the eye: a number as a grey, a direction as normal maps have it.</summary>
    private string Seen(Got got, GraphWire wire)
    {
        string Colour(string words) => _isEncoded ? words : $"sheet_seen({words})";
        return wire.Type switch
        {
            GraphType.Colour => $"vec4({Colour(got.Words)}, 1.0)",
            GraphType.ColourAlpha when _options.IsForFiles => $"vec4({Colour($"{got.Words}.xyz")}, {got.Words}.w)",
            GraphType.ColourAlpha => $"sheet_open({Colour($"{got.Words}.xyz")}, {got.Words}.w, {Place})",
            GraphType.Vector2 => Way($"vec3({got.Words}, 0.0)"),
            GraphType.Vector3 => Way(got.Words),
            GraphType.Vector4 => Way($"{got.Words}.xyz"),
            _ => $"vec4(vec3({got.As(GraphType.Number)}), 1.0)",
        };
        string Way(string words) => wire.Node.Kind!.IsDirection && !_options.IsForFiles ? $"vec4({words} * 0.5 + 0.5, 1.0)" : $"vec4({words}, 1.0)";
    }

    private string PicturesText(Stage stage, string cells)
    {
        var text = new StringBuilder(PicturesPart);
        if (_slotNames.Count > 0)
        {
            text.Append($"\nuniform {WrittenPictures.NumbersBlock} : 1 {{\n");
            foreach (var slot in _slotNames) text.Append($"{Indent}vec4 {slot};\n");
            text.Append("}\n");
        }
        for (var slot = 0; slot < _pictures.Count; slot++) text.Append($"\ntexture2d {_pictures[slot].Name} : {slot};");
        foreach (var function in _functions) text.Append('\n').Append(function).Append('\n');
        text.Append($"\n{Fragment} {{\n");
        foreach (var word in _target.Shader.Words)
        {
            if (word.Use != ShaderWordUse.Reads || word.Stage is not (null or Fragment) || !stage.Lines.Exists(line => HasWord(line.Text, word.Name))) continue;
            var parts = OnTheSheet.GetValueOrDefault(word.Name, []);
            var count = char.IsAsciiDigit(word.Type[^1]) ? word.Type[^1] - '0' : 1;
            text.Append($"{Indent}{word.Type} {word.Name} = {word.Type}({string.Join(", ", Enumerable.Range(0, count).Select(part => part < parts.Length ? parts[part] : "0.0"))});\n");
        }
        foreach (var (words, _) in stage.Lines) text.Append(Indent).Append(words).Append('\n');
        return text.Append($"{Indent}vec4 {Shown} = vec4(0.0);\n").Append(cells).Append($"{Indent}target = {Shown};\n}}\n").ToString();
    }

    private static bool HasWord(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
            if ((at == 0 || !GraphTypes.PartOfName.Contains(text[at - 1])) && (at + word.Length == text.Length || !GraphTypes.PartOfName.Contains(text[at + word.Length]))) return true;
        return false;
    }
}
