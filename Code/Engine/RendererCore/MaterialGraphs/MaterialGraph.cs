// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Graphics;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>The words that a document has for what a graph is made of. Those that begin with <c>fluxion</c> are ours: MaterialX leaves room for them, and other
/// programs pass over them.</summary>
public static class GraphWords
{
    public const string Document = "materialx", Graph = "nodegraph", Definition = "nodedef", Input = "input", Output = "output", Material = "surfacematerial", Box = "backdrop";
    public const string Name = "name", Type = "type", Value = "value", FromNode = "nodename", FromGraph = "nodegraph", FromOutput = "output", FromValue = "interfacename";
    public const string Across = "xpos", Down = "ypos", Doc = "doc", Space = "colorspace", Prefix = "fileprefix", DefinedBy = "nodedef", Defines = "node";
    public const string Title = "uiname", Folder = "uifolder", Least = "uimin", Most = "uimax", UsualLeast = "uisoftmin", UsualMost = "uisoftmax", Step = "uistep";
    /// <summary>On what a function takes: where it has it from while nobody gives it anything, <c>UV0</c>.</summary>
    public const string UsualPlace = "defaultgeomprop";
    /// <summary>On what a function is: the group of nodes that it is found in.</summary>
    public const string Group = "nodegroup";
    /// <summary>On a picture's input: its id, which stays when the file is moved.</summary>
    public const string Asset = "fluxion_asset";
    /// <summary>A node that is a function of a shader file of the project's: the file's id and, where the file has several, the function's name.</summary>
    public const string OwnNode = "fluxion_code", OwnFile = "fluxion_file", OwnFunction = "fluxion_function";
    /// <summary>What stands before the name of what an end's kind keeps beside its inputs.</summary>
    public const string OwnAttribute = "fluxion_";
    public const string SurfaceInput = "surfaceshader", DisplacementInput = "displacementshader";
    /// <summary>What a picture's own colours are in where nobody says otherwise.</summary>
    public const string Version = "1.39";
}

/// <summary>An output that a wire comes from.</summary>
public readonly record struct GraphWire(GraphNode Node, NodeOutput Output)
{
    public GraphType Type => Output.TypeIn(Node.Type);
}

/// <summary>An input of a node, as the document has it.</summary>
public sealed class GraphInput
{
    internal GraphInput(NodeInput about, GraphType type, MarkupElement? element) => (About, Type, Element) = (about, type, element);

    public NodeInput About { get; }
    public string Name => About.Name;
    public GraphType Type { get; }
    /// <summary>What says it in the document; null while nobody did.</summary>
    public MarkupElement? Element { get; }
    private GraphWire _wire;
    private bool _isMisfit;

    /// <summary>What is joined to it.</summary>
    public GraphWire? From => _wire.Node is null || _isMisfit ? null : _wire;
    /// <summary>What a wire brings that it cannot take, or that would lead back into itself: it counts as nothing.</summary>
    public GraphWire? Misfit => _isMisfit ? _wire : null;

    internal void Join(GraphWire wire, bool fits) => (_wire, _isMisfit) = (wire, !fits);
    /// <summary>The offered value that it takes.</summary>
    public GraphValue? Offered { get; internal set; }
    /// <summary>In a function that is made of nodes: the input of the function that it takes.</summary>
    internal string? Argument { get; set; }
    /// <summary>Whether it is joined through an input of its graph.</summary>
    internal bool IsThroughGraph { get; set; }
    /// <summary>What is written there; null while it is as usual.</summary>
    public string? Text { get; internal set; }

    /// <summary>The numbers it has while nothing is joined to it, a colour as light; as usual where it says none.</summary>
    public float[] Numbers => Text is { } text && About.Choices.Count == 0 && GraphTypes.Numbers(text, Type) is { } numbers ? ColourSpaces.ToLinear(numbers, Type, Element) : About.UsualNumbers(Type);

    /// <summary>Whether nobody said anything of it.</summary>
    public bool IsUsual => Text is null && From is null && Offered is null && Argument is null;
}

