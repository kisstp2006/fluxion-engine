// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>Nodes as a text that can be put into a graph, the same one or another: it is a small document itself.</summary>
public sealed partial class GraphEdit
{
    /// <summary>Nodes and boxes of a graph as a text. What they are joined to is said too, by its name on the sheet.</summary>
    public static string Copy(MaterialGraph graph, IEnumerable<string> nodes, IEnumerable<GraphBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var copy = new Markup(GraphWords.Document) { ["version"] = GraphWords.Version };
        foreach (var box in boxes) copy.Children.Add(Markup.Like(box.Element));
        foreach (var name in nodes)
        {
            if (graph.Find(name) is not { } node || node.Element.Name == GraphWords.Graph) continue;
            if (node.Kind?.Made is { } function) TakeAlong(copy, function);
            var made = Taken(node.Element, "");
            made[GraphWords.Name] = node.Name;
            foreach (var input in made.Children)
            {
                if (input.Name != GraphWords.Input || node.Input(input[GraphWords.Name] ?? "") is not { } its) continue;
                foreach (var attribute in (string[])[GraphWords.FromNode, GraphWords.FromGraph, GraphWords.FromOutput]) input[attribute] = null;
                if (its.From is { } wire)
                {
                    input[GraphWords.FromValue] = null;
                    input[GraphWords.FromNode] = wire.Node.Name;
                    if (wire.Node.Kind is { Outputs.Count: > 1 }) input[GraphWords.FromOutput] = wire.Output.Name;
                }
                // Another graph may have no value of the name, and then it is what it was.
                else if (its.Offered is { } value) input[GraphWords.Value] = value.Text;
            }
            copy.Children.Add(made);
        }
        return copy.ToString();
    }

    /// <summary>Whether a text is one that <see cref="Paste"/> takes: a document of materials.</summary>
    public static bool IsCopy(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains('<' + GraphWords.Document, StringComparison.Ordinal) && TryRead(text) is { Name: GraphWords.Document };
    }

    private static MarkupElement? TryRead(string text)
    {
        try
        {
            return MarkupText.Read(Encoding.UTF8.GetBytes(text), "").Root;
        }
        catch (SceneTextException)
        {
            return null;
        }
    }

    /// <summary>Puts what <see cref="Copy"/> said on the sheet, the upper left of it at a place, and gives the names of the new nodes.</summary>
    /// <param name="keepsOutside">Whether a new node is joined to what the old one was joined to, where that was not copied with it.</param>
    public IReadOnlyList<string> Paste(string copy, float across, float down, bool keepsOutside)
    {
        if (TryRead(copy) is not { } root) return [];
        var copied = _graph.Read(MarkupText.Read(Encoding.UTF8.GetBytes(copy), ""));
        var functions = PasteFunctions(copied);
        var prefix = PrefixIn(Sheet);
        // A document has its nodes in graphs too.
        var elements = root.Children.SelectMany(static child => child.Name == GraphWords.Graph && child[GraphWords.DefinedBy] is null ? child.Children : [child]).Where(static child => child.Name == GraphWords.Box || MaterialGraph.IsNode(child)).ToList();
        if (elements.Count == 0) return [];
        var (left, top) = (elements.Min(element => Place(element, GraphWords.Across)), elements.Min(element => Place(element, GraphWords.Down)));
        var called = new Dictionary<string, string>(StringComparer.Ordinal);
        var made = new List<string>();
        foreach (var element in elements)
        {
            var one = functions.TryGetValue(element.Name, out var word) ? Renamed(Taken(element, prefix), word) : Taken(element, prefix);
            var name = one[GraphWords.Name] = Free(element[GraphWords.Name] is { } its && its != element.Name ? its : one.Name);
            one[GraphWords.Across] = Number(Place(element, GraphWords.Across) - left + across);
            one[GraphWords.Down] = Number(Place(element, GraphWords.Down) - top + down);
            if (element.Name == GraphWords.Box)
            {
                Put(Sheet, one, FirstNodeOf(Sheet));
                continue;
            }
            foreach (var input in one.Children)
                foreach (var attribute in (string[])[GraphWords.FromNode, GraphWords.FromGraph, GraphWords.FromOutput, GraphWords.FromValue]) input[attribute] = null;
            one.Children.RemoveAll(static input => input.Name == GraphWords.Input && input[GraphWords.Value] is null);
            var kind = copied.Find(element[GraphWords.Name] ?? "")?.Kind;
            // A function has no surface.
            if (_graph.Inside is not null && kind is { IsEnd: true }) continue;
            var home = kind is { IsEnd: true } ? Root : Sheet;
            _things[name] = new(name, one, home, kind) { Type = GraphTypes.Of(element[GraphWords.Type]) };
            Put(home, one);
            called.TryAdd(element[GraphWords.Name] ?? "", name);
            made.Add(name);
        }
        foreach (var element in elements)
        {
            if (!called.TryGetValue(element[GraphWords.Name] ?? "", out var name) || _things[name].Kind is not { } kind) continue;
            foreach (var input in element.Children)
            {
                if (input.Name != GraphWords.Input || input[GraphWords.Name] is not { } given || kind.Input(given) is null) continue;
                if (input[GraphWords.FromNode] is { } from)
                {
                    var source = called.GetValueOrDefault(from) ?? (keepsOutside && _graph.Find(from) is not null && !_removed.Contains(_graph.Find(from)!.Element) ? from : null);
                    if (source is not null) Join(source, input[GraphWords.FromOutput], name, given);
                }
                else if (input[GraphWords.FromValue] is { } value && _graph.Values.FirstOrDefault(offered => offered.Name == value) is { } known && known.Type == GraphTypes.Of(input[GraphWords.Type])) Take(name, given, known);
            }
        }
        return made;
    }
}
