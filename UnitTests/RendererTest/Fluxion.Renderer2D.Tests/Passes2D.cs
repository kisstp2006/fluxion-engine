// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Said = Materials2D.Said;
using Stage = Materials2D.Stage;

/// <summary>Passes over the whole picture of a camera's 2D world: what their files say, how they come into the picture, one after another and half
/// seen, their values and pictures, those that cannot be drawn, those of a scene and of code, and what they cost.</summary>
static class Passes2D
{
    private const int Width = 64;

    private const string Darker = "uniform Look {\n    float darkness = 0.5;\n}\nfragment {\n    target = vec4(0.0, 0.0, 0.0, darkness);\n}\n";
    private const string Inverted = "fragment {\n    target = vec4(vec3(1.0) - sample(SCREEN_TEXTURE, UV).rgb, 1.0);\n}\n";
    private const string Places = "fragment {\n    target = vec4(VIEW_UV, step(SCREEN_PIXEL_SIZE.x, 0.016) * step(0.0, TIME), 1.0);\n}\n";
    private const string Moved = "fragment {\n    target = vec4(sample(SCREEN_TEXTURE, SCREEN_UV - vec2(0.5, 0.0)).rgb, 1.0);\n}\n";
    private const string Patterned = "texture2d pattern;\nfragment {\n    target = vec4(sample(pattern, VIEW_UV).rgb, 1.0);\n}\n";
    private const string Far = "fragment {\n    target = vec4(vec3(DISTANCE), 1.0);\n}\n";
    private const string Broken = "fragment {\n    target = vec3(1.0);\n}\n";
    private const string Nowhere = "fragment {\n    float nothing = 0.0;\n    target = vec4(vec3(1.0) / nothing * nothing, -1.0 / nothing);\n}\n";

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        Reading(check);
        var said = new Said();
        Log.AddWriter(said);
        try
        {
            using var stage = new Stage(application);
            Files(application, stage, said, check);
            Drawn(stage, check);
            Several(stage, check);
            Refused(stage, said, check);
            Followed(stage, said, check);
            OfTheGame(application, stage, check);
            OfNodes(stage, check);
            Quiet(stage, check);
        }
        finally
        {
            Log.RemoveWriter(said);
        }
    }

    private static void Reading(Action<bool, string> check)
    {
        check(PassShader.Read("darker", Darker) is { Problem: null, ReadsScreen: false, ReadsWorld: false, Values: [{ Name: "darkness", Default.X: 0.5f }] }, "a pass's shader has values of its own");
        check(PassShader.Read("template", PassShader.Kind.Template) is { Problem: null, ReadsWorld: false }, "a new one reads, and is one for both worlds");
        check(PassShader.Read("inverted", Inverted) is { Problem: null, ReadsScreen: true }, "one that reads the picture says so");
        foreach (var word in (string[])["DEPTH", "DISTANCE", "NORMAL.x", "MOTION.x", "WORLD_POSITION.x", "depth_at(UV)", "distance_at(UV)", "normal_at(UV).x", "motion_at(UV).x", "position_at(UV).x"])
            check(PassShader.Read(word, $"fragment {{\n    target = vec4({word});\n}}\n") is { Problem: null, ReadsWorld: true }, $"{word} is there to be read over a 3D world");
        foreach (var (what, text, expected) in ((string, string, string)[])
                 [("a mistake", Broken, "2:14:"), ("a sprite's picture", "fragment {\n    target = sample(TEXTURE, UV);\n}\n", "2:21:"), ("a name of the engine's", "float DEPTH() {\n    return 1.0;\n}\nfragment {\n    target = vec4(1.0);\n}\n", "1:7:")])
            check(PassShader.Read(what, text).Problem?.StartsWith(expected, StringComparison.Ordinal) == true, $"{what} is said where it is: {PassShader.Read(what, text).Problem}");
    }

    private static Handle<PicturePass> Pass(Stage stage, string name, string shader, Action<PicturePass>? more = null)
    {
        var pass = new PicturePass { Shader = stage.Service.AddPassShader(name, shader) };
        more?.Invoke(pass);
        return stage.Service.AddPass(name, pass);
    }

    /// <summary>A world red on its left and green on its right, seen by a camera with these passes.</summary>
    private static Entity Seen(Stage stage, params ReadOnlySpan<Handle<PicturePass>> passes)
    {
        stage.Fresh();
        stage.Sprite(0, 0, Width / 2, new Sprite2D { Tint = Color.Red });
        stage.Sprite(Width / 2, 0, Width / 2, new Sprite2D { Tint = Color.Green });
        return stage.Camera = stage.World.Spawn(Transform2D.At(0, 0), new Camera2D(), PicturePasses2D.Of(passes));
    }

    private static void Files(GameApplication application, Stage stage, Said said, Action<bool, string> check)
    {
        var shader = stage.Write("patterned.shaderpass", "uniform Look {\n    float much = 0.5;\n    float more = 2.0;\n}\n" + Patterned.Replace("rgb,", "rgb * much * more,", StringComparison.Ordinal));
        var below = stage.Write("below.matpass", $$"""{ "shader": "{{shader}}", "shader_values": { "much": 0.25, "pattern": "{{stage.IdOf("pattern.png")}}" }, "at": "after_tone" }""");
        stage.Write("above.matpass", $$"""{ "base": "{{below}}", "shader_values": { "more": 4 }, "tint": 1 }""");
        var above = stage.Service.LoadPass("res://above.matpass");
        application.Resources.FinishAll();
        var read = application.Resources.Get(above)!;
        check(read is { At: PassPlace.AfterTone, Name: "above" } && !read.Shader.IsNone && read.ShaderValues["much"].X == 0.25f && read.ShaderValues["more"].X == 4 && !read.ShaderPictures["pattern"].IsNone,
              "a pass goes on from another, its shader's values one by one");
        check(said.Has("above.matpass") && said.Has("tint"), "a key it has not is said");
        var camera = Seen(stage, above);
        camera.Get<PicturePasses2D>().Value.Passes[2] = new WornPass(above, 0.5f);
        camera.Name = "camera";
        stage.Show();
        check(stage.Is(8, 8, 255, 255, 255) && stage.Is(56, 8, 128, 128, 128), $"it is drawn with its values and its picture: {stage.At(8, 8)} {stage.At(56, 8)}");
        var saved = Scene.Save(stage.World, new SceneSaveOptions { Resources = application.Resources });
        var text = Encoding.UTF8.GetString(saved);
        using var again = new GameWorld();
        Scene.Load(again, saved, new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
        var passes = again.FindByName("camera").Get<PicturePasses2D>().Value.Passes;
        check(passes[0].Pass == above && passes[0].Strength == 1 && passes[1].Pass.IsNone && passes[2].Pass == above && passes[2].Strength == 0.5f && passes[7].Strength == 1, "a scene keeps a camera's passes: " + text);
    }

    /// <summary>A pass made of nodes, which reads what is on the picture already.</summary>
    private static void OfNodes(Stage stage, Action<bool, string> check)
    {
        string Turned(string much) => $"""
            <materialx version="1.39">
              <screen_picture name="seen" type="color3" />
              <invert name="round" type="color3"><input name="in" type="color3" nodename="seen" /></invert>
              <picture_pass name="end" type="surfaceshader"><input name="color" type="color3" nodename="round" /><input name="opacity" type="float" value="{much}" /></picture_pass>
            </materialx>
            """;
        stage.Lay("turned.graphpass", Turned("1"));
        var pass = stage.Service.LoadPass("res://turned.graphpass");
        stage.FinishAll();
        Seen(stage, pass);
        stage.Show();
        check(stage.Is(8, 8, 0, 255, 255) && stage.Is(40, 8, 255, 0, 255), $"a pass of nodes has what is drawn: {stage.At(8, 8)} {stage.At(40, 8)}");
        stage.Lay("turned.graphpass", Turned("0.5"));
        stage.Reload("turned.graphpass");
        stage.Show();
        check(stage.Is(8, 8, 128, 128, 128), $"and is followed while it is changed: {stage.At(8, 8)}");
        stage.LayBytes("turned.graphpass", null);
    }

    private static void Drawn(Stage stage, Action<bool, string> check)
    {
        var darker = Pass(stage, "darker", Darker);
        Seen(stage, darker);
        stage.Show();
        check(stage.Is(8, 8, 128, 0, 0) && stage.Is(40, 8, 0, 128, 0) && stage.Is(8, 50, 26, 51, 77), $"a pass goes over the whole picture by its alpha: {stage.At(8, 8)} {stage.At(40, 8)} {stage.At(8, 50)}");
        stage.Camera = default;
        stage.Show();
        check(stage.Is(8, 8, 255, 0, 0), $"and over nothing that is not seen by its camera: {stage.At(8, 8)}");

        Seen(stage, Pass(stage, "inverted", Inverted));
        stage.Show();
        check(stage.Is(8, 8, 0, 255, 255) && stage.Is(40, 8, 255, 0, 255) && stage.Is(8, 50, 204, 153, 102), $"one that reads the picture has what is drawn: {stage.At(8, 8)} {stage.At(40, 8)} {stage.At(8, 50)}");
        Seen(stage, Pass(stage, "moved", Moved));
        stage.Show();
        check(stage.Is(40, 8, 255, 0, 0) && stage.Is(40, 50, 51, 102, 153), $"at the place it reads: {stage.At(40, 8)} {stage.At(40, 50)}");
        Seen(stage, Pass(stage, "places", Places));
        stage.Show();
        check(stage.Is(16, 48, (int)(16.5f / Width * 255), (int)(48.5f / Width * 255), 255), $"and knows where on the picture a pixel is: {stage.At(16, 48)}");

        var given = Pass(stage, "given", Darker, pass => pass.ShaderValues["darkness"] = new Vector4(1));
        var camera = Seen(stage, given);
        stage.Show();
        check(stage.Is(8, 8, 0, 0, 0), $"a pass gives its shader values: {stage.At(8, 8)}");
        camera.Get<PicturePasses2D>().Value.Passes[0].Strength = 0.25f;
        stage.Show();
        check(stage.Is(8, 8, 191, 0, 0), $"and is seen as much as the camera says: {stage.At(8, 8)}");
        camera.Get<PicturePasses2D>().Value.Passes[0].Strength = 0;
        stage.Show();
        check(stage.Is(8, 8, 255, 0, 0), $"down to not at all: {stage.At(8, 8)}");
        Seen(stage, Pass(stage, "patterned", Patterned, pass => pass.ShaderPictures["pattern"] = stage.Picture("pattern.png", TextureFilter.Nearest)));
        stage.Show();
        check(stage.Is(8, 8, 255, 255, 255) && stage.Is(56, 8, 128, 128, 128), $"and pictures: {stage.At(8, 8)} {stage.At(56, 8)}");
    }

    private static void Several(Stage stage, Action<bool, string> check)
    {
        var (darker, inverted, moved) = (Pass(stage, "darker", Darker), Pass(stage, "inverted", Inverted), Pass(stage, "moved", Moved));
        Seen(stage, darker, inverted);
        stage.Show();
        check(stage.Is(8, 8, 127, 255, 255), $"passes follow one another: {stage.At(8, 8)}");
        Seen(stage, inverted, darker);
        stage.Show();
        check(stage.Is(8, 8, 0, 128, 128), $"in the order the camera has them: {stage.At(8, 8)}");
        Seen(stage, inverted, darker, inverted);
        stage.Show();
        check(stage.Is(8, 8, 255, 128, 128), $"whether they read the picture or not: {stage.At(8, 8)}");
        Seen(stage, inverted, inverted, moved, inverted);
        stage.Show();
        check(stage.Is(40, 8, 0, 255, 255) && stage.Is(40, 50, 204, 153, 102), $"however many read it: {stage.At(40, 8)} {stage.At(40, 50)}");
        var camera = Seen(stage, inverted, darker);
        camera.Get<PicturePasses2D>().Value.Passes[0].Strength = 0.5f;
        stage.Service.Renderer!.PicturePasses.Add(new WornPass(inverted));
        stage.Show();
        check(stage.Is(8, 8, 191, 191, 191), $"code's come after the camera's: {stage.At(8, 8)}");
        stage.Service.Renderer!.PicturePasses.Clear();
    }

    private static void Refused(Stage stage, Said said, Action<bool, string> check)
    {
        Seen(stage, Pass(stage, "far", Far), Pass(stage, "wrong", Broken), stage.Service.AddPass("empty", new PicturePass()), Pass(stage, "darker", Darker));
        stage.Show();
        stage.Show();
        check(stage.Is(8, 8, 128, 0, 0), $"a pass that cannot be drawn is left out, and the others are drawn: {stage.At(8, 8)}");
        check(said.All.Count(text => text.StartsWith("far:", StringComparison.Ordinal) && text.Contains("DISTANCE", StringComparison.Ordinal)) == 1 && said.All.Count(text => text.StartsWith("wrong:2:14:", StringComparison.Ordinal)) == 1,
              $"and why is said once: {string.Join(" | ", said.All.TakeLast(3))}");
        Seen(stage, Pass(stage, "nowhere", Nowhere), Pass(stage, "inverted", Inverted));
        stage.Show();
        check(stage.At(8, 8) is { Green: 255, Blue: 255 }, $"what is no number spoils nothing: {stage.At(8, 8)}");
    }

    private static void Followed(Stage stage, Said said, Action<bool, string> check)
    {
        var shader = stage.Write("followed.shaderpass", Darker);
        stage.Write("followed.matpass", $$"""{ "shader": "{{shader}}" }""");
        var pass = stage.Service.LoadPass("res://followed.matpass");
        Seen(stage, pass);
        stage.Show();
        check(stage.Is(8, 8, 128, 0, 0), $"a pass of the project's is drawn by its shader: {stage.At(8, 8)}");
        stage.Write("followed.shaderpass", Inverted);
        stage.Reload("followed.shaderpass");
        stage.Show();
        check(stage.Is(8, 8, 0, 255, 255), $"by what its file says now: {stage.At(8, 8)}");
        stage.Write("followed.shaderpass", Broken);
        stage.Reload("followed.shaderpass");
        stage.Show();
        check(stage.Is(8, 8, 0, 255, 255) && said.Has("followed.shaderpass:2:14:"), $"a mistake there is said, and the last good one drawn: {stage.At(8, 8)}");
        stage.Write("followed.shaderpass", Darker);
        stage.Reload("followed.shaderpass");
        stage.Write("followed.matpass", $$"""{ "shader": "{{shader}}", "shader_values": { "darkness": 1 } }""");
        stage.Reload("followed.matpass");
        stage.Show();
        check(stage.Is(8, 8, 0, 0, 0), $"and a changed pass with the values its file says: {stage.At(8, 8)}");
    }

    /// <summary>The running game's own world: whether its frame has to go into a texture is known before it is drawn.</summary>
    private static void OfTheGame(GameApplication application, Stage stage, Action<bool, string> check)
    {
        var renderer = stage.Service.Renderer!;
        stage.Fresh();
        var world = application.State!.World;
        // Shaders of materials that read the screen are there from other tests.
        var held = application.Resources.HoldsAny<Shader2D>(static shader => shader.ReadsScreen);
        var camera = world.Spawn(Transform2D.At(0, 0), new Camera2D(), PicturePasses2D.Of(Pass(stage, "darker", Darker)));
        check(renderer.ReadsTarget == held, "a pass that does not read the picture needs no texture of the frame's own");
        camera.Get<PicturePasses2D>().Value.Passes[1].Pass = Pass(stage, "inverted", Inverted);
        check(renderer.ReadsTarget, "one that does needs one");
        application.RunFrame();
        camera.Despawn();
        world.Step();
    }

    private static void Quiet(Stage stage, Action<bool, string> check)
    {
        const int Settle = 400, Steady = 300;
        var patterned = Pass(stage, "patterned", Patterned, pass => pass.ShaderPictures["pattern"] = stage.Picture("pattern.png", TextureFilter.Nearest));
        var camera = Seen(stage, Pass(stage, "darker", Darker), Pass(stage, "inverted", Inverted), patterned, Pass(stage, "moved", Moved));
        var before = 0L;
        for (var frame = 0; frame < Settle + Steady; frame++)
        {
            if (frame == Settle) before = GC.GetAllocatedBytesForCurrentThread();
            camera.Get<PicturePasses2D>().Value.Passes[0].Strength = frame % 100 / 100f;
            _ = stage.Service.Renderer!.ReadsTarget;
            stage.Draw();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"frames with passes take no memory: {allocated} bytes in {Steady} frames");
    }
}
