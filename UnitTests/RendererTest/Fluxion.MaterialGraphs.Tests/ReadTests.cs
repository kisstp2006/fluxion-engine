// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>What stands on a sheet, what is joined to what, and what is wrong with it.</summary>
static class ReadTests
{
    public static void Run()
    {
        Wires();
        Offered();
        Functions();
        Faults();
        Circles();
        Materials();
    }

    private static void Wires()
    {
        var graph = Graphs.Read("""
            <nodegraph name="paint">
              <noise2d name="spots" type="float" xpos="1.5" ypos="-2" />
              <mix name="both" type="color3">
                <input name="fg" type="color3" value="1, 0, 0" />
                <input name="mix" type="float" nodename="spots" />
              </mix>
              <output name="out" type="color3" nodename="both" />
            </nodegraph>
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" nodegraph="paint" output="out" />
              <input name="specular_roughness" type="float" nodename="spots" />
            </open_pbr_surface>
            <surfacematerial name="Paint" type="material"><input name="surfaceshader" type="surfaceshader" nodename="skin" /></surfacematerial>
            """);
        Expect.Equal(string.Join(' ', graph.Nodes.Select(static node => node.Name)), "spots both skin Paint", "the nodes stand in the order of the file");
        Expect.True(graph.Find("spots") is { Across: 1.5f, Down: -2 }, "a node stands where the document says");
        Expect.True(graph.Find("both")!.Across is null, "and nowhere where it does not");
        Expect.Equal(graph.Find("skin")!.Input("base_color")!.From!.Value.Node.Name, "both", "a wire goes through the output of a graph");
        Expect.Equal(graph.Find("both")!.Input("mix")!.From!.Value.Node.Name, "spots", "a wire inside a graph");
        Expect.Equal(graph.Find("both")!.Input("fg")!.Text, "1, 0, 0", "an input has its own value");
        Expect.True(graph.Find("both")!.Input("bg")!.IsUsual, "an input that nobody speaks of is as usual");
        // The node is in the graph, and the surface out of it: the wire has no way.
        Expect.Equal(graph.Problems.Count, 1, "one wire is lost: " + Graphs.Problems(graph));
        Expect.True(graph.Problems[0] is { Fault: GraphFault.LostWire, Line: 12, Input: "specular_roughness", Node.Name: "skin" }, "and it says where: " + graph.Problems[0]);
        Expect.True(graph.Material("Paint") is { Surface.Name: "skin", Displacement: null }, "the material wears the surface");
        Expect.Equal(string.Join(' ', graph.NodesOf(graph.Material(null)!).Select(static node => node.Name).Order(StringComparer.Ordinal)), "Paint both skin spots", "all that a material is made of");
        // A number may go where three are taken, and a colour not where a number is.
        var wrong = Graphs.Read("""
            <constant name="red" type="color3"><input name="value" type="color3" value="1, 0, 0" /></constant>
            <constant name="half" type="float"><input name="value" type="float" value="0.5" /></constant>
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_color" type="float" nodename="half" />
              <input name="base_metalness" type="color3" nodename="red" />
            </open_pbr_surface>
            """);
        Expect.True(wrong.Problems is [{ Fault: GraphFault.WrongType, Input: "base_metalness" }], "only the colour does not fit: " + Graphs.Problems(wrong));
        Expect.True(wrong.Find("skin")!.Input("base_metalness") is { From: null, Misfit.Node.Name: "red" }, "and its wire is left out, but not forgotten: a sheet shows it");
    }

