// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>What a graph is made into: a material's file alone where numbers and pictures say it all, and else a shader that somebody can read.</summary>
static class WriteTests
{
    public static void Run()
    {
        Plain();
        Keys();
        Choices();
        Shaders();
        Offered();
        Edited();
        Functions();
        Colours();
        Pictures();
        Corners();
        Slopes();
        Names();
        Limits();
    }

    private static string Skin(string inputs, string before = "") => $"{before}<open_pbr_surface name=\"skin\" type=\"surfaceshader\">{inputs}</open_pbr_surface>";

    private static void Plain()
    {
        var written = Graphs.Write(Graphs.Read(Skin("""
            <input name="base_color" type="color3" nodename="wood" /><input name="base_metalness" type="float" nodename="blue" />
            <input name="specular_roughness" type="float" nodename="weaker" /><input name="geometry_normal" type="vector3" nodename="relief" />
            <input name="coat_weight" type="float" value="0.25" />
            """, """
            <image name="wood" type="color3"><input name="file" type="filename" value="wood.png" colorspace="srgb_texture" /></image>
            <image name="packed" type="color3"><input name="file" type="filename" value="orm.png" colorspace="lin_rec709" /></image>
            <extract name="blue" type="float"><input name="in" type="color3" nodename="packed" /><input name="index" type="integer" value="2" /></extract>
            <extract name="green" type="float"><input name="in" type="color3" nodename="packed" /><input name="index" type="integer" value="1" /></extract>
            <multiply name="weaker" type="float"><input name="in1" type="float" nodename="green" /><input name="in2" type="float" value="0.5" /></multiply>
            <image name="bumps" type="vector3"><input name="file" type="filename" value="bumps.png" /></image>
            <normalmap name="relief" type="vector3"><input name="in" type="vector3" nodename="bumps" /><input name="scale" type="float" value="0.7" /></normalmap>
            """)));
        Expect.True(written.Shader is null, "pictures, channels and a number times one need no shader:\n" + written.Shader);
        Expect.Equal(written.Problems.Count, 0, "and nothing is wrong: " + string.Join("\n", written.Problems));
        var plain = written.Plain;
        Expect.True(plain["base_color"] is { Picture: "res://wood.png", Channel: null }, "a picture of a colour: " + plain["base_color"]);
        Expect.True(plain["base_metalness"] is { Picture: "res://orm.png", Channel: 2 }, "a channel of a picture: " + plain["base_metalness"]);
        Expect.True(plain["specular_roughness"] is { Picture: "res://orm.png", Channel: 1, Value.X: 0.5f }, "one times a number: " + plain["specular_roughness"]);
        Expect.True(plain["geometry_normal"] is { Picture: "res://bumps.png", NormalScale: 0.7f }, "a normal map and its strength: " + plain["geometry_normal"]);
        Expect.True(plain["coat_weight"] is { Picture: null, Value.X: 0.25f, IsSaid: true }, "a number: " + plain["coat_weight"]);
        Expect.True(plain["specular_ior"] is { IsSaid: false, Value.X: 1.5f }, "what nobody says is as the node has it: " + plain["specular_ior"]);
        Expect.True(!plain.ContainsKey("geometry_coat_normal"), "a direction that nobody says is not told");
    }

