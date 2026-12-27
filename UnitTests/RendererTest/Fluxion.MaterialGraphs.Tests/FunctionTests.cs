// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.RegularExpressions;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>Functions that a document makes of nodes: made of what stands on a sheet, looked into, changed there, taken apart and carried to other documents. What is
/// drawn stays the same by all of it.</summary>
static partial class FunctionTests
{
    private const string Rust = """
        <materialx version="1.39">
          <nodegraph name="NG_crate">
            <input name="amount" type="float" value="0.8" uiname="Amount" uimin="0" uimax="2"/>
            <texcoord name="place" type="vector2" xpos="0" ypos="0"/>
            <noise2d name="spots" type="float" xpos="1.5" ypos="0"><input name="texcoord" type="vector2" nodename="place"/></noise2d>
            <multiply name="strong" type="float" xpos="3" ypos="0"><input name="in1" type="float" nodename="spots"/><input name="in2" type="float" interfacename="amount"/></multiply>
            <mix name="colour" type="color3" xpos="4.5" ypos="0">
              <input name="bg" type="color3" value="0.2, 0.2, 0.25"/><input name="fg" type="color3" value="0.4, 0.1, 0.02"/><input name="mix" type="float" nodename="strong"/>
            </mix>
            <output name="colour_out" type="color3" nodename="colour"/><output name="rough_out" type="float" nodename="spots"/>
          </nodegraph>
          <open_pbr_surface name="skin" type="surfaceshader" xpos="6" ypos="0">
            <input name="base_color" type="color3" nodegraph="NG_crate" output="colour_out"/>
            <input name="specular_roughness" type="float" nodegraph="NG_crate" output="rough_out"/>
          </open_pbr_surface>
        </materialx>
        """;