    private static void Offered()
    {
        var graph = Graphs.Read("""
            <nodegraph name="paint">
              <input name="rust" type="color3" value="0.4, 0.2, 0.1" uiname="Rust" uifolder="Metal" />
              <input name="amount" type="float" value="0.5" uimin="0" uimax="2" />
              <mix name="both" type="color3">
                <input name="fg" type="color3" interfacename="rust" />
                <input name="mix" type="float" interfacename="amount" />
                <input name="bg" type="color3" interfacename="gone" />
              </mix>
              <output name="out" type="color3" nodename="both" />
            </nodegraph>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="base_color" type="color3" nodegraph="paint" /></open_pbr_surface>
            """);
        Expect.Equal(string.Join(' ', graph.Values.Select(static value => $"{value.Name}:{value.Type.Word()}")), "rust:color3 amount:float", "the values that the graph offers");
        Expect.Equal(graph.Find("both")!.Input("fg")!.Offered!.Name, "rust", "an input takes one");
        Expect.True(graph.Problems is [{ Fault: GraphFault.LostWire, Input: "bg" }], "one that is not there is told: " + Graphs.Problems(graph));
    }

    public const string TwiceNoise = """
        <nodedef name="ND_twice" node="twice" nodegroup="own" uiname="Twice">
          <input name="size" type="float" value="3" />
          <input name="tint" type="color3" value="1, 1, 1" />
          <output name="colour" type="color3" /><output name="height" type="float" />
        </nodedef>
        <nodegraph name="NG_twice" nodedef="ND_twice">
          <texcoord name="where" type="vector2" />
          <multiply name="placed" type="vector2"><input name="in1" type="vector2" nodename="where" /><input name="in2" type="float" interfacename="size" /></multiply>
          <noise2d name="spots" type="float"><input name="texcoord" type="vector2" nodename="placed" /></noise2d>
          <multiply name="painted" type="color3"><input name="in1" type="color3" interfacename="tint" /><input name="in2" type="float" nodename="spots" /></multiply>
          <output name="colour" type="color3" nodename="painted" /><output name="height" type="float" nodename="spots" />
        </nodegraph>

        """;

    private static void Functions()
    {
        var graph = Graphs.Read(TwiceNoise + """
            <twice name="one" type="multioutput"><input name="size" type="float" value="8" /></twice>
            <open_pbr_surface name="skin" type="surfaceshader">
              <input name="base_color" type="color3" nodename="one" output="colour" />
              <input name="specular_roughness" type="float" nodename="one" output="height" />
            </open_pbr_surface>
            """);
        Expect.Equal(Graphs.Problems(graph), "", "a function made of nodes is a node");
        Expect.Equal(string.Join(' ', graph.Nodes.Select(static node => node.Name)), "one skin", "what it is made of does not stand on the sheet");
        var one = graph.Find("one")!;
        Expect.Equal(string.Join(' ', one.Kind!.Outputs.Select(static output => output.Name)), "colour height", "it has its outputs");
        Expect.Equal(string.Join(' ', one.Inputs.Select(static input => $"{input.Name}={input.Text}")), "size=8 tint=", "and its inputs");
    }

    private static void Faults()
    {
        static GraphProblem Only(string inside, GraphFault fault, GraphTarget? target = null)
        {
            var graph = Graphs.Read(inside, target);
            Expect.True(graph.Problems.Any(problem => problem.Fault == fault), $"{fault} is told: {Graphs.Problems(graph)}");
            return graph.Problems.First(problem => problem.Fault == fault);
        }
        const string Skin = "<open_pbr_surface name=\"skin\" type=\"surfaceshader\" />";
        Expect.Equal(Only(Skin + "<whirl name=\"a\" type=\"float\" />", GraphFault.UnknownNode).Message, "no node is called \"whirl\" here: nought is taken in its place", "a node that nobody knows");
        // What a pass alone has means nothing on a surface.
        Only(Skin + "<screen_picture name=\"a\" type=\"color3\" />", GraphFault.UnknownNode);
        Expect.Equal(Graphs.Read("<screen_picture name=\"a\" type=\"color3\" /><picture_pass name=\"end\" type=\"surfaceshader\" />", GraphPass.Target).Problems.Count, 0, "it is known where it means something");
        Only(Skin + "<add name=\"a\" type=\"float\" /><add name=\"a\" type=\"float\" />", GraphFault.SameName);
        Expect.True(Only(Skin + "\n<add name=\"a\" type=\"float\">\n<input name=\"in1\" type=\"float\" value=\"many\" /></add>", GraphFault.WrongValue) is { Line: 4, Input: "in1" }, "a value that is no number, by its line");
        Expect.True(!Only(Skin + "<add name=\"a\" type=\"float\"><input name=\"in9\" type=\"float\" value=\"1\" /></add>", GraphFault.LostInput).IsFault, "an input that a node has not is only told");
        Only("<add name=\"a\" type=\"float\" />", GraphFault.NoEnd);
        Only(Skin + "<fluxion_code name=\"a\" type=\"float\" fluxion_file=\"res://a.fxs\" />", GraphFault.LostFunction);
        foreach (var fault in Enum.GetValues<GraphFault>()) Expect.True(new GraphProblem(fault, 1, null, null, ["a", "b", "c"]).Message.Length > 0, $"{fault} has a sentence");
    }

