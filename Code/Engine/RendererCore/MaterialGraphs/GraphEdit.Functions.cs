// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Scripting;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>Functions: nodes that are made one node of, what such a node takes and gives, and the way back.</summary>
public sealed partial class GraphEdit
{
    private const string DefinitionPrefix = "ND_", GraphPrefix = "NG_";

    /// <summary>A word that no kind of nodes has here.</summary>
    private string FreeWord(string wanted)
    {
        var word = Spelled(wanted);
        for (var number = 2; _graph.KindOfWord(word) is not null || !MaterialGraph.IsNode(word); number++) word = $"{Spelled(wanted)}{number.ToString(CultureInfo.InvariantCulture)}";
        return word;
    }

    /// <summary>Where a node is by now: it may have been moved since the graph was read.</summary>
    private float AcrossOf(GraphNode node) => Place(node.Element, GraphWords.Across);
    private float DownOf(GraphNode node) => Place(node.Element, GraphWords.Down);

    // ---- From nodes to a function

    /// <summary>What a function is given, or gives, while it is being made.</summary>
    private sealed record Passed(string Name, GraphType Type);

    /// <summary>Makes a function of nodes, and puts one node in their place that is made of it. What came to them from others, and the offered values that they took, are what
    /// the function takes; what others had of them is what it gives. A node that stands between two of them goes along, as it would lead in a circle otherwise.</summary>
    /// <param name="title">What people read; the function's word is made of it.</param>
    /// <param name="boxes">The boxes that go along.</param>
    /// <returns>What the new node is called on the sheet; null where none of the nodes can be in a function, as a surface.</returns>
    public string? MakeFunction(IEnumerable<string> nodes, string title, IEnumerable<GraphBox>? boxes = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var picked = WithThoseBetween([.. nodes.Select(_graph.Find).OfType<GraphNode>().Where(static node => !node.IsEnd)]);
        if (picked.Count == 0) return null;
        var word = FreeWord(title);
        var definition = new Markup(GraphWords.Definition) { [GraphWords.Name] = Free(DefinitionPrefix + word), [GraphWords.Defines] = word };
        if (title != word) definition[GraphWords.Title] = title;
        var (right, middle) = (picked.Max(AcrossOf), picked.Average(DownOf));
        var graph = new Markup(GraphWords.Graph)
        {
            [GraphWords.Name] = Free(GraphPrefix + word), [GraphWords.DefinedBy] = definition[GraphWords.Name], [GraphWords.Across] = Number(right + BesideOf), [GraphWords.Down] = Number(middle),
        };
        // What a graph says of all colours in it.
        graph[GraphWords.Space] = picked.Select(static node => node.Graph).FirstOrDefault(static home => home is not null)?[GraphWords.Space];

        // Names are taken as they are, but where nodes of several graphs have the same.
        var (inner, taken) = (new Dictionary<GraphNode, string>(), new HashSet<string>(StringComparer.Ordinal));
        foreach (var node in picked) inner[node] = NameAmong(taken, node.Element[GraphWords.Name] ?? node.Element.Name);

        var (takes, gives) = (new Dictionary<object, Passed>(), new Dictionary<(GraphNode, string), Passed>());
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var box in boxes ?? [])
        {
            graph.Children.Add(Markup.Like(box.Element));
            Remove(box);
        }
        foreach (var node in picked)
        {
            var made = Taken(node.Element, PrefixIn(Root));
            foreach (var place in (string[])[GraphWords.Across, GraphWords.Down]) made[place] = Of(node.Element, place);
            made[GraphWords.Name] = inner[node];
            for (var at = made.Children.Count - 1; at >= 0; at--)
            {
                var element = made.Children[at];
                if (element.Name != GraphWords.Input || node.Input(element[GraphWords.Name] ?? "") is not { } input) continue;
                foreach (var attribute in (string[])[GraphWords.FromNode, GraphWords.FromGraph, GraphWords.FromOutput, GraphWords.FromValue]) element[attribute] = null;
                if (input.From is { } wire)
                {
                    if (inner.TryGetValue(wire.Node, out var beside))
                    {
                        element[GraphWords.FromNode] = beside;
                        if (wire.Node.Kind is { Outputs.Count: > 1 }) element[GraphWords.FromOutput] = wire.Output.NameIn(wire.Node.Type);
                    }
                    else element[GraphWords.FromValue] = TakesFor((wire.Node, wire.Output.Name), wire.Type, () => IsNamed(wire.Node) ? wire.Node.Element[GraphWords.Name]! : NameFor(input), node, input).Name;
                }
                else if (input.Offered is { } value) element[GraphWords.FromValue] = TakesFor(value, value.Type, () => value.Name, node, input).Name;
                else if (element[GraphWords.Value] is null) made.Children.RemoveAt(at);
            }
            graph.Children.Add(made);
        }