/// <summary>A node of a graph.</summary>
public sealed class GraphNode
{
    internal GraphNode(string name, MarkupElement element, MarkupElement? graph) => (Name, Element, Graph) = (name, element, graph);

    /// <summary>What it is called on the sheet: its name, and that of the graph it is in before a stroke where another has the same.</summary>
    public string Name { get; }
    public MarkupElement Element { get; }
    /// <summary>The <c>nodegraph</c> that holds it; null for one that stands in the document itself.</summary>
    public MarkupElement? Graph { get; }
    /// <summary>What it is; null where nobody knows.</summary>
    public NodeKind? Kind { get; internal set; }
    /// <summary>What it is made for: a mix of colours, or of numbers.</summary>
    public GraphType Type { get; internal set; }
    public IReadOnlyList<GraphInput> Inputs { get; internal set; } = [];
    /// <summary>Where it stands, in the document's own measure; null where the document does not say.</summary>
    public float? Across { get; internal init; }
    public float? Down { get; internal init; }
    public bool IsEnd => Kind?.IsEnd == true;

    public GraphInput? Input(string name)
    {
        foreach (var input in Inputs)
            if (input.Name == name) return input;
        return null;
    }

    public override string ToString() => $"{Name} ({Element.Name})";
}

/// <summary>A value that a graph offers to the materials that go on from it.</summary>
public sealed record GraphValue(string Name, GraphType Type, MarkupElement Element)
{
    /// <summary>What it is called where people see it.</summary>
    public string Title => Element[GraphWords.Title] is { Length: > 0 } title ? title : Name;
    /// <summary>What it is where a material says nothing.</summary>
    public string Text => Element[GraphWords.Value] ?? "";
    /// <summary>The numbers of that, a colour as light.</summary>
    public float[] Numbers => GraphTypes.Numbers(Text, Type) is { } numbers ? ColourSpaces.ToLinear(numbers, Type, Element) : new float[Type.Count()];
    /// <summary>Of what a function takes: what it has from where it is drawn, while nobody gives it anything.</summary>
    public GivenValue Given { get; internal init; }
}

/// <summary>A box that nodes stand in, with a title.</summary>
public sealed record GraphBox(string Name, string Title, float Across, float Down, float Width, float Height, string? Colour, MarkupElement Element);

/// <summary>A material of a document: what its surface is, and what moves its corners.</summary>
/// <param name="Element">Null for a surface that no material names.</param>
/// <param name="Itself">The material as a node, for what it keeps beside its surface.</param>
public sealed record GraphMaterial(string Name, MarkupElement? Element, GraphNode? Itself, GraphNode? Surface, GraphNode? Displacement);

/// <summary>
/// A MaterialX document, or one of our own of the same words, read as a sheet of nodes. It never changes: <see cref="GraphEdit"/> gives another. What is wrong
/// with it costs what hangs from it, is said in <see cref="Problems"/>, and never throws.
/// <para>All nodes that stand in the document or in its graphs are on one sheet, and a wire that leaves a graph is one wire. A graph that is a function
/// (<see cref="GraphFunction"/>) is a node of its own kind there, and has a sheet of its own: read with its name, the graph shows that one.</para>
/// </summary>
public sealed class MaterialGraph
{
    private readonly GraphSheet _sheet = new();
    private readonly List<GraphFunction> _functions = [];
    private readonly List<GraphMaterial> _materials = [];
    private readonly List<GraphProblem> _problems = [];
    /// <summary>The nodes that stand in the document itself, and those of each graph, by the names that they have there.</summary>
    private readonly Dictionary<string, GraphNode> _root = new(StringComparer.Ordinal);
    private readonly Dictionary<MarkupElement, Dictionary<string, GraphNode>> _inGraphs = [];
    private readonly Dictionary<string, MarkupElement> _graphs = new(StringComparer.Ordinal);
    private readonly Dictionary<(MarkupElement Graph, string Name), GraphValue> _valueOf = [];
    private readonly Dictionary<string, NodeKind> _ownKinds = new(StringComparer.Ordinal);
    private readonly NodeLibrary _library;
    private readonly OwnNodes? _own;

