// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Scripting;
using Fluxion.Renderer3D;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>Changes of a graph as changes of its text.</summary>
static class EditTests
{
    private const string Crate = """
        <?xml version="1.0"?>
        <!-- Made by hand. -->
        <materialx version="1.39">
          <nodegraph name="NG_crate">
            <input name="rust" type="float" value="0.8" uiname="Rust"/>
            <image name="picture" type="color3" xpos="0" ypos="0">
              <input name="file" type="filename" value="crate.png" colorspace="srgb_texture"/>
            </image>
            <fractal3d name="spots" type="float" xpos="0" ypos="2"/>   <!-- where the rust is -->
            <mix name="colour" type="color3" xpos="3" ypos="0">
              <input name="bg" type="color3" nodename="picture"/>
              <input name="fg" type="color3" value="0.2, 0.04, 0.01"/>
              <input name="mix" type="float" nodename="spots"/>
            </mix>
            <output name="colour_out" type="color3" nodename="colour"/>
          </nodegraph>
          <open_pbr_surface name="SR_crate" type="surfaceshader" xpos="4.5" ypos="0">
            <input name="base_color" type="color3" nodegraph="NG_crate" output="colour_out"/>
            <input name="specular_roughness" type="float" value="0.7"/>
          </open_pbr_surface>
          <surfacematerial name="Crate" type="material" xpos="6" ypos="0">
            <input name="surfaceshader" type="surfaceshader" nodename="SR_crate"/>
          </surfacematerial>
        </materialx>
        """;

    private static void Same(string wanted, string value, string what) => Expect.Equal(value, wanted, what);

    private static MaterialGraph Read(string text) => MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")), "crate.mtlx"), MaterialX.Target);
    private static MaterialGraph Again(GraphEdit edit) => MaterialGraph.Read(edit.Done(), MaterialX.Target);
    private static string FromOf(MaterialGraph graph, string node, string input) => graph.Find(node)?.Input(input)?.From is { } wire ? wire.Node.Name + (wire.Node.Kind!.Outputs.Count > 1 ? "." + wire.Output.Name : "") : "";

    private static MaterialGraph Changed(MaterialGraph graph, Action<GraphEdit> change)
    {
        var edit = new GraphEdit(graph);
        change(edit);
        var made = Again(edit);
        Same("", Graphs.Problems(made), "nothing is wrong after a change:\n" + made.Text);
        return made;
    }