    private static void Same(string wanted, string value, string what) => Expect.Equal(value, wanted, what);
    private static MaterialGraph Read(string text, string? inside = null, GraphTarget? target = null) => MaterialGraph.Read(MarkupText.Read(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")), "crate.mtlx"), target ?? MaterialX.Target, inside: inside);
    private static MaterialGraph Into(MaterialGraph graph, string? inside) => MaterialGraph.Read(graph.Text, graph.Target, inside: inside);
    private static string Names<T>(IEnumerable<T> things, Func<T, string> name) => string.Join(", ", things.Select(name));

    private static MaterialGraph Changed(MaterialGraph graph, Action<GraphEdit> change)
    {
        var edit = new GraphEdit(graph);
        change(edit);
        var made = MaterialGraph.Read(edit.Done(), graph.Target, inside: graph.Inside?.Name);
        Same("", Graphs.Problems(made), "nothing is wrong after a change:\n" + made.Text);
        return made;
    }

    [GeneratedRegex(@"^\s*(?:float|int|bool|vec[234]) (\w+) = ", RegexOptions.Multiline)]
    private static partial Regex Named();

    /// <summary>What a shader works out, whatever it calls the things on the way.</summary>
    private static string WorkOf(MaterialGraph graph)
    {
        var text = Graphs.ShaderText(graph);
        var number = 0;
        foreach (var name in Named().Matches(text).Select(static match => match.Groups[1].Value).Distinct().ToArray()) text = Regex.Replace(text, $@"\b{name}\b", $"v{number++}_");
        return text;
    }

    public static void Run()
    {
        Made();
        Inside();
        Results();
        Between();
        Circles();
        Copies();
        Anything();
    }

    private static void Made()
    {
        var crate = Read(Rust);
        var (call, before) = ("", WorkOf(crate));
        var made = Changed(crate, edit => call = edit.MakeFunction(["spots", "strong"], "Rust spots")!);
        Same("Rust_spots", call, "the node is called what the function is");
        Same("place, Rust_spots, colour, skin", Names(made.Nodes.OrderBy(static node => node.Across), static node => node.Name), "one node stands for two:\n" + made.Text);
        var node = made.Find(call)!;
        Expect.True(node.Kind!.Made is { Title: "Rust spots", Name: "Rust_spots" } function && made.Functions.Single() == function, "it is made of nodes");
        Same("place:vector2 amount:float", string.Join(' ', node.Inputs.Select(static input => $"{input.Name}:{input.Type.Word()}")), "it takes what came from outside");
        Expect.True(node.Input("place")!.From is { Node.Name: "place" } && node.Input("amount")!.Offered is { Name: "amount" } && made.Values is [{ Name: "amount" }], "and is given it");
        Same("mix specular_roughness", string.Join(' ', node.Kind.Outputs.Select(static output => output.Name)), "it gives what others took, by the names of where it went");
        Expect.True(node is { Across: 2.25f, Down: 0 }, "it stands in the middle of where they were");
        Same(before, WorkOf(made), "the same is drawn");
        Expect.True(!made.Text.ToString().Contains("\"spots\" type=\"float\" nodename", StringComparison.Ordinal), "no output is left hanging:\n" + made.Text);

        // And back.
        IReadOnlyList<string> back = [];
        var apart = Changed(made, edit => back = edit.TakeApart(call));
        Same("spots, strong", Names(back, static name => name), "taken apart they have the names that they had");
        Expect.True(apart.Functions.Count == 0 && apart.Find("spots") is { Across: 1.5f, Down: 0 } && apart.Find("strong") is { Across: 3, Down: 0 } && apart.Find("strong")!.Input("in2")!.Offered is { Name: "amount" }, "they stand where they stood, and the function is gone:\n" + apart.Text);
        Same(before, WorkOf(apart), "the same is drawn still");

        // What is given by the place where it is drawn stays so.
        var noise = Changed(Graphs.Read("""<noise2d name="n" type="float"/><open_pbr_surface name="s" type="surfaceshader"><input name="base_metalness" type="float" nodename="n"/></open_pbr_surface>"""), static edit => edit.MakeFunction(["n"], "Spots"));
        Expect.True(noise.Find("Spots")!.Inputs.Count == 0 && Graphs.ShaderText(noise).Contains("UV", StringComparison.Ordinal), "a node that takes its place by itself does so in a function");
        Same("out", noise.Find("Spots")!.Kind!.Outputs[0].Name, "one output is called as everybody calls it");

        // Nothing hangs from them: what they end in is given.
        var loose = Changed(crate, static edit => { edit.Cut("colour", "mix"); edit.Cut("skin", "specular_roughness"); });
        var alone = Changed(loose, static edit => edit.MakeFunction(["spots", "strong"], "Twice"));
        Expect.True(alone.Find("Twice")!.Kind!.Outputs is [{ Type: GraphType.Number }], "nodes that nobody takes anything of give what they end in:\n" + alone.Text);
        Expect.True(new GraphEdit(crate).MakeFunction(["skin"], "Skin") is null, "a surface is no function");

        // A name that a kind of nodes has is not taken.
        var mixed = Changed(crate, static edit => edit.MakeFunction(["strong"], "mix"));
        Expect.True(mixed.Functions is [{ Name: "mix2", Title: "mix" }], "the library's names stay the library's: " + Names(mixed.Functions, static function => function.Name));

        // Used twice, it stays when one of the two is taken apart.
        var twice = Changed(made, static edit => edit.Join(edit.Add(edit.Graph.KindOfWord("Rust_spots")!, GraphType.Several, 2, 4), "mix", "skin", "base_metalness"));
        var one = Changed(twice, static edit => edit.TakeApart("Rust_spots"));
        Expect.True(one.Functions.Count == 1 && one.Find("Rust_spots2") is not null, "a function that is used still stays");
        Same(WorkOf(twice), WorkOf(one), "whichever way it is worked out");
    }

    private static void Inside()
    {
        var made = Changed(Read(Rust), static edit => edit.MakeFunction(["spots", "strong"], "Rust spots"));
        var inside = Into(made, "Rust_spots");
        var end = inside.Nodes.Single(static node => node.IsEnd);
        Expect.True(inside.Inside is { Title: "Rust spots" } && inside.Nodes.Count == 3 && inside.Find("place") is null, "its own sheet is seen: " + Names(inside.Nodes, static node => node.Name));
        Same("place, amount", Names(inside.Values, static value => value.Name), "what it takes is what it offers inside");
        Expect.True(inside.Find("spots")!.Input("texcoord")!.Offered == inside.Values[0] && inside.Values[1].Numbers[0] == 0.8f, "with the value that it had");
        Same("mix=strong specular_roughness=spots", string.Join(' ', end.Inputs.Select(static input => $"{input.Name}={input.From?.Node.Name}")), "what it gives stands as one node");
        Expect.True(Into(made, "nobody").Inside is null, "a function that is not there is not looked into");
        Expect.True(inside.Kinds.All(static kind => !kind.IsEnd && kind.Name != "Rust_spots") && made.Kinds.Any(static kind => kind.Name == "Rust_spots"), "a function has no surface, and not itself");

        // Everything that a sheet's nodes can have done to them.
        var before = WorkOf(made);
        var changed = Changed(inside, edit =>
        {
            var power = edit.Add(NodeLibrary.Shared.Find("power")!, GraphType.Number, 4, 1);
            edit.Join("strong", null, power, "in1");
            edit.Give(power, "in2", "2");
            edit.Join(power, null, end.Name, "mix");
            edit.Move(end.Name, 9, 1);
            edit.Rename("spots", "Dots");
        });
        Expect.True(changed.Find("power") is { Graph: { } home } && home == changed.Inside!.Graph && changed.Find(end.Name) is { Across: 9, Down: 1 } last && last.Input("mix")!.From is { Node.Name: "power" } && last.Input("specular_roughness")!.From is { Node.Name: "Dots" }, "nodes are put, joined and named in it:\n" + changed.Text);
        Expect.True(Graphs.Fault(MaterialX.Target, Graphs.ShaderText(Into(changed, null))) is null && WorkOf(Into(changed, null)).Contains("pow(", StringComparison.Ordinal) && !before.Contains("pow(", StringComparison.Ordinal), "and are drawn wherever it is used");
        Expect.True(new GraphEdit(inside).MakeFunction([end.Name], "End") is null, "what it gives cannot be put into another");

        // What it takes.
        var offered = Changed(inside, static edit => Same("Scale", edit.Offer("strong", "in1", "Scale"), "an input is offered"));
        Expect.True(offered.Values is [_, _, { Name: "Scale" }] && Into(offered, null).Find("Rust_spots")!.Input("Scale") is not null, "whoever uses it gives it that one too:\n" + offered.Text);
        var without = Changed(inside, edit => edit.Remove(edit.Graph.Values[1]));
        Expect.True(without.Values.Count == 1 && without.Find("strong")!.Input("in2")!.Text == "0.8" && Into(without, null).Find("Rust_spots")!.Input("amount") is null && !without.Text.ToString().Contains("interfacename=\"amount\"", StringComparison.Ordinal), "or no more:\n" + without.Text);

        // Its nodes have pictures, with what it takes as it is while nobody gives it anything, and so has a node that is made of it.
        foreach (var (sheet, shown) in new[] { (inside, "spots strong"), (made, "place Rust_spots colour") })
        {
            var pictures = GraphWriter.WritePictures(sheet, sheet.Nodes.OrderBy(static node => node.Across), new() { Folder = "res://" })!;
            Same(shown, string.Join(' ', pictures.Nodes), "nodes are seen on both sheets");
            Expect.True(Fluxion.ShaderCompiler.ShaderCompiler.Compile(pictures.Shader, new Fluxion.ShaderCompiler.ShaderOptions { Targets = Fluxion.ShaderCompiler.ShaderTargets.All }).Ok, "by a shader that is right:\n" + pictures.Shader);
        }

        // One in another, and that one taken out.
        var nested = Changed(inside, static edit => edit.MakeFunction(["spots"], "Dots"));
        Same("Dots, Rust_spots", Names(nested.Functions.OrderBy(static function => function.Name), static function => function.Name), "a function in a function");
        Same(before, WorkOf(Into(nested, null)), "draws the same");
        Expect.True(Into(nested, "Dots").Kinds.All(static kind => kind.Name is not ("Dots" or "Rust_spots")), "and is not offered what it stands in");
        Same(before, WorkOf(Into(Changed(nested, static edit => edit.TakeApart("Dots")), null)), "as before when it is taken apart");
    }

    private static void Results()
    {
        var made = Changed(Read(Rust), static edit => edit.MakeFunction(["spots", "strong"], "Rust spots"));
        var inside = Into(made, "Rust_spots");
        var more = Changed(inside, static edit => Same("Height", edit.AddResult("Height", GraphType.Number), "it gives one more"));
        Expect.True(Into(more, null).Find("Rust_spots")!.Kind!.Outputs.Count == 3 && more.Nodes.Single(static node => node.IsEnd).Input("Height") is { From: null }, "which nothing is joined to yet");
        var joined = Changed(inside, static edit => edit.Join("spots", null, edit.Graph.Nodes.Single(static node => node.IsEnd).Name, edit.AddResult("Spots", GraphType.Number)));
        Expect.True(joined.Nodes.Single(static node => node.IsEnd).Input("Spots") is { From.Node.Name: "spots" }, "it can be joined at once:\n" + joined.Text);
        var less = Changed(more, static edit => edit.RemoveResult("mix"));
        Expect.True(Into(less, null).Find("colour")!.Input("mix")!.IsUsual && Into(less, null).Find("skin")!.Input("specular_roughness")!.From is not null, "without one, what hung from it is cut:\n" + less.Text);
        var one = Changed(less, static edit => edit.RemoveResult("Height"));
        Expect.True(Into(one, null).Find("Rust_spots") is { Type: GraphType.Number, Element: var element } && element["type"] == "float", "one that gives one thing says what it gives:\n" + one.Text);
        Expect.True(Into(Changed(one, static edit => edit.AddResult("More", GraphType.Colour)), null).Find("Rust_spots")!.Element["type"] == "multioutput", "and one that gives several that it does");
        var none = Changed(one, static edit => edit.RemoveResult("specular_roughness"));
        Expect.True(Into(none, null).Find("skin")!.Input("specular_roughness")!.IsUsual, "even the last can go:\n" + none.Text);

        var said = Changed(inside, static edit =>
        {
            edit.Say(edit.Graph.Inside!, GraphWords.Title, "Old iron");
            edit.Say(edit.Graph.Inside!, GraphWords.Doc, "Rust in spots.");
            edit.SayOfResult("mix", GraphWords.Title, "Amount of it");
        });
        Expect.True(said.Inside is { Title: "Old iron", Name: "Rust_spots" } && Into(said, null).Find("Rust_spots")!.Kind is { Hints.Doc: "Rust in spots.", Outputs: [{ Hints: var hints }, _] } && hints.Get<System.ComponentModel.DisplayNameAttribute>()?.DisplayName == "Amount of it", "it says what it is:\n" + said.Text);

        var gone = new GraphEdit(made);
        gone.Remove(made.Functions[0]);
        Expect.True(MaterialGraph.Read(gone.Done(), MaterialX.Target) is { Functions.Count: 0 } left && left.Problems.Any(static problem => problem.Fault == GraphFault.UnknownNode), "taken out while it is used, its nodes are told");
    }

    /// <summary>A node between two that are picked comes along: the function would hang from itself otherwise.</summary>
    private static void Between()
    {
        var crate = Read(Rust);
        var made = Changed(crate, static edit => edit.MakeFunction(["spots", "colour"], "Paint"));
        Same("spots, strong, colour", Names(made.Functions[0].Nodes.Where(static node => !node.IsEnd), static node => node.Name), "the one between them is in it");
        Same(WorkOf(crate), WorkOf(made), "the same is drawn");
    }

    private static void Circles()
    {
        const string Two = """
            <nodedef name="ND_a" node="a"><output name="out" type="float"/></nodedef><nodegraph name="NG_a" nodedef="ND_a"><b name="b1" type="float"/><output name="out" type="float" nodename="b1"/></nodegraph>
            <nodedef name="ND_b" node="b"><output name="out" type="float"/></nodedef><nodegraph name="NG_b" nodedef="ND_b"><a name="a1" type="float"/><output name="out" type="float" nodename="a1"/></nodegraph>
            <a name="one" type="float"/><open_pbr_surface name="s" type="surfaceshader"><input name="base_metalness" type="float" nodename="one"/></open_pbr_surface>
            """;
        var graph = Graphs.Read(Two);
        Expect.True(graph.Problems is [{ Fault: GraphFault.Circle, Node.Name: "a1" }] && graph.FunctionOf(graph.Problems[0].Node!) is { Name: "b" }, "two functions that are made of each other are told, by the node that does it: " + Graphs.Problems(graph));
        Expect.True(Graphs.Fault(MaterialX.Target, Graphs.ShaderText(graph)) is null, "and drawn as far as they go");
        var twice = Graphs.Read("""
            <nodedef name="ND_a" node="a"><input name="in" type="float" value="1"/><output name="out" type="float"/></nodedef>
            <nodegraph name="NG_a" nodedef="ND_a"><power name="p" type="float"/><power name="p" type="float"/><power name="q" type="float"><input name="in1" type="float" interfacename="gone"/></power><output name="out" type="float" nodename="p"/></nodegraph>
            <surface_unlit name="s" type="surfaceshader"/>
            """);
        Same("SameName LostWire", string.Join(' ', twice.Problems.Select(static problem => problem.Fault)), "what is wrong in a function is told as anywhere:\n" + Graphs.Problems(twice));
        // Each made of the one before it twice: that many cannot be written.
        var wide = new StringBuilder();
        const int Deep = 15;
        for (var level = 0; level < Deep; level++)
            wide.Append($"<nodedef name=\"ND_{level}\" node=\"w{level}\"><output name=\"out\" type=\"float\"/></nodedef><nodegraph name=\"NG_{level}\" nodedef=\"ND_{level}\">")
                .Append(level == 0 ? "<noise2d name=\"x\" type=\"float\"/>" : $"<w{level - 1} name=\"l\" type=\"float\"/><w{level - 1} name=\"r\" type=\"float\"/><add name=\"x\" type=\"float\"><input name=\"in1\" type=\"float\" nodename=\"l\"/><input name=\"in2\" type=\"float\" nodename=\"r\"/></add>")
                .Append("<output name=\"out\" type=\"float\" nodename=\"x\"/></nodegraph>");
        var written = Graphs.Write(Graphs.Read(wide + $"<w{Deep - 1} name=\"one\" type=\"float\"/><open_pbr_surface name=\"s\" type=\"surfaceshader\"><input name=\"base_metalness\" type=\"float\" nodename=\"one\"/></open_pbr_surface>"));
        Expect.True(written.Shader is { Length: < 4_000_000 } && written.Problems.Count(static problem => problem.Fault == GraphFault.TooManyFunctions) == 1, "functions of functions of functions end somewhere: " + written.Shader?.Length);
    }

    private static void Copies()
    {
        var made = Changed(Changed(Read(Rust), static edit => edit.MakeFunction(["spots", "strong"], "Rust spots")), static _ => { });
        var nested = Into(Changed(Into(made, "Rust_spots"), static edit => edit.MakeFunction(["spots"], "Dots")), null);
        var copy = GraphEdit.Copy(nested, ["Rust_spots"], []);
        IReadOnlyList<string> names = [];
        var other = Changed(Graphs.Read("""<surface_unlit name="s" type="surfaceshader"/>"""), edit => names = edit.Paste(copy, 0, 0, keepsOutside: false));
        Expect.True(names is ["Rust_spots"] && other.Functions.Count == 2 && other.Find("Rust_spots")!.Kind!.Made is not null, "a copied node takes its functions to another document:\n" + other.Text);
        var again = Changed(nested, edit => names = edit.Paste(copy, 5, 5, keepsOutside: false));
        Expect.True(again.Functions.Count == 2 && names is ["Rust_spots2"], "where they are known they are not there twice:\n" + again.Text);
        // The other document has another function of that name.
        var strange = Graphs.Read("""
            <nodedef name="ND_Dots" node="Dots"><output name="out" type="float"/></nodedef><nodegraph name="NG_Dots" nodedef="ND_Dots"><randomfloat name="r" type="float"/><output name="out" type="float" nodename="r"/></nodegraph>
            <Dots name="d" type="float"/><surface_unlit name="s" type="surfaceshader"/>
            """);
        var both = Changed(strange, edit => names = edit.Paste(copy, 5, 5, keepsOutside: false));
        Expect.True(both.Functions.Count == 3 && both.Functions.Single(static function => function.Name == "Rust_spots").Nodes.Any(static node => node.Kind?.Name == "Dots2"), "another of the same name is another:\n" + both.Text);
        // A function's own end is copied by nobody, and a surface is put into no function.
        var inside = Into(nested, "Rust_spots");
        Expect.True(!GraphEdit.Copy(inside, [.. inside.Nodes.Select(static node => node.Name)], []).Contains("nodename=\"/end\"", StringComparison.Ordinal), "all of a function's nodes can be copied");
        Same("place2", Names(new GraphEdit(inside) is var edit ? edit.Paste("""<materialx version="1.39"><texcoord name="place" type="vector2"/><surface_unlit name="s" type="surfaceshader"/></materialx>""", 0, 0, false) : [], static name => name) is var pasted && pasted == "place" ? "place2" : pasted, "a surface does not go into a function");
    }

    /// <summary>Any nodes of any graph made one of, one after another and one in another, and taken apart again: what is drawn never changes.</summary>
    private static void Anything()
    {
        const int Rounds = 150, Seed = 11, MostNodes = 24;
        var dice = new Random(Seed);
        var (functions, deepest) = (0, 0);
        NodeKind[] kinds = [.. NodeLibrary.Shared.All.Where(static kind => GraphPass.Target.Has(kind) && !kind.IsEnd && kind.Outputs.Count > 0)];
        for (var round = 0; round < Rounds; round++)
        {
            var graph = Changed(Read("""<materialx version="1.39"><nodegraph name="g"><input name="much" type="float" value="0.3"/></nodegraph><picture_pass name="end" type="surfaceshader"/></materialx>""", target: GraphPass.Target), edit =>
            {
                var there = new List<(string Name, NodeKind Kind, GraphType Type)>();
                for (var count = 0; count < MostNodes; count++)
                {
                    var kind = kinds[dice.Next(kinds.Length)];
                    var type = kind.Types[dice.Next(kind.Types.Count)];
                    var name = edit.Add(kind, type, dice.Next(20), dice.Next(20));
                    foreach (var input in kind.WithInputsFor(type).Inputs)
                    {
                        if (input.IsAttribute || input.IsTyped || dice.Next(3) == 0) continue;
                        var takes = input.TypeIn(type);
                        if (takes == GraphType.Number && dice.Next(6) == 0) edit.Take(name, input.Name, edit.Graph.Values[0]);
                        else if (there.Count > 0 && there[dice.Next(there.Count)] is var (from, its, made) && its.Outputs[dice.Next(its.Outputs.Count)] is var output && !input.TakesAny && GraphTypes.Fits(output.TypeIn(made), takes) == GraphFit.Yes) edit.Join(from, output.Name, name, input.Name);
                    }
                    there.Add((name, kind, type));
                }
                foreach (var (name, kind, type) in Enumerable.Reverse(there))
                    if (GraphTypes.Fits(kind.Outputs[0].TypeIn(type), GraphType.Colour) == GraphFit.Yes)
                    {
                        edit.Join(name, kind.Outputs[0].Name, "end", "color");
                        break;
                    }
            });
            var wanted = WorkOf(graph);
            var stage = graph;
            string? inside = null;
            for (var step = 0; step < 3; step++)
            {
                stage = Into(stage, inside);
                string[] picked = [.. stage.Nodes.Where(static node => !node.IsEnd).Where(_ => dice.Next(4) == 0).Select(static node => node.Name)];
                if (picked.Length == 0) continue;
                var before = stage;
                string? call = null;
                stage = Changed(stage, edit => call = edit.MakeFunction(picked, "Part"));
                functions++;
                Expect.True(WorkOf(Into(stage, null)) == wanted, $"round {round}: {string.Join(' ', picked)} as a function draw another picture:\n{before.Text}\n---\n{stage.Text}\n---\n{wanted}\n---\n{WorkOf(Into(stage, null))}");
                if (dice.Next(2) == 0)
                {
                    stage = Changed(stage, edit => edit.TakeApart(call!));
                    Expect.True(WorkOf(Into(stage, null)) == wanted, $"round {round}: {call} taken apart draws another picture:\n{before.Text}\n---\n{stage.Text}\n---\n{wanted}\n---\n{WorkOf(Into(stage, null))}");
                }
                else inside = stage.Find(call!)!.Kind!.Made!.Name;
                deepest = Math.Max(deepest, stage.Functions.Count);
            }
        }
        Console.WriteLine($"  {functions} functions made of any nodes, {deepest} in one another at most");
    }
}