        names.Clear();
        List<(GraphNode Node, GraphInput Input, GraphWire From)> behind = [.. from node in _graph.Nodes where !inner.ContainsKey(node) from input in node.Inputs where input.From is { } wire && inner.ContainsKey(wire.Node) select (node, input, input.From!.Value)];
        foreach (var (_, input, from) in behind) GivesOf(from, NameFor(input));
        if (gives.Count == 0)
        {
            var used = picked.SelectMany(static node => node.Inputs).Where(static input => input.From is not null).Select(static input => input.From!.Value.Node).ToHashSet();
            foreach (var node in picked)
                if (!used.Contains(node) && node.Kind is { Outputs.Count: > 0 } kind) GivesOf(new(node, kind.Outputs[0]), node.Name);
        }
        // One output has the name that everybody calls it by.
        if (gives.Count == 1) gives[gives.Keys.First()] = gives.Values.First() with { Name = NodeOutput.Only };
        foreach (var ((node, output), passed) in gives)
        {
            definition.Children.Add(new(GraphWords.Output) { [GraphWords.Name] = passed.Name, [GraphWords.Type] = passed.Type.Word() });
            var given = new Markup(GraphWords.Output) { [GraphWords.Name] = passed.Name, [GraphWords.Type] = passed.Type.Word(), [GraphWords.FromNode] = inner[node] };
            if (node.Kind is { Outputs.Count: > 1 } several) given[GraphWords.FromOutput] = several.Output(output)!.NameIn(node.Type);
            graph.Children.Add(given);
        }

        var first = _graph.Root.Children.FirstOrDefault();
        Put(Root, definition, first);
        Put(Root, graph, first);
        // The one node in the middle of where they were.
        NodeOutput[] outputs = [.. gives.Values.Select(static passed => new NodeOutput(passed.Name, passed.Type))];
        var kind2 = new NodeKind(word, FieldHints.None) { Inputs = [.. takes.Values.Select(static passed => new NodeInput(passed.Name, passed.Type, FieldHints.None))], Outputs = outputs, Types = [outputs.Length == 1 ? outputs[0].Type : GraphType.Several] };
        var call = AddFor(picked[0], kind2, picked.Average(AcrossOf), middle);
        foreach (var (node, input, from) in behind) Join(call, gives[(from.Node, from.Output.Name)].Name, node.Name, input.Name);
        foreach (var (source, passed) in takes)
        {
            if (source is GraphValue value) Take(call, passed.Name, value);
            else if (source is (GraphNode from, string output)) Join(from.Name, output, call, passed.Name);
        }
        Remove(picked.Select(static node => node.Name));
        return call;

        void GivesOf(GraphWire from, string name)
        {
            if (!gives.ContainsKey((from.Node, from.Output.Name))) gives.Add((from.Node, from.Output.Name), new(NameAmong(names, name), from.Type));
        }

