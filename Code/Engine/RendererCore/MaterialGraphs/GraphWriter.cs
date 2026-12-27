// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Fluxion.Core.Graphics;

namespace Fluxion.MaterialGraphs;

/// <summary>
/// Makes a material of a graph. What its surface has as a number or a picture goes into the material's file as it would be written by hand, and no shader is
/// made for that. What is worked out is written as a shader of the target's kind: a line for each node that something hangs from, in the order that it is
/// needed.
/// <code>
/// fragment {
///     vec3 place = vec2(UV.x, 1.0 - UV.y);
///     vec3 picture = image_vec3(sample(picture_file, image_place(place)));    // Picture
///     float amount = fractal_3d(1.0, 3, 2.0, 0.5, WORLD_POSITION);            // Clouds in space
///     vec3 colour = mix_values_vec3(rust, picture, amount);                   // Mix
///     ALBEDO = open_colour(colour, 1.0);                                      // Surface
/// }
/// </code>
/// </summary>
public sealed partial class GraphWriter
{
    /// <summary>How deep functions that are made of nodes may be made of others.</summary>
    private const int DeepestFunctions = 16;
    /// <summary>How many of them one shader may have written out: a few that are each made of others twice are thousands.</summary>
    private const int MostFunctions = 4096;
    private const int LanesOfSlot = 4;
    /// <summary>What every API has room for in one block of uniforms.</summary>
    private const int MostSlotsOfPictures = 1000;
    private const string Lanes = "xyzw", Fragment = "fragment", SlotName = "typed", FileSuffix = "_file", Indent = "    ";

    /// <summary>A value as the shader has it.</summary>
    private readonly record struct Got(string Words, GraphType Type)
    {
        public string As(GraphType type) => GraphTypes.Made(Words, Type, type);
    }

    /// <summary>A node that is made of nodes, at one place where it is used.</summary>
    private sealed class Frame(GraphNode caller, Frame? outer)
    {
        public GraphNode Caller { get; } = caller;
        public Frame? Outer { get; } = outer;
        public int Depth { get; } = outer is null ? 1 : outer.Depth + 1;
    }

    /// <summary>One stage of the shader as it grows.</summary>
    /// <param name="middle">Where nodes are worked out once more for a pixel's neighbour: the stage of the pixel itself, in whose text they are.</param>
    private sealed class Stage(ShaderFileStage about, Stage? middle = null)
    {
        public ShaderFileStage About { get; } = about;
        public bool IsCorners => About.Word != Fragment;
        public Stage? Middle { get; } = middle;
        /// <summary>What says how much something changes from the pixel to the neighbour, and what the neighbour's names end with.</summary>
        public string Step { get; private init; } = "";
        public string Side { get; private init; } = "";
        public Stage Right => field ??= new(About, this) { Step = "ddx", Side = "_right" };
        public Stage Below => field ??= new(About, this) { Step = "ddy", Side = "_below" };
        /// <summary>The engine's words as they are in the neighbour.</summary>
        public Dictionary<string, string> Moved { get; } = new(StringComparer.Ordinal);
        public List<(string Text, GraphNode? Node)> Lines { get; } = middle?.Lines ?? [];
        /// <summary>What each node came to; each output of one that is made of nodes has a place of its own.</summary>
        public Dictionary<(Frame?, GraphNode, string Output), Got> Results { get; } = [];
        public Dictionary<(Frame?, GraphNode), Frame?> Frames { get; } = middle?.Frames ?? [];
        public Dictionary<GivenValue, string> Givens { get; } = [];
        public HashSet<string> Written { get; } = new(StringComparer.Ordinal);
        public float? Reach { get; set; }
    }

    private readonly MaterialGraph _graph;
    private readonly GraphTarget _target;
    private readonly WriteOptions _options;
    private readonly ShaderNames _shaderNames;
    private readonly List<string> _functions = [];
    private readonly List<GraphProblem> _problems = [];
    private readonly Dictionary<GraphValue, string> _names = [];
    private readonly List<GraphValue> _values = [];
    private readonly Dictionary<(Frame?, object), string> _numbers = [];
    private readonly List<(Vector4 Numbers, int Used)> _slots = [];
    private readonly List<string> _slotNames = [];
    private readonly List<(string Name, string Reading, string Hints, string? File)> _pictures = [];
    private readonly Dictionary<string, string> _pictureOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Stage> _stages = new(StringComparer.Ordinal);
    private Dictionary<GraphNode, bool>? _isReadAsNormal;
    private int _picturesLeftOut;
    private bool _isEncoded;

    private readonly Func<string, bool> _isTaken;

    /// <param name="isTaken">Whether the engine has something of a name in every such shader.</param>
    private GraphWriter(MaterialGraph graph, WriteOptions options, Func<string, bool> isTaken) => (_graph, _target, _options, _isTaken, _shaderNames) = (graph, graph.Target, options, isTaken, new(isTaken));

    /// <summary>One of the graph's materials as a shader and as what its file says. What is wrong with the graph costs what hangs from it.</summary>
    public static WrittenMaterial Write(MaterialGraph graph, GraphMaterial material, WriteOptions? options = null) => new GraphWriter(graph, options ?? new(), graph.Target.IsTaken).Write(material);

    // ---- The whole

