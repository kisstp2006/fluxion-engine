// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.ShaderCompiler;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>The shader that draws the small pictures of nodes: every graphics API's compiler takes what is written for each node there is, and numbers are
/// changed without another.</summary>
static class PictureTests
{
    public static void Run()
    {
        EachNode();
        Together();
        Numbers();
        Files();
        Limits();
    }

    private static WrittenPictures? Pictures(MaterialGraph graph) => GraphWriter.WritePictures(graph, graph.Nodes, new() { Folder = "res://" });

    private static string? Fault(string shader)
    {
        var compiled = ShaderCompiler.ShaderCompiler.Compile(shader, new ShaderOptions { Targets = ShaderTargets.All });
        return compiled.Ok ? null : compiled.Log;
    }

    private static void EachNode()
    {
        var faults = new ConcurrentBag<string>();
        var tries = from target in Graphs.Targets from kind in NodeLibrary.Shared.All where kind.HasPicture && !kind.IsEnd && target.Has(kind) from type in kind.Types from isJoined in (bool[])[false, true]
                    select (Target: target, Kind: kind, Type: type, IsJoined: isJoined);
        Parallel.ForEach(tries.ToArray(), one =>
        {
            var what = $"{one.Target.Ending} {one.Kind.Name} {one.Type.Word()}{(one.IsJoined ? " joined" : "")}";
            var graph = Graphs.Read(NodeTests.Node(one.Kind, one.Type, one.IsJoined), one.Target);
            if (Pictures(graph) is not { } written) faults.Add($"{what} has no picture");
            else if (!written.Nodes.Contains("tried")) faults.Add($"{what} is not among those shown");
            else if (Fault(written.Shader) is { } fault) faults.Add($"{what}: {fault}\n{written.Shader}");
            Expect.True(true, what);
        });
        if (!faults.IsEmpty) throw new Exception($"{faults.Count} are wrong, as\n{string.Join("\n\n", faults.Order().Take(3))}");
    }

    /// <summary>Many different nodes in one shader do not get into each other's way.</summary>
    private static void Together()
    {
        foreach (var target in Graphs.Targets)
        {
            NodeKind[] kinds = [.. NodeLibrary.Shared.All.Where(kind => kind.HasPicture && !kind.IsEnd && target.Has(kind) && !kind.Inputs.Any(static input => input.Type == GraphType.Picture))];
            foreach (var some in kinds.Chunk(GraphWriter.MostPictures))
            {
                var text = new StringBuilder();
                for (var index = 0; index < some.Length; index++) text.Append(NodeTests.Node(some[index], some[index].Types[^1], isJoined: false).Replace("name=\"tried\"", $"name=\"{some[index].Name}\""));
                var written = Pictures(Graphs.Read(text.ToString(), target))!;
                Expect.Equal(written.Nodes.Count, some.Length, "each of them has a cell");
                Expect.True(Fault(written.Shader) is not { } fault, $"{target.Ending}: {some.Length} nodes in one shader: {Fault(written.Shader)}\n{written.Shader}");
            }
        }
    }

    private static string Mixed(string low, string colour, string offered = "0.25") => $"""
        <nodegraph name="paint">
          <input name="rust" type="float" value="{offered}" />
          <fractal3d name="clouds" type="float"><input name="amplitude" type="float" value="1.5" /></fractal3d>
          <smoothstep name="edge" type="float"><input name="in" type="float" nodename="clouds" /><input name="low" type="float" value="{low}" /><input name="high" type="float" interfacename="rust" /></smoothstep>
          <mix name="both" type="color3"><input name="fg" type="color3" value="{colour}" /><input name="mix" type="float" nodename="edge" /></mix>
          <output name="out" type="color3" nodename="both" />
        </nodegraph>
        <open_pbr_surface name="end" type="surfaceshader"><input name="base_color" type="color3" nodegraph="paint" output="out" /></open_pbr_surface>
        """;