    private MaterialGraph(MarkupText text, GraphTarget target, NodeLibrary library, OwnNodes? own, string? inside)
    {
        (Text, Target, _library, _own) = (text, target, library, own);
        Root = text.Root;
        ReadFunctions();
        CutEndless();
        ReadSheet();
        CutCircles();
        FindMaterials();
        Inside = inside is null ? null : _functions.Find(function => function.Name == inside);
    }

    /// <param name="own">The project's own nodes; null where there is no project.</param>
    /// <param name="library">The nodes that there are; null for those that every project has.</param>
    /// <param name="inside">The name of the function whose sheet is wanted; the document's own for null, or where no function has the name.</param>
    public static MaterialGraph Read(MarkupText text, GraphTarget target, OwnNodes? own = null, NodeLibrary? library = null, string? inside = null) => new(text, target, library ?? NodeLibrary.Shared, own, inside);

    /// <summary>Another text read just as this one was.</summary>
    internal MaterialGraph Read(MarkupText text) => new(text, Target, _library, _own, null);

    public MarkupText Text { get; }
    public GraphTarget Target { get; }
    /// <summary>The document's element: the nodes hold theirs, which are of it.</summary>
    public MarkupElement Root { get; }
    /// <summary>The function whose sheet it is that <see cref="Nodes"/>, <see cref="Values"/> and <see cref="Boxes"/> are of; null for the document's own.</summary>
    public GraphFunction? Inside { get; }
    private GraphSheet Shown => Inside?.Sheet ?? _sheet;

    /// <summary>What stands on the sheet, in the order of the file.</summary>
    public IReadOnlyList<GraphNode> Nodes => Shown.Nodes;
    /// <summary>What the graph offers, or what the function takes.</summary>
    public IReadOnlyList<GraphValue> Values => Shown.Values;
    public IReadOnlyList<GraphBox> Boxes => Shown.Boxes;
    /// <summary>The document's materials and all that is wrong in it, whichever sheet is shown.</summary>
    public IReadOnlyList<GraphMaterial> Materials => _materials;
    public IReadOnlyList<GraphProblem> Problems => _problems;
    /// <summary>What the document makes of nodes, in the order of the file.</summary>
    public IReadOnlyList<GraphFunction> Functions => _functions;
    /// <summary>The nodes of all sheets.</summary>
    public IEnumerable<GraphNode> Everywhere => _sheet.Nodes.Concat(_functions.SelectMany(static function => function.Nodes));

    /// <summary>The function whose sheet a node stands on; null for one on the document's.</summary>
    public GraphFunction? FunctionOf(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Graph is null ? null : _functions.Find(function => function.Graph == node.Graph);
    }

    /// <summary>The nodes that this sheet can have by their own names: the library's, and the functions that the document makes of nodes. A function has no surface, and
    /// is not made of itself.</summary>
    public IEnumerable<NodeKind> Kinds => Inside is not { } function ? _library.All.Where(Target.Has).Concat(_ownKinds.Values)
        : _library.All.Where(kind => !kind.IsEnd && Target.Has(kind)).Concat(_ownKinds.Values.Where(kind => !kind.Made!.IsMadeWith(function)));

    /// <summary>What a node of a name is; null for one that nobody knows.</summary>
    public NodeKind? KindOfWord(string word) => _ownKinds.GetValueOrDefault(word) ?? (_library.Find(word) is { } known && Target.Has(known) ? known : null);

    /// <summary>The kind of the same name that is made for a type.</summary>
    internal NodeKind KindFor(NodeKind kind, GraphType type) => (kind.IsOwn ? kind : KindOfWord(kind.Name) ?? kind).For(type);

    /// <summary>A node by its name on the sheet.</summary>
    public GraphNode? Find(string name) => Shown.ByName.GetValueOrDefault(name);

    /// <summary>Whether one node is made of another: a wire that goes back from it would lead in a circle.</summary>
    public static bool IsMadeOf(GraphNode node, GraphNode other)
    {
        var reached = new HashSet<GraphNode> { node };
        var open = new Stack<GraphNode>();
        open.Push(node);
        while (open.TryPop(out var at))
        {
            if (at == other) return true;
            foreach (var input in at.Inputs)
                if (input.From is { } wire && reached.Add(wire.Node)) open.Push(wire.Node);
        }
        return false;
    }

