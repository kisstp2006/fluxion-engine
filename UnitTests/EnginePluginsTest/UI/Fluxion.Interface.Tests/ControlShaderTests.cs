// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>Controls drawn by shaders of the game's: one that inverts what is under it, drawn twice over itself; one that
/// tints its picture, its values from the scene, a script and its file; clip, fade, children and where on the screen a
/// pixel is; a separate 2D world's interface; a file that is broken; and a camera's picture in a control.</summary>
static class ControlShaderTests
{
    private const uint Width = 160, Height = 120;
    private const int Tolerance = 3;
    private const byte Ground0 = 51, Ground1 = 102, Ground2 = 153;

    private const string Invert = "fragment {\n    vec3 under = sample(SCREEN_TEXTURE, SCREEN_UV).rgb;\n    target = vec4(vec3(1.0) - under, 1.0);\n}\n";
    private const string Paint = """
        // Its picture, coloured.
        uniform Look : 1 {
            vec4 paint = vec4(1.0, 0.5, -1.0, 1.0);
            float strength = 0.25;
            vec2 spread = vec2(0.5);
            int steps = 3;
        }

        vec4 painted(vec4 colour) {
            return vec4(mix(colour.rgb, paint.rgb, strength), colour.a);
        }

        fragment {
            target = painted(sample(TEXTURE, UV) * COLOR);
            if (steps < 0) {
                target = vec4(spread, 0.0, 1.0);
                return;
            }
        }
        """;
    private const string Places = "fragment {\n    target = vec4(VIEW_UV, UV.x, 1.0);\n    target.b = target.b * step(0.0, TIME) * step(SCREEN_PIXEL_SIZE.x, 0.00626);\n}\n";
    /// <summary>A picture of its own, in the shader's own slot of old, where in the control the pixel is and what part of its picture is shown.</summary>
    private const string Patterned = """
        texture2d pattern : 0;
        [[black]] texture2d absent;
        fragment {
            target = vec4(sample(pattern, BOX_UV * 2.0).r, REGION.z, sample(absent, UV).r + BOX_UV.x, 1.0);
        }
        """;
    private const string Broken = "// Not a colour.\nfragment {\n    target = vec2(1.0, 0.0);\n}\n";

    private sealed class Warnings : LogWriter
    {
        public readonly List<string> Said = [];
        public override void Write(in LogEntry entry)
        {
            if (entry.Level is LogLevel.Warning or LogLevel.Error) Said.Add(entry.Text);
        }
    }

    private sealed class Stage : GameState
    {
        public Entity Root;
        protected override void OnActivated() => Root = LoadScene("res://shaders.json")[0];
    }

    public static void Run(string pictures)
    {
        Reading();
        Drawing(pictures);
        CameraPicture(pictures);
    }

    private static void Reading()
    {
        var paint = CanvasShader.Read("paint", Paint);
        Check.That(paint.Problem is null && paint is { ReadsPicture: true, ReadsScreen: false } && paint.Values.Count == 4
                   && paint.Values[0].Default == new Vector4(1, 0.5f, -1, 1) && paint.Values[1].Default.X == 0.25f
                   && paint.Values[2].Default == new Vector4(0.5f, 0.5f, 0, 0) && paint.Values[3].Default.X == 3,
            $"a control shader's own values have their names and defaults ({paint.Problem})");
        Check.That(CanvasShader.Read("invert", Invert) is { Problem: null, ReadsScreen: true, ReadsPicture: false }, "a control shader says it reads the screen");
        Said("a mistake", Broken, "3:");
        Said("a mistake after its target on the line", "fragment { target = vec4(1.0); vec3 a = 1; }", "1:41:");
        Said("a text that is no shader", "fragment {\n    target = `;\n}\n", "2:14:");
        Said("no fragment stage", "float one() {\n    return 1.0;\n}\n", "1:1: there is no fragment stage");
        Said("a vertex stage", "fragment {\n    target = vec4(1.0);\n}\nvertex {\n}\n", "4:1: a control's shader has no vertex stage");
        Check.That(CanvasShader.Read("patterned", Patterned) is { Problem: null, Pictures: [{ Name: "pattern" }, { Name: "absent" }] }, $"a control's shader has pictures of its own: {CanvasShader.Read("patterned", Patterned).Problem}");
        Check.That(CanvasShader.Read("slot", "uniform Look : 3 {\n    float a = 1.0;\n}\nfragment {\n    target = vec4(a);\n}\n") is { Problem: null, Values.Count: 1 }, "the slot a file writes its block at means nothing");
        Said("a matrix of its own", "uniform Look : 1 {\n    mat4 turn;\n}\nfragment {\n    target = turn * vec4(1.0);\n}\n", "2:10: `turn`");
    }

