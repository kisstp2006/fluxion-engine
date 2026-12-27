// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Renderer3D;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>A function of a project's own shader file is a node like any other.</summary>
static class OwnNodeTests
{
    private const string File = "res://dirt.fxs", Dirt = """
        float torn(float where) {
            return 0.1 * sin(where * 23.0);
        }

        // Dirt on the lower part of a thing.
        [[node("dirt_below"), name("Dirt from below"), picture]]
        [[colour]] vec3 dirt_below([[colour, name("Surface"), value(0.8, 0.8, 0.8)]] vec3 surface, [[name("Height"), value(0.5)]] float height, [[engine, given(position)]] vec3 where) {
            return mix(vec3(0.2, 0.1, 0.05), surface, smoothstep(height - 0.2, height + 0.2, where.y + torn(where.x)));
        }
        """;

    public static void Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-graph-tests", $"own-{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            using var files = new GameFiles(folder, Path.Combine(folder, "user"));
            WithFaults(files);
            Drawn(files);
            WhileWritten(files);
            Choice(files);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static MaterialGraph Read(OwnNodes own) => MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes($"""
        <materialx version="1.39">
        <fluxion_code name="dirt" type="color3" fluxion_file="{File}" fluxion_function="dirt_below"><input name="height" type="float" value="0.25" /></fluxion_code>
        <open_pbr_surface name="skin" type="surfaceshader"><input name="base_color" type="color3" nodename="dirt" /></open_pbr_surface>
        </materialx>
        """), "one.mtlx"), MaterialX.Target, own);

    private static void Choice(GameFiles files)
    {
        const string lines = "res://lines.fxs";
        files.Lay(lines, """
            // Lines up or across.
            [[node("lines"), name("Lines"), picture]]
            float lines([[name("Way"), choice("across", "up", "aslant"), value(1)]] int way, [[engine, given(position)]] vec3 where) {
                return fract(way == 0 ? where.x : way == 1 ? where.y : where.x + where.y);
            }
            """u8.ToArray());
        MaterialGraph With(string input) => MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes($"""
            <materialx version="1.39">
            <fluxion_code name="lines" type="float" fluxion_file="{lines}" fluxion_function="lines">{input}</fluxion_code>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="specular_roughness" type="float" nodename="lines" /></open_pbr_surface>
            </materialx>
            """), "one.mtlx"), MaterialX.Target, new OwnNodes(files));
        foreach (var (input, number) in ((string, int)[])[("", 1), ("<input name=\"way\" type=\"string\" value=\"across\" />", 0), ("<input name=\"way\" type=\"string\" value=\"aslant\" />", 2)])
        {
            var graph = With(input);
            Expect.True(graph.Problems.Count == 0, Graphs.Problems(graph));
            foreach (var isBeingEdited in (bool[])[false, true])
            {
                var shader = GraphWriter.Write(graph, graph.Materials[0], new() { IsBeingEdited = isBeingEdited }).Shader!;
                Expect.True(shader.Contains($"lines({number}, ") && Graphs.Fault(MaterialX.Target, shader) is null, $"a word goes to the function as its place among them, {number}:\n{shader}");
            }
        }
        var wrong = With("<input name=\"way\" type=\"string\" value=\"round\" />");
        Expect.True(wrong.Problems is [{ Fault: GraphFault.WrongValue, Node.Name: "lines" }] && Graphs.ShaderText(wrong).Contains("lines(1, "), "another word is told, and the usual one counts: " + Graphs.Problems(wrong));
    }

    private static void Drawn(GameFiles files)
    {
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt));
        var own = new OwnNodes(files);
        var graph = Read(own);
        Expect.True(graph.Problems.Count == 0 && graph.Find("dirt")!.Kind is { IsOwn: true, IsOurs: true, Name: "dirt_below", Inputs: [{ Name: "surface" }, { Name: "height" }] }, Graphs.Problems(graph));
        Expect.Equal(string.Join(' ', own.Files), File, "the file is known, so that a change of it is a change of the material");
        var written = Graphs.Write(graph);
        Expect.True(Graphs.Fault(MaterialX.Target, written.Shader!) is null && written.Shader!.Contains("float torn(") && written.Shader.Contains("0.25"), "it goes into the shader with what it calls:\n" + written.Shader);
        var pictures = GraphWriter.WritePictures(graph, graph.Nodes, new() { Folder = "res://" })!;
        Expect.Equal(string.Join(' ', pictures.Nodes), "dirt", "it has a small picture");

        // Another text of it is read once it is told of.
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt.Replace("23.0", "42.0")));
        Expect.True(!Graphs.ShaderText(Read(own)).Contains("42.0"), "a file is read once");
        own.Forget(File);
        Expect.True(Graphs.ShaderText(Read(own)).Contains("42.0"), "and again when it changed");
    }

    private static void WithFaults(GameFiles files)
    {
        // Neither a mistake in it nor a file that is not there takes the material along: the node gives nought, and it is told.
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt.Replace("smoothstep(", "smoothstop(")));
        var own = new OwnNodes(files);
        var wrong = Read(own);
        Expect.True(own.Find(File, "dirt_below") is { Kind: null, Faults: [{ Line: > 0 }, ..] }, "a mistake says its line");
        Expect.True(wrong.Problems is [{ Fault: GraphFault.BadFunction or GraphFault.LostFunction, Node.Name: "dirt" }, ..], Graphs.Problems(wrong));
        Expect.True(Graphs.Write(wrong).Shader is var shader && (shader is null || Graphs.Fault(MaterialX.Target, shader) is null), "what is left is drawn:\n" + shader);

        files.Lay(File, null);
        var lost = Read(new OwnNodes(files));
        Expect.True(lost.Problems is [{ Fault: GraphFault.LostFunction, Node.Name: "dirt" }, ..], Graphs.Problems(lost));
    }

    /// <summary>What is made of a file that has a mistake by now goes on as it was, and is told.</summary>
    private static void WhileWritten(GameFiles files)
    {
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt));
        var before = Graphs.ShaderText(Read(new OwnNodes(files)));
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt.Replace("smoothstep(", "smoothstop(")));
        var wrong = Read(new OwnNodes(files));
        Expect.True(wrong.Problems is [{ Fault: GraphFault.BadFunction, Node.Name: "dirt" }], Graphs.Problems(wrong));
        Expect.Equal(Graphs.ShaderText(wrong), before, "it is drawn as it was without the mistake");
        files.Lay(File, Encoding.UTF8.GetBytes(Dirt.Replace("23.0", "17.0")));
        var mended = Read(new OwnNodes(files));
        Expect.True(mended.Problems.Count == 0 && Graphs.ShaderText(mended).Contains("17.0"), "and mended it is the new one");
    }
}
