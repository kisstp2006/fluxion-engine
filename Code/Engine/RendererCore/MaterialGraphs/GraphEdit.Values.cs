// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>The values that a graph offers, and the boxes that nodes stand in.</summary>
public sealed partial class GraphEdit
{
    /// <summary>What holds the offered values: what a function takes stands in its definition. Otherwise only a <c>nodegraph</c> can have them, so one is made where the
    /// document has none.</summary>
    private Part GraphOfValues()
    {
        if (_graph.Inside is { } function) return function.Definition;
        if (!IsRoot(Sheet)) return Sheet;
        var graph = Put(Root, new(GraphWords.Graph) { [GraphWords.Name] = Free("NG_" + (_graph.Materials.Count > 0 ? _graph.Materials[0].Name : "values")) }, _graph.Root.Children.FirstOrDefault());
        return Sheet = graph;
    }

    private Part ElementOf(GraphValue value) => value.Element;

    /// <summary>Makes an offered value of what stands in an input, and says what it is called: materials that go on from the graph can say another. Where the node
    /// stands outside the graph that has the values, a node for the value stands before it.</summary>
    /// <param name="title">What people read; the input's own name where it is left out.</param>
    public string Offer(string node, string input, string title)
    {
        var thing = Find(node);
        var about = thing.Kind?.Input(input) ?? throw new ArgumentException($"{node} has no input \"{input}\"");
        var type = about.TypeIn(thing.Type);
        var old = InputOf(thing, input);
        var text = (old is { } its ? Of(its, GraphWords.Value) : null) ?? about.UsualText(thing.Type);
        var graph = GraphOfValues();
        var name = Free(title);
        var value = new Markup(GraphWords.Input) { [GraphWords.Name] = name, [GraphWords.Type] = type.Word(), [GraphWords.Value] = text };
        if (title != name) value[GraphWords.Title] = title;
        if (old is { } picture && type == GraphType.Picture)
        {
            foreach (var attribute in (string[])[GraphWords.Space, GraphWords.Asset]) value[attribute] = Of(picture, attribute);
            SetPath(value, PathIn(thing, picture), PrefixIn(graph));
        }
        if (about.Hints.Get<RangeAttribute>() is { } range) (value[GraphWords.Least], value[GraphWords.Most]) = (Number((float)range.Minimum), Number((float)range.Maximum));
        else if (about.Hints.Get<UsualAttribute>() is { } usual) (value[GraphWords.UsualLeast], value[GraphWords.UsualMost]) = (Number((float)usual.Minimum), Number((float)usual.Maximum));
        Put(graph, value, FirstNodeOf(graph));
        TakeValue(thing, about, graph, name, type);
        return name;
    }

    /// <summary>Whether an offered value comes to this node only by a node of its own, as it stands outside of the graph that has the values.</summary>
    public bool TakesValuesByNode(string node) => (_graph.Inside?.Graph ?? Sheet) is var home && (IsRoot(home) || Find(node).Home != home);

    /// <summary>Has an input take an offered value.</summary>
    public void Take(string node, string input, GraphValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var thing = Find(node);
        TakeValue(thing, thing.Kind?.Input(input) ?? throw new ArgumentException($"{node} has no input \"{input}\""), value.Element.Parent!, value.Name, value.Type);
    }

    private void TakeValue(Thing thing, NodeInput input, Part graph, string value, GraphType type)
    {
        if (graph.Word == GraphWords.Definition) graph = _graph.Inside!.Graph;
        if (thing.Home == graph)
        {
            var element = ElementOf(thing, input);
            LetGo(thing.Home, element);
            foreach (var attribute in (string[])[GraphWords.Value, GraphWords.Asset, GraphWords.Space, GraphWords.Prefix]) Set(element, attribute, null);
            SayType(thing, input, element, type);
            Set(element, GraphWords.FromValue, value);
            return;
        }
        var constant = _graph.KindOfWord(ConstantWord) ?? throw new InvalidOperationException("there is no node for a value");
        var node = Free(value + "_value");
        var written = new Markup(ConstantWord) { [GraphWords.Name] = node, [GraphWords.Type] = type.Word() };
        if (PlaceBefore(thing) is var (across, down)) (written[GraphWords.Across], written[GraphWords.Down]) = (Number(across), Number(down));
        var made = Put(graph, written);
        Put(made, new(GraphWords.Input) { [GraphWords.Name] = GraphWords.Value, [GraphWords.Type] = type.Word(), [GraphWords.FromValue] = value });
        _things[node] = new(node, made, graph, constant) { Type = type };
        Join(node, null, thing.Name, input.Name);
    }

