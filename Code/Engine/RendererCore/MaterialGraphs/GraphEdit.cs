// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Scripting;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>
/// Changes of a graph that are done together, as one step: each changes the document's text where it has to, and all else stays as somebody wrote it. A node is
/// spoken of by its name on the sheet, a new one by the name that <see cref="Add"/> gave it.
/// <code>
/// var edit = new GraphEdit(graph);
/// var mix = edit.Add(library.Find("mix"), GraphType.Colour, 2, 0);
/// edit.Join("rust", null, mix, "fg");
/// graph = MaterialGraph.Read(edit.Done(), graph.Target);
/// </code>
/// Which graph of the document a node stands in is no matter of who joins them: a wire that leaves one goes through an output that is made for it, and taken away
/// with the last wire.
/// </summary>
public sealed partial class GraphEdit
{
    /// <summary>An element of the document, or one that is put into it.</summary>
    private readonly record struct Part(MarkupElement? Old, Markup? New)
    {
        public string Word => Old?.Name ?? New!.Name;
        public static implicit operator Part(MarkupElement old) => new(old, null);
        public static implicit operator Part(Markup made) => new(null, made);
    }

    /// <summary>A node, and the graph that holds it, or the document itself.</summary>
    private sealed record Thing(string Name, Part Element, Part Home, NodeKind? Kind)
    {
        public GraphType Type { get; set; }
        /// <summary>Whether it stands for what the function gives whose sheet this is: what is joined to it are the function's outputs.</summary>
        public bool IsEndOfFunction => Element.Word == GraphWords.Graph;
        /// <summary>What a document calls its inputs.</summary>
        public string InputWord => IsEndOfFunction ? GraphWords.Output : GraphWords.Input;
    }

    private readonly MaterialGraph _graph;
    private readonly MarkupEdit _text;
    /// <summary>What was set, was put in, and was taken away here: the text's own edit is told at the end.</summary>
    private readonly Dictionary<MarkupElement, Dictionary<string, string?>> _set = [];
    private readonly Dictionary<MarkupElement, List<(Markup Element, MarkupElement? Before)>> _added = [];
    private readonly HashSet<MarkupElement> _removed = [];
    private readonly Dictionary<string, Thing> _things = new(StringComparer.Ordinal);
    private HashSet<string>? _names;

    public GraphEdit(MaterialGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        (_graph, _text) = (graph, graph.Text.Edit());
        Sheet = _graph.Inside?.Graph ?? _graph.Root;
        if (_graph.Inside is not null) return;
        foreach (var element in _graph.Root.Children)
            if (element.Name == GraphWords.Graph && element[GraphWords.DefinedBy] is null)
            {
                Sheet = element;
                break;
            }
    }

    /// <summary>What it changes, as it was before: values and boxes that are spoken of are of this one.</summary>
    public MaterialGraph Graph => _graph;

    /// <summary>Where new nodes go: the function that is looked into, or the document's first graph that is no function, or the document where it has none.</summary>
    private Part Sheet { get; set; }

    /// <summary>The document as it is after all of them.</summary>
    public MarkupText Done()
    {
        foreach (var thing in _things.Values.ToArray()) KeepType(thing);
        foreach (var (element, attributes) in _set)
            foreach (var (attribute, value) in attributes) _text.Set(element, attribute, value);
        foreach (var (parent, elements) in _added)
            foreach (var (element, before) in elements) _text.Add(parent, element, before is not null && _removed.Contains(before) ? null : before);
        foreach (var element in _removed) _text.Remove(element);
        return _text.Done();
    }

    // ---- Elements, old and new

    private string? Of(Part part, string attribute) =>
        part.New is { } made ? made[attribute] : _set.TryGetValue(part.Old!, out var set) && set.TryGetValue(attribute, out var value) ? value : part.Old![attribute];

    private void Set(Part part, string attribute, string? value)
    {
        if (part.New is { } made) made[attribute] = value;
        else if (Of(part, attribute) != value)
        {
            if (!_set.TryGetValue(part.Old!, out var set)) _set[part.Old!] = set = new(StringComparer.Ordinal);
            set[attribute] = value;
        }
    }