    private static void Keys()
    {
        var written = Graphs.Write(Graphs.Read("""
            <image name="skin" type="color3"><input name="file" type="filename" value="skin.png" /></image>
            <toon_surface name="toon" type="surfaceshader">
              <input name="base_color" type="color3" nodename="skin" /><input name="shading_toony" type="float" value="0.5" /><input name="outline" type="string" value="world" />
            </toon_surface>
            <surfacematerial name="M" type="material" fluxion_transparency="scissor"><input name="surfaceshader" type="surfaceshader" nodename="toon" /></surfacematerial>
            """));
        Expect.True(written.Shader is null, "a toon surface of numbers and a picture needs none either:\n" + written.Shader);
        var said = written.Says.ToDictionary(static said => said.Key, static said => said.Value?.ToJsonString());
        Expect.Equal(said["shading"], "\"toon\"", "it says its shading");
        Expect.Equal(said["albedo_texture"], "\"res://skin.png\"", "its picture by the key of a material's file");
        Expect.Equal(said["toon/shading_toony"], "0.5", "its number");
        Expect.Equal(said["toon/outline_width_mode"], "\"world\"", "its choice");
        Expect.Equal(said["transparency"], "\"scissor\"", "and what stands with the material itself");
        Expect.True(!said.ContainsKey("toon/shading_shift"), "and nothing of what nobody said");
        var file = new System.Text.Json.Nodes.JsonObject { ["toon"] = new System.Text.Json.Nodes.JsonObject { ["part"] = "face" } };
        written.AddTo(file, "");
        Expect.Equal(file["toon"]!.ToJsonString(), """{"part":"face","shading_toony":0.5,"outline_width_mode":"world"}""", "its file has them where a material's file has them, beside what stood there");
        var see = Graphs.Write(Graphs.Read("<surface_unlit name=\"glass\" type=\"surfaceshader\"><input name=\"opacity\" type=\"float\" value=\"0.5\" /></surface_unlit>"));
        Expect.True(see.Shader!.Contains("ALPHA = opacity_there(0.5);") && see.Says.Any(static one => one.Key == "transparency" && one.Value!.ToString() == "alpha"), "what is half there is seen through:\n" + see.Shader);
    }

    /// <summary>Each choice that an end offers is said in the material's file, and shown as it is.</summary>
    private static void Choices()
    {
        foreach (var target in Graphs.Targets)
            foreach (var end in NodeLibrary.Shared.EndsOf(target))
                foreach (var input in end.Inputs.Where(static input => input.Choices.Count > 0 && input.Key is not null))
                    foreach (var choice in input.Choices)
                    {
                        var (beside, inside) = input.IsAttribute ? ($"fluxion_{input.Name}=\"{choice}\"", "") : ("", $"<input name=\"{input.Name}\" type=\"string\" value=\"{choice}\" />");
                        var graph = Graphs.Read(end.Name == "surfacematerial"
                            ? $"<surface_unlit name=\"skin\" type=\"surfaceshader\" /><surfacematerial name=\"end\" type=\"material\" {beside}><input name=\"surfaceshader\" type=\"surfaceshader\" nodename=\"skin\" /></surfacematerial>"
                            : $"<{end.Name} name=\"end\" type=\"surfaceshader\" {beside}>{inside}</{end.Name}>", target);
                        Expect.Equal(Graphs.Problems(graph), "", $"{end.Name}: nothing is wrong with {choice}");
                        Expect.Equal(graph.Find("end")!.Inputs.First(one => one.Name == input.Name).Text, choice, $"{end.Name}: {input.Name}");
                        Expect.Equal(Graphs.Write(graph).Says.FirstOrDefault(said => said.Key == input.Key).Value?.ToString(), choice, $"{end.Name}: {input.Name} as {input.Key}");
                    }
    }

    private static void Shaders()
    {
        var written = Graphs.Write(Graphs.Read(Skin("<input name=\"base_color\" type=\"color3\" nodename=\"mixed\" /><input name=\"specular_roughness\" type=\"float\" nodename=\"spots\" /><input name=\"base_metalness\" type=\"float\" value=\"1\" />", """
            <noise2d name="spots" type="float" />
            <mix name="mixed" type="color3"><input name="fg" type="color3" value="1, 0, 0" /><input name="bg" type="color3" value="0, 0, 1" /><input name="mix" type="float" nodename="spots" /></mix>
            """)));
        var shader = written.Shader!;
        Expect.True(Graphs.Fault(MaterialX.Target, shader) is null, "it is a surface shader:\n" + shader);
        Expect.Equal(shader.Split("float spots = ").Length, 2, "a node that two inputs hang from is worked out once:\n" + shader);
        Expect.True(written.Writes.SetEquals(["ALBEDO", "ROUGHNESS"]), "it writes what is worked out, and no more: " + string.Join(' ', written.Writes));
        Expect.True(written.Plain["base_metalness"] is { Value.X: 1 }, "the rest stays with the material's file");
        Expect.True(!written.Plain.ContainsKey("base_color"), "which says nothing of what the shader does");
        Expect.True(shader.StartsWith("// Made of one.mtlx."), "its first line says where it is from");
        Expect.True(shader.Contains("// Mix\n"), "each line says its node's name");
        var lines = shader.Split('\n');
        var at = Array.FindIndex(lines, static line => line.Contains("vec3 mixed = "));
        Expect.Equal(written.NodeOfLine[at]?.Name, "mixed", "and each line is known by its node");
        // What nothing hangs from is not in it.
        Expect.True(!Graphs.ShaderOf(Skin("<input name=\"specular_roughness\" type=\"float\" nodename=\"spots\" />", "<noise2d name=\"spots\" type=\"float\" /><noise3d name=\"idle\" type=\"float\" />")).Contains("idle"), "a node that nothing hangs from is left out");
        // A wire from a node that nobody knows is nought.
        Expect.True(Graphs.Fault(MaterialX.Target, Graphs.ShaderOf(Skin("<input name=\"specular_roughness\" type=\"float\" nodename=\"sum\" />", "<whirl name=\"w\" type=\"float\" /><noise2d name=\"n\" type=\"float\" /><add name=\"sum\" type=\"float\"><input name=\"in1\" type=\"float\" nodename=\"w\" /><input name=\"in2\" type=\"float\" nodename=\"n\" /></add>"))) is null, "an unknown node costs only itself");
        // An input that has no word in a shader: it is told, and stays as it is.
        var coat = Graphs.Write(Graphs.Read(Skin("<input name=\"coat_weight\" type=\"float\" nodename=\"spots\" />", "<noise2d name=\"spots\" type=\"float\" />")));
        Expect.True(coat.Problems is [{ Fault: GraphFault.NotDrawn, Input: "coat_weight", Node.Name: "skin" }], "an input that a shader has no word for is told: " + string.Join("\n", coat.Problems));
    }