    /// <summary>A material by its name; the first for null.</summary>
    public GraphMaterial? Material(string? name)
    {
        if (name is null or "") return _materials.Count > 0 ? _materials[0] : null;
        foreach (var material in _materials)
            if (material.Name == name) return material;
        return null;
    }

    /// <summary>The nodes that a material is made of, itself with them.</summary>
    public IReadOnlySet<GraphNode> NodesOf(GraphMaterial material)
    {
        var reached = new HashSet<GraphNode>();
        var open = new Stack<GraphNode>();
        foreach (var end in (GraphNode?[])[material.Itself, material.Surface, material.Displacement])
            if (end is not null && reached.Add(end)) open.Push(end);
        while (open.TryPop(out var node))
            foreach (var input in node.Inputs)
                if (input.From is { } wire && reached.Add(wire.Node)) open.Push(wire.Node);
        return reached;
    }

    private void Say(GraphFault fault, MarkupElement at, GraphNode? node, string? input, params string[] about) => _problems.Add(new(fault, at.Line, node, input, about));

    // ---- Nodes

    internal static bool IsNode(MarkupElement element) => IsNode(element.Name);

    /// <summary>Whether elements of a name are nodes, and nothing else that a document can have.</summary>
    internal static bool IsNode(string word) => word switch
    {
        GraphWords.Input or GraphWords.Output or GraphWords.Graph or GraphWords.Definition or GraphWords.Box or "token" or "comment" or "look" or "lookgroup" or "collection" or "geominfo" or "propertyset"
            or "typedef" or "unitdef" or "unittypedef" or "targetdef" or "implementation" or "variantset" or "materialassign" or "attributedef" or "doc" => false,
        _ => true,
    };

    private void ReadFunctions()
    {
        var definitions = new Dictionary<string, MarkupElement>(StringComparer.Ordinal);
        foreach (var element in Root.Children)
            if (element.Name == GraphWords.Definition && element[GraphWords.Name] is { } name) definitions.TryAdd(name, element);
        // First all of them, as one may be made of others.
        foreach (var graph in Root.Children)
        {
            if (graph.Name != GraphWords.Graph || graph[GraphWords.DefinedBy] is not { } by || !definitions.TryGetValue(by, out var definition) || definition[GraphWords.Defines] is not { Length: > 0 } called) continue;
            var function = new GraphFunction(called, definition, graph);
            var inputs = new List<NodeInput>();
            var outputs = new List<NodeOutput>();
            foreach (var part in definition.Children)
            {
                if (part[GraphWords.Name] is not { } name) continue;
                var type = GraphTypes.Of(part[GraphWords.Type]);
                if (part.Name == GraphWords.Input)
                {
                    var given = GivenBy(part[GraphWords.UsualPlace]);
                    inputs.Add(new(name, type, HintsOf(part)) { Usual = GraphTypes.Numbers(part[GraphWords.Value] ?? "", type) is { Length: > 0 } usual ? ColourSpaces.ToLinear(usual, type, part) : [0], Given = given });
                    var value = new GraphValue(name, type, part) { Given = given };
                    if (_valueOf.TryAdd((graph, name), value)) function.Sheet.Values.Add(value);
                }
                else if (part.Name == GraphWords.Output) outputs.Add(new(name, type) { Hints = HintsOf(part) });
            }
            if (outputs.Count == 0) outputs.Add(new(NodeOutput.Only, GraphTypes.Of(definition[GraphWords.Type])));
            var kind = new NodeKind(called, HintsOf(definition))
            {
                Inputs = inputs, Outputs = outputs, Types = [outputs.Count > 1 ? GraphType.Several : outputs[0].Type], Group = definition[GraphWords.Group] is { Length: > 0 } group ? group : NodeKind.OwnGroup, HasPicture = true, Made = function,
            };
            if (_ownKinds.TryAdd(called, kind)) _functions.Add(function);
        }
        foreach (var function in _functions)
        {
            _inGraphs[function.Graph] = function.Sheet.ByName;
            foreach (var element in function.Graph.Children)
            {
                if (element.Name == GraphWords.Box) function.Sheet.Boxes.Add(BoxOf(element));
                else if (IsNode(element) && Node(element[GraphWords.Name] ?? "", element, function.Graph) is var node && !function.Sheet.Add(node)) Say(GraphFault.SameName, element, node, null, node.Name);
            }
            foreach (var node in function.Nodes) Join(node, isFunction: true);
            function.Sheet.Add(function.End = EndOf(function));
            foreach (var input in function.End.Inputs) Join(input, function.Graph, function.End, isFunction: true);
        }
    }