    private IEnumerable<Part> PartsOf(Part parent)
    {
        if (parent.New is { } made) return made.Children.Select(static child => (Part)child);
        var old = parent.Old!.Children.Where(child => !_removed.Contains(child)).Select(static child => (Part)child);
        return _added.TryGetValue(parent.Old, out var added) ? old.Concat(added.Select(static child => (Part)child.Element)) : old;
    }

    private Part Put(Part parent, Markup child, MarkupElement? before = null)
    {
        if (parent.New is { } made) made.Children.Add(child);
        else
        {
            if (!_added.TryGetValue(parent.Old!, out var list)) _added[parent.Old!] = list = [];
            list.Add((child, before));
        }
        return child;
    }

    private void Take(Part parent, Part child)
    {
        if (child.Old is { } old) _removed.Add(old);
        else if (parent.New is { } made) made.Children.Remove(child.New!);
        else _added[parent.Old!].RemoveAll(added => added.Element == child.New);
    }

    private Part? Child(Part parent, string word, string name)
    {
        foreach (var part in PartsOf(parent))
            if (part.Word == word && Of(part, GraphWords.Name) == name) return part;
        return null;
    }

    private Part Root => _graph.Root;
    private bool IsRoot(Part home) => home.Old == _graph.Root;

    /// <summary>What nodes can stand in: the document and all its graphs.</summary>
    private IEnumerable<Part> Homes()
    {
        yield return Root;
        foreach (var part in PartsOf(Root))
            if (part.Word == GraphWords.Graph) yield return part;
    }

    private Thing Find(string node)
    {
        if (_things.TryGetValue(node, out var known)) return known;
        var found = _graph.Find(node) ?? throw new ArgumentException($"no node is called \"{node}\"");
        return _things[node] = new(node, found.Element, found.Graph ?? _graph.Root, found.Kind) { Type = found.Type };
    }

    private Part? InputOf(Thing thing, string input) => Child(thing.Element, thing.InputWord, input);

    private string LocalName(Thing thing) => Of(thing.Element, GraphWords.Name) ?? "";

    // ---- Names

    private HashSet<string> Names()
    {
        if (_names is { } known) return known;
        _names = new(StringComparer.Ordinal);
        var function = _graph.Inside;
        foreach (var element in _graph.Root.Children)
        {
            // What is in a function is called as it likes: nobody else speaks of it.
            var isOfFunctions = element.Name == GraphWords.Definition || element[GraphWords.DefinedBy] is not null;
            if ((function is null || isOfFunctions) && element[GraphWords.Name] is { } name) _names.Add(name);
            if (function is null ? element.Name == GraphWords.Graph && !isOfFunctions : element == function.Graph || element == function.Definition)
                foreach (var child in element.Children)
                    if (child[GraphWords.Name] is { } inside) _names.Add(inside);
        }
        return _names;
    }

    /// <summary>A name that nothing has yet, made of <paramref name="wanted"/>: a document's names are letters, digits and strokes.</summary>
    private string Free(string wanted)
    {
        var name = Spelled(wanted);
        var names = Names();
        var (plain, number) = (name.TrimEnd("0123456789".ToCharArray()) is { Length: > 0 } trimmed ? trimmed : name, 2);
        while (!names.Add(name)) name = $"{plain}{number++}";
        return name;
    }

    /// <summary>Letters with a mark, and what is written for them: a game has no tables of the world's letters with it.</summary>
    private const string Marked = "áàâäãåăāąéèêëěēęėíìîïīįóòôöõőōøúùûüűūůųýÿçćčďðđğģķłļľñńňņřŕśšşșťţțžźżß", Plain = "aaaaaaaaaeeeeeeeeiiiiiioooooooouuuuuuuuyycccdddggklllnnnnrrsssstttzzzs";

    /// <summary>Words as a name that a document can have.</summary>
    public static string Spelled(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var name = new System.Text.StringBuilder(words.Length);
        foreach (var written in words)
        {
            var letter = Marked.IndexOf(char.ToLowerInvariant(written)) is >= 0 and var index ? char.IsUpper(written) ? char.ToUpperInvariant(Plain[index]) : Plain[index] : written;
            if (char.IsAsciiLetterOrDigit(letter)) name.Append(letter);
            else if (name.Length > 0 && name[^1] != '_') name.Append('_');
        }
        while (name.Length > 0 && name[^1] == '_') name.Length--;
        if (name.Length == 0) return "node";
        return char.IsAsciiDigit(name[0]) ? "n" + name : name.ToString();
    }