    private static void Circles()
    {
        var graph = Graphs.Read("""
            <add name="a" type="float"><input name="in1" type="float" nodename="c" /></add>
            <add name="b" type="float"><input name="in1" type="float" nodename="a" /></add>
            <add name="c" type="float"><input name="in1" type="float" nodename="b" /></add>
            <add name="self" type="float"><input name="in1" type="float" nodename="self" /><input name="in2" type="float" nodename="a" /></add>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="base_metalness" type="float" nodename="self" /></open_pbr_surface>
            """);
        Expect.Equal(graph.Problems.Count(static problem => problem.Fault == GraphFault.Circle), 2, "both circles are found: " + Graphs.Problems(graph));
        Expect.True(graph.Problems.Any(static problem => problem.About[0].Split(", ").Order(StringComparer.Ordinal).SequenceEqual(["a", "b", "c"])), "with every node that is in one: " + Graphs.Problems(graph));
        Expect.True(Graphs.Fault(MaterialX.Target, Graphs.Write(graph).Shader!) is null, "and with one wire of each cut it is drawn");
        // One node may be reached by many ways, which is no circle.
        var wide = Graphs.Read("""
            <noise2d name="a" type="float" />
            <add name="b" type="float"><input name="in1" type="float" nodename="a" /><input name="in2" type="float" nodename="a" /></add>
            <add name="c" type="float"><input name="in1" type="float" nodename="a" /><input name="in2" type="float" nodename="b" /></add>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="base_metalness" type="float" nodename="c" /></open_pbr_surface>
            """);
        Expect.Equal(Graphs.Problems(wide), "", "several ways to a node are no circle");
    }

    private static void Materials()
    {
        var graph = Graphs.Read("""
            <open_pbr_surface name="a" type="surfaceshader"><input name="base_color" type="color3" value="1, 0, 0" /></open_pbr_surface>
            <open_pbr_surface name="b" type="surfaceshader"><input name="base_color" type="color3" value="0, 0, 1" /></open_pbr_surface>
            <surfacematerial name="Red" type="material"><input name="surfaceshader" type="surfaceshader" nodename="a" /></surfacematerial>
            <surfacematerial name="Blue" type="material"><input name="surfaceshader" type="surfaceshader" nodename="b" /></surfacematerial>
            <surfacematerial name="None" type="material" />
            """);
        Expect.Equal(string.Join(' ', graph.Materials.Select(static material => material.Name)), "Red Blue None", "each material by its name");
        Expect.True(graph.Problems is [{ Fault: GraphFault.NoEnd, Node.Name: "None" }], "one without a surface is told: " + Graphs.Problems(graph));
        Expect.Equal(graph.Material("Blue")!.Surface!.Name, "b", "found by its name");
        Expect.True(graph.Material("blue") is null, "which is written as it is");
        var bare = Graphs.Read("<sprite_surface name=\"end\" type=\"surfaceshader\" />", Graph2D.Target);
        Expect.True(bare.Materials is [{ Name: "end", Itself: null }], "an end alone is a material");
    }
}