    /// <summary>What a function gives as a node, behind the others where the document does not say where.</summary>
    private GraphNode EndOf(GraphFunction function)
    {
        const float Behind = 1.75f;
        var outputs = _ownKinds[function.Name].Outputs;
        MarkupElement[] given = [.. function.Graph.Children.Where(static child => child.Name == GraphWords.Output)];
        var (across, down) = (Number(function.Graph[GraphWords.Across]), Number(function.Graph[GraphWords.Down]));
        if (across is null && down is null && function.Nodes.Any(static node => node.Across is not null))
            (across, down) = (function.Nodes.Max(static node => node.Across ?? 0) + Behind, function.Nodes.Average(static node => node.Down ?? 0));
        return new(GraphFunction.EndName, function.Graph, function.Graph)
        {
            Kind = GraphFunction.EndOf(outputs), Type = GraphType.Several, Across = across, Down = down,
            Inputs = [.. outputs.Select(output => new GraphInput(new(output.Name, output.Type, output.Hints), output.Type,
                given.FirstOrDefault(element => element[GraphWords.Name] == output.Name) ?? (outputs.Count == 1 ? given.FirstOrDefault() : null)))],
        };
    }

    /// <summary>Has nobody know a node by which a function would be made of itself: written out it would never end.</summary>
    private void CutEndless()
    {
        var (seen, above) = (new HashSet<GraphFunction>(), new HashSet<GraphFunction>());
        foreach (var function in _functions) Look(function);

        void Look(GraphFunction function)
        {
            if (!seen.Add(function)) return;
            above.Add(function);
            foreach (var node in function.Nodes)
            {
                if (node.Kind?.Made is not { } other) continue;
                if (above.Contains(other))
                {
                    Say(GraphFault.Circle, node.Element, node, null, other.Title);
                    node.Kind = null;
                }
                else Look(other);
            }
            above.Remove(function);
        }
    }

    private static GivenValue GivenBy(string? place) => place switch
    {
        "UV0" => GivenValue.Place,
        "Pobject" or "Pworld" => GivenValue.Position,
        "Nworld" or "Nobject" => GivenValue.Normal,
        "Tworld" or "Tobject" => GivenValue.Tangent,
        "Bworld" or "Bobject" => GivenValue.Bitangent,
        "Vworld" => GivenValue.View,
        _ => GivenValue.None,
    };

    private void ReadSheet()
    {
        foreach (var element in Root.Children)
        {
            if (element.Name == GraphWords.Graph)
            {
                if (element[GraphWords.Name] is { } called) _graphs.TryAdd(called, element);
                if (element[GraphWords.DefinedBy] is not null) continue;
                _inGraphs.TryAdd(element, new(StringComparer.Ordinal));
                foreach (var child in element.Children)
                {
                    if (IsNode(child)) Put(child, element, _inGraphs[element]);
                    else if (child.Name == GraphWords.Box) _sheet.Boxes.Add(BoxOf(child));
                    else if (child.Name == GraphWords.Input && child[GraphWords.Name] is { } offered && child[GraphWords.FromNode] is null && child[GraphWords.FromGraph] is null)
                    {
                        var value = new GraphValue(offered, GraphTypes.Of(child[GraphWords.Type]), child);
                        if (_valueOf.TryAdd((element, offered), value)) _sheet.Values.Add(value);
                    }
                }
            }
            else if (IsNode(element)) Put(element, null, _root);
            else if (element.Name == GraphWords.Box) _sheet.Boxes.Add(BoxOf(element));
        }
        foreach (var node in _sheet.Nodes) Join(node, isFunction: false);
    }