    private static void Said(string what, string text, string expected)
    {
        var problem = CanvasShader.Read(what, text).Problem;
        Check.That(problem?.Contains(expected, StringComparison.Ordinal) == true, $"a control shader with {what} says so where it is: \"{problem}\" has \"{expected}\"");
    }

    private static TestApp App(string folder, string picture, params string[] plugins)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"),
            "{\"fluxion_project\":2,\"plugins\":{\"enabled\":[" + string.Join(',', plugins.Select(plugin => $"\"{plugin}\"")) + "]}}");
        var backend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true);
        return new TestApp(new GameApplicationOptions
        {
            Backend = Backend.None, Width = Width, Height = Height, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
            CapturePath = picture, FixedFrameSeconds = 1f / 60, ShowConsole = false,
            GraphicsBackend = backend,
        });
    }

    private static void Asset(string folder, string name, byte[] bytes, int number)
    {
        File.WriteAllBytes(Path.Combine(folder, name), bytes);
        File.WriteAllText(Path.Combine(folder, name + ".uid"), $"uid://00000000-0000-4000-8000-{number:x12}\n");
    }

    private static void Drawing(string pictures)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-control-shaders-" + Environment.ProcessId);
        var picture = Path.Combine(pictures, "control-shaders.png");
        var warnings = new Warnings();
        Log.AddWriter(warnings);
        // An error is shown over the picture, which is measured here.
        ErrorDisplay.ShowErrors.Value = false;
        using var application = App(folder, picture, "UI", "Renderer2D");
        Asset(folder, "invert.shader", Encoding.UTF8.GetBytes(Invert), 1);
        Asset(folder, "paint.shader", Encoding.UTF8.GetBytes(Paint), 2);
        Asset(folder, "places.shader", Encoding.UTF8.GetBytes(Places), 3);
        Asset(folder, "broken.shader", Encoding.UTF8.GetBytes(Broken), 4);
        Asset(folder, "patterned.shader", Encoding.UTF8.GetBytes(Patterned), 5);
        // Green on its left, red on its right.
        byte[] texels = [0, 200, 0, 255, 0, 200, 0, 255, 200, 0, 0, 255, 200, 0, 0, 255];
        File.WriteAllBytes(Path.Combine(folder, "halves.png"), Fluxion.Image.Image.EncodePng(texels, 4, 1));
        File.WriteAllText(Path.Combine(folder, "shaders.json"), Scene);
        var stage = new Stage();
        application.SetState(stage);
        application.RunFrame();
        application.RunFrame();
        var shown = application.Graphics!.ReadPixels();
        application.Graphics.SaveCapture(picture);
        void Shows(int x, int y, int red, int green, int blue, string reason)
        {
            var at = (y * (int)Width + x) * 4;
            Check.That(Math.Abs(shown[at] - red) <= Tolerance && Math.Abs(shown[at + 1] - green) <= Tolerance && Math.Abs(shown[at + 2] - blue) <= Tolerance,
                $"{reason} ({shown[at]}, {shown[at + 1]}, {shown[at + 2]})");
        }

        Shows(150, 110, Ground0, Ground1, Ground2, "the ground is as its colour");
        Shows(10, 30, 255 - Ground0, 255 - Ground1, 255 - Ground2, "a control's shader inverts what is under it");
        Shows(30, 10, Ground0, Ground1, Ground2, "one over it inverts that again");
        Shows(50, 10, 255 - Ground0, 255 - Ground1, 255 - Ground2, "and what is beside it once");
        Shows(75, 10, 128, 100, 0, "a shader paints its own picture's left by the scene's values");
        Shows(95, 10, 228, 0, 0, "and its right");
        Shows(115, 10, 255 - Ground0, 255 - Ground1, 255 - Ground2, "a shader's control is drawn in its parent's clip");
        Shows(135, 10, Ground0, Ground1, Ground2, "and not out of it");
        Shows(10, 50, (Ground0 + 255 - Ground0) / 2, (Ground1 + 255 - Ground1) / 2, (Ground2 + 255 - Ground2) / 2, "a shader that reads no colour fades with its control");
        Shows(30, 50, 255, 0, 255, "a control whose shader is broken is drawn plain");
        Shows(50, 50, 255, 255, 0, "a shader's control has its children over it");
        Shows(60, 80, (int)(60.5f / Width * 255), (int)(80.5f / Height * 255), (int)(20.5f / 40 * 255), "a shader is told where on the screen and in its picture a pixel is");
        Shows(105, 45, 255, 255 - 128, 255, "a shader in a separate 2D world's interface reads that world's picture");
        void ShowsPattern(string when)
        {
            Shows(94, 90, 0, 255, 29, $"a shader reads a picture of its own {when}");
            Shows(106, 90, 200, 255, 105, "and that is where in the control the pixel is");
            Shows(114, 90, 0, 255, 156, "again past its edge");
            Shows(126, 90, 200, 255, 233, "with one that nobody gives as the shader says");
        }
        ShowsPattern("that the scene names");
        Check.That(warnings.Said.FindAll(static said => said.Contains("res://broken.shader:3:", StringComparison.Ordinal)).Count == 1,
            $"a broken shader is said in the log once, with its line: {string.Join(" | ", warnings.Said)}");

        var painted = stage.Root.FindByName("Paint");
        Check.That(painted.ShaderDefault("strength").X == 0.25f && painted.ShaderValue("strength").X == 0.5f && painted.ShaderValue("steps").X == 3,
            "a script reads a value the scene gives, and the shader's own default");
        var saved = Encoding.UTF8.GetString(Fluxion.Core.Scenes.Scene.Save(stage.World, new SceneSaveOptions { Resources = application.Resources }));
        Check.That(saved.Contains("uid://00000000-0000-4000-8000-000000000002", StringComparison.Ordinal), "a scene keeps a control's shader by its id");
        File.WriteAllText(Path.Combine(folder, "shaders.json"), saved);
        painted.SetShaderValue("strength", 1f);
        painted.SetShaderValue("paint", new Color(0, 0, 1));
        application.RunFrame();
        shown = application.Graphics.ReadPixels();
        Shows(75, 10, 0, 0, 255, "a value set by a script is drawn with");
        painted.SetShaderValue("steps", -1);
        painted.SetShaderValue("spread", new Vector2(1, 0.5f));
        application.RunFrame();
        shown = application.Graphics.ReadPixels();
        Shows(75, 10, 255, 128, 0, "a whole number and a vector too");
        painted.SetShaderValue("strenght", 1f);
        application.RunFrame();
        application.RunFrame();
        Check.That(warnings.Said.FindAll(static said => said.Contains("`strenght`", StringComparison.Ordinal)).Count == 1, "a value the shader does not have is said once");

        const int SettleFrames = 300, SteadyFrames = 300;
        var allocated = 0L;
        for (var frame = 0; frame < SettleFrames + SteadyFrames; frame++)
        {
            if (frame == SettleFrames) allocated = GC.GetAllocatedBytesForCurrentThread();
            painted.SetShaderValue("strength", frame / 1000f);
            painted.SetShaderValue("paint", new Vector4(frame / 1000f));
            application.RunFrame();
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check.That(allocated == 0, $"values set each frame and shaders that read the screen allocate nothing ({allocated} bytes in {SteadyFrames} frames)");

        stage = new Stage();
        application.SetState(stage);
        application.RunFrame();
        application.RunFrame();
        shown = application.Graphics.ReadPixels();
        Shows(75, 10, 128, 100, 0, "the scene's values are there after it is saved and loaded");
        ShowsPattern("after the scene is saved and loaded");
        stage.Root.FindByName("Patterned").SetShaderPicture("absent", "res://halves.png");
        application.RunFrame();
        shown = application.Graphics.ReadPixels();
        Shows(126, 90, 200, 255, 255, "a picture given by a script is read");

        // The file is changed: into another shader, then into one with a mistake, which leaves the last good one.
        var red = "fragment {\n    target = vec4(1.0, 0.0, 0.0, 1.0);\n}\n";
        foreach (var text in (string[])[red, Broken])
        {
            File.WriteAllText(Path.Combine(folder, "patterned.shader"), text);
            application.Resources.Reload(["res://patterned.shader"]);
            application.Resources.FinishAll();
            application.RunFrame();
            shown = application.Graphics.ReadPixels();
            Shows(126, 90, 255, 0, 0, text == red ? "a shader whose file is changed is drawn as it is now" : "a mistake in its file leaves the last good one drawn");
        }
        Check.That(warnings.Said.Exists(static said => said.Contains("res://patterned.shader:3:", StringComparison.Ordinal)), "and is said with its line");
        Log.RemoveWriter(warnings);
        ErrorDisplay.ShowErrors.Value = true;
    }

    /// <summary>A camera that looks at a red box and draws into a picture of its own, shown by a control as it is and
    /// through a shader, and by a sprite.</summary>
    private static void CameraPicture(string pictures)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-control-cameras-" + Environment.ProcessId);
        var picture = Path.Combine(pictures, "control-camera.png");
        using var application = App(folder, picture, "UI", "Renderer2D", "Renderer3D");
        if (application.Plugins.Service<Graphics3D>() is not { Renderer: not null } graphics)
        {
            Console.WriteLine("Skipped a camera's picture: this device draws no 3D.");
            return;
        }
        var stage = new Empty();
        application.SetState(stage);
        var world = stage.World;
        var red = graphics.AddMaterial("red", new Material { Name = "red", Color = new Vector4(1, 0, 0, 1), Unlit = true });
        world.Spawn(new Transform3D { Position = new Vector3(0, 0, -3) }, new MeshInstance3D { Mesh = graphics.AddMesh("box", Mesh3D.Box(new Vector3(40, 40, 1), red)) });
        // The game's own camera looks the other way.
        world.Spawn(new Transform3D { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) }, new Camera3D());
        var camera = world.Spawn(new Transform3D(), new Camera3D(), RenderView3D.Of(64, 64), Exposure3D.At(MathF.Log2(1 / 1.2f)));
        var canvas = world.Spawn(Control.Fill(), new CanvasLayer());
        var plain = world.Spawn(Box(0, 0, 80, 60), new TextureRect(), new ViewTexture { View = camera.Id });
        plain.SetParent(canvas);
        var swapped = application.Resources.Add("swap", CanvasShader.Read("swap", "fragment {\n    target = vec4(sample(TEXTURE, UV).bgr, 1.0);\n}\n"));
        var shaded = world.Spawn(Box(80, 0, 80, 60), new TextureRect(), new ViewTexture { View = camera.Id }, new ControlShader { Shader = swapped });
        shaded.SetParent(canvas);
        world.Spawn(Transform2D.At(80, 90), new Sprite2D { Width = 160, Height = 60 }, new ViewTexture { View = camera.Id });
        const int Frames = 4;
        for (var frame = 0; frame < Frames; frame++) application.RunFrame();
        var shown = application.Graphics!.ReadPixels();
        application.Graphics.SaveCapture(picture);
        var (left, right) = ((30 * (int)Width + 40) * 4, (30 * (int)Width + 120) * 4);
        Check.That(shown[left] > 100 && shown[left + 2] < shown[left] / 3, $"a TextureRect shows a camera's own picture ({shown[left]}, {shown[left + 1]}, {shown[left + 2]})");
        Check.That(Math.Abs(shown[right + 2] - shown[left]) <= Tolerance && Math.Abs(shown[right] - shown[left + 2]) <= Tolerance,
            $"and its shader reads it ({shown[right]}, {shown[right + 1]}, {shown[right + 2]})");
        var below = (90 * (int)Width + 40) * 4;
        Check.That(Math.Abs(shown[below] - shown[left]) <= Tolerance && shown[below + 2] < shown[below] / 3,
            $"a sprite shows it too ({shown[below]}, {shown[below + 1]}, {shown[below + 2]})");
        camera.Get<RenderView3D>().Value.Width = 32;
        for (var frame = 0; frame < Frames; frame++) application.RunFrame();
        shown = application.Graphics.ReadPixels();
        Check.That(shown[left] > 100 && shown[right + 2] > 100 && shown[below] > 100, "and each shows it at a new size");
    }

    private sealed class Empty : GameState;

    private static Control Box(float x, float y, float width, float height) => new()
    {
        Placement = ControlPosition.Anchored, OffsetLeft = x, OffsetTop = y, Width = ControlSize.Fixed(width), Height = ControlSize.Fixed(height),
    };

    private const string Scene = """
        {
          "fluxion_scene":3,
          "entities":[
            {"name":"Root","uuid":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","anchor_right":1,"anchor_bottom":1},"CanvasLayer":{}},
            {"name":"Ground","uuid":"10000000-0000-4000-8000-000000000002","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","anchor_right":1,"anchor_bottom":1},"ColorRect":{"color":{"r":0.2,"g":0.4,"b":0.6,"a":1}}},
            {"name":"Over","uuid":"10000000-0000-4000-8000-000000000003","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","z_index":2,"offset_left":20,"width":{"mode":"fixed","value":40},"height":{"mode":"fixed","value":20}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}},
            {"name":"Under","uuid":"10000000-0000-4000-8000-000000000004","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","z_index":1,"width":{"mode":"fixed","value":40},"height":{"mode":"fixed","value":40}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}},
            {"name":"Paint","uuid":"10000000-0000-4000-8000-000000000005","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":70,"width":{"mode":"fixed","value":30},"height":{"mode":"fixed","value":30}},
             "TextureRect":{"texture":"res://halves.png"},
             "ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000002","values":{"strength":0.5,"paint":"#ff0000"}}},
            {"name":"Clip","uuid":"10000000-0000-4000-8000-000000000006","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","clip":true,"offset_left":110,"width":{"mode":"fixed","value":20},"height":{"mode":"fixed","value":20}}},
            {"name":"Clipped","uuid":"10000000-0000-4000-8000-000000000007","parent":"10000000-0000-4000-8000-000000000006",
             "Control":{"position":"anchored","width":{"mode":"fixed","value":40},"height":{"mode":"fixed","value":40}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}},
            {"name":"Faded","uuid":"10000000-0000-4000-8000-000000000008","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_top":40,"width":{"mode":"fixed","value":20},"height":{"mode":"fixed","value":20}},
             "Appearance":{"modulate":{"r":1,"g":1,"b":1,"a":0.5}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}},
            {"name":"Broken","uuid":"10000000-0000-4000-8000-000000000009","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":20,"offset_top":40,"width":{"mode":"fixed","value":20},"height":{"mode":"fixed","value":20}},
             "ColorRect":{"color":{"r":1,"g":0,"b":1,"a":1}},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000004"}},
            {"name":"BrokenToo","uuid":"10000000-0000-4000-8000-00000000000a","parent":"10000000-0000-4000-8000-000000000009",
             "Control":{"position":"anchored","offset_top":20,"width":{"mode":"fixed","value":10},"height":{"mode":"fixed","value":5}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000004"}},
            {"name":"Parent","uuid":"10000000-0000-4000-8000-00000000000b","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":40,"offset_top":40,"width":{"mode":"fixed","value":20},"height":{"mode":"fixed","value":20}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}},
            {"name":"Child","uuid":"10000000-0000-4000-8000-00000000000c","parent":"10000000-0000-4000-8000-00000000000b",
             "Control":{"position":"anchored","offset_left":5,"offset_top":5,"width":{"mode":"fixed","value":10},"height":{"mode":"fixed","value":10}},
             "ColorRect":{"color":{"r":1,"g":1,"b":0,"a":1}}},
            {"name":"Places","uuid":"10000000-0000-4000-8000-00000000000d","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":40,"offset_top":70,"width":{"mode":"fixed","value":40},"height":{"mode":"fixed","value":40}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000003"}},
            {"name":"Patterned","uuid":"10000000-0000-4000-8000-000000000013","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":90,"offset_top":80,"width":{"mode":"fixed","value":40},"height":{"mode":"fixed","value":20}},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000005","values":{"pattern":"res://halves.png"}}},
            {"name":"WorldScreen","uuid":"10000000-0000-4000-8000-00000000000e","parent":"10000000-0000-4000-8000-000000000001",
             "Control":{"position":"anchored","offset_left":90,"offset_top":40,"width":{"mode":"fixed","value":32},"height":{"mode":"fixed","value":32}},
             "TextureRect":{},"ViewTexture":{"view":"10000000-0000-4000-8000-00000000000f"}},
            {"name":"World","uuid":"10000000-0000-4000-8000-00000000000f","World2D":{"width":32,"height":32}},
            {"name":"WorldCanvas","uuid":"10000000-0000-4000-8000-000000000010","parent":"10000000-0000-4000-8000-00000000000f",
             "Control":{},"CanvasLayer":{}},
            {"name":"WorldGround","uuid":"10000000-0000-4000-8000-000000000011","parent":"10000000-0000-4000-8000-000000000010",
             "Control":{"position":"anchored","anchor_right":1,"anchor_bottom":1},"ColorRect":{"color":{"r":0,"g":0.5,"b":0,"a":1}}},
            {"name":"WorldInvert","uuid":"10000000-0000-4000-8000-000000000012","parent":"10000000-0000-4000-8000-000000000010",
             "Control":{"position":"anchored","anchor_right":1,"anchor_bottom":0.5},
             "ColorRect":{},"ControlShader":{"shader":"uid://00000000-0000-4000-8000-000000000001"}}
          ]
        }
        """;
}
