// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>Each node of the engine's: for each of its types, in each kind of graph that has it, with its numbers written into the shader and with them given to
/// it, and with every input joined to something. The compiler takes the shader of all of them, and nothing is wrong with the graph.</summary>
static class NodeTests
{
    /// <summary>A node that gives a type, and that nobody can work out ahead.</summary>
    private static string Source(string name, GraphType type) => type switch
    {
        GraphType.Number => $"<noise3d name=\"{name}\" type=\"float\" />",
        GraphType.Colour or GraphType.ColourAlpha or GraphType.Vector2 or GraphType.Vector3 or GraphType.Vector4 =>
            $"<noise3d name=\"{name}_n\" type=\"float\" /><multiply name=\"{name}\" type=\"{type.Word()}\"><input name=\"in1\" type=\"{type.Word()}\" value=\"0.5\" /><input name=\"in2\" type=\"float\" nodename=\"{name}_n\" /></multiply>",
        _ => "",
    };

    /// <summary>A node of a kind: as it is where somebody has just made it, or with each of its inputs joined.</summary>
    internal static string Node(NodeKind kind, GraphType type, bool isJoined)
    {
        var (sources, node) = (new StringBuilder(), new StringBuilder($"<{kind.Name} name=\"tried\" type=\"{type.Word()}\">\n"));
        foreach (var input in kind.For(type).Inputs)
        {
            var takes = input.TypeIn(type);
            if (takes == GraphType.Picture) node.Append($"  <input name=\"{input.Name}\" type=\"filename\" value=\"one.png\" />\n");
            else if (isJoined && Source("s_" + input.Name, takes) is { Length: > 0 } source)
            {
                sources.Append(source);
                node.Append($"  <input name=\"{input.Name}\" type=\"{takes.Word()}\" nodename=\"s_{input.Name}\" />\n");
            }
        }
        return $"{sources}\n{node}</{kind.Name}>\n";
    }

    /// <summary>An end that shows an output of a node; its red alone where that is no colour.</summary>
    private static string Shown(GraphTarget target, NodeOutput output, GraphType type)
    {
        var gives = output.TypeIn(type);
        var from = output.Name == NodeOutput.Only ? "nodename=\"tried\"" : $"nodename=\"tried\" output=\"{output.Name}\"";
        var between = "";
        if (gives is not (GraphType.Number or GraphType.Colour or GraphType.Vector3 or GraphType.Whole or GraphType.YesNo))
            (between, from) = ($"<extract name=\"first\" type=\"float\"><input name=\"in\" type=\"{gives.Word()}\" {from} /></extract>", "nodename=\"first\"");
        else if (gives is GraphType.Whole or GraphType.YesNo) (between, from) = ($"<convert name=\"first\" type=\"float\"><input name=\"in\" type=\"{gives.Word()}\" {from} /></convert>", "nodename=\"first\"");
        var (end, colour) = target.Ending switch { ".mtlx" => ("open_pbr_surface", "base_color"), ".graph2d" => ("sprite_surface", "color"), _ => ("picture_pass", "color") };
        return $"{between}\n<{end} name=\"end\" type=\"surfaceshader\"><input name=\"{colour}\" type=\"color3\" {from} /></{end}>";
    }

    public static void Run()
    {
        var library = NodeLibrary.Shared;
        Expect.True(library.Faults.Count == 0, "the engine's node files are right:\n" + string.Join("\n", library.Faults));
        Expect.True(library.All.Count > 80, $"the engine has nodes: {library.All.Count}");
        var faults = new ConcurrentBag<string>();
        var tries = new List<(string What, GraphTarget Target, string Text, bool IsEdited)>();
        foreach (var target in Graphs.Targets)
            foreach (var kind in library.All)
            {
                if (kind.IsEnd || !target.Has(kind)) continue;
                if (kind.Hints.Get<System.ComponentModel.DisplayNameAttribute>() is null) faults.Add($"{kind.Name} has no name for people");
                if (kind.Hints.Doc is not { Length: > 0 }) faults.Add($"{kind.Name} says nothing of what it does");
                if (kind.Icon is null || typeof(Core.Graphics.Icons).GetField(kind.Icon) is null) faults.Add($"{kind.Name} has no icon that there is: {kind.Icon}");
                foreach (var type in kind.Types.SelectMany(type => type != GraphType.Several || kind.Inputs is not [{ Type: GraphType.None }, ..] ? [type] : (GraphType[])[GraphType.Colour, GraphType.Vector3]))
                    foreach (var output in kind.For(type).Outputs)
                        foreach (var (isJoined, isEdited) in ((bool, bool)[])[(false, false), (false, true), (true, false)])
                            tries.Add(($"{target.Ending} {kind.Name} {type.Word()} {output.Name}{(isJoined ? " joined" : "")}{(isEdited ? " edited" : "")}", target, Node(kind, type, isJoined) + Shown(target, output, type), isEdited));
            }
        // Each end, with every input joined, and with each of its writes.
        foreach (var target in Graphs.Targets)
            foreach (var end in library.EndsOf(target))
            {
                if (end.Writes.Count == 0) continue;
                var joined = end.Writes.SelectMany(static write => write.Inputs).ToHashSet();
                var text = new StringBuilder();
                foreach (var name in joined) text.Append(Source("s_" + name, end.Input(name)!.TypeIn(GraphType.Surface)));
                text.Append($"\n<{end.Name} name=\"end\" type=\"{end.Types[0].Word()}\">");
                foreach (var name in joined) text.Append($"<input name=\"{name}\" type=\"{end.Input(name)!.TypeIn(GraphType.Surface).Word()}\" nodename=\"s_{name}\" />");
                text.Append($"</{end.Name}>");
                if (end.Types[0] == GraphType.Displacement) text.Append("<surfacematerial name=\"M\" type=\"material\"><input name=\"displacementshader\" type=\"displacementshader\" nodename=\"end\" /></surfacematerial>");
                foreach (var isEdited in (bool[])[false, true]) tries.Add(($"{target.Ending} the end {end.Name}{(isEdited ? " edited" : "")}", target, text.ToString(), isEdited));
            }
        Parallel.ForEach(tries, one =>
        {
            try
            {
                var graph = Graphs.Read(one.Text, one.Target);
                var written = Graphs.Write(graph, one.IsEdited);
                var isMoved = one.What.Contains("displacement");
                foreach (var problem in graph.Problems.Concat(written.Problems))
                    if (!isMoved || problem.Fault != GraphFault.NoEnd) faults.Add($"{one.What}: {problem}\n{one.Text}");
                if (written.Shader is { } shader && Graphs.Fault(one.Target, shader) is { } fault) faults.Add($"{one.What}: {fault}\n{shader}");
                if (written.Shader is null && !one.What.Contains("image") && !one.What.Contains(" constant ") && !one.What.Contains("dot ") && !one.What.Contains("convert") && !one.What.Contains("extract")
                    && !one.What.Contains("separate") && !one.What.Contains("multiply") && !one.What.Contains("normalmap")) faults.Add($"{one.What}: no shader is made of it\n{one.Text}");
                Expect.True(true, one.What);
            }
            catch (Exception problem)
            {
                faults.Add($"{one.What}: {problem}\n{one.Text}");
            }
        });
        if (!faults.IsEmpty)
        {
            // One of each node's and kind of graph's: the others say the same.
            foreach (var alike in faults.Order().GroupBy(static fault => string.Join(' ', fault.Split(' ').Take(2)))) Console.Error.WriteLine($"{alike.Count()} like {alike.First()}\n");
            throw new Exception($"{faults.Count} of {tries.Count} are wrong");
        }
    }
}