    private static GraphBox BoxOf(MarkupElement element) =>
        new(element[GraphWords.Name] ?? "", element[GraphWords.Doc] ?? "", Number(element[GraphWords.Across]) ?? 0, Number(element[GraphWords.Down]) ?? 0, Number(element[GraphEdit.BoxWidth]) ?? 1, Number(element[GraphEdit.BoxHeight]) ?? 1, element[GraphEdit.BoxColour], element);

    private void Put(MarkupElement element, MarkupElement? graph, Dictionary<string, GraphNode> among)
    {
        var name = element[GraphWords.Name] ?? "";
        var onSheet = name;
        if (_sheet.ByName.ContainsKey(name) && graph?[GraphWords.Name] is { } inside && !among.ContainsKey(name)) onSheet = $"{inside}/{name}";
        var node = Node(onSheet, element, graph);
        if (!among.TryAdd(name, node))
        {
            // What is told of one of the two would be told of the other.
            Say(GraphFault.SameName, element, node, null, name);
            return;
        }
        _sheet.Add(node);
    }

    private GraphNode Node(string name, MarkupElement element, MarkupElement? graph)
    {
        var node = new GraphNode(name, element, graph) { Across = Number(element[GraphWords.Across]), Down = Number(element[GraphWords.Down]) };
        (node.Kind, var why) = KindOf(element);
        if (why is not null) _problems.Add(why with { Node = node });
        var said = GraphTypes.Of(element[GraphWords.Type]);
        node.Type = node.Kind is { IsToldByInputs: true } told ? told.ToldBy(input => GraphTypes.Of(Child(element, input)?[GraphWords.Type]), said)
            : said is GraphType.None or GraphType.Several && node.Kind is { } known ? PartsOf(element, known) : said;
        if (node.Kind is not { } kind) return node;
        kind = node.Kind = kind.WithInputsFor(node.Type);
        var inputs = new GraphInput[kind.Inputs.Count];
        for (var index = 0; index < inputs.Length; index++)
        {
            var about = kind.Inputs[index];
            var type = about.TypeIn(node.Type);
            if (about.IsAttribute) inputs[index] = new(about, type, null) { Text = element[GraphWords.OwnAttribute + about.Name] };
            else inputs[index] = new(about, type, Child(element, about.Name));
        }
        node.Inputs = inputs;
        foreach (var child in element.Children)
            if (child.Name == GraphWords.Input && child[GraphWords.Name] is { } given && kind.Input(given) is null or { IsAttribute: true } && !kind.Ignored.Contains(given))
                _problems.Add(new(GraphFault.LostInput, child.Line, node, given, [name, given], IsFault: false));
        return node;
    }

    /// <summary>What a node that says no type of its own is made for: what it takes apart, or its kind's only type.</summary>
    private static GraphType PartsOf(MarkupElement element, NodeKind kind)
    {
        if (kind.Types is [not GraphType.Several and var only]) return only;
        return kind.Inputs.Count > 0 && Child(element, kind.Inputs[0].Name) is { } first && GraphTypes.Of(first[GraphWords.Type]) is not GraphType.None and var type ? type : GraphType.Several;
    }

    internal (NodeKind? Kind, GraphProblem? Why) KindOf(MarkupElement element)
    {
        if (element.Name == GraphWords.OwnNode)
        {
            var (file, function) = (element[GraphWords.OwnFile] ?? "", element[GraphWords.OwnFunction]);
            if (_own is null) return (null, new(GraphFault.LostFunction, element.Line, null, null, [function ?? "", file]));
            var (kind, faults) = _own.Find(file, function);
            foreach (var fault in faults)
                if (fault.IsFault) return (kind, new(GraphFault.BadFunction, element.Line, null, null, [_own.NameOf(file), fault.ToString()]));
            return (kind, kind is null ? new(GraphFault.LostFunction, element.Line, null, null, [function ?? "", _own.NameOf(file)]) : null);
        }
        if (_ownKinds.TryGetValue(element.Name, out var made)) return (made, null);
        if (_library.Find(element.Name) is { } known && Target.Has(known)) return (known, null);
        return (null, new(GraphFault.UnknownNode, element.Line, null, null, [element.Name]));
    }