    /// <summary>Whether a node was given its name by a person: one that is its kind's word and a number is not.</summary>
    public static bool IsNamed(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var name = node.Element[GraphWords.Name] ?? "";
        var kind = node.Kind is { IsOwn: true } own ? Spelled(own.Function) : node.Element.Name;
        return name.Length > 0 && kind != GraphWords.Graph && !(name.StartsWith(kind, StringComparison.Ordinal) && !name.AsSpan(kind.Length).ContainsAnyExceptInRange('0', '9'));
    }

    /// <summary>Gives a node another name, and says what the sheet has for it now: a number is put behind one that something else has.</summary>
    public string Rename(string node, string words)
    {
        var thing = Find(node);
        var before = LocalName(thing);
        if (thing.IsEndOfFunction || Spelled(words) == before) return node;
        var name = Free(words);
        foreach (var (_, element) in WiresFrom(thing.Home, before)) Set(element, GraphWords.FromNode, name);
        Set(thing.Element, GraphWords.Name, name);
        _things.Remove(node);
        _things[name] = thing with { Name = name };
        return name;
    }

    // ---- Nodes

    /// <summary>Gives a node a name of its own that has the one of another, and says what it is: the wires that name them come from the other.</summary>
    public string TellApart(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var name = Free(node.Name);
        Set(node.Element, GraphWords.Name, name);
        return name;
    }