    private const string ConstantWord = "constant";
    /// <summary>How far before a node the one stands that is made for it, in the document's measure.</summary>
    private const float BesideOf = 1.75f;

    private float Place(Part element, string attribute) => float.TryParse(Of(element, attribute), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var place) ? place : 0;

    /// <summary>Puts a value among the offered ones that nothing takes yet, and says what it is called.</summary>
    public string AddValue(string title, GraphType type)
    {
        var graph = GraphOfValues();
        var name = Free(title);
        var value = new Markup(GraphWords.Input) { [GraphWords.Name] = name, [GraphWords.Type] = type.Word(), [GraphWords.Value] = type.Count() > 0 ? GraphTypes.Text(new float[type.Count()], type) : "" };
        if (title != name) value[GraphWords.Title] = title;
        Put(graph, value, FirstNodeOf(graph));
        return name;
    }

    /// <summary>What a value is where a material says nothing, a colour as light.</summary>
    public void Give(GraphValue value, string text)
    {
        var element = ElementOf(value);
        Set(element, GraphWords.Value, text);
        SayLight(element, value.Type);
    }

    public void GivePicture(GraphValue value, string path, string? id, string? space)
    {
        var element = ElementOf(value);
        SetPath(element, path, PrefixIn(value.Element.Parent!));
        Set(element, GraphWords.Space, space);
        Set(element, GraphWords.Asset, id);
    }

    /// <summary>Says something of a value: its title, its section, its range, what it is for (<see cref="GraphWords"/>). Null takes it away.</summary>
    /// <remarks>Its name stays with its title: the materials that go on from the graph know it by that.</remarks>
    public void Say(GraphValue value, string attribute, string? text) => Set(ElementOf(value), attribute, text is { Length: > 0 } ? text : null);

    /// <summary>Puts a value before another; behind all of them for null.</summary>
    public void Move(GraphValue value, GraphValue? before)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value == before) return;
        var (element, graph) = (value.Element, value.Element.Parent!);
        var behind = before is not null && before.Element.Parent == graph ? before.Element : graph.Children.FirstOrDefault(child => child.Name != GraphWords.Input);
        var moved = Markup.Like(element);
        _removed.Add(element);
        Put(graph, moved, behind);
    }

    /// <summary>Offers a value no more: what took it has what it was.</summary>
    public void Remove(GraphValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Part element = value.Element, graph = value.Element.Parent!;
        var usual = (string[])[GraphWords.Value, GraphWords.Space, GraphWords.Asset];
        if (_graph.Inside is { } function) ForgetInCallers(function, value.Name);
        foreach (var (_, input) in Joined(_graph.Inside?.Graph ?? graph).ToList())
        {
            if (Of(input, GraphWords.FromValue) != value.Name) continue;
            Set(input, GraphWords.FromValue, null);
            foreach (var attribute in usual) Set(input, attribute, Of(element, attribute));
            if (value is { Type: GraphType.Picture, Text.Length: > 0 }) SetPath(input, DocumentPaths.WithPrefix(value.Element, value.Text), PrefixIn(_graph.Inside?.Graph ?? graph));
        }
        Take(graph, element);
    }

    // ---- Boxes

    /// <summary>Puts a box on the sheet, and says what it is called.</summary>
    /// <param name="colour">Three numbers as a document writes them, or null for none of its own.</param>
    public string AddBox(string title, float across, float down, float width, float height, string? colour = null)
    {
        var name = Free("box");
        var home = Sheet;
        // Before the nodes, as it lies under them.
        Put(home, new(GraphWords.Box) { [GraphWords.Name] = name, [GraphWords.Across] = Number(across), [GraphWords.Down] = Number(down), [BoxWidth] = Number(width), [BoxHeight] = Number(height), [GraphWords.Doc] = title, [BoxColour] = colour },
            FirstNodeOf(home));
        return name;
    }

    internal const string BoxWidth = "width", BoxHeight = "height", BoxColour = "uicolor";

    public void SetBox(GraphBox box, float across, float down, float width, float height)
    {
        ArgumentNullException.ThrowIfNull(box);
        Set(box.Element, GraphWords.Across, Number(across));
        Set(box.Element, GraphWords.Down, Number(down));
        Set(box.Element, BoxWidth, Number(width));
        Set(box.Element, BoxHeight, Number(height));
    }

    public void SetBox(GraphBox box, string title, string? colour)
    {
        ArgumentNullException.ThrowIfNull(box);
        Set(box.Element, GraphWords.Doc, title);
        Set(box.Element, BoxColour, colour);
    }

    public void Remove(GraphBox box)
    {
        ArgumentNullException.ThrowIfNull(box);
        _removed.Add(box.Element);
    }
}