    private static MarkupElement? Child(MarkupElement element, string name)
    {
        foreach (var child in element.Children)
            if (child.Name == GraphWords.Input && child[GraphWords.Name] == name) return child;
        return null;
    }

    private static float? Number(string? text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number) ? number : null;

    // ---- Wires

    private void Join(GraphNode node, bool isFunction)
    {
        foreach (var input in node.Inputs) Join(input, node.Graph, node, isFunction);
    }

    /// <summary>Finds what an input is given: a wire, an offered value, or a value of its own.</summary>
    private void Join(GraphInput input, MarkupElement? graph, GraphNode? node, bool isFunction)
    {
        if (input.Element is not { } element) return;
        input.Text = element[GraphWords.Value];
        if (Follow(input, element, graph, node, isFunction, depth: 0) is not { } wire)
        {
            if (input is { Text: { } text, Type: var type, Offered: null } && type.Count() > 0 && input.About.Choices.Count == 0 && !GraphTypes.AreNumbers(text, GraphTypes.Of(element[GraphWords.Type]) is GraphType.Number ? GraphType.Number : type))
            {
                Say(GraphFault.WrongValue, element, node, input.Name, input.Name, text, type.Word());
                input.Text = null;
            }
            // An end's are told where it is written, which other programs have words of their own for.
            else if (input is { Text: { } word, Offered: null, About.Choices: { Count: > 0 } choices } && node?.Kind is { IsEnd: false } && !choices.Contains(word))
            {
                Say(GraphFault.WrongValue, element, node, input.Name, input.Name, word, string.Join(", ", choices));
                input.Text = null;
            }
            return;
        }
        if (input.About.TakesAny || GraphTypes.Fits(wire.Type, input.Type) == GraphFit.Yes || wire.Node.Kind is null) input.Join(wire, fits: true);
        else
        {
            input.Join(wire, fits: false);
            Say(GraphFault.WrongType, element, node, input.Name, input.Name, input.Type.Word(), wire.Type.Word());
        }
    }

    private const int DeepestGraphs = 16;

    private GraphWire? Follow(GraphInput input, MarkupElement from, MarkupElement? graph, GraphNode? node, bool isFunction, int depth)
    {
        if (depth > DeepestGraphs) return null;
        if (from[GraphWords.FromValue] is { } named)
        {
            if (graph is not null && _valueOf.TryGetValue((graph, named), out var value))
            {
                input.Offered = value;
                // Whoever has the function gives it something else.
                if (isFunction) input.Argument = named;
            }
            // An input of the graph that is joined to something out there.
            else if (!isFunction && graph is not null && Child(graph, named) is { } passed)
            {
                input.IsThroughGraph = true;
                return Follow(input, passed, null, node, isFunction, depth + 1);
            }
            else Say(GraphFault.LostWire, from, node, input.Name, input.Name, named);
            return null;
        }
        if (from[GraphWords.FromNode] is { } nodeName)
        {
            var among = graph is null ? _root : _inGraphs[graph];
            if (among.TryGetValue(nodeName, out var there) || !isFunction && _root.TryGetValue(nodeName, out there))
            {
                if (there.Kind is null) return new(there, new(NodeOutput.Only, input.Type));
                if (there.Kind.Output(from[GraphWords.FromOutput]) is { } output) return new(there, output);
                nodeName = $"{nodeName}.{from[GraphWords.FromOutput]}";
            }
            Say(GraphFault.LostWire, from, node, input.Name, input.Name, nodeName);
            return null;
        }
        if (from[GraphWords.FromGraph] is not { } graphName) return null;
        var called = from[GraphWords.FromOutput];
        if (_graphs.TryGetValue(graphName, out var other))
            foreach (var output in other.Children)
                if (output.Name == GraphWords.Output && (called is null || output[GraphWords.Name] == called))
                {
                    if (output[GraphWords.FromNode] is not null || output[GraphWords.FromGraph] is not null || output[GraphWords.FromValue] is not null) return Follow(input, output, other, node, isFunction, depth + 1);
                    input.Text = output[GraphWords.Value];
                    return null;
                }
        Say(GraphFault.LostWire, from, node, input.Name, input.Name, called is null ? graphName : $"{graphName}.{called}");
        return null;
    }

