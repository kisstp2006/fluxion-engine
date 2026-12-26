// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>What stands on one sheet: the document's own nodes, or those of one of its functions.</summary>
internal sealed class GraphSheet
{
    public List<GraphNode> Nodes { get; } = [];
    public Dictionary<string, GraphNode> ByName { get; } = new(StringComparer.Ordinal);
    public List<GraphValue> Values { get; } = [];
    public List<GraphBox> Boxes { get; } = [];

    /// <summary>Puts a node there, but for one that another has the name of.</summary>
    public bool Add(GraphNode node)
    {
        if (!ByName.TryAdd(node.Name, node)) return false;
        Nodes.Add(node);
        return true;
    }
}

/// <summary>A function that a document makes of nodes: a <c>nodedef</c>, which says what it takes and what it gives, and the <c>nodegraph</c> that names it and holds
/// the nodes. Every node that is called by its name is worked out by them.</summary>
public sealed class GraphFunction
{
    /// <summary>What the node is called that stands for what the function gives: no element of a document can have the name.</summary>
    internal const string EndName = "/end";

    internal GraphFunction(string name, MarkupElement definition, MarkupElement graph) => (Name, Definition, Graph) = (name, definition, graph);

    /// <summary>What a document calls the nodes that are made of it: <c>rust</c>.</summary>
    public string Name { get; }
    /// <summary>What it is called where people see it.</summary>
    public string Title => Definition[GraphWords.Title] is { Length: > 0 } title ? title : Name;
    public MarkupElement Definition { get; }
    public MarkupElement Graph { get; }
    public IReadOnlyList<GraphNode> Nodes => Sheet.Nodes;

    internal GraphSheet Sheet { get; } = new();
    /// <summary>What it gives, as a node: each of its outputs is an input there.</summary>
    internal GraphNode? End { get; set; }

    /// <summary>What the kind of <see cref="End"/> is.</summary>
    internal static NodeKind EndOf(IReadOnlyList<NodeOutput> outputs) => new(GraphWords.Graph, FieldHints.None)
    {
        Inputs = [.. outputs.Select(static output => new NodeInput(output.Name, output.Type, output.Hints))], Types = [GraphType.Several], Group = NodeKind.OwnGroup, IsEnd = true,
    };

    /// <summary>Whether a node of another function is among its own, or among those of one that it is made of.</summary>
    internal bool IsMadeWith(GraphFunction other, HashSet<GraphFunction>? seen = null)
    {
        if (this == other) return true;
        seen ??= [];
        return seen.Add(this) && Nodes.Any(node => node.Kind?.Made?.IsMadeWith(other, seen) == true);
    }

    public override string ToString() => Name;
}