    private static void Numbers()
    {
        WrittenPictures Of(string low, string colour, string offered = "0.25") => Pictures(Graphs.Read(Mixed(low, colour, offered)))!;
        var first = Of("0.1", "0.5, 0.2, 0.1");
        Expect.Equal(string.Join(' ', first.Nodes), "clouds edge both", "the nodes with something to see have a cell, and the end has none");
        foreach (var (other, what) in ((WrittenPictures, string)[])[(Of("0.2", "0.5, 0.2, 0.1"), "a number"), (Of("0.1", "0.1, 0.2, 0.1"), "a colour"), (Of("0.1", "0.5, 0.2, 0.1", "0.5"), "an offered value")])
        {
            Expect.Equal(other.Shader, first.Shader, what + " is changed without another shader");
            Expect.True(!other.Numbers.AsSpan().SequenceEqual(first.Numbers), what + " is among the numbers");
        }
        Expect.True(!first.Moves, "nothing of it moves");
        Expect.True(first.Shader.Contains("sheet_seen(both)"), "light is shown as an eye sees it:\n" + first.Shader);
        var moving = Pictures(Graphs.Read("""<time name="now" type="float" /><sin name="wave" type="float"><input name="in" type="float" nodename="now" /></sin>"""))!;
        Expect.True(moving.Moves, "what reads the time moves");
        var flat = Pictures(Graphs.Read("""<constant name="red" type="color3"><input name="value" type="color3" value="1, 0, 0" /></constant><invert name="other" type="color3"><input name="in" type="color3" nodename="red" /></invert>""", Graph2D.Target))!;
        Expect.True(!flat.Shader.Contains("= vec4(sheet_seen("), "the 2D world's colours are so already:\n" + flat.Shader);
        Expect.True(Pictures(Graphs.Read("""<open_pbr_surface name="end" type="surfaceshader" />""")) is null, "a graph without such nodes has no pictures");
    }

    private static void Files()
    {
        const string Three = """
            <image name="paint" type="color3"><input name="file" type="filename" value="paint.png" colorspace="srgb_texture" /></image>
            <image name="heights" type="float"><input name="file" type="filename" value="heights.png" /></image>
            <image name="none" type="color3" />
            """;
        var written = Pictures(Graphs.Read(Three))!;
        Expect.Equal(string.Join(' ', written.Pictures.Select(static picture => $"{picture.File}:{picture.IsLight}")), "res://paint.png:True res://heights.png:False :True", "each picture and how it is read");
        for (var slot = 0; slot < written.Pictures.Count; slot++) Expect.True(written.Shader.Contains($"texture2d {written.Pictures[slot].Name} : {slot};"), "it is at its slot");
        Expect.True(Pictures(Graphs.Read(Three, Graph2D.Target))!.Pictures.All(static picture => !picture.IsLight), "the 2D world reads colours as they are stored");
    }

    private static void Limits()
    {
        var many = new StringBuilder();
        for (var index = 0; index < GraphWriter.MostPictures + 6; index++) many.Append($"<noise2d name=\"n{index}\" type=\"float\" />");
        Expect.Equal(Pictures(Graphs.Read(many.ToString()))!.Nodes.Count, GraphWriter.MostPictures, "a sheet has so many cells and no more");
        var chain = new StringBuilder("<noise2d name=\"n0\" type=\"float\" />");
        for (var index = 1; index <= GraphWriter.MostWorkedOut + 5; index++) chain.Append($"<sin name=\"n{index}\" type=\"float\"><input name=\"in\" type=\"float\" nodename=\"n{index - 1}\" /></sin>");
        var graph = Graphs.Read(chain.ToString());
        var written = GraphWriter.WritePictures(graph, [graph.Nodes[^1], graph.Nodes[10]])!;
        Expect.Equal(string.Join(' ', written.Nodes), "n10", "one that hangs from too many others is left out, and the next one is not");
    }
}