        Passed TakesFor(object source, GraphType type, Func<string> name, GraphNode node, GraphInput input)
        {
            if (takes.TryGetValue(source, out var known)) return known;
            var passed = takes[source] = new(NameAmong(names, name()), type);
            Markup element;
            if (source is GraphValue value)
            {
                element = Taken(value.Element, PrefixIn(Root));
                element[GraphWords.Name] = passed.Name;
            }
            else
            {
                element = new(GraphWords.Input) { [GraphWords.Name] = passed.Name, [GraphWords.Type] = type.Word() };
                if (type.Count() > 0) element[GraphWords.Value] = GraphTypes.Text(Widened(input.About.UsualNumbers(node.Type), type), type);
                if (NameOf(input.About.Given) is { } place) element[GraphWords.UsualPlace] = place;
            }
            definition.Children.Add(element);
            return passed;
        }
    }

    /// <summary>What an input is called in a function that is made of its node: <c>in1</c> would say nothing there.</summary>
    private static string NameFor(GraphInput input) => input.Name.TrimEnd("0123456789".ToCharArray()) is "in" && input.About.Hints.Get<System.ComponentModel.DisplayNameAttribute>()?.DisplayName is { } title ? title : input.Name;

    private static string NameAmong(HashSet<string> names, string wanted)
    {
        var name = Spelled(wanted);
        for (var number = 2; !names.Add(name); number++) name = $"{Spelled(wanted)}{number.ToString(CultureInfo.InvariantCulture)}";
        return name;
    }

    private static float[] Widened(float[] numbers, GraphType type)
    {
        var all = new float[type.Count()];
        for (var lane = 0; lane < all.Length; lane++) all[lane] = numbers.Length == 0 ? 0 : lane < numbers.Length ? numbers[lane] : numbers.Length == 1 ? numbers[0] : lane == 3 && type.IsColour() ? 1 : 0;
        return all;
    }

    private static string? NameOf(GivenValue given) => given switch
    {
        GivenValue.Place => "UV0",
        GivenValue.Position => "Pworld",
        GivenValue.Normal => "Nworld",
        GivenValue.Tangent => "Tworld",
        GivenValue.Bitangent => "Bworld",
        GivenValue.View => "Vworld",
        _ => null,
    };

    /// <summary>Nodes with those that are made of one of them and that another is made of, in the order of the document.</summary>
    private List<GraphNode> WithThoseBetween(HashSet<GraphNode> picked)
    {
        // Whether a node is one of them or made of one; what it hangs from is looked at first, without a call for each as a chain may be long.
        var reaches = new Dictionary<GraphNode, bool>();
        var open = new Stack<(GraphNode Node, int Next)>();
        foreach (var node in picked) open.Push((node, 0));
        while (open.TryPop(out var at))
        {
            if (at.Next < at.Node.Inputs.Count)
            {
                open.Push((at.Node, at.Next + 1));
                if (at.Node.Inputs[at.Next].From is { } wire && !reaches.ContainsKey(wire.Node)) open.Push((wire.Node, 0));
            }
            else reaches[at.Node] = picked.Contains(at.Node) || at.Node.Inputs.Any(input => input.From is { } wire && reaches.GetValueOrDefault(wire.Node));
        }
        return [.. _graph.Nodes.Where(reaches.GetValueOrDefault)];
    }

    /// <summary>Puts a node of a kind that the document learns with this change where another stands.</summary>
    private string AddFor(GraphNode there, NodeKind kind, float across, float down)
    {
        var (name, type) = (Free(kind.Name), kind.Types[0]);
        Part home = there.Graph ?? _graph.Root;
        var element = Put(home, new(kind.Name) { [GraphWords.Name] = name, [GraphWords.Type] = type.Word(), [GraphWords.Across] = Number(across), [GraphWords.Down] = Number(down) });
        _things[name] = new(name, element, home, kind) { Type = type };
        return name;
    }

    // ---- And back

    /// <summary>Puts the nodes of a function in the place of one that is made of it, and gives their names on the sheet. The function goes with the last node that was made
    /// of it.</summary>
    public IReadOnlyList<string> TakeApart(string node)
    {
        if (_graph.Find(node) is not { Kind.Made: { } function } call) return [];
        var home = Find(node).Home;
        var placed = function.Nodes.Where(static its => !its.IsEnd).ToArray();
        var (across, down) = placed.Length == 0 ? (0, 0) : (placed.Average(static its => its.Across ?? 0) - AcrossOf(call), placed.Average(static its => its.Down ?? 0) - DownOf(call));
        foreach (var box in function.Sheet.Boxes) AddBox(box.Title, box.Across - across, box.Down - down, box.Width, box.Height, box.Colour);
        var outer = new Dictionary<GraphNode, string>();
        foreach (var its in placed)
        {
            var made = Taken(its.Element, PrefixIn(home));
            var name = outer[its] = made[GraphWords.Name] = Free(its.Name);
            if (its.Across is { } acrossThere) made[GraphWords.Across] = Number(acrossThere - across);
            if (its.Down is { } downThere) made[GraphWords.Down] = Number(downThere - down);
            made.Children.RemoveAll(input => input.Name == GraphWords.Input && its.Input(input[GraphWords.Name] ?? "") is { } joined && (joined.From is not null || joined.Misfit is not null || joined.Argument is not null));
            _things[name] = new(name, Put(home, made), home, its.Kind) { Type = its.Type };
        }
        foreach (var its in placed)
            foreach (var input in its.Inputs)
                if (input.From is not null || input.Argument is not null) Pass(input, outer[its], input.Name);
        foreach (var behind in _graph.Nodes)
            foreach (var input in behind.Inputs)
                if (input.From is { } wire && wire.Node == call && function.End!.Input(wire.Output.Name) is { } given) Pass(given, behind.Name, input.Name);
        Remove([node]);
        if (!_graph.Everywhere.Any(other => other != call && other.Kind?.Made == function)) Remove(function);
        return [.. outer.Values];

        // Hands on what an input in the function has: another node of it, or whatever the function was given.
        void Pass(GraphInput from, string to, string input)
        {
            if (from.From is { } wire) Join(outer[wire.Node], wire.Output.Name, to, input);
            else if (from.Argument is not { } argument || call.Input(argument) is not { } given) GiveAs(from, to, input);
            else if (given.From is { } outside) Join(outside.Node.Name, outside.Output.Name, to, input);
            else if (given.Offered is { } value) Take(to, input, value);
            else if (given.Element is not null || given.About.Given == GivenValue.None) GiveAs(given, to, input);
            else Give(to, input, null);
        }
    }

    /// <summary>Gives an input what another one has: what is joined to it, the offered value that it takes, or what is typed in it.</summary>
    public void GiveSame(string node, string input, GraphInput like)
    {
        ArgumentNullException.ThrowIfNull(like);
        if (like.From is { } wire) Join(wire.Node.Name, wire.Output.Name, node, input);
        else if (like.Offered is { } value) Take(node, input, value);
        else if (like.Element is not null) GiveAs(like, node, input);
    }

    private void GiveAs(GraphInput from, string to, string input)
    {
        var type = Find(to) is var thing && thing.Kind?.Input(input) is { } about ? about.TypeIn(thing.Type) : from.Type;
        if (type == GraphType.Picture) GivePicture(to, input, DocumentPaths.WithPrefix(from.Element, from.Text ?? ""), from.Element?[GraphWords.Asset], from.Element?[GraphWords.Space]);
        else Give(to, input, type.Count() == 0 ? from.Text : GraphTypes.Text(Widened(from.Numbers, type), type));
    }

    // ---- What a function takes and gives

    /// <summary>All nodes that are made of a function, each with what holds it.</summary>
    private IEnumerable<(Part Home, Part Element)> CallersOf(GraphFunction function) =>
        from home in Homes().ToArray() from part in PartsOf(home).ToArray() where part.Word == function.Name select (home, part);

    private void ForgetInCallers(GraphFunction function, string input)
    {
        foreach (var (home, caller) in CallersOf(function).ToList())
            if (Child(caller, GraphWords.Input, input) is { } given)
            {
                LetGo(home, given);
                Take(caller, given);
            }
    }

    private GraphFunction Function => _graph.Inside ?? throw new InvalidOperationException("no function is looked into");

    /// <summary>Has the function that is looked into give one more, and says what it is called.</summary>
    public string AddResult(string title, GraphType type)
    {
        var name = NameAmong([.. PartsOf(Function.Definition).Select(part => Of(part, GraphWords.Name) ?? "")], title);
        var output = new Markup(GraphWords.Output) { [GraphWords.Name] = name, [GraphWords.Type] = type.Word() };
        if (title != name) output[GraphWords.Title] = title;
        Put(Function.Definition, output);
        SayWhatCallersAre();
        return name;
    }

    /// <summary>Something that the function gives since this edit began.</summary>
    private NodeInput? NewResult(string name)
    {
        foreach (var part in PartsOf(Function.Definition))
            if (part.Word == GraphWords.Output && Of(part, GraphWords.Name) == name) return new(name, GraphTypes.Of(Of(part, GraphWords.Type)), FieldHints.None);
        return null;
    }

    /// <summary>Has the function that is looked into give something no more: what hung from it is cut.</summary>
    public void RemoveResult(string name)
    {
        var several = _graph.Find(GraphFunction.EndName)!.Inputs.Count > 1;
        foreach (var (home, caller) in CallersOf(Function).ToList())
            foreach (var (holder, element) in WiresFrom(home, Of(caller, GraphWords.Name) ?? "").ToList())
                if (!several || Of(element, GraphWords.FromOutput) == name) CutBehind(holder, element, home);
        foreach (var part in (MarkupElement[])[Function.Definition, Function.Graph])
            if (Child(part, GraphWords.Output, name) is { } output) Take(part, output);
        SayWhatCallersAre();
    }

    /// <summary>Cuts a wire with all that is behind it where it leads out of a graph.</summary>
    private void CutBehind(Part holder, Part element, Part home)
    {
        if (element.Word != GraphWords.Output || Of(home, GraphWords.DefinedBy) is not null)
        {
            Loosen(holder, element, home);
            return;
        }
        foreach (var (behind, through) in WiresFromOutput(holder, Of(element, GraphWords.Name)).ToList()) Loosen(behind, through);
        if (Child(holder, GraphWords.Output, Of(element, GraphWords.Name) ?? "") is { } left) Take(holder, left);
    }

    /// <summary>Nodes say what type they are, and one that gives several things that it does.</summary>
    private void SayWhatCallersAre()
    {
        var outputs = PartsOf(Function.Definition).Where(static part => part.Word == GraphWords.Output).ToArray();
        if (outputs.Length == 0) return;
        var type = outputs.Length == 1 ? Of(outputs[0], GraphWords.Type) : GraphType.Several.Word();
        foreach (var (_, caller) in CallersOf(Function)) Set(caller, GraphWords.Type, type);
    }

    /// <summary>Says something of a function: its title, what it is (<see cref="GraphWords"/>). Null takes it away.</summary>
    /// <remarks>Its name stays with its title: nodes are called by that.</remarks>
    public void Say(GraphFunction function, string attribute, string? text)
    {
        ArgumentNullException.ThrowIfNull(function);
        Set(function.Definition, attribute, text is { Length: > 0 } ? text : null);
    }

    /// <summary>Says something of what the function that is looked into gives.</summary>
    public void SayOfResult(string name, string attribute, string? text)
    {
        if (Child(Function.Definition, GraphWords.Output, name) is { } output) Set(output, attribute, text is { Length: > 0 } ? text : null);
    }

    /// <summary>Takes a function out of the document. Nodes that are made of it are nothing any more.</summary>
    public void Remove(GraphFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        _removed.Add(function.Definition);
        _removed.Add(function.Graph);
    }

    // ---- In copies

    /// <summary>Puts a function into a copy, and those that it is made of.</summary>
    private static void TakeAlong(Markup copy, GraphFunction function)
    {
        if (copy.Children.Exists(child => child.Name == GraphWords.Definition && child[GraphWords.Defines] == function.Name)) return;
        copy.Children.Insert(0, Taken(function.Graph, ""));
        copy.Children.Insert(0, Taken(function.Definition, ""));
        foreach (var node in function.Nodes)
            if (node.Kind?.Made is { } other) TakeAlong(copy, other);
    }

    private static bool AreAlike(GraphFunction one, GraphFunction other) =>
        Taken(one.Definition, "").ToString() == Taken(other.Definition, "").ToString() && Taken(one.Graph, "").ToString() == Taken(other.Graph, "").ToString();

    /// <summary>Puts the functions of a copy into the document that are not in it, and says what those are called here that have another name now, as something else has
    /// theirs.</summary>
    private Dictionary<string, string> PasteFunctions(MaterialGraph copied)
    {
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        List<GraphFunction> missing = [.. copied.Functions.Where(function => _graph.KindOfWord(function.Name)?.Made is not { } known || !AreAlike(known, function))];
        foreach (var function in missing)
            if (FreeWord(function.Name) is var word && word != function.Name) words.Add(function.Name, word);
        var first = _graph.Root.Children.FirstOrDefault();
        foreach (var function in missing)
        {
            var (definition, graph) = (Taken(function.Definition, PrefixIn(Root)), Taken(function.Graph, PrefixIn(Root)));
            definition[GraphWords.Defines] = words.GetValueOrDefault(function.Name, function.Name);
            definition[GraphWords.Name] = graph[GraphWords.DefinedBy] = Free(definition[GraphWords.Name]!);
            graph[GraphWords.Name] = Free(graph[GraphWords.Name] ?? GraphPrefix + function.Name);
            for (var at = 0; at < graph.Children.Count; at++)
                if (words.TryGetValue(graph.Children[at].Name, out var word)) graph.Children[at] = Renamed(graph.Children[at], word);
            Put(Root, definition, first);
            Put(Root, graph, first);
        }
        return words;
    }

    /// <summary>The same as an element of another name.</summary>
    private static Markup Renamed(Markup element, string word)
    {
        var renamed = new Markup(word);
        foreach (var (name, value) in element.Attributes) renamed[name] = value;
        renamed.Children.AddRange(element.Children);
        return renamed;
    }
}