    private WrittenMaterial Write(GraphMaterial material)
    {
        _isEncoded = _target.IsEncoded(material.Surface);
        foreach (var value in _graph.Values) _names.TryAdd(value, "");
        ShaderNames.Ask(_graph.Nodes.Select(static node => node.Element[GraphWords.Name] ?? node.Name));
        var says = new List<(string, JsonNode?)>();
        var plain = new Dictionary<string, PlainValue>(StringComparer.Ordinal);
        GraphNode?[] ends = [material.Surface, material.Displacement];
        // A material lays all its pictures alike, its shader's too. So where there is a shader, a picture that is laid in a way of its own is read there.
        var needsShader = ends.Any(end => end is not null && WritesOf(end, mayPlace: true).Any());
        foreach (var end in ends)
        {
            if (end?.Kind is not { IsEnd: true } kind) continue;
            foreach (var (key, value) in kind.Fixed) says.Add((key, value));
            var writes = WritesOf(end, mayPlace: !needsShader).ToList();
            foreach (var write in writes) Put(end, write);
            var said = writes.SelectMany(static write => write.Inputs).ToHashSet(StringComparer.Ordinal);
            foreach (var input in end.Inputs)
                if (!said.Contains(input.Name)) Say(end, input, says, plain, mayPlace: !needsShader);
            if (writes.Exists(static write => write.Word == OpacityWord)) says.Add((TransparencyKey, OpacityMode));
        }
        if (material.Itself is { } itself)
            foreach (var input in itself.Inputs)
                if (input.About.IsAttribute) Say(itself, input, says, plain, mayPlace: false);
        // What the material itself says counts over what its surface would have.
        var last = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (key, value) in says) last[key] = value;
        if (_picturesLeftOut > 0) Tell(GraphFault.TooManyPictures, null, null, (_pictures.Count + _picturesLeftOut).ToString(CultureInfo.InvariantCulture), _target.Shader.MostPictures.ToString(CultureInfo.InvariantCulture));
        var (text, nodes) = _stages.Count > 0 ? Text() : (null, []);
        return new()
        {
            Shader = text, NodeOfLine = nodes, Says = [.. last.Select(static said => (said.Key, said.Value))], Plain = plain, Surface = material.Surface, Problems = _problems,
            ShaderValues = text is null ? [] : Given(), Writes = _stages.Values.SelectMany(static stage => stage.Written).ToHashSet(StringComparer.Ordinal),
            Names = _names.Where(static name => name.Value.Length > 0).ToDictionary(),
        };
    }

    private const string OpacityWord = "ALPHA", TransparencyKey = "transparency", OpacityMode = "alpha";

    private void Tell(GraphFault fault, GraphNode? node, GraphInput? input, params string[] about) =>
        _problems.Add(new(fault, input?.Element?.Line ?? node?.Element.Line ?? 1, node, input?.Name, about, IsFault: fault is not GraphFault.UnknownSpace and not GraphFault.TooManyValues));

    /// <summary>What an end writes in the shader: what one of its inputs is worked out for, or has no place in a material's file.</summary>
    private IEnumerable<NodeWrite> WritesOf(GraphNode end, bool mayPlace)
    {
        foreach (var write in end.Kind!.Writes)
            if (IsNeeded(write) || write.Beside is { } other && end.Kind.Writes.Any(its => its.Word == other && IsNeeded(its))) yield return write;

        bool IsNeeded(NodeWrite write) =>
            StageOf(write.Word) is { } stage && (stage.IsNeeded || write.Inputs.Any(name => end.Input(name) is { } input && !HasPlace(end, input, mayPlace)));
    }

    /// <summary>Whether the material's file can say an input.</summary>
    private bool HasPlace(GraphNode end, GraphInput input, bool mayPlace)
    {
        if (input.IsUsual) return true;
        if (Plain(input, mayPlace, isStrict: true) is not { } plain) return false;
        // A kind without any key is one that the renderer has a table for.
        if (IsTabled(end)) return true;
        return plain.Picture is null ? input.About.Key is not null || IsAsUsual(input, plain) : input.About.PictureKey is not null && (input.About.Key is not null || plain.Value == Vector4.One);
    }

    private static bool IsAsUsual(GraphInput input, PlainValue plain)
    {
        var usual = input.About.UsualNumbers(input.Type);
        for (var lane = 0; lane < usual.Length; lane++)
            if (usual[lane] != plain.Value[lane]) return false;
        return true;
    }

    /// <summary>Whether the renderer knows by a table of its own what each input of an end is: such an end names no keys.</summary>
    private static bool IsTabled(GraphNode end) => !end.Kind!.Inputs.Any(static input => input.Key is not null || input.PictureKey is not null || input.IsAttribute);

    private ShaderFileStage? StageOf(string word)
    {
        foreach (var known in _target.Shader.Words)
            if (known.Name == word) return _target.Shader.Stages.FirstOrDefault(stage => known.Stage is null ? stage.IsNeeded : stage.Word == known.Stage);
        return word == "target" ? _target.Shader.Stages.FirstOrDefault(static stage => stage.Word == Fragment) : null;
    }

    /// <summary>What the material's file says of an input that the shader does not.</summary>
    private void Say(GraphNode end, GraphInput input, List<(string, JsonNode?)> says, Dictionary<string, PlainValue> plain, bool mayPlace)
    {
        var about = input.About;
        if (about.Choices.Count > 0)
        {
            if (input.Text is not { } word || about.Key is null) return;
            if (about.Choices.Contains(word)) says.Add((about.Key, word));
            else Tell(GraphFault.WrongValue, end, input, input.Name, word, string.Join(", ", about.Choices));
            return;
        }
        if (about.IsAttribute)
        {
            if (about.Key is not null && input.Text is not null) says.Add((about.Key, Json(NumbersOf(input), input.Type)));
            return;
        }
        // What it is where nobody says is told to a renderer's table alone: a material's file is so by itself.
        if (input.IsUsual && (about.Key is null && !IsTabled(end) || about.Given != GivenValue.None || input.Type.Count() == 0)) return;
        var value = Plain(input, mayPlace, isStrict: false);
        if (value is null)
        {
            if (input.Offered is not null)
            {
                _problems.Add(new(GraphFault.NotDrawn, input.Element!.Line, end, input.Name, [input.Name], IsFault: false));
                value = new() { Value = Wide(NumbersOf(input.Offered, input.Type)), IsSaid = true };
            }
            else
            {
                Tell(GraphFault.NotDrawn, end, input, input.Name);
                return;
            }
        }
        if (IsTabled(end))
        {
            plain[input.Name] = value;
            return;
        }
        if (about.Key is not null && (value.IsSaid || value.Picture is not null)) says.Add((about.Key, Json([value.Value.X, value.Value.Y, value.Value.Z, 1], input.Type is GraphType.Colour ? GraphType.ColourAlpha : input.Type)));
        if (value.Picture is not null && about.PictureKey is not null) says.Add((about.PictureKey, value.Picture));
        if (value.Picture is not null && about.Given == GivenValue.Normal && value.NormalScale != 1) says.Add((NormalScaleKey, value.NormalScale));
        if (value.Tiling is { } tiling) says.Add((ScaleKey, new JsonArray(tiling.X, tiling.Y)));
        if (value.Offset is { } offset) says.Add((OffsetKey, new JsonArray(offset.X, offset.Y)));
    }

    private const string NormalScaleKey = "normal_scale", ScaleKey = "uv_scale", OffsetKey = "uv_offset";

    private static JsonNode? Json(ReadOnlySpan<float> numbers, GraphType type)
    {
        if (type == GraphType.YesNo) return numbers[0] != 0;
        if (type.Count() == 1) return type == GraphType.Whole ? (int)numbers[0] : numbers[0];
        var list = new JsonArray();
        for (var index = 0; index < type.Count(); index++) list.Add((JsonNode?)numbers[index]);
        return list;
    }

    private static Vector4 Wide(ReadOnlySpan<float> numbers) => numbers.Length switch
    {
        0 => Vector4.One,
        1 => new(numbers[0]),
        2 => new(numbers[0], numbers[1], 0, 1),
        3 => new(numbers[0], numbers[1], numbers[2], 1),
        _ => new(numbers[0], numbers[1], numbers[2], numbers[3]),
    };

    // ---- What needs no shader

    /// <summary>What an input comes to where that is a number, a picture, a channel of one or a number times one; null for anything else.</summary>
    /// <param name="mayPlace">Whether a picture may be laid in a way of its own.</param>
    /// <param name="isStrict">Whether a picture has to be stored as the input reads it; else it is only told.</param>
    private PlainValue? Plain(GraphInput input, bool mayPlace, bool isStrict)
    {
        if (input.Offered is not null || input.Argument is not null) return null;
        if (input.From is not { } wire) return input.Type.Count() == 0 ? null : new() { Value = Wide(NumbersOf(input)), IsSaid = input.Text is not null };
        var got = PlainOf(wire, input, mayPlace, isStrict, 0);
        if (got is not { Picture: not null } || input.Type.IsColour() || input.About.Given is not GivenValue.None) return got;
        return got with { Channel = got.Channel ?? 0 };
    }

    private const int DeepestPlain = 32;

    private PlainValue? PlainOf(GraphWire wire, GraphInput asked, bool mayPlace, bool isStrict, int depth)
    {
        var (node, output) = (wire.Node, wire.Output);
        if (depth > DeepestPlain || node.Kind is not { } kind) return null;
        PlainValue? Of(string name)
        {
            if (node.Input(name) is not { } input || input.Offered is not null || input.Argument is not null) return null;
            if (input.From is { } from) return PlainOf(from, asked, mayPlace, isStrict, depth + 1);
            return input.Type.Count() == 0 ? null : new() { Value = Wide(NumbersOf(input)), IsSaid = true };
        }
        if (kind.Passes) return Of(node.Inputs[0].Name);
        switch (kind.Name)
        {
            case "image" or "tiledimage" or "gltf_image" or "gltf_colorimage":
                return PlainPicture(node, asked, mayPlace, isStrict);
            case "extract":
                return node.Input("index") is { From: null, Offered: null } index && Of("in") is { } whole ? ChannelOf(whole, (int)NumbersOf(index)[0]) : null;
            case "separate2" or "separate3" or "separate4":
                return Of("in") is { } parted ? ChannelOf(parted, Math.Max(0, Lanes.IndexOf(output.Lanes, StringComparison.Ordinal))) : null;
            case "multiply":
                if (Of("in1") is not { } first || Of("in2") is not { } second || first.Picture is not null && second.Picture is not null) return null;
                return (first.Picture is not null ? first : second) with { Value = first.Value * second.Value };
            case "normalmap":
                if (asked.About.Given != GivenValue.Normal || Of("in") is not { Picture: not null, Channel: null } map || map.Value != Vector4.One) return null;
                if (node.Input("scale") is not { From: null, Offered: null, Argument: null } scale) return null;
                foreach (var way in (ReadOnlySpan<string>)["normal", "tangent", "bitangent"])
                    if (node.Input(way) is { IsUsual: false }) return null;
                return map with { NormalScale = NumbersOf(scale)[0] };
        }
        return null;
    }

    private static PlainValue ChannelOf(PlainValue value, int index)
    {
        var lane = Math.Clamp(index, 0, LanesOfSlot - 1);
        // A channel of a channel is that channel.
        return value.Channel is not null ? value : value with { Value = new(value.Value[lane]), Channel = lane };
    }

    private PlainValue? PlainPicture(GraphNode node, GraphInput asked, bool mayPlace, bool isStrict)
    {
        if (node.Input("file") is not { Offered: null, Argument: null } file || node.Input("texcoord") is { IsUsual: false }) return null;
        var isColour = asked.Type.IsColour() && node.Type.IsColour();
        var space = SpaceOf(file, node);
        if (space is not null && ColourSpaces.IsEncoded(space) != isColour && (isColour || node.Type.IsColour()))
        {
            if (isStrict) return null;
            Tell(GraphFault.UnknownSpace, node, file, space);
        }
        var value = new PlainValue { IsSaid = true };
        foreach (var name in (ReadOnlySpan<string>)["uvtiling", "uvoffset", "uv_scale", "uv_offset", "realworldimagesize", "realworldtilesize", "factor"])
        {
            if (node.Input(name) is not { IsUsual: false } input) continue;
            if (input.From is not null || input.Offered is not null || input.Argument is not null || name.StartsWith("realworld", StringComparison.Ordinal)) return null;
            var numbers = NumbersOf(input);
            if (name == "factor") value = value with { Value = Wide(numbers) };
            else if (!mayPlace) return null;
            // A tiledimage takes its offset away from where it reads, counted from the foot; a renderer adds it, counted from the top.
            else if (name == "uvoffset") value = value with { Offset = new Vector2(-numbers[0], -numbers[1]) };
            else if (name == "uv_offset") value = value with { Offset = new Vector2(numbers[0], numbers[1]) };
            else value = value with { Tiling = new Vector2(numbers[0], numbers[1]) };
        }
        if (value.Offset is not null || value.Tiling is not null)
        {
            // All the pictures of a material lie alike: the first says how.
            var placed = (value.Tiling ?? Vector2.One, value.Offset ?? Vector2.Zero);
            if (_placed is null) _placed = placed;
            else if (_placed != placed) return null;
        }
        return Found(file, node) is { } picture ? value with { Picture = picture } : value;
    }

    private (Vector2 Tiling, Vector2 Offset)? _placed;

    // ---- Pictures

    /// <summary>What a picture says its numbers are stored as, itself or its node; null where neither says.</summary>
    private static string? SpaceOf(GraphInput file, GraphNode node) => file.Element?[GraphWords.Space] ?? node.Element[GraphWords.Space];

    private readonly Dictionary<GraphInput, string?> _found = [];

    /// <summary>What the material's file calls the picture that an input names; null for none.</summary>
    private string? Found(GraphInput file, GraphNode node) => _found.TryGetValue(file, out var known) ? known : _found[file] = Found(file.Element, file.Text, node, file);

    private string? Found(SceneText.MarkupElement? element, string? text, GraphNode? node, GraphInput? input)
    {
        var id = element?[GraphWords.Asset];
        if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(id)) return null;
        var path = "";
        if (!string.IsNullOrEmpty(text))
        {
            text = DocumentPaths.WithPrefix(element, text);
            path = DocumentPaths.Resolve(_options.Folder, text, out _) ?? "";
            if (path.Length == 0 && string.IsNullOrEmpty(id))
            {
                Tell(GraphFault.StrangePicture, node, input, text);
                return null;
            }
        }
        if (_options.Find(string.IsNullOrEmpty(id) ? null : id, path) is { } found) return found;
        Tell(GraphFault.LostPicture, node, input, string.IsNullOrEmpty(text) ? id! : text);
        return null;
    }

    /// <summary>The picture that a node reads, as the shader calls it; null where it has no more room.</summary>
    private string? PictureOf(GraphInput file, GraphNode node, Frame? frame)
    {
        var (from, at) = (file, frame);
        // Of a function made of nodes: whatever its caller gave it.
        while (from.Argument is { } argument && at is not null)
        {
            if (at.Caller.Input(argument) is not { } given) break;
            (from, at) = (given, at.Outer);
        }
        if (from.Offered is { } offered) return ValueName(offered, ReadingOf(node, SpaceOf(file, node) ?? offered.Element[GraphWords.Space]));
        var reading = ReadingOf(node, SpaceOf(from, node));
        var picture = Found(from, node);
        // While the graph is changed each node keeps a picture of its own, so that another one is chosen without compiling anything.
        var key = _options.IsBeingEdited || picture is null ? $"{at?.Depth}/{node.Name}/{RuntimeId(frame)}" : $"{reading}/{picture}";
        if (_pictureOf.TryGetValue(key, out var known)) return known;
        if (_pictures.Count == _target.Shader.MostPictures)
        {
            _picturesLeftOut++;
            return null;
        }
        var name = _shaderNames.Take(node.Name + FileSuffix);
        _pictures.Add((name, reading, $"[[{reading}, black, hidden]]", picture));
        return _pictureOf[key] = name;
    }

    private readonly Dictionary<Frame, int> _frameNumbers = [];
    private int RuntimeId(Frame? frame) => frame is null ? 0 : _frameNumbers.TryGetValue(frame, out var number) ? number : _frameNumbers[frame] = _frameNumbers.Count + 1;

    /// <summary>What a node's picture is read as: a map of normals where nothing else reads it, colours where it gives colours and does not say that they
    /// are stored as light, and else numbers.</summary>
    private string ReadingOf(GraphNode node, string? space)
    {
        if (space is not null && !ColourSpaces.IsKnown(space)) Tell(GraphFault.UnknownSpace, node, null, space);
        if (IsReadAsNormal(node)) return "normal";
        return node.Type.IsColour() && (space is null || ColourSpaces.IsEncoded(space)) ? ColourReading : "numbers";
    }

    private const string ColourReading = "colour";

    private bool IsReadAsNormal(GraphNode node)
    {
        if (_isReadAsNormal is null)
        {
            _isReadAsNormal = [];
            foreach (var other in _graph.Everywhere)
                foreach (var input in other.Inputs)
                    if (input.From is { } wire) _isReadAsNormal[wire.Node] = input.About.Reading == ShaderPictureReading.Normal && _isReadAsNormal.GetValueOrDefault(wire.Node, true);
        }
        return _isReadAsNormal.GetValueOrDefault(node);
    }

    // ---- Numbers

    private float[] NumbersOf(GraphInput input) => input.Text is { } text && input.About.Choices.Count == 0
        ? Coloured(GraphTypes.Numbers(text, input.Type) ?? input.About.UsualNumbers(input.Type), input.Type, input.Element)
        : Coloured(input.About.UsualNumbers(input.Type), input.Type, null);

    private float[] NumbersOf(GraphValue value, GraphType type)
    {
        var own = Coloured(GraphTypes.Numbers(value.Text, value.Type) ?? new float[value.Type.Count()], value.Type, value.Element);
        if (own.Length == type.Count()) return own;
        var numbers = new float[type.Count()];
        for (var lane = 0; lane < numbers.Length; lane++) numbers[lane] = own.Length == 0 ? 0 : own[own.Length == 1 ? 0 : Math.Min(lane, own.Length - 1)];
        return numbers;
    }

    /// <summary>A colour as the target's shaders have it: linear light, or as an eye sees it.</summary>
    private float[] Coloured(float[] numbers, GraphType type, SceneText.MarkupElement? element)
    {
        if (!type.IsColour()) return numbers;
        var space = ColourSpaces.Of(element);
        if (!ColourSpaces.IsKnown(space) && _unknownSpaces.Add(space)) _problems.Add(new(GraphFault.UnknownSpace, element!.Line, null, null, [space], IsFault: false));
        var linear = ColourSpaces.ToLinear(new(numbers[0], numbers[1], numbers[2]), space);
        if (_isEncoded) linear = new(Color.Encode(linear.X), Color.Encode(linear.Y), Color.Encode(linear.Z));
        (numbers[0], numbers[1], numbers[2]) = (linear.X, linear.Y, linear.Z);
        return numbers;
    }

    private readonly HashSet<string> _unknownSpaces = new(StringComparer.Ordinal);

    /// <summary>A number of an input as the shader has it: written, or given while somebody changes the graph.</summary>
    private Got Number(GraphInput input, Frame? frame)
    {
        // One of some words is the word's place among them: a node's function takes it as a whole number.
        if (input.About.Choices is { Count: > 0 } choices)
        {
            var chosen = input.Text is { } word ? choices.TakeWhile(other => other != word).Count() : -1;
            if (chosen == choices.Count) chosen = -1;
            return new((chosen < 0 ? (int)input.About.Usual[0] : chosen).ToString(CultureInfo.InvariantCulture), GraphType.Whole);
        }
        var numbers = NumbersOf(input);
        var type = input.Type;
        return !_options.IsBeingEdited || input.About.IsAttribute ? new(GraphTypes.Literal(numbers, type), type) : Given(numbers, type, (frame, input));
    }

    /// <summary>Numbers that the shader is given, and does not have in its text: another one compiles nothing. Those that say how something is worked out
    /// are written there all the same.</summary>
    /// <param name="of">What they are the numbers of.</param>
    private Got Given(float[] numbers, GraphType type, (Frame?, object) of)
    {
        if (type is GraphType.Whole or GraphType.YesNo || type.Count() == 0) return new(GraphTypes.Literal(numbers, type), type);
        if (_numbers.TryGetValue(of, out var known)) return new(known, type);
        var slot = _slots.FindIndex(slot => LanesOfSlot - slot.Used >= numbers.Length);
        if (slot < 0)
        {
            if (_values.Count + _slots.Count >= (_isForPictures ? MostSlotsOfPictures : _target.Shader.MostValues)) return new(GraphTypes.Literal(numbers, type), type);
            slot = _slots.Count;
            _slots.Add(default);
            _slotNames.Add(_shaderNames.Take($"{SlotName}_{slot}"));
        }
        var (kept, used) = _slots[slot];
        for (var lane = 0; lane < numbers.Length; lane++) kept[used + lane] = numbers[lane];
        _slots[slot] = (kept, used + numbers.Length);
        var words = numbers.Length == LanesOfSlot ? _slotNames[slot] : $"{_slotNames[slot]}.{Lanes.AsSpan(used, numbers.Length)}";
        _numbers.Add(of, words);
        return new(words, type);
    }

    /// <summary>What an offered value is called in the shader, which has it from then on; null where it has no more room.</summary>
    private string? ValueName(GraphValue value, string? reading)
    {
        if (_names.GetValueOrDefault(value) is { Length: > 0 } known) return known;
        if (value.Type == GraphType.Picture)
        {
            if (_pictures.Count == _target.Shader.MostPictures)
            {
                _picturesLeftOut++;
                return null;
            }
            var picture = _shaderNames.Take(value.Name);
            _pictures.Add((picture, reading ?? ColourReading, $"[[{string.Join(", ", (string[])[reading ?? ColourReading, "black", .. HintsOf(value)])}]]", Found(value.Element, value.Text, null, null)));
            return _names[value] = picture;
        }
        if (_values.Count + _slots.Count >= _target.Shader.MostValues)
        {
            Tell(GraphFault.TooManyValues, null, null, _graph.Values.Count.ToString(CultureInfo.InvariantCulture), _target.Shader.MostValues.ToString(CultureInfo.InvariantCulture));
            return null;
        }
        _values.Add(value);
        return _names[value] = _shaderNames.Take(value.Name);
    }

    private static IEnumerable<string> HintsOf(GraphValue value)
    {
        string? Said(string word) => value.Element[word] is { Length: > 0 } said ? said.Replace('"', '\'').ReplaceLineEndings(" ").Replace('\\', '/') : null;
        if (Said(GraphWords.Title) is { } title) yield return $"name(\"{title}\")";
        if (Said(GraphWords.Folder) is { } folder) yield return $"group(\"{folder}\")";
        if (Said(GraphWords.Doc) is { } doc) yield return $"help(\"{doc}\")";
        if (value.Type.IsColour()) yield return "colour";
        if (value.Type == GraphType.YesNo) yield return "toggle";
        var hints = MaterialGraph.HintsOf(value.Element);
        if (value.Type is GraphType.Picture or GraphType.YesNo) yield break;
        if (hints.Get<Core.Scripting.RangeAttribute>() is { } range) yield return range.Step > 0 ? $"range({Plain(range.Minimum)}, {Plain(range.Maximum)}, {Plain(range.Step)})" : $"range({Plain(range.Minimum)}, {Plain(range.Maximum)})";
        else if (hints.Get<Core.Scripting.UsualAttribute>() is { } usual) yield return $"usual({Plain(usual.Minimum)}, {Plain(usual.Maximum)})";

        static string Plain(double number) => number.ToString("0.######", CultureInfo.InvariantCulture);
    }

    // ---- What is worked out

    private Stage StageFor(ShaderFileStage about)
    {
        if (!_stages.TryGetValue(about.Word, out var stage)) _stages.Add(about.Word, stage = new(about));
        return stage;
    }

    /// <summary>Writes what an end gives the engine.</summary>
    private void Put(GraphNode end, NodeWrite write)
    {
        var stage = StageFor(StageOf(write.Word)!);
        var arguments = Arguments(end, write.Arguments, null, stage);
        var function = end.Kind!.Source!.Take(write.Function, write.Gives, _shaderNames.Taken, _isTaken, _functions);
        stage.Lines.Add(($"{write.Word} = {function}({arguments});", end));
        stage.Written.Add(write.Word);
        if (!stage.About.NeedsReach) return;
        var reach = end.Input("reach") is { } said ? MathF.Max(NumbersOf(said)[0], 0) : 0;
        stage.Reach = MathF.Max(stage.Reach ?? 0, reach);
    }

    private string Arguments(GraphNode node, IReadOnlyList<NodeArgument> wanted, Frame? frame, Stage stage)
    {
        var words = new string[wanted.Count];
        for (var index = 0; index < words.Length; index++)
            words[index] = wanted[index] switch
            {
                NodeArgument.OfInput input => ValueOf(node.Input(input.Input)!, frame, stage).Words,
                NodeArgument.OfWord word => Word(word.Word, node, stage),
                NodeArgument.OfNext next => Next(node.Input(next.Input)!, frame, stage),
                NodeArgument.OfPlace place => Given(place.Given, stage).Words,
                NodeArgument.OfPicture picture => Texel(picture, node, frame, stage),
                _ => throw new InvalidOperationException(),
            };
        return string.Join(", ", words);
    }

    private string Word(string word, GraphNode node, Stage stage)
    {
        foreach (var known in _target.Shader.Words)
        {
            if (known.Name != word) continue;
            if (known.Stage is null || known.Stage == stage.About.Word) return There(word, word, known.Type, stage);
            Tell(GraphFault.NotForCorners, node, null, node.Name);
            return $"{known.Type}(0.0)";
        }
        return word;
    }

    /// <summary>A number in the pixel to the right and in the one below. A graphics card tells the difference between two pixels only once for each two by two of
    /// them, and a glint on a slope made of those has steps: so what the number is made of is worked out there, too.</summary>
    private string Next(GraphInput input, Frame? frame, Stage stage)
    {
        var here = ValueOf(input, frame, stage).Words;
        // A slope of a slope would be nine times the nodes.
        return stage.Middle is null ? $"vec2({ValueOf(input, frame, stage.Right).Words}, {ValueOf(input, frame, stage.Below).Words})" : $"vec2({here} + ddx({here}), {here} + ddy({here}))";
    }

    /// <summary>A word of the engine's as it is in the pixel that a stage is for.</summary>
    private string There(string words, string name, string type, Stage stage)
    {
        if (stage.Middle is null || type is not ("float" or "vec2" or "vec3" or "vec4") || _target.InPixels.GetValueOrDefault(GivenValue.Time) == words) return words;
        if (stage.Moved.TryGetValue(words, out var known)) return known;
        var there = _shaderNames.Take(name.ToLowerInvariant() + stage.Side);
        stage.Lines.Add(($"{type} {there} = {words} + {stage.Step}({words});", null));
        stage.Moved.Add(words, there);
        return there;
    }

    private string Texel(NodeArgument.OfPicture picture, GraphNode node, Frame? frame, Stage stage)
    {
        var name = picture.IsEngines ? picture.Picture : PictureOf(node.Input(picture.Picture)!, node, frame);
        if (name is null) return "vec4(0.0, 0.0, 0.0, 1.0)";
        string place;
        if (picture.Place is null) place = Given(GivenValue.Place, stage).Words;
        else
        {
            var arguments = Arguments(node, picture.PlaceArguments, frame, stage);
            place = $"{node.Kind!.For(node.Type).Source!.Take(picture.Place, GraphType.Vector2, _shaderNames.Taken, _isTaken, _functions)}({arguments})";
        }
        if (picture.IsEngines && _isForPictures) return $"sheet_stand_in({place})";
        // A corner has no size on the screen to choose a small copy by.
        return stage.IsCorners ? $"sample_level({name}, {place}, 0.0)" : $"sample({name}, {place})";
    }

    /// <summary>What an input takes from where it is drawn.</summary>
    private Got Given(GivenValue given, Stage stage)
    {
        var type = given switch { GivenValue.Place => GraphType.Vector2, GivenValue.Time => GraphType.Number, _ => GraphType.Vector3 };
        if (stage.Givens.TryGetValue(given, out var known)) return new(known, type);
        if (!(stage.IsCorners ? _target.InCorners : _target.InPixels).TryGetValue(given, out var words)) return new(GraphTypes.Literal(new float[type.Count()], type), type);
        if (stage.Middle is { } middle) return new(There(Given(given, middle).Words, given.ToString(), type.InShader(), stage), type);
        if (words.AsSpan().ContainsAny('(', ' '))
        {
            var name = _shaderNames.Take(given.ToString().ToLowerInvariant());
            stage.Lines.Add(($"{type.InShader()} {name} = {words};", null));
            words = name;
        }
        stage.Givens.Add(given, words);
        return new(words, type);
    }

    private Got ValueOf(GraphInput input, Frame? frame, Stage stage)
    {
        var type = input.Type;
        if (input.From is { } wire)
        {
            if (wire.Node.Kind is null) return new(GraphTypes.Literal(new float[type.Count()], type), type);
            return new(ResultOf(wire, frame, stage).As(type), type);
        }
        if (input.Argument is { } argument && frame is not null)
        {
            if (frame.Caller.Input(argument) is { } given) return new(ValueOf(given, frame.Outer, stage).As(type), type);
            return new(GraphTypes.Literal(new float[type.Count()], type), type);
        }
        if (input.Offered is { Given: not GivenValue.None } placed) return new(Given(placed.Given, stage).As(type), type);
        if (input.Offered is { Type: not GraphType.Picture } own && _isForPictures) return new(Given(NumbersOf(own, own.Type), own.Type, (null, own)).As(type), type);
        if (input.Offered is { } offered)
            return ValueName(offered, null) is { } name ? new(new Got(name, offered.Type == GraphType.YesNo ? GraphType.Whole : offered.Type).As(type), type) : new(GraphTypes.Literal(NumbersOf(offered, type), type), type);
        if (input.Text is null && input.About.Given != GivenValue.None && type.Count() > 0) return new(Given(input.About.Given, stage).As(type), type);
        return Number(input, frame);
    }

    /// <summary>What an output of a node is, worked out where it was not yet: before it what it hangs from, in whatever functions that is, as a chain of nodes may be
    /// longer than calls can be deep.</summary>
    private Got ResultOf(GraphWire wanted, Frame? frame, Stage stage)
    {
        var key = KeyOf(wanted, frame);
        if (!stage.Results.ContainsKey(key))
        {
            var open = new Stack<(GraphWire Wire, Frame? Frame, int Next)>();
            open.Push((wanted, frame, 0));
            while (open.TryPop(out var at))
            {
                var (wire, its, next) = at;
                if (stage.Results.ContainsKey(KeyOf(wire, its))) continue;
                var function = wire.Node.Kind!.Made;
                var given = function?.End!.Input(wire.Output.Name);
                var inner = function is null ? its : FrameOf(wire.Node, its, stage);
                (GraphWire Wire, Frame? Frame)? before = null;
                for (; before is null && next < (function is null ? wire.Node.Inputs.Count : 1); next++)
                    if (SourceOf(function is null ? wire.Node.Inputs[next] : given, inner) is { } source && !stage.Results.ContainsKey(KeyOf(source.Wire, source.Frame))) before = source;
                if (before is { } first)
                {
                    open.Push((wire, its, next));
                    open.Push((first.Wire, first.Frame, 0));
                }
                else if (function is null) stage.Results.Add(KeyOf(wire, its), Worked(wire.Node, its, stage));
                else stage.Results.Add(KeyOf(wire, its), given is null || inner is null ? new(GraphTypes.Literal(new float[wire.Type.Count()], wire.Type), wire.Type) : new(ValueOf(given, inner, stage).As(wire.Type), wire.Type));
            }
        }
        var got = stage.Results[key];
        return wanted.Output.Lanes.Length == 0 ? got : new($"{got.Words}.{wanted.Output.Lanes}", GraphType.Number);
    }

    private static (Frame?, GraphNode, string) KeyOf(GraphWire wire, Frame? frame) => (frame, wire.Node, wire.Node.Kind!.Made is null ? "" : wire.Output.Name);

    /// <summary>What is joined to an input, and in which function: what one is given may come from far outside of it.</summary>
    private static (GraphWire Wire, Frame? Frame)? SourceOf(GraphInput? input, Frame? frame)
    {
        while (input is not null)
        {
            if (input.From is { } wire) return wire.Node.Kind is null ? null : (wire, frame);
            if (input.Argument is not { } argument || frame is null) break;
            (input, frame) = (frame.Caller.Input(argument), frame.Outer);
        }
        return null;
    }

    /// <summary>Where the nodes are written out that a node is made of; null where that would be too many, which is told.</summary>
    private Frame? FrameOf(GraphNode node, Frame? outer, Stage stage)
    {
        if (stage.Frames.TryGetValue((outer, node), out var inner)) return inner;
        if ((outer?.Depth ?? 0) < DeepestFunctions && stage.Frames.Count < MostFunctions) inner = new(node, outer);
        else if (!_hasTooManyFunctions)
        {
            _hasTooManyFunctions = true;
            Tell(GraphFault.TooManyFunctions, node, null, node.Kind?.Made?.Title ?? node.Element.Name);
        }
        stage.Frames.Add((outer, node), inner);
        return inner;
    }

    private bool _hasTooManyFunctions;

    private Got Worked(GraphNode node, Frame? frame, Stage stage)
    {
        var kind = node.Kind!.For(node.Type);
        var type = kind.Gives == GraphType.None ? node.Type : kind.Gives;
        if (kind.IsEnd || stage.IsCorners && kind.IsForPixels)
        {
            if (!kind.IsEnd) Tell(GraphFault.NotForCorners, node, null, node.Name);
            return new(GraphTypes.Literal(new float[type.Count()], type), type);
        }
        if (kind.Passes) return new(ValueOf(node.Inputs[0], frame, stage).As(node.Type), node.Type);
        var arguments = Arguments(node, kind.Arguments, frame, stage);
        // What does not change from one pixel to the next is worked out once.
        if (stage.Middle is { } middle && middle.Results.TryGetValue((frame, node, ""), out var same) && arguments == Arguments(node, kind.Arguments, frame, middle)) return same;
        var function = kind.Source!.Take(kind.Function, node.Type, _shaderNames.Taken, _isTaken, _functions);
        var name = _shaderNames.Take((node.Element[GraphWords.Name] ?? node.Name) + stage.Side);
        stage.Lines.Add(($"{type.InShader()} {name} = {function}({arguments});", node));
        // A colour with another type of three numbers is the same to a shader, and to a wire it is what the node says.
        return new(name, kind.Gives == GraphType.None || node.Type.Count() == type.Count() ? node.Type : type);
    }

    // ---- The text

    private (string Text, IReadOnlyList<GraphNode?> Nodes) Text()
    {
        var (text, nodes) = (new StringBuilder(), new List<GraphNode?>());
        void Line(string words, GraphNode? node = null)
        {
            foreach (var line in words.Split('\n'))
            {
                text.Append(line).Append('\n');
                nodes.Add(node);
            }
        }
        // They stand in the order that a person gave them, and not in the one they are met in.
        var order = _graph.Values.Select(static (value, place) => (value, place)).ToDictionary(static each => each.value, static each => each.place);
        _values.Sort((one, other) => order.GetValueOrDefault(one).CompareTo(order.GetValueOrDefault(other)));
        Line($"// Made of {_options.Name}. Change the graph and not this text: the graph's next change makes it anew.");
        if (_values.Count + _slots.Count > 0)
        {
            Line("");
            Line("uniform Values {");
            foreach (var value in _values)
            {
                var hints = string.Join(", ", HintsOf(value));
                var type = value.Type == GraphType.YesNo ? GraphType.Whole : value.Type;
                // While the graph is changed the values are given and not written, as the numbers are.
                var numbers = _options.IsBeingEdited ? new float[value.Type.Count()] : NumbersOf(value, value.Type);
                Line($"{Indent}{(hints.Length > 0 ? $"[[{hints}]] " : "")}{type.InShader()} {_names[value]} = {GraphTypes.Literal(numbers, type)};");
            }
            foreach (var slot in _slotNames) Line($"{Indent}[[hidden]] vec4 {slot} = vec4(0.0);");
            Line("}");
        }
        if (_pictures.Count > 0) Line("");
        foreach (var (name, _, hints, _) in _pictures) Line($"{hints} texture2d {name};");
        foreach (var function in _functions)
        {
            Line("");
            Line(function);
        }
        foreach (var about in _target.Shader.Stages)
        {
            if (!_stages.TryGetValue(about.Word, out var stage)) continue;
            Line("");
            if (stage.Reach is { } reach) Line($"[[reach({GraphTypes.Literal([reach], GraphType.Number)})]]");
            Line($"{about.Word} {{");
            foreach (var (words, node) in stage.Lines) Line(node?.Kind?.Hints.Get<System.ComponentModel.DisplayNameAttribute>() is { } title ? $"{Indent}{words}    // {title.DisplayName}" : Indent + words, node);
            Line("}");
        }
        return (text.ToString(), nodes);
    }

    /// <summary>What the shader's values and pictures are given.</summary>
    private List<(string, JsonNode?)> Given()
    {
        var given = new List<(string, JsonNode?)>();
        if (_options.IsBeingEdited)
        {
            foreach (var value in _values) given.Add((_names[value], Json(NumbersOf(value, value.Type), value.Type)));
            for (var slot = 0; slot < _slots.Count; slot++) given.Add((_slotNames[slot], Json([_slots[slot].Numbers.X, _slots[slot].Numbers.Y, _slots[slot].Numbers.Z, _slots[slot].Numbers.W], GraphType.Vector4)));
        }
        foreach (var (name, _, _, file) in _pictures)
            if (file is not null) given.Add((name, file));
        return given;
    }
}