    /// <summary>Cuts a wire of every circle, and says which nodes it went through.</summary>
    private void CutCircles()
    {
        var seen = new HashSet<GraphNode>(_sheet.Nodes.Count);
        var path = new List<GraphNode>();
        // A chain may be thousands of nodes long, which would be too deep to call.
        var open = new Stack<(GraphNode Node, int Next)>();
        var above = new HashSet<GraphNode>();
        foreach (var node in _sheet.Nodes) Look(node);
        foreach (var graph in _inGraphs.Values)
            foreach (var node in graph.Values) Look(node);

        void Look(GraphNode start)
        {
            if (!seen.Add(start)) return;
            above.Add(start);
            open.Push((start, 0));
            while (open.TryPop(out var at))
            {
                if (at.Next == at.Node.Inputs.Count)
                {
                    above.Remove(at.Node);
                    continue;
                }
                open.Push((at.Node, at.Next + 1));
                var input = at.Node.Inputs[at.Next];
                if (input.From is not { } wire) continue;
                if (above.Contains(wire.Node))
                {
                    path.Clear();
                    foreach (var (between, _) in open)
                    {
                        path.Add(between);
                        if (between == wire.Node) break;
                    }
                    Say(GraphFault.Circle, input.Element!, at.Node, input.Name, string.Join(", ", path.Select(static between => between.Name)));
                    input.Join(wire, fits: false);
                }
                else if (seen.Add(wire.Node))
                {
                    above.Add(wire.Node);
                    open.Push((wire.Node, 0));
                }
            }
        }
    }

    // ---- Materials

    private void FindMaterials()
    {
        var named = new HashSet<GraphNode>();
        foreach (var node in _sheet.Nodes)
        {
            if (node.Element.Name != GraphWords.Material) continue;
            var (surface, moved) = (node.Input(GraphWords.SurfaceInput)?.From?.Node, node.Input(GraphWords.DisplacementInput)?.From?.Node);
            if (surface is not null) named.Add(surface);
            _materials.Add(new(node.Element[GraphWords.Name] ?? "", node.Element, node, surface, moved));
            if (surface is null) Say(GraphFault.NoEnd, node.Element, node, null);
        }
        if (_materials.Count > 0) return;
        foreach (var node in _sheet.Nodes)
            if (node is { IsEnd: true, Type: GraphType.Surface } && !named.Contains(node)) _materials.Add(new(node.Name, null, null, node, null));
        if (_materials.Count == 0) Say(GraphFault.NoEnd, Root, null, null);
    }

    // ---- What an inspector knows of an offered value

    /// <summary>What a document says of a value: what it is called, from where to where it goes, and what it is for.</summary>
    public static Core.Scripting.FieldHints HintsOf(MarkupElement element)
    {
        var said = new List<Attribute>();
        if (element[GraphWords.Title] is { Length: > 0 } title) said.Add(new System.ComponentModel.DisplayNameAttribute(title));
        if (element[GraphWords.Folder] is { Length: > 0 } folder) said.Add(new System.ComponentModel.CategoryAttribute(folder));
        if (Bound(GraphWords.Least) is { } least && Bound(GraphWords.Most) is { } most) said.Add(new Core.Scripting.RangeAttribute(least, most) { Step = Bound(GraphWords.Step) ?? 0 });
        else if (Bound(GraphWords.UsualLeast) is { } from && Bound(GraphWords.UsualMost) is { } to) said.Add(new Core.Scripting.UsualAttribute(from, to));
        if (GraphTypes.Of(element[GraphWords.Type]).IsColour()) said.Add(new Core.Assets.LinearColorAttribute());
        return new(element[GraphWords.Doc] is { Length: > 0 } doc ? doc : null, [.. said]);

        // A direction has one for each of its numbers, and a row one for all: the first.
        float? Bound(string attribute) => Number(element[attribute]?.Split(',')[0]);
    }
}