    private const string Rusty = """
        <nodegraph name="paint">
          <input name="rust" type="color3" value="0.4, 0.2, 0.1" uiname="Rust &quot;red&quot;" uifolder="Metal" doc="The colour&#10;of the rust." />
          <input name="amount" type="float" value="0.5" uimin="0" uimax="2" uistep="0.1" />
          <input name="wet" type="boolean" value="true" />
          <input name="scratches" type="filename" value="scratches.png" />
          <noise2d name="spots" type="float"><input name="amplitude" type="float" interfacename="amount" /></noise2d>
          <image name="lines" type="float"><input name="file" type="filename" interfacename="scratches" /></image>
          <multiply name="both" type="float"><input name="in1" type="float" nodename="spots" /><input name="in2" type="float" nodename="lines" /></multiply>
          <mix name="mixed" type="color3"><input name="fg" type="color3" interfacename="rust" /><input name="mix" type="float" nodename="both" /></mix>
          <ifequal name="shine" type="float"><input name="value1" type="boolean" interfacename="wet" /><input name="value2" type="boolean" value="true" /><input name="in1" type="float" value="0.1" /><input name="in2" type="float" nodename="both" /></ifequal>
          <output name="colour" type="color3" nodename="mixed" /><output name="rough" type="float" nodename="shine" />
        </nodegraph>

        """;

    private static void Offered()
    {
        var graph = Graphs.Read(Rusty + Skin("<input name=\"base_color\" type=\"color3\" nodegraph=\"paint\" output=\"colour\" /><input name=\"specular_roughness\" type=\"float\" nodegraph=\"paint\" output=\"rough\" />"));
        Expect.Equal(Graphs.Problems(graph), "", "the graph is right");
        var written = Graphs.Write(graph);
        var file = ShaderFile.Read(MaterialX.Target.Shader, "one", written.Shader!);
        Expect.True(file.CanBeDrawn, "it is drawn:\n" + string.Join("\n", file.Faults) + "\n" + written.Shader);
        var values = file.Values.ToDictionary(static value => value.Name);
        Expect.True(values.Keys.ToHashSet().SetEquals(["rust", "amount", "wet"]), "what the graph offers are the shader's values: " + string.Join(' ', values.Keys));
        Expect.Equal(string.Join(' ', file.Values.Select(static value => value.Name)), string.Join(' ', graph.Values.Where(static value => value.Type != GraphType.Picture).Select(static value => value.Name)), "in the order that the graph has them");
        Expect.Equal(values["rust"].Hints.Get<System.ComponentModel.DisplayNameAttribute>()?.DisplayName, "Rust 'red'", "by their titles");
        Expect.Equal(values["rust"].Hints.Get<System.ComponentModel.CategoryAttribute>()?.Category, "Metal", "in their groups");
        Expect.Equal(values["rust"].Hints.Doc, "The colour of the rust.", "with what is said of them");
        Expect.True(values["amount"].Hints.Get<Core.Scripting.RangeAttribute>() is { Minimum: 0, Maximum: 2 }, "between their ends");
        Expect.True(values["amount"].Default.X == 0.5f && values["wet"].Default.X == 1, "beginning at what the graph says");
        Expect.True(file.Pictures is [{ Name: "scratches", Reading: ShaderPictureReading.Numbers }], "an offered picture is one of the shader's: " + string.Join(' ', file.Pictures));
        Expect.True(written.ShaderValues is [("scratches", { } picture)] && picture.ToString() == "res://scratches.png", "which the material's file names");
        Expect.Equal(written.Names[graph.Values[0]], "rust", "and the graph's value is found by its name there");
    }