    /// <summary>A colour is read and given as light, whatever the document has its colours in.</summary>
    private static void Colours()
    {
        const string Inside = """
            <materialx version="1.39" colorspace="srgb_texture">
              <nodegraph name="NG">
                <input name="rust" type="color3" value="0.5, 0.5, 0.5"/>
                <constant name="red" type="color3"><input name="value" type="color3" value="0.5, 0, 1" colorspace="g22_rec709"/></constant>
                <constant name="wet" type="color3"><input name="value" type="color3" value="0.5, 0.5, 0.5"/></constant>
                <constant name="far" type="vector3"><input name="value" type="vector3" value="0.5, 0.5, 0.5"/></constant>
              </nodegraph>
            </materialx>
            """;
        static string Words(float[] numbers) => string.Join(" ", numbers.Select(static number => number.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)));
        var graph = Read(Inside);
        Same("0.214 0.214 0.214", Words(graph.Values[0].Numbers), "an offered colour as light");
        Same("0.218 0.000 1.000", Words(graph.Find("red")!.Inputs[0].Numbers), "a colour by its own space");
        Same("0.214 0.214 0.214", Words(graph.Find("wet")!.Inputs[0].Numbers), "a colour by its document's");
        Same("0.500 0.500 0.500", Words(graph.Find("far")!.Inputs[0].Numbers), "a direction is no colour");
        var edit = new GraphEdit(graph);
        foreach (var node in (string[])["red", "wet", "far"]) edit.Give(node, "value", "0.25, 0.25, 0.25");
        edit.Give(graph.Values[0], "0.25, 0.25, 0.25");
        graph = Again(edit);
        foreach (var node in (string[])["red", "wet", "far"]) Same("0.250 0.250 0.250", Words(graph.Find(node)!.Inputs[0].Numbers), $"{node} is what it was given");
        Same("0.250 0.250 0.250", Words(graph.Values[0].Numbers), "an offered colour is what it was given");
        // Where nobody says a space, light is what is meant, and nothing more is written.
        var plain = Changed(Read(Crate), static change => change.Give("colour", "fg", "0.1, 0.2, 0.3"));
        Expect.True(!plain.Text.TextOf(plain.Find("colour")!.Element).Contains("colorspace"), "no space is said where none is needed");
    }

    public static void Run()
    {
        var crate = Read(Crate);
        Same("", Graphs.Problems(crate), "the crate reads");
        Same("SR_crate", FromOf(crate, "Crate", "surfaceshader"), "a material's surface is joined to it");
        Expect.True(ReferenceEquals(new GraphEdit(crate).Done(), crate.Text), "no change is the same text");
        Wires(crate);
        Colours();
        Nodes(crate);
        ToldByInputs();
        Mended();
        Values(crate);
        Copies(crate);
        Boxes(crate);
        AnyChanges();
    }

    private static void Wires(MaterialGraph crate)
    {
        // In one graph.
        var joined = Changed(crate, static edit => edit.Join("spots", null, "colour", "fg"));
        Same("spots", FromOf(joined, "colour", "fg"), "a wire in a graph");
        Expect.True(joined.Text.ToString().Contains("<input name=\"fg\" type=\"float\" nodename=\"spots\"/>", StringComparison.Ordinal) && joined.Text.ToString().Contains("<!-- where the rust is -->", StringComparison.Ordinal), "only its own element is another:\n" + joined.Text);

        // Out of a graph: an output is made, once for all that take the same, and gone with the last.
        var twice = Changed(crate, static edit =>
        {
            edit.Join("spots", null, "SR_crate", "specular_roughness");
            edit.Join("spots", null, "SR_crate", "base_metalness");
        });
        Expect.True(FromOf(twice, "SR_crate", "specular_roughness") == "spots" && FromOf(twice, "SR_crate", "base_metalness") == "spots" && Count(twice, "<output ") == 2, "two wires leave a graph by one output:\n" + twice.Text);
        var once = Changed(twice, static edit => edit.Cut("SR_crate", "specular_roughness"));
        Expect.True(Count(once, "<output ") == 2 && once.Find("SR_crate")!.Input("specular_roughness")!.IsUsual, "one is cut");
        Expect.True(Count(Changed(once, static edit => edit.Cut("SR_crate", "base_metalness")), "<output ") == 1, "the last takes the output along");
        var other = Changed(crate, static edit => edit.Join("picture", null, "SR_crate", "base_color"));
        Expect.True(FromOf(other, "SR_crate", "base_color") == "picture" && Count(other, "<output ") == 1 && !other.Text.ToString().Contains("colour_out", StringComparison.Ordinal), "a wire takes another's place:\n" + other.Text);

        // Into a graph, from a node that stands in the document.
        var outside = Read(Crate.Replace("  <open_pbr", "  <constant name=\"red\" type=\"color3\" xpos=\"0\" ypos=\"4\"><input name=\"value\" type=\"color3\" value=\"1, 0, 0\"/></constant>\n  <open_pbr", StringComparison.Ordinal));
        var inside = Changed(outside, static edit => edit.Join("red", null, "colour", "fg"));
        Expect.True(FromOf(inside, "colour", "fg") == "red" && inside.Values.Count == 1 && inside.Text.ToString().Contains("nodename=\"red\"", StringComparison.Ordinal) && inside.Text.ToString().Contains("interfacename=\"red_fg\"", StringComparison.Ordinal), "a wire into a graph goes through an input of it:\n" + inside.Text);
        Expect.True(!Changed(inside, static edit => edit.Cut("colour", "fg")).Text.ToString().Contains("red_fg", StringComparison.Ordinal), "which goes with it");
        Expect.True(Changed(inside, static edit => edit.Remove(["red"])) is { Values: [{ Name: "rust" }] } without && !without.Text.ToString().Contains("\"red", StringComparison.Ordinal), "and with the node; the offered rust stays");

        // One of several outputs.
        var parts = Changed(crate, static edit =>
        {
            var split = edit.Add(NodeLibrary.Shared.Find("separate3")!, GraphType.Several, 2, 3);
            edit.Join("picture", null, split, "in");
            edit.Join(split, "outy", "SR_crate", "specular_roughness");
        });
        Expect.True(FromOf(parts, "SR_crate", "specular_roughness") == "separate3.outy" && parts.Text.ToString().Contains("output=\"outg\"", StringComparison.Ordinal), "a colour's green goes over a wire:\n" + parts.Text);
        Expect.True(MaterialGraph.IsMadeOf(crate.Find("SR_crate")!, crate.Find("spots")!) && !MaterialGraph.IsMadeOf(crate.Find("spots")!, crate.Find("colour")!), "what is made of what");
    }

    private static int Count(MaterialGraph graph, string what) => graph.Text.ToString().Split(what).Length - 1;

    private static void Nodes(MaterialGraph crate)
    {
        var added = Changed(crate, static edit =>
        {
            var noise = edit.Add(NodeLibrary.Shared.Find("noise2d")!, GraphType.Number, 1.5f, 2.25f);
            Same("noise2d", noise, "a node is called what it is");
            Same("noise2d2", edit.Add(NodeLibrary.Shared.Find("noise2d")!, GraphType.Number, 1.5f, 3), "and the second has a number");
            edit.Join(noise, null, "colour", "mix");
        });
        Expect.True(added.Find("noise2d") is { Across: 1.5f, Down: 2.25f, Graph: not null } node && !GraphEdit.IsNamed(node) && GraphEdit.IsNamed(added.Find("spots")!), "it stands where it was put, in the graph");
        var moved = Changed(crate, static edit => edit.Move("spots", 0.5f, -2));
        Same(crate.Text.ToString().Replace("xpos=\"0\" ypos=\"2\"", "xpos=\"0.5\" ypos=\"-2\"", StringComparison.Ordinal), moved.Text.ToString(), "a move writes two numbers and nothing else");

        var renamed = Changed(crate, static edit => Same("Rust_foltok", edit.Rename("spots", "Rust foltók"), "a name is spelled as documents have it"));
        Same("Rust_foltok", FromOf(renamed, "colour", "mix"), "its wires follow");
        Same("Rust_foltok", FromOf(Changed(crate, static edit =>
        {
            edit.Rename("spots", "Rust foltók");
            edit.Cut("colour", "mix");
            edit.Join("Rust_foltok", null, "colour", "mix");
        }), "colour", "mix"), "and what comes behind speaks of the new one");
        Same("SR", FromOf(Changed(crate, static edit => edit.Rename("SR_crate", "SR")), "Crate", "surfaceshader"), "the surface's name too");

        var gone = Changed(crate, static edit => edit.Remove(["colour"]));
        Expect.True(gone.Find("colour") is null && gone.Find("SR_crate")!.Input("base_color")!.IsUsual && Count(gone, "<output ") == 0, "a node goes with its wires and the output that it had:\n" + gone.Text);
        Same("picture", FromOf(Changed(crate, static edit => edit.Remove(["colour"], joinsAcross: true)), "SR_crate", "base_color"), "or what was before it takes its place");

        // Another type takes the numbers along, and cuts what does not fit.
        var typed = Changed(crate, static edit => edit.MakeFor("colour", GraphType.Number));
        Expect.True(typed.Find("colour") is { Type: GraphType.Number } mix && mix.Input("fg")!.Text == "0.2" && mix.Input("bg")!.IsUsual && FromOf(typed, "SR_crate", "base_color") == "colour", "a mix of colours is made one of numbers:\n" + typed.Text);
        Same("0.2, 0.2, 0.2", Changed(typed, static edit => edit.MakeFor("colour", GraphType.Colour)).Find("colour")!.Input("fg")!.Text ?? "", "and back");
    }

    /// <summary>A distance gives a number, whether it is that of two places on a picture or in space: which one stands at its inputs, as other programs have it.</summary>
    private static void ToldByInputs()
    {
        const string Far = """<distance name="far" type="float"><input name="in1" type="vector2" value="0.5, 0.5"/></distance><surface_unlit name="end" type="surfaceshader"/>""";
        var read = Graphs.Read(Far);
        Expect.True(read.Find("far") is { Type: GraphType.Vector2 } far && far.Input("in2")!.Type == GraphType.Vector2 && read.Problems.Count == 0, "made for what its inputs are:\n" + Graphs.Problems(read));
        Expect.True(Graphs.Read("""<distance name="far" type="float"/>""").Find("far")!.Type == GraphType.Vector3 && Graphs.Read("""<distance name="far" type="vector2"/>""").Find("far")!.Type == GraphType.Vector2, "and for places in space where nobody says");
        var added = Changed(read, static edit => { var name = edit.Add(edit.Graph.KindOfWord("distance")!, GraphType.Vector2, 0, 0); Same("distance", name, "a new one"); });
        Expect.True(added.Find("distance") is { Type: GraphType.Vector2, Element: var element } && element["type"] == "float" && added.Problems.Count == 0, "a new one says what it gives, and its inputs what it is made for:\n" + added.Text);
        var usual = Changed(read, static edit => edit.Give("far", "in1", null));
        Expect.True(usual.Find("far")!.Type == GraphType.Vector2, "it stays so when nothing is typed any more:\n" + usual.Text);
        var other = Changed(read, static edit => edit.MakeFor("far", GraphType.Vector4));
        Expect.True(other.Find("far") is { Type: GraphType.Vector4, Element: var its } && its["type"] == "float" && other.Problems.Count == 0, "made for another:\n" + other.Text);
        // Whatever is joined to it, it stays made for what it was.
        foreach (var from in (string[])["color4", "float", "vector4"])
        {
            var long4 = Changed(Graphs.Read($"""<constant name="c" type="{from}"/><magnitude name="long" type="float"><input name="in" type="vector4" value="1, 2, 3, 4"/></magnitude><surface_unlit name="end" type="surfaceshader"/>"""), static edit => edit.Join("c", null, "long", "in"));
            Expect.True(long4.Find("long") is { Type: GraphType.Vector4 } && FromOf(long4, "long", "in") == "c", $"{from} joined to the length of a vector of four:\n{long4.Text}");
        }
        // What it gives goes on to what took it.
        var joined = Changed(Graphs.Read(Far + """<power name="more" type="float"><input name="in1" type="float" nodename="far"/></power>"""), static edit => edit.MakeFor("far", GraphType.Vector3));
        Same("far", FromOf(joined, "more", "in1"), "what it gives is a number still");
    }

    /// <summary>What is wrong with a document and hangs on no node's name: two of one name, and a word that means nothing.</summary>
    private static void Mended()
    {
        const string End = """<surface_unlit name="end" type="surfaceshader"><input name="emission" type="float" nodename="one"/></surface_unlit>""";
        var twice = Graphs.Read("""<power name="one" type="float"/><power name="one" type="float"/>""" + End);
        var same = twice.Problems.Single(static problem => problem.Fault == GraphFault.SameName);
        var apart = Changed(twice, edit => Same("one2", edit.TellApart(same.Node!), "the second has a name of its own"));
        Expect.True(apart.Problems.Count == 0 && apart.Nodes.Count == 3 && FromOf(apart, "end", "emission") == "one", "and what was joined to the first still is:\n" + apart.Text);
        var odd = Graphs.Read("""<power name="one" type="float"><input name="in1" type="float" value="2"/><input name="in9" type="float" value="1"/></power>""" + End);
        var said = odd.Problems.Single(static problem => problem.Fault == GraphFault.LostInput);
        var without = Changed(odd, edit => edit.Forget(said.Node!, said.Input!));
        Expect.True(without.Problems.Count == 0 && !without.Text.ToString().Contains("in9") && without.Find("one")!.Input("in1")!.Text == "2", "what nobody knows is said no more:\n" + without.Text);
        // The bounds of a value of several numbers are given for each of them: a field has the first.
        var moved = Graphs.Read("""<nodegraph name="n"><input name="way" type="vector2" value="0, 0" uimin="-1, -1" uimax="2, 2"/></nodegraph>""" + End);
        Expect.True(MaterialGraph.HintsOf(moved.Values[0].Element).Get<RangeAttribute>() is { Minimum: -1, Maximum: 2 }, "bounds of several numbers");
    }

    private static void Values(MaterialGraph crate)
    {
        var offered = Changed(crate, static edit => Same("Rust_colour", edit.Offer("colour", "fg", "Rust colour"), "a value has a name of its own"));
        Expect.True(offered.Values is [{ Name: "rust" }, { Name: "Rust_colour", Title: "Rust colour", Text: "0.2, 0.04, 0.01", Type: GraphType.Colour }] && offered.Find("colour")!.Input("fg")!.Offered == offered.Values[1], "what stood in the input is offered:\n" + offered.Text);
        var taken = Changed(offered, edit => edit.Remove(offered.Values[1]));
        Same("0.2, 0.04, 0.01", taken.Find("colour")!.Input("fg")!.Text ?? "", "and stands there again when it is offered no more");

        // The surface stands outside: a node for the value stands before it.
        var rough = Changed(crate, static edit => edit.Offer("SR_crate", "specular_roughness", "Roughness"));
        Expect.True(FromOf(rough, "SR_crate", "specular_roughness") == "Roughness_value" && rough.Find("Roughness_value") is { Kind.Name: "constant" } constant && constant.Input("value")!.Offered is { Text: "0.7" } value
                    && value.Element["uimin"] == "0" && value.Element["uimax"] == "1", "a surface's input is offered over a node:\n" + rough.Text);
        // Several of them stand below each other, each with room for itself.
        var several = Changed(crate, static edit =>
        {
            edit.Move("SR_crate", 6, 1);
            Same("True False", $"{edit.TakesValuesByNode("SR_crate")} {edit.TakesValuesByNode("colour")}", "which one needs a node");
            foreach (var input in (string[])["specular_roughness", "base_metalness"]) edit.Offer("SR_crate", input, input);
        });
        several = Changed(several, static edit => edit.Offer("SR_crate", "coat_weight", "coat_weight"));
        var places = several.Nodes.Where(static node => node.Name.EndsWith("_value", StringComparison.Ordinal)).Select(static node => (node.Across, node.Down)).ToArray();
        Expect.True(places.Length == 3 && places.All(static place => place.Across == 4.25f) && places.Select(static place => place.Down).Distinct().Count() == 3, "places before the surface: " + string.Join(' ', places));
        var alone = Read("<materialx version=\"1.39\">\n  <open_pbr_surface name=\"s\" type=\"surfaceshader\"/>\n</materialx>\n");
        var first = Changed(alone, static edit => edit.Offer("s", "base_color", "Paint"));
        Expect.True(first.Values is [{ Name: "Paint" }] && FromOf(first, "s", "base_color") == "Paint_value", "a document without a graph is given one:\n" + first.Text);
        Expect.True(first.Find("Paint_value") is { Across: null, Down: null }, "beside one without a place it has none either");

        var set = Changed(crate, edit =>
        {
            edit.Give(crate.Values[0], "0.25");
            edit.Say(crate.Values[0], GraphWords.Title, "Rust < more");
            edit.Take("SR_crate", "base_metalness", crate.Values[0]);
        });
        Expect.True(set.Values is [{ Name: "rust", Text: "0.25", Title: "Rust < more" }] && FromOf(set, "SR_crate", "base_metalness") == "rust_value", "a value is changed, and taken once more:\n" + set.Text);
        var two = Changed(crate, static edit => edit.AddValue("Depth", GraphType.Number));
        Same("Depth, rust", string.Join(", ", Changed(two, edit => edit.Move(two.Values[1], two.Values[0])).Values.Select(static its => its.Name)), "values are put in another order");
        Same("Depth, rust", string.Join(", ", Changed(two, edit => edit.Move(two.Values[0], null)).Values.Select(static its => its.Name)), "or behind the last");

        var pictured = Changed(crate, static edit => edit.GivePicture("picture", "file", "../oak.png", "uid://5b0e2c44-7f10-8a21-b1c4-3d2e9a7c5501", null)).Find("picture")!.Input("file")!;
        Expect.True(pictured is { Text: "../oak.png" } && pictured.Element![GraphWords.Asset] is not null && pictured.Element[GraphWords.Space] is null, "a picture has its path and its id");
        Prefixed();
        Expect.True(Changed(crate, static edit => edit.Give("SR_crate", "specular_roughness", null)).Find("SR_crate")!.Input("specular_roughness")!.Element is null, "as usual again is not there again");
        Same("scissor", Changed(crate, static edit => edit.Give("Crate", "transparency", "scissor")).Find("Crate")!.Element["fluxion_transparency"] ?? "", "what the material keeps beside its surface");
    }

    /// <summary>A document may say once what all of its paths begin with, and they stay what they are wherever a node goes.</summary>
    private static void Prefixed()
    {
        var graph = Graphs.Read("""
            <nodegraph name="paint" fileprefix="wood/">
              <image name="oak" type="color3"><input name="file" type="filename" value="oak.png" /></image>
              <image name="pine" type="color3"><input name="file" type="filename" value="../pine.png" fileprefix="" /></image>
              <mix name="both" type="color3"><input name="fg" type="color3" nodename="oak" /><input name="bg" type="color3" nodename="pine" /></mix>
              <output name="colour" type="color3" nodename="both" />
            </nodegraph>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="base_color" type="color3" nodegraph="paint" output="colour" /></open_pbr_surface>
            """);
        Same("../pine.png wood/oak.png", PathsOf(graph), "one stands before the others, and one is without it");
        string Given(string path) => Changed(graph, edit => edit.GivePicture("oak", "file", path, null, null)) is var given && PathsOf(given).Split(' ')[^1] == path ? given.Find("oak")!.Input("file")!.Text! : "wrong: " + given.Text;
        Same("elm.png", Given("wood/elm.png"), "what is below it is said without it");
        Same("wool.png", Given("wool.png"), "and what is beside it as it is");
        var offered = Changed(graph, static edit => edit.Offer("oak", "file", "Wood"));
        Same("../pine.png wood/oak.png", PathsOf(offered), "an offered one");
        Same("../pine.png wood/oak.png", PathsOf(Changed(offered, edit => edit.Remove(offered.Values[0]))), "and one that is offered no more");
        var made = Changed(graph, static edit => edit.MakeFunction(["oak", "pine", "both"], "Woods"));
        Same("../pine.png wood/oak.png", PathsOf(made), "those in a function");
        Same("../pine.png wood/oak.png", PathsOf(Changed(made, edit => edit.TakeApart(made.Nodes.Single(static node => node.Kind?.Made is not null).Name))), "and those that are taken out of it");
        var copy = GraphEdit.Copy(graph, ["oak", "pine"], []);
        Same("../pine.png wood/oak.png", PathsOf(Graphs.Read(copy[(copy.IndexOf('>') + 1)..copy.LastIndexOf('<')])), "those that are copied");
        Same("../pine.png ../pine.png wood/oak.png wood/oak.png", PathsOf(Changed(graph, edit => edit.Paste(copy, 0, 0, keepsOutside: false))), "and pasted");

        static string PathsOf(MaterialGraph graph) => string.Join(' ', from node in graph.Everywhere from input in node.Inputs
            where input is { Type: GraphType.Picture } let given = input.Offered is { } value ? DocumentPaths.WithPrefix(value.Element, value.Text ?? "") : DocumentPaths.WithPrefix(input.Element, input.Text ?? "")
            where given.Length > 0 orderby given select given);
    }

    private static void Copies(MaterialGraph crate)
    {
        var copy = GraphEdit.Copy(crate, ["picture", "colour"], []);
        Expect.True(GraphEdit.IsCopy(copy) && !GraphEdit.IsCopy("<crate/>") && !GraphEdit.IsCopy("materialx"), "a copy is known");
        IReadOnlyList<string> made = [];
        var pasted = Changed(crate, edit => made = edit.Paste(copy, 10, 20, keepsOutside: false));
        Same("picture2, colour2", string.Join(", ", made), "each has a name of its own");
        Expect.True(FromOf(pasted, "colour2", "bg") == "picture2" && pasted.Find("colour2")!.Input("mix")!.IsUsual && pasted.Find("picture2") is { Across: 10, Down: 20 } && pasted.Find("colour2") is { Across: 13, Down: 20 }, "wires between them come along:\n" + pasted.Text);
        Same("spots", FromOf(Changed(crate, edit => edit.Paste(copy, 10, 20, keepsOutside: true)), "colour2", "mix"), "and those from outside where that is asked");
        var offered = Changed(crate, static edit => edit.Offer("colour", "fg", "Rust colour"));
        var withValue = GraphEdit.Copy(offered, ["colour"], []);
        Expect.True(Changed(offered, edit => edit.Paste(withValue, 0, 9, keepsOutside: false)).Find("colour2")!.Input("fg")!.Offered is not null, "an offered value is taken by the copy too");
        Same("0.2, 0.04, 0.01", Changed(crate, edit => edit.Paste(withValue, 0, 9, keepsOutside: false)).Find("colour2")!.Input("fg")!.Text ?? "", "and is a plain one where nobody offers it");
        var whole = Changed(Read("<materialx version=\"1.39\"/>"), static edit => edit.Paste(Crate, 0, 0, keepsOutside: false));
        Expect.True(whole.Nodes.Count == 5 && whole.Materials is [{ Name: "Crate", Surface.Name: "SR_crate" }], "a whole document can be pasted:\n" + whole.Text);
    }

    private static void Boxes(MaterialGraph crate)
    {
        var boxed = Changed(crate, static edit => edit.AddBox("Where the rust is", -0.25f, 1.5f, 4.5f, 2, "0.4, 0.3, 0.7"));
        Expect.True(boxed.Boxes is [{ Title: "Where the rust is", Width: 4.5f, Colour: "0.4, 0.3, 0.7" }] && boxed.Nodes.Count == crate.Nodes.Count, "a box stands on the sheet:\n" + boxed.Text);
        var larger = Changed(boxed, edit =>
        {
            edit.SetBox(boxed.Boxes[0], 0, 1, 5, 3);
            edit.SetBox(boxed.Boxes[0], "Rust", null);
        });
        Expect.True(larger.Boxes is [{ Title: "Rust", Across: 0, Down: 1, Width: 5, Height: 3, Colour: null }], "it is moved, and called another name");
        Same(crate.Text.ToString(), Changed(boxed, edit => edit.Remove(boxed.Boxes[0])).Text.ToString(), "and goes without a trace");
    }

    /// <summary>Hundreds of changes one after the other, as somebody might do them: nothing of a graph is ever left hanging.</summary>
    private static void AnyChanges()
    {
        const int Rounds = 600, Seed = 5;
        var dice = new Random(Seed);
        var graph = Read(Crate);
        var kinds = NodeLibrary.Shared.All.Where(static kind => MaterialX.Target.Has(kind) && !kind.IsEnd).ToArray();
        for (var round = 0; round < Rounds; round++)
        {
            var before = graph;
            var node = graph.Nodes[dice.Next(graph.Nodes.Count)];
            var other = graph.Nodes[dice.Next(graph.Nodes.Count)];
            var input = node.Inputs.Count > 0 ? node.Inputs[dice.Next(node.Inputs.Count)] : null;
            var what = dice.Next(10);
            graph = Changed(graph, edit =>
            {
                if (what <= 1)
                {
                    var kind = kinds[dice.Next(kinds.Length)];
                    edit.Add(kind, kind.Types[dice.Next(kind.Types.Count)], dice.Next(20), dice.Next(20));
                }
                else if (what <= 5 && input is { About.IsAttribute: false } && other.Kind!.Outputs is { Count: > 0 } outputs && !MaterialGraph.IsMadeOf(other, node))
                {
                    var output = outputs[dice.Next(outputs.Count)];
                    if (input.About.TakesAny || GraphTypes.Fits(output.TypeIn(other.Type), input.Type) == GraphFit.Yes) edit.Join(other.Name, output.Name, node.Name, input.Name);
                }
                else if (what == 6 && input is not null) edit.Cut(node.Name, input.Name);
                else if (what == 7 && input is { From: null, Offered: null, About.IsAttribute: false } && input.Type.Count() > 0) edit.Offer(node.Name, input.Name, input.Name);
                else if (what == 8 && !node.IsEnd && round % 3 == 0) edit.Remove([node.Name], joinsAcross: round % 2 == 0);
                else if (what == 9 && node.Kind!.Types.Count > 1) edit.MakeFor(node.Name, node.Kind.Types[dice.Next(node.Kind.Types.Count)]);
            });
            foreach (var element in graph.Root.Children)
                foreach (var part in element.Children)
                    if (part.Name == GraphWords.Output) Expect.True(graph.Text.ToString().Contains($"output=\"{part["name"]}\"", StringComparison.Ordinal), $"every output of a graph is taken, after {what} of {node}: {part["name"]}\n{before.Text}\n---\n{graph.Text}");
            Expect.True(graph.Materials is [{ Name: "Crate" }], "the material stays");
        }
        Console.WriteLine($"  after {Rounds} changes: {graph.Nodes.Count} nodes, {graph.Values.Count} values, {graph.Nodes.Sum(static node => node.Inputs.Count(static input => input.From is not null))} wires");
        if (Graphs.Fault(MaterialX.Target, Graphs.Write(graph).Shader ?? MaterialX.Target.Shader.Template) is { } fault) throw new Exception($"what came of them does not compile: {fault}\n{graph.Text}");
    }
}