    /// <summary>Takes away what is said of an input that the node's kind does not have.</summary>
    public void Forget(GraphNode node, string input)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (Child(node.Element, GraphWords.Input, input) is { } element) Take(node.Element, element);
    }

    /// <summary>Puts a node on the sheet, and says what it is called.</summary>
    /// <param name="type">What it is made for, of its kind's types.</param>
    /// <param name="across">Null for no place, as where those beside it have none either.</param>
    /// <param name="own">For a function of the project's own: what its file is found by, <c>uid://…</c>.</param>
    public string Add(NodeKind kind, GraphType type, float? across, float? down, string? own = null)
    {
        ArgumentNullException.ThrowIfNull(kind);
        kind = kind.For(type);
        if (!kind.Types.Contains(type)) type = kind.Types[0];
        var name = Free(kind.IsOwn ? kind.Function : kind.Name);
        var element = new Markup(kind.IsOwn ? GraphWords.OwnNode : kind.Name) { [GraphWords.Name] = name, [GraphWords.Type] = kind.Written(type).Word() };
        if (kind.IsOwn)
        {
            element[GraphWords.OwnFile] = own ?? kind.File;
            element[GraphWords.OwnFunction] = kind.Function;
        }
        if (across is { } x) element[GraphWords.Across] = Number(x);
        if (down is { } y) element[GraphWords.Down] = Number(y);
        foreach (var input in kind.Inputs)
            if (input.Start is { } start) Write(element, input, type, TextOf(input, start, type));
        var home = kind.IsEnd ? Root : Sheet;
        _things[name] = new(name, element, home, kind) { Type = type };
        Put(home, element);
        return name;
    }

    private static string TextOf(NodeInput input, IReadOnlyList<float> numbers, GraphType node)
    {
        if (input.Choices.Count > 0) return input.Choices[(int)numbers[0]];
        var type = input.TypeIn(node);
        var all = new float[type.Count()];
        for (var index = 0; index < all.Length; index++) all[index] = numbers[Math.Min(index, numbers.Count - 1)];
        return GraphTypes.Text(all, type);
    }

    private static string Number(float number) => number.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Puts a node at a place on the sheet, in the document's own measure.</summary>
    public void Move(string node, float across, float down)
    {
        var thing = Find(node);
        Set(thing.Element, GraphWords.Across, Number(across));
        Set(thing.Element, GraphWords.Down, Number(down));
    }

    /// <summary>Where a node stands by now, with what this edit did; null where it has no place.</summary>
    public (float Across, float Down)? PlaceOf(string node) => PlaceOf(Find(node).Element);

    private (float Across, float Down)? PlaceOf(Part element) =>
        Of(element, GraphWords.Across) is null && Of(element, GraphWords.Down) is null ? null : (Place(element, GraphWords.Across), Place(element, GraphWords.Down));

    /// <summary>The first free place before a node, from its own height on down; null where it has none itself.</summary>
    private (float Across, float Down)? PlaceBefore(Thing thing)
    {
        // About the width of a node, how far one with a picture goes down, and the height of the lowest.
        const float Wide = 0.95f, High = 1.1f, Low = 0.5f;
        if (PlaceOf(thing.Element) is not var (across, down)) return null;
        across -= BesideOf;
        // Of those that this edit did not touch it knows nothing else than what the graph says.
        var elements = _graph.Nodes.Select(static node => node.Element).Where(element => !_removed.Contains(element)).Select(static element => (Part)element).Concat(_things.Values.Select(static each => each.Element));
        var beside = elements.Select(PlaceOf).OfType<(float Across, float Down)>().Where(place => MathF.Abs(place.Across - across) < Wide).ToArray();
        while (beside.Any(place => down > place.Down - Low && down < place.Down + High)) down += Low;
        return (across, down);
    }

    /// <summary>What a person wrote to a node; null takes it away.</summary>
    public void Note(string node, string? words) => Set(Find(node).Element, GraphWords.Doc, words is { Length: > 0 } ? words : null);

    /// <summary>Takes nodes away with all that hangs from them.</summary>
    /// <param name="joinsAcross">Whether what was before one and what was behind it are joined where they fit.</param>
    public void Remove(IEnumerable<string> nodes, bool joinsAcross = false)
    {
        var gone = nodes.Select(Find).Where(static thing => !thing.IsEndOfFunction).ToList();
        var names = gone.Select(static thing => thing.Name).ToHashSet(StringComparer.Ordinal);
        if (joinsAcross) JoinAcross(names);
        foreach (var thing in gone)
        {
            foreach (var (holder, element) in WiresFrom(thing.Home, LocalName(thing)).ToList())
            {
                // An output of the graph goes with what it gave; what hung from that is cut.
                if (element.Word == GraphWords.Output)
                {
                    foreach (var (behind, through) in WiresFromOutput(holder, Of(element, GraphWords.Name)).ToList()) Loosen(behind, through);
                    Take(holder, element);
                }
                else Loosen(holder, element);
            }
            foreach (var input in PartsOf(thing.Element).ToList())
                if (input.Word == GraphWords.Input) LetGo(thing.Home, input);
            Take(thing.Home, thing.Element);
            _things.Remove(thing.Name);
        }
    }

    private void JoinAcross(HashSet<string> gone)
    {
        var wires = new List<(GraphNode To, string Input, GraphWire From)>();
        foreach (var node in _graph.Nodes)
        {
            if (gone.Contains(node.Name)) continue;
            foreach (var input in node.Inputs)
            {
                if (input.From is not { } wire || !gone.Contains(wire.Node.Name)) continue;
                var before = wire;
                while (gone.Contains(before.Node.Name))
                {
                    if (before.Node.Inputs.FirstOrDefault(static its => its.From is not null)?.From is not { } further) break;
                    before = further;
                }
                if (!gone.Contains(before.Node.Name) && GraphTypes.Fits(before.Type, input.Type) == GraphFit.Yes) wires.Add((node, input.Name, before));
            }
        }
        foreach (var (to, input, from) in wires) Join(from.Node.Name, from.Output.Name, to.Name, input);
    }

    // ---- Wires

    /// <summary>What a wire comes over in a graph: the inputs and the outputs that name a node there, each with what holds it.</summary>
    private IEnumerable<(Part Holder, Part Element)> WiresFrom(Part home, string node)
    {
        foreach (var (holder, element) in Joined(home))
            if (Of(element, GraphWords.FromNode) == node) yield return (holder, element);
        if (!IsRoot(home)) yield break;
        // What a graph takes from outside stands in the graph and speaks of the document's nodes.
        foreach (var other in Homes())
        {
            if (IsRoot(other)) continue;
            foreach (var part in PartsOf(other))
                if (part.Word == GraphWords.Input && Of(part, GraphWords.FromNode) == node) yield return (other, part);
        }
    }

    private IEnumerable<(Part Holder, Part Element)> WiresFromOutput(Part graph, string? output)
    {
        var name = Of(graph, GraphWords.Name);
        foreach (var home in Homes())
        {
            foreach (var (holder, element) in Joined(home))
                if (Of(element, GraphWords.FromGraph) == name && (Of(element, GraphWords.FromOutput) ?? output) == output) yield return (holder, element);
            if (IsRoot(home)) continue;
            foreach (var part in PartsOf(home))
                if (part.Word == GraphWords.Input && Of(part, GraphWords.FromGraph) == name && (Of(part, GraphWords.FromOutput) ?? output) == output) yield return (home, part);
        }
    }

    /// <summary>The inputs of all nodes of a graph, each with its node, and the graph's outputs.</summary>
    private IEnumerable<(Part Holder, Part Element)> Joined(Part home)
    {
        foreach (var part in PartsOf(home))
        {
            if (part.Word == GraphWords.Output) yield return (home, part);
            else if (part.Word is not (GraphWords.Graph or GraphWords.Definition or GraphWords.Input))
                foreach (var input in PartsOf(part))
                    if (input.Word == GraphWords.Input) yield return (part, input);
        }
    }

    /// <summary>Joins an output of a node to an input of another; what was there is let go.</summary>
    /// <param name="output">Which of its outputs; null for its only one.</param>
    public void Join(string from, string? output, string node, string input)
    {
        var (source, target) = (Find(from), Find(node));
        var about = target.Kind?.Input(input) ?? (target.IsEndOfFunction ? NewResult(input) : null) ?? throw new ArgumentException($"{node} has no input \"{input}\"");
        var element = ElementOf(target, about);
        LetGo(target.Home, element);
        foreach (var attribute in (string[])[GraphWords.Value, GraphWords.Asset, GraphWords.Space]) Set(element, attribute, null);
        var given = source.Kind?.Output(output);
        var type = given?.TypeIn(source.Type) ?? about.TypeIn(target.Type);
        SayType(target, about, element, type);
        // A node with one output needs no word for it.
        var called = source.Kind is { Outputs.Count: > 1 } && given is not null ? given.NameIn(source.Type == GraphType.Several ? PartsType(source) : source.Type) : null;
        Lead(source.Home, LocalName(source), called, target.Home, element, type, input);
    }

    /// <summary>Has an input say what comes to it.</summary>
    private void SayType(Thing thing, NodeInput about, Part element, GraphType type)
    {
        // What a function gives is said by the function.
        if (thing.IsEndOfFunction) return;
        Set(element, GraphWords.Type, type.Word());
        // A number that is joined to its only input would have the node forget what it is made for.
        if (thing.Kind is { IsToldByInputs: true } told && ToldBy(told, thing.Element) != thing.Type) Set(element, GraphWords.Type, about.TypeIn(thing.Type).Word());
    }

    /// <summary>What a node takes apart, where it says only that it gives several.</summary>
    private GraphType PartsType(Thing thing)
    {
        foreach (var part in PartsOf(thing.Element))
            if (part.Word == GraphWords.Input) return GraphTypes.Of(Of(part, GraphWords.Type));
        return thing.Type;
    }

    /// <summary>Writes a wire, over the borders of graphs where there are some.</summary>
    private void Lead(Part from, string node, string? output, Part to, Part element, GraphType type, string input)
    {
        if (from == to)
        {
            Set(element, GraphWords.FromNode, node);
            Set(element, GraphWords.FromOutput, output);
            return;
        }
        if (!IsRoot(to))
        {
            // Into a graph: by an input of it.
            var passed = Put(to, new(GraphWords.Input) { [GraphWords.Name] = Free($"{node}_{input}"), [GraphWords.Type] = type.Word() }, FirstNodeOf(to));
            Set(element, GraphWords.FromValue, Of(passed, GraphWords.Name));
            Lead(from, node, output, Root, passed, type, input);
            return;
        }
        // Out of a graph: by an output of it, one for all that takes the same.
        var outside = PartsOf(from).Where(part => part.Word == GraphWords.Output && Of(part, GraphWords.FromNode) == node && Of(part, GraphWords.FromOutput) == output).Cast<Part?>().FirstOrDefault()
            ?? Put(from, output is null ? new(GraphWords.Output) { [GraphWords.Name] = Free(node + "_out"), [GraphWords.Type] = type.Word(), [GraphWords.FromNode] = node }
                : new(GraphWords.Output) { [GraphWords.Name] = Free($"{node}_{output}"), [GraphWords.Type] = type.Word(), [GraphWords.FromNode] = node, [GraphWords.FromOutput] = output });
        Set(element, GraphWords.FromGraph, Of(from, GraphWords.Name));
        Set(element, GraphWords.FromOutput, Of(outside, GraphWords.Name));
    }

    /// <summary>What a graph's inputs stand before.</summary>
    private static MarkupElement? FirstNodeOf(Part graph) => graph.Old?.Children.FirstOrDefault(static child => child.Name != GraphWords.Input);

    /// <summary>Cuts what is joined to an input: it is as usual then.</summary>
    public void Cut(string node, string input)
    {
        var thing = Find(node);
        if (InputOf(thing, input) is { } element) Loosen(thing.Element, element, thing.Home);
    }

    private void Loosen(Part holder, Part element) => Loosen(holder, element, HomeOf(holder));

    private void Loosen(Part holder, Part element, Part home)
    {
        // What a graph takes from outside is taken further by its nodes.
        if (holder.Word == GraphWords.Graph && element.Word == GraphWords.Input)
            foreach (var (behind, through) in Joined(holder).Where(wire => Of(wire.Element, GraphWords.FromValue) == Of(element, GraphWords.Name)).ToList())
            {
                Set(through, GraphWords.FromValue, null);
                Take(behind, through);
            }
        LetGo(home, element);
        if (Of(element, GraphWords.Value) is null) Take(holder, element);
    }

    private Part HomeOf(Part holder)
    {
        if (holder.Old is { } old) return old.Name == GraphWords.Graph ? holder : old.Parent!;
        foreach (var home in Homes())
            if (PartsOf(home).Contains(holder)) return home;
        return Root;
    }

    /// <summary>Takes a wire's words from what it was joined to, and what the graphs had for it alone.</summary>
    private void LetGo(Part home, Part element)
    {
        var (graph, output, value) = (Of(element, GraphWords.FromGraph), Of(element, GraphWords.FromOutput), Of(element, GraphWords.FromValue));
        foreach (var attribute in (string[])[GraphWords.FromNode, GraphWords.FromGraph, GraphWords.FromOutput, GraphWords.FromValue]) Set(element, attribute, null);
        if (graph is not null)
        {
            foreach (var other in Homes().ToList())
            {
                if (IsRoot(other) || Of(other, GraphWords.Name) != graph || output is null || Child(other, GraphWords.Output, output) is not { } outside) continue;
                if (!WiresFromOutput(other, output).Any()) Take(other, outside);
            }
        }
        if (value is null || IsRoot(home) || Child(home, GraphWords.Input, value) is not { } passed) return;
        // An offered value stays: it is there for the materials.
        if (Of(passed, GraphWords.FromNode) is null && Of(passed, GraphWords.FromGraph) is null) return;
        if (Joined(home).Any(wire => Of(wire.Element, GraphWords.FromValue) == value)) return;
        LetGo(Root, passed);
        Take(home, passed);
    }

    // ---- Values

    private Part ElementOf(Thing thing, NodeInput input) =>
        InputOf(thing, input.Name) ?? Put(thing.Element, new(thing.InputWord) { [GraphWords.Name] = input.Name, [GraphWords.Type] = input.TypeIn(thing.Type).Word() });

    private static void Write(Markup node, NodeInput input, GraphType type, string text)
    {
        if (input.IsAttribute) node[GraphWords.OwnAttribute + input.Name] = text;
        else node.Children.Add(new(GraphWords.Input) { [GraphWords.Name] = input.Name, [GraphWords.Type] = input.TypeIn(type).Word(), [GraphWords.Value] = text });
    }

    /// <summary>Gives an input a value, as a document writes it: <c>0.5, 0.2, 1</c>, a colour as light. Null has it as usual again. What was joined to it is
    /// cut.</summary>
    public void Give(string node, string input, string? text)
    {
        var thing = Find(node);
        var about = thing.Kind?.Input(input) ?? throw new ArgumentException($"{node} has no input \"{input}\"");
        if (about.IsAttribute)
        {
            Set(thing.Element, GraphWords.OwnAttribute + input, text);
            return;
        }
        if (text is null)
        {
            if (InputOf(thing, input) is not { } there) return;
            LetGo(thing.Home, there);
            Take(thing.Element, there);
            return;
        }
        var element = ElementOf(thing, about);
        LetGo(thing.Home, element);
        Set(element, GraphWords.Type, about.TypeIn(thing.Type).Word());
        Set(element, GraphWords.Value, text);
        SayLight(element, about.TypeIn(thing.Type));
        if (about.TypeIn(thing.Type) != GraphType.Picture) return;
        Set(element, GraphWords.Asset, null);
        Set(element, GraphWords.Space, null);
    }

    /// <summary>Has all that say one colour space say another: the numbers stay as they are, and are read otherwise.</summary>
    public void SaySpace(string before, string now)
    {
        var open = new Stack<MarkupElement>([_graph.Root]);
        while (open.TryPop(out var element))
        {
            if (element[GraphWords.Space] == before) Set(element, GraphWords.Space, now);
            foreach (var child in element.Children) open.Push(child);
        }
    }

    /// <summary>A colour is given as light: where a document has its colours otherwise, the element says so.</summary>
    private void SayLight(Part element, GraphType type)
    {
        if (!type.IsColour()) return;
        if (Of(element, GraphWords.Space) is not null) Set(element, GraphWords.Space, null);
        var above = element.Old is { } old ? old.Parent : Root.Old;
        if (ColourSpaces.Of(above) != ColourSpaces.Usual) Set(element, GraphWords.Space, ColourSpaces.Usual);
    }

    /// <summary>Gives an input a picture.</summary>
    /// <param name="path">As the document names it, beside its own file.</param>
    /// <param name="id">What it is found by when it is moved; null where it has none.</param>
    /// <param name="space">What its colours are in; null for a picture of numbers.</param>
    public void GivePicture(string node, string input, string path, string? id, string? space)
    {
        Give(node, input, path);
        var thing = Find(node);
        var element = InputOf(thing, input)!.Value;
        SetPath(element, path, Of(thing.Element, GraphWords.Prefix) ?? PrefixIn(thing.Home));
        Set(element, GraphWords.Space, space);
        Set(element, GraphWords.Asset, id);
    }

    // ---- Paths in a document that says once what all of them begin with

    private string PrefixIn(Part home) => Of(home, GraphWords.Prefix) ?? Of(Root, GraphWords.Prefix) ?? "";
    /// <summary>The path of a node's picture, beside the document's own file.</summary>
    private string PathIn(Thing thing, Part picture) => (Of(picture, GraphWords.Value) ?? "") is { Length: > 0 } path ? (Of(picture, GraphWords.Prefix) ?? Of(thing.Element, GraphWords.Prefix) ?? PrefixIn(thing.Home)) + path : "";

    /// <summary>Writes where a picture is, beside the document's own file.</summary>
    private void SetPath(Part element, string path, string prefix)
    {
        var (written, own) = DocumentPaths.Under(prefix, path);
        Set(element, GraphWords.Prefix, own);
        Set(element, GraphWords.Value, written);
    }

    /// <summary>What an element is in another place, where paths begin with <paramref name="prefix"/>: the same pictures are found there.</summary>
    private static Markup Taken(MarkupElement element, string prefix)
    {
        var taken = Markup.Like(element);
        Follow(element, taken);
        return taken;

        void Follow(MarkupElement old, Markup now)
        {
            now[GraphWords.Prefix] = null;
            if (old[GraphWords.Type] == GraphType.Picture.Word() && old[GraphWords.Value] is { } path)
                (now[GraphWords.Value], now[GraphWords.Prefix]) = DocumentPaths.Under(prefix, DocumentPaths.WithPrefix(old, path));
            for (var at = 0; at < old.Children.Length; at++) Follow(old.Children[at], now.Children[at]);
        }
    }

    /// <summary>Makes a node for another of its kind's types. What was typed in it is taken along; what does not fit any more is cut.</summary>
    public void MakeFor(string node, GraphType type)
    {
        var thing = Find(node);
        if (thing.Kind is not { } kind || thing.Type == type) return;
        var before = thing.Type;
        kind = _graph.KindFor(kind, type);
        thing.Type = type;
        Set(thing.Element, GraphWords.Type, kind.Written(type).Word());
        foreach (var input in kind.Inputs)
        {
            if (input.Type != GraphType.None || Child(thing.Element, GraphWords.Input, input.Name) is not { } element) continue;
            if (Of(element, GraphWords.Value) is { } text && GraphTypes.Numbers(text, before) is { } numbers)
            {
                var all = new float[type.Count()];
                // How much of a colour is there is all of it, where nobody said.
                for (var index = 0; index < all.Length; index++) all[index] = index < numbers.Length ? numbers[index] : numbers.Length == 1 ? numbers[0] : index == 3 && type.IsColour() ? 1 : 0;
                Set(element, GraphWords.Value, GraphTypes.Text(all, type));
                Set(element, GraphWords.Type, type.Word());
            }
            else if (GraphTypes.Of(Of(element, GraphWords.Type)) is var given && given != GraphType.None && GraphTypes.Fits(given, type) != GraphFit.Yes) Loosen(thing.Element, element, thing.Home);
        }
        // It gives what it did.
        if (kind.IsToldByInputs) return;
        // What hangs from it is told, and cut where it cannot take the other type.
        foreach (var (holder, element) in WiresFrom(thing.Home, LocalName(thing)).ToList())
        {
            if (Of(element, GraphWords.FromOutput) is not null && kind.Outputs.Count > 1) continue;
            if (element.Word == GraphWords.Output && Of(holder, GraphWords.DefinedBy) is not null)
            {
                if (GraphTypes.Fits(type, GraphTypes.Of(Of(element, GraphWords.Type))) != GraphFit.Yes) Loosen(holder, element, holder);
                continue;
            }
            foreach (var (behind, through) in element.Word == GraphWords.Output ? WiresFromOutput(holder, Of(element, GraphWords.Name)).ToList() : [(holder, element)])
            {
                if (TakenAs(behind, Of(through, GraphWords.Name)) is { } takes && GraphTypes.Fits(type, takes) != GraphFit.Yes) Loosen(behind, through);
                else Set(through, GraphWords.Type, type.Word());
            }
            if (element.Word == GraphWords.Output && WiresFromOutput(holder, Of(element, GraphWords.Name)).Any()) Set(element, GraphWords.Type, type.Word());
        }
    }

    private GraphType ToldBy(NodeKind kind, Part node) =>
        kind.ToldBy(input => Child(node, GraphWords.Input, input) is { } element ? GraphTypes.Of(Of(element, GraphWords.Type)) : GraphType.None, GraphTypes.Of(Of(node, GraphWords.Type)));

    /// <summary>Has the first input of a node say what the node is made for, where that stands nowhere else.</summary>
    private void KeepType(Thing thing)
    {
        if (thing.Kind is not { IsToldByInputs: true } kind || thing.Element.Old is { } old && _removed.Contains(old) || ToldBy(kind, thing.Element) == thing.Type) return;
        foreach (var input in kind.Inputs)
        {
            if (input.Type != GraphType.None || Child(thing.Element, GraphWords.Input, input.Name) is not null) continue;
            Give(thing.Name, input.Name, input.UsualText(thing.Type));
            return;
        }
    }

    /// <summary>What an input of a node takes; null where that is not known.</summary>
    private GraphType? TakenAs(Part holder, string? input)
    {
        if (input is null || holder.Word is GraphWords.Graph) return null;
        var kind = _graph.KindOfWord(holder.Word);
        return kind?.Input(input) is { } about ? about.TypeIn(kind.IsToldByInputs ? ToldBy(kind, holder) : GraphTypes.Of(Of(holder, GraphWords.Type))) : null;
    }
}