    /// <summary>While somebody changes a graph a number is given to the shader: another number, picture or offered value makes no other shader.</summary>
    private static void Edited()
    {
        string Text(string size, string colour, string rust, string picture, string wet) => Rusty.Replace("0.4, 0.2, 0.1", rust).Replace("scratches.png", picture).Replace("value=\"true\" />\n  <input name=\"scratches\"", $"value=\"{wet}\" />\n  <input name=\"scratches\"")
            + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"tinted\" /><input name=\"specular_roughness\" type=\"float\" nodegraph=\"paint\" output=\"rough\" />",
                $"<multiply name=\"tinted\" type=\"color3\"><input name=\"in1\" type=\"color3\" nodegraph=\"paint\" output=\"colour\" /><input name=\"in2\" type=\"color3\" value=\"{colour}\" /></multiply><noise2d name=\"other\" type=\"float\"><input name=\"pivot\" type=\"float\" value=\"{size}\" /></noise2d>");
        var before = Graphs.Write(Graphs.Read(Text("1", "1, 1, 1", "0.4, 0.2, 0.1", "a.png", "true")), isBeingEdited: true);
        var after = Graphs.Write(Graphs.Read(Text("2", "0, 1, 0.5", "0.9, 0.1, 0", "b.png", "false")), isBeingEdited: true);
        Expect.True(Graphs.Fault(MaterialX.Target, before.Shader!) is null, "it is drawn:\n" + Graphs.Fault(MaterialX.Target, before.Shader!) + "\n" + before.Shader);
        Expect.Equal(after.Shader, before.Shader, "no number, picture or value is in the text");
        string Given(WrittenMaterial written) => string.Join("; ", written.ShaderValues.Select(static value => $"{value.Name}={value.Value?.ToJsonString()}"));
        Expect.True(Given(after) != Given(before) && Given(after).Contains("rust=[0.9,0.1,0]") && Given(after).Contains("scratches=\"res://b.png\"") && Given(after).Contains("wet=0") | Given(after).Contains("wet=false"), "all of them are given: " + Given(after));
        var file = ShaderFile.Read(MaterialX.Target.Shader, "one", before.Shader!);
        Expect.True(file.Values.Where(static value => value.Name.StartsWith("typed", StringComparison.Ordinal)).All(static value => value.Hints.Get<HiddenAttribute>() is not null) && file.Values.Any(static value => value.Name.StartsWith("typed", StringComparison.Ordinal)),
            "those that were typed at a node are hidden from whoever shows the shader's values");
        // Another wire is another shader.
        Expect.True(Graphs.Write(Graphs.Read(Text("1", "1, 1, 1", "0.4, 0.2, 0.1", "a.png", "true").Replace("nodename=\"tinted\"", "nodename=\"other\"").Replace("type=\"color3\" nodename=\"other\"", "type=\"float\" nodename=\"other\"")), isBeingEdited: true).Shader != before.Shader, "another wire makes another shader");
    }

    private static void Functions()
    {
        var graph = Graphs.Read(ReadTests.TwiceNoise + """
            <twice name="one" type="multioutput"><input name="size" type="float" value="8" /></twice>
            <twice name="two" type="multioutput"><input name="size" type="float" nodename="one" output="height" /></twice>
            """ + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"two\" output=\"colour\" /><input name=\"specular_roughness\" type=\"float\" nodename=\"one\" output=\"height\" />"));
        var shader = Graphs.Write(graph).Shader!;
        Expect.True(Graphs.Fault(MaterialX.Target, shader) is null, "a function of nodes is written out where it stands:\n" + Graphs.Fault(MaterialX.Target, shader) + "\n" + shader);
        Expect.True(shader.Contains("float spots = ") && shader.Contains("float spots_2 = ") && !shader.Contains("spots_3"), "once for each node that is one:\n" + shader);
        // One that is made of itself ends somewhere.
        var endless = Graphs.Read("""
            <nodedef name="ND_deep" node="deep"><input name="in" type="float" value="1" /><output name="out" type="float" /></nodedef>
            <nodegraph name="NG_deep" nodedef="ND_deep"><deep name="more" type="float"><input name="in" type="float" interfacename="in" /></deep><noise2d name="n" type="float" /><add name="sum" type="float"><input name="in1" type="float" nodename="more" /><input name="in2" type="float" nodename="n" /></add><output name="out" type="float" nodename="sum" /></nodegraph>
            <deep name="a" type="float" />
            """ + Skin("<input name=\"base_metalness\" type=\"float\" nodename=\"a\" />"));
        var written = Graphs.Write(endless);
        Expect.True(endless.Problems.Any(static problem => problem.Fault == GraphFault.Circle), "a function that is made of itself is told");
        Expect.True(Graphs.Fault(MaterialX.Target, written.Shader!) is null, "and still drawn");
        // A picture that is given to a function.
        var pictured = Graphs.Write(Graphs.Read("""
            <nodedef name="ND_shown" node="shown"><input name="which" type="filename" value="" /><output name="out" type="color3" /></nodedef>
            <nodegraph name="NG_shown" nodedef="ND_shown"><image name="i" type="color3"><input name="file" type="filename" interfacename="which" /></image><output name="out" type="color3" nodename="i" /></nodegraph>
            <shown name="a" type="color3"><input name="which" type="filename" value="a.png" /></shown><shown name="b" type="color3"><input name="which" type="filename" value="b.png" /></shown>
            <add name="sum" type="color3"><input name="in1" type="color3" nodename="a" /><input name="in2" type="color3" nodename="b" /></add>
            """ + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"sum\" />")));
        Expect.True(Graphs.Fault(MaterialX.Target, pictured.Shader!) is null, "a function may read a picture that it is given:\n" + pictured.Shader);
        Expect.Equal(string.Join(' ', pictured.ShaderValues.Select(static value => value.Value!.ToString())), "res://a.png res://b.png", "each time another");
    }

    private static void Colours()
    {
        string Tinted(string space, GraphTarget target, string end) => Graphs.ShaderOf($"""
            <noise2d name="n" type="float" />
            <multiply name="m" type="color3"><input name="in1" type="color3" value="0.5, 0.5, 0.2"{space} /><input name="in2" type="float" nodename="n" /></multiply>
            <{end} type="surfaceshader"><input name="COLOUR" type="color3" nodename="m" /></{end.Split(' ')[0]}>
            """.Replace("COLOUR", end.StartsWith("open", StringComparison.Ordinal) ? "base_color" : "color"), target);
        const string Encoded = " colorspace=\"srgb_texture\"";
        Expect.True(Tinted("", MaterialX.Target, "open_pbr_surface name=\"e\"").Contains("vec3(0.5, 0.5, 0.2)"), "a surface has colours as light, as the document says them");
        Expect.True(Tinted(Encoded, MaterialX.Target, "open_pbr_surface name=\"e\"").Contains("vec3(0.21404"), "one said as an eye sees it is turned into light:\n" + Tinted(Encoded, MaterialX.Target, "open_pbr_surface name=\"e\""));
        Expect.True(Tinted("", Graph2D.Target, "sprite_surface name=\"e\"").Contains("vec3(0.7353"), "the 2D world has colours as an eye sees them:\n" + Tinted("", Graph2D.Target, "sprite_surface name=\"e\""));
        Expect.True(Tinted("", GraphPass.Target, "picture_pass name=\"e\"").Contains("vec3(0.7353"), "and so has a pass over the finished picture");
        Expect.True(Tinted("", GraphPass.Target, "picture_pass name=\"e\" fluxion_at=\"before_tone\"").Contains("vec3(0.5, 0.5, 0.2)"), "but not one that is drawn while there is light");
        var inMine = "<noise2d name=\"n\" type=\"float\" /><multiply name=\"m\" type=\"color3\"><input name=\"in1\" type=\"color3\" value=\"0.5, 0.5, 0.2\" colorspace=\"mine\" /><input name=\"in2\" type=\"float\" nodename=\"n\" /></multiply>" + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"m\" />");
        var strange = Graphs.Write(Graphs.Read(inMine));
        Expect.True(strange.Problems is [{ Fault: GraphFault.UnknownSpace, IsFault: false }], "a colour space that nobody knows is told once: " + string.Join("\n", strange.Problems));
        var asked = new GraphEdit(Graphs.Read(inMine));
        asked.SaySpace("mine", ColourSpaces.All[0]);
        var said = MaterialGraph.Read(asked.Done(), Graphs.Read(inMine).Target);
        Expect.True(Graphs.Write(said).Problems.Count == 0 && said.Text.ToString().Contains("value=\"0.5, 0.5, 0.2\" colorspace=\"srgb_texture\""), "and is another where a person says so:\n" + said.Text);
    }

    private static void Pictures()
    {
        // What is read twice is one picture; read as something else it is another.
        var written = Graphs.Write(Graphs.Read("""
            <noise2d name="n" type="float" />
            <image name="a" type="color3"><input name="file" type="filename" value="wood.png" /></image>
            <image name="b" type="color3"><input name="file" type="filename" value="wood.png" /></image>
            <image name="c" type="float"><input name="file" type="filename" value="wood.png" /></image>
            <add name="ab" type="color3"><input name="in1" type="color3" nodename="a" /><input name="in2" type="color3" nodename="b" /></add>
            <multiply name="abn" type="color3"><input name="in1" type="color3" nodename="ab" /><input name="in2" type="float" nodename="n" /></multiply>
            <multiply name="cn" type="float"><input name="in1" type="float" nodename="c" /><input name="in2" type="float" nodename="n" /></multiply>
            """ + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"abn\" /><input name=\"specular_roughness\" type=\"float\" nodename=\"cn\" />")));
        var file = ShaderFile.Read(MaterialX.Target.Shader, "one", written.Shader!);
        Expect.Equal(string.Join(' ', file.Pictures.Select(static picture => picture.Reading)), "Colour Numbers", "a picture is there once for each way it is read:\n" + written.Shader);
        // Pictures that lie each in a way of its own have to be read by a shader.
        var placed = Graphs.Write(Graphs.Read("""
            <tiledimage name="a" type="color3"><input name="file" type="filename" value="a.png" /><input name="uvtiling" type="vector2" value="2, 2" /></tiledimage>
            <tiledimage name="b" type="float"><input name="file" type="filename" value="b.png" /><input name="uvtiling" type="vector2" value="3, 3" /></tiledimage>
            """ + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"a\" /><input name=\"specular_roughness\" type=\"float\" nodename=\"b\" />")));
        Expect.True(placed.Shader is not null && Graphs.Fault(MaterialX.Target, placed.Shader) is null && placed.Writes.SetEquals(["ALBEDO", "ROUGHNESS"]), "two pictures that lie otherwise are read in a shader:\n" + placed.Shader);
        var alike = Graphs.Write(Graphs.Read("""
            <tiledimage name="a" type="color3"><input name="file" type="filename" value="a.png" /><input name="uvtiling" type="vector2" value="2, 2" /></tiledimage>
            """ + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"a\" />")));
        Expect.True(alike.Shader is null && alike.Plain["base_color"].Tiling == new Vector2(2, 2), "one alone lies as the material's file can say");
        // A normal map is read as one where it alone is there for that.
        var normal = Graphs.Write(Graphs.Read("""
            <noise2d name="n" type="float" /><image name="bumps" type="vector3"><input name="file" type="filename" value="bumps.png" /></image>
            <normalmap name="relief" type="vector3"><input name="in" type="vector3" nodename="bumps" /><input name="scale" type="float" nodename="n" /></normalmap>
            """ + Skin("<input name=\"geometry_normal\" type=\"vector3\" nodename=\"relief\" />")));
        Expect.True(ShaderFile.Read(MaterialX.Target.Shader, "one", normal.Shader!).Pictures is [{ Reading: ShaderPictureReading.Normal }], "a normal map is one also where a shader reads it:\n" + normal.Shader);
        var lost = GraphWriter.Write(Graphs.Read("<image name=\"a\" type=\"color3\"><input name=\"file\" type=\"filename\" value=\"gone.png\" /></image>" + Skin("<input name=\"base_color\" type=\"color3\" nodename=\"a\" />")) is var graph ? graph : null!,
            graph.Materials[0], new() { Folder = "res://", Find = static (_, _) => null });
        Expect.True(lost.Problems is [{ Fault: GraphFault.LostPicture, Node.Name: "a", Input: "file" }], "a picture that is not there is told once: " + string.Join("\n", lost.Problems));
    }

    private static void Corners()
    {
        var written = Graphs.Write(Graphs.Read("""
            <noise3d name="n" type="float" />
            <bump name="b" type="vector3" />
            <displacement name="moved" type="displacementshader" fluxion_reach="0.5"><input name="displacement" type="float" nodename="n" /></displacement>
            <open_pbr_surface name="skin" type="surfaceshader"><input name="specular_roughness" type="float" nodename="n" /></open_pbr_surface>
            <surfacematerial name="M" type="material"><input name="surfaceshader" type="surfaceshader" nodename="skin" /><input name="displacementshader" type="displacementshader" nodename="moved" /></surfacematerial>
            """));
        var file = ShaderFile.Read(MaterialX.Target.Shader, "one", written.Shader!);
        Expect.True(file.CanBeDrawn && file.HasStage("vertex") && file.HasStage("fragment"), "corners are moved in a stage of their own:\n" + string.Join("\n", file.Faults) + "\n" + written.Shader);
        Expect.True(written.Shader!.Contains("[[reach(0.5)]]"), "which says how far they go:\n" + written.Shader);
        // Everything of 2D may move too, by its place alone.
        var sprite = Graphs.Write(Graphs.Read("""
            <time name="t" type="float" /><sin name="s" type="float"><input name="in" type="float" nodename="t" /></sin>
            <combine2 name="way" type="vector2"><input name="in1" type="float" nodename="s" /></combine2>
            <sprite_surface name="end" type="surfaceshader" fluxion_reach="3"><input name="offset" type="vector2" nodename="way" /></sprite_surface>
            """, Graph2D.Target));
        Expect.True(Graphs.Fault(Graph2D.Target, sprite.Shader!) is null && sprite.Writes.Contains("VERTEX"), "a sprite sways:\n" + sprite.Shader);
        var slope = Graphs.Write(Graphs.Read("""
            <noise3d name="n" type="float" /><bump name="b" type="vector3"><input name="height" type="float" nodename="n" /></bump>
            <displacement name="moved" type="displacementshader"><input name="offset" type="vector3" nodename="b" /></displacement><open_pbr_surface name="skin" type="surfaceshader" />
            <surfacematerial name="M" type="material"><input name="surfaceshader" type="surfaceshader" nodename="skin" /><input name="displacementshader" type="displacementshader" nodename="moved" /></surfacematerial>
            """));
        Expect.True(slope.Problems is [{ Fault: GraphFault.NotForCorners, Node.Name: "b" }] && Graphs.Fault(MaterialX.Target, slope.Shader!) is null, "what only a pixel has is told: " + string.Join("\n", slope.Problems));
    }

    /// <summary>What a slope is made of is worked out for the pixels beside, too, but not what is the same there.</summary>
    private static void Slopes()
    {
        var written = Graphs.Write(Graphs.Read("""
            <time name="now" type="float" /><multiply name="speed" type="float"><input name="in1" type="float" nodename="now" /></multiply>
            <position name="where" type="vector3" /><add name="moved" type="vector3"><input name="in1" type="vector3" nodename="where" /><input name="in2" type="float" nodename="speed" /></add>
            <noise3d name="wave" type="float"><input name="position" type="vector3" nodename="moved" /></noise3d>
            <bump name="slope" type="vector3"><input name="height" type="float" nodename="wave" /></bump>
            <dotproduct name="steep" type="float"><input name="in1" type="vector3" nodename="slope" /></dotproduct>
            <bump name="again" type="vector3"><input name="height" type="float" nodename="steep" /></bump>
            """ + Skin("<input name=\"geometry_normal\" type=\"vector3\" nodename=\"again\" />")));
        var shader = written.Shader!;
        Expect.True(Graphs.Fault(MaterialX.Target, shader) is null, shader + "\n" + Graphs.Fault(MaterialX.Target, shader));
        int Times(string word) => shader.Split(word).Length - 1;
        Expect.True(Times("float speed = ") == 1 && !shader.Contains("speed_right") && !shader.Contains("time_right"), "what is the same everywhere is there once:\n" + shader);
        Expect.True(Times("float wave_right = ") == 1 && Times("float wave_below = ") == 1 && Times("float wave_right_right") == 0, "what is not is there once for each neighbour:\n" + shader);
        // One that has nothing but a number has no slope, and needs no neighbours.
        var flat = Graphs.Write(Graphs.Read("<bump name=\"slope\" type=\"vector3\"><input name=\"height\" type=\"float\" value=\"0.5\" /></bump>" + Skin("<input name=\"geometry_normal\" type=\"vector3\" nodename=\"slope\" />"))).Shader!;
        Expect.True(!flat.Contains("_right") && Graphs.Fault(MaterialX.Target, flat) is null, flat);
    }

    private static void Names()
    {
        // Names that mean something to the language, to the engine, to a function of another node, or nothing that can be a name.
        string[] names = ["float", "sample", "position", "half", "ALBEDO", "UV", "mix", "mix_values_vec3", "1st", "a b", "ékezet", "a__b", "_", "place", "material", "fragment"];
        var text = new System.Text.StringBuilder("<noise2d name=\"seed\" type=\"float\" />");
        var last = "seed";
        foreach (var name in names)
        {
            text.Append($"<add name=\"{name}\" type=\"float\"><input name=\"in1\" type=\"float\" nodename=\"{last}\" /><input name=\"in2\" type=\"float\" value=\"0.1\" /></add>");
            last = name;
        }
        foreach (var target in Graphs.Targets)
        {
            var end = target == MaterialX.Target ? $"<open_pbr_surface name=\"end\" type=\"surfaceshader\"><input name=\"base_metalness\" type=\"float\" nodename=\"{last}\" /></open_pbr_surface>"
                : $"<{(target == Graph2D.Target ? "sprite_surface" : "picture_pass")} name=\"end\" type=\"surfaceshader\"><input name=\"opacity\" type=\"float\" nodename=\"{last}\" /></{(target == Graph2D.Target ? "sprite_surface" : "picture_pass")}>";
            var shader = Graphs.ShaderOf(text + end, target);
            Expect.True(Graphs.Fault(target, shader) is null, $"{target.Ending}: nodes may be called anything:\n{Graphs.Fault(target, shader)}\n{shader}");
        }
    }

    private static void Limits()
    {
        var most = MaterialX.Target.Shader.MostPictures;
        var text = new System.Text.StringBuilder("<noise2d name=\"sum_0\" type=\"float\" />");
        for (var index = 1; index <= most + 2; index++)
            text.Append($"<image name=\"i{index}\" type=\"float\"><input name=\"file\" type=\"filename\" value=\"{index}.png\" /></image><add name=\"sum_{index}\" type=\"float\"><input name=\"in1\" type=\"float\" nodename=\"sum_{index - 1}\" /><input name=\"in2\" type=\"float\" nodename=\"i{index}\" /></add>");
        var written = Graphs.Write(Graphs.Read(text + Skin($"<input name=\"base_metalness\" type=\"float\" nodename=\"sum_{most + 2}\" />")));
        Expect.True(written.Problems is [{ Fault: GraphFault.TooManyPictures }] && written.Problems[0].About[0] == $"{most + 2}", "too many pictures are told: " + string.Join("\n", written.Problems));
        Expect.True(Graphs.Fault(MaterialX.Target, written.Shader!) is null, "and it is drawn with those that fit");
        // More typed numbers than fit are written where they stand.
        text.Clear().Append("<noise2d name=\"sum_0\" type=\"float\" />");
        for (var index = 1; index <= 400; index++) text.Append($"<add name=\"sum_{index}\" type=\"float\"><input name=\"in1\" type=\"float\" nodename=\"sum_{index - 1}\" /><input name=\"in2\" type=\"float\" value=\"0.{index}\" /></add>");
        var many = Graphs.Write(Graphs.Read(text + Skin("<input name=\"base_metalness\" type=\"float\" nodename=\"sum_400\" />")), isBeingEdited: true);
        Expect.True(Graphs.Fault(MaterialX.Target, many.Shader!) is null && many.Problems.Count == 0, "four hundred numbers fit somehow: " + Graphs.Fault(MaterialX.Target, many.Shader!));
    }
}
