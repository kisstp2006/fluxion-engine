// SPDX-License-Identifier: MIT OR Apache-2.0
// The project file obeyed: what it says of the game, its window, its actions and
// its layers, written back with all it says that this engine does not know; and
// a game made at one size shown in a window of another.
using System.Numerics;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Configuration;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Platform;
using Fluxion.Rhi;

internal static partial class Program
{
    private const string FullProject = """
        {
          // Written by hand.
          "fluxion_project": 2,
          "application": { "name": "Meadow", "version": "1.2.0", "user_folder": "Studio/Meadow: the game", "quit_on_close": false, "max_fps": 144, "tags": ["farm"], "of_an_editor": 7 },
          "display": { "width": 320, "height": 180, "window_width": 640, "window_height": 400, "stretch_mode": "picture", "stretch_scale_mode": "integer", "vsync_mode": "disabled", "position": [10, 20] },
          "rendering": { "backend": "d3d11", "clear_color": "#ff8000" },
          "time": { "fixed_steps_per_second": 30, "max_fixed_steps": 3 },
          "input": { "actions": [
            { "name": "jump", "bindings": [{ "type": "key", "key": "space" }] },
            { "name": "wave", "deadzone": 0.25, "bindings": [{ "type": "pad_axis", "axis": "left_x", "direction": "negative" }] }
          ] },
          "touch": { "mouse_from_touch": false, "touch_from_mouse": true },
          "layer_names": { "physics_3d": ["world", "player", "", "glass"] },
          "of_another_engine": { "kept": [1, 2] }
        }
        """;

    private sealed class Jumping : GameState
    {
        protected override IEnumerable<InputActionDefinition> InputActions => [new("jump", [InputBinding.OfKey(Key.J)])];
    }

    private static GameApplicationOptions Headless(string project, string? user = null) =>
        new() { Backend = Fluxion.Platform.Backend.None, ProjectRoot = project, UserRoot = user, FixedFrameSeconds = FrameSeconds };

    private static string ProjectWith(string folder, string text)
    {
        var made = NewFolder(folder);
        File.WriteAllText(Path.Combine(made, ProjectFile.FileName), text);
        return made;
    }

    private static void ProjectObeyed()
    {
        var folder = ProjectWith("obeyed", FullProject);
        using (var application = new GameApplication(Headless(folder)))
        {
            var settings = application.Settings<ApplicationSettings>();
            Check(settings is { Name: "Meadow", Version: "1.2.0", QuitOnClose: false } && settings.Tags.SequenceEqual(["farm"]), "a game reads its own name and version");
            Check(application.Files.UserRoot.EndsWith(Path.Combine("Studio", "Meadow the game"), StringComparison.Ordinal) && !Directory.Exists(application.Files.UserRoot),
                  "the player's folder is where the project says, and not made before it is written to: " + application.Files.UserRoot);
            Check(FramePacer.MaxFramesPerSecond.Value == 144 && !GraphicsDevice.VerticalSync.Value && FramePacer.MaxFramesPerSecond.IsDefault,
                  "the project says how fast it runs until the player does");
            Check(application.Settings<DisplaySettings>() is { Position: { X: 10, Y: 20 }, StretchMode: StretchMode.Picture, StretchScaleMode: StretchScaling.Integer },
                  "vectors and enums of the display");
            var rendering = application.Settings<RenderingSettings>();
            Check(rendering.Backend == Fluxion.Rhi.Backend.D3D11 && rendering.ClearColor.ToHex() == "#ff8000", "a backend by its name, a colour by its digits");
            ColoursOfFiles();
            Check(!application.Input.Mouse.FromTouch && application.Input.Touch is { FromMouse: true, PinchFromCtrlWheel: true }, "what fingers and the mouse do for each other");

            application.SetState(new Jumping());
            var actions = application.Input.Actions;
            Check(actions["wave"].Deadzone == 0.25f && actions["jump"].Bindings.SequenceEqual([InputBinding.OfKey(Key.J)]) && actions.Find("ui_accept") is not null,
                  "the project's actions over the built-in ones, a state's over the project's");
            Check(application.State!.World.Time is { FixedDelta: 1f / 30, MaxFixedSteps: 3 }, "and its fixed step");
            var layers = application.Settings<LayerNames>().Physics3D;
            Check(layers.Mask("world", "glass") == 0b1001 && layers[1] == "player" && layers[9] == "" && Throws<KeyNotFoundException>(() => layers.Mask("water")),
                  "layers by the names the project gives them");

            var asked = 0;
            application.CloseRequested += () => asked++;
            application.Send(new Event { Kind = EventKind.Close });
            Check(application.RunFrame() && asked == 1, "a window closed is only said, where the game asks the player first");
            application.QuitOnClose = true;
            application.Send(new Event { Kind = EventKind.Close });
            Check(!application.RunFrame() && asked == 2, "until it is to end with it");
        }
        using (var application = new GameApplication(Headless(NewFolder("no-project"), TestUserFolder)))
            Check(FramePacer.MaxFramesPerSecond.Value == 0 && GraphicsDevice.VerticalSync.Value && application.QuitOnClose, "a project's choices do not stay for the next");

        var user = NewFolder("chooser");
        File.WriteAllText(Path.Combine(user, "settings.json"), """{ "values": { "app.max_fps": 90 } }""");
        using (var application = new GameApplication(Headless(folder, user)))
            Check(FramePacer.MaxFramesPerSecond.Value == 90, $"what the player chose goes over the project: {FramePacer.MaxFramesPerSecond.Value}");
        FramePacer.MaxFramesPerSecond.SetDefault(0);
        FramePacer.MaxFramesPerSecond.Reset();
    }

    private static void SettingsExplained()
    {
        var display = SettingsCatalog.Find(typeof(DisplaySettings))!;
        var least = display.Fields.Single(field => field.Key == "min_width").Hints;
        Check(display.Hints.Doc!.StartsWith("The game's window", StringComparison.Ordinal) && least.Doc!.StartsWith("The least the player", StringComparison.Ordinal)
              && least.Get<UnitAttribute>()?.Unit == "px" && least.Get<UsualAttribute>() is { Minimum: 0, Maximum: 7680 }, "a section and its fields say what they are, in what and from where to where");
        Check(display.Fields.Single(field => field.Key == "screen").Hints.Get<UsedWhenAttribute>()?.Values.Single() == nameof(WindowPlacement.CenterOfScreen), "and when they are of use");

        using var unsaid = ProjectFile.FromText("""{ "export": { "leave_out": ["*.psd"] } }""");
        var export = unsaid.Settings<ExportSettings>();
        Check(export.LeaveOut.SequenceEqual(["*.psd"]) && export.Graphics is null, "a list the file has not is none");
        export.Graphics = [];
        unsaid.Set(export);
        Check(unsaid.Text.Contains("\"graphics\": []"), "an empty one is another thing, and written: " + unsaid.Text);
        using var said = ProjectFile.FromText("""{ "export": { "graphics": ["d3d12", "vulkan"], "leave_out": "*.psd" } }""");
        export = said.Settings<ExportSettings>();
        Check(export.Graphics!.SequenceEqual([Fluxion.Rhi.Backend.D3D12, Fluxion.Rhi.Backend.Vulkan]) && export.LeaveOut.Length == 0, "a list of an enum's names");
        export.Graphics = null;
        said.Set(export);
        Check(!said.Text.Contains("graphics") && said.Text.Contains("\"leave_out\": \"*.psd\""), "none is taken out of the file: " + said.Text);
        using var wrong = ProjectFile.FromText("""{ "export": { "graphics": ["d3d12", "crayons"] } }""");
        List<string> warnings = WarningsOf(() => export = wrong.Settings<ExportSettings>());
        Check(export.Graphics is null && warnings.Single().Contains("export.graphics"), "a name of none is passed over with a warning");

        const string Letters = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1d01", More = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1d02";
        using var fonts = ProjectFile.FromText($$"""{ "text": { "font": "{{Letters}}", "fallback_fonts": ["{{More}}", "{{Letters}}"] } }""");
        var text = fonts.Settings<TextSettings>();
        Check(text.Font == AssetId.Parse(Letters) && text.FallbackFonts.SequenceEqual([AssetId.Parse(More), AssetId.Parse(Letters)]), "assets by their ids, alone and in a list");
        text.FallbackFonts = [AssetId.Parse(Letters)];
        fonts.Set(text);
        using var again = ProjectFile.FromText(fonts.Text);
        Check(again.Settings<TextSettings>().FallbackFonts.SequenceEqual([AssetId.Parse(Letters)]), "which is written as it is read: " + fonts.Text);
        using var spelled = ProjectFile.FromText("""{ "text": { "fallback_fonts": ["Arial"] } }""");
        warnings = WarningsOf(() => text = spelled.Settings<TextSettings>());
        Check(text.FallbackFonts.Length == 0 && warnings.Single().Contains("text.fallback_fonts"), "and what is no id is passed over with a warning");
    }

    private static void ProjectWrittenBack()
    {
        var folder = ProjectWith("written", FullProject.Replace("\"version\": \"1.2.0\"", "\"version\": 12"));
        using var files = new GameFiles(folder, TestUserFolder, projectWritable: true);
        using (var project = ProjectFile.Read(files))
        {
            var application = project.Settings<ApplicationSettings>();
            Check(application.Version == "" && application.Name == "Meadow", "a value a setting cannot be leaves it as it was");
            application.Name = "Árvácska";
            application.Tags = [];
            project.Set(application);
            var input = project.Settings<InputSettings>();
            input.Actions = [.. input.Actions, new InputActionDefinition("wave_back", [InputBinding.OfKey(Key.B)])];
            project.Set(input);
            var time = project.Settings<TimeSettings>();
            project.Set(time);
            project.EnabledPlugins = ["Physics2D"];
            project.Save(files);
        }
        var text = File.ReadAllText(Path.Combine(folder, ProjectFile.FileName));
        Check(text.Contains("\"of_an_editor\": 7") && text.Contains("\"of_another_engine\"") && text.Contains("\"version\": 12"), "all it says that this engine does not know is still there");
        Check(text.Contains("Árvácska") && !text.Contains("splash_color") && !text.Contains("\"screen\""), "letters as they are written, and nothing that is as it would be anyway: " + text);
        using (var again = ProjectFile.Read(files))
        {
            Check(again.Name == "Árvácska" && again.EnabledPlugins.SequenceEqual(["Physics2D"]) && again.Settings<ApplicationSettings>() is { Tags.Length: 0, MaxFps: 144 }, "read again");
            var actions = again.Settings<InputSettings>().Actions;
            Check(actions.Length == 3 && actions[1] is { Name: "wave", Deadzone: 0.25f } && actions[2].Bindings.SequenceEqual([InputBinding.OfKey(Key.B)]), "with every action");
        }
        using var made = ProjectFile.Empty;
        made.Set(new DisplaySettings { Width = 320, MouseCursorHotspot = new Vector2(3, 4) });
        using var read = ProjectFile.FromText(made.Text);
        Check(made.Text.StartsWith("{\n  \"fluxion_project\": 2", StringComparison.Ordinal) || made.Text.StartsWith("{\r\n  \"fluxion_project\": 2", StringComparison.Ordinal), "a new file says its version first: " + made.Text);
        Check(read.Settings<DisplaySettings>() is { Width: 320, Height: 720, MouseCursorHotspot: { X: 3, Y: 4 } }, "and holds what was set");
    }

    private static void MainSceneOpened()
    {
        var folder = NewFolder("main-scene");
        ProjectTemplate.Create(folder, "Opened", EngineFolder());
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, ProjectRoot = folder, UserRoot = TestUserFolder, FixedFrameSeconds = FrameSeconds, FrameLimit = 2,
        });
        application.Run();
        Check(application.State?.World is not null && application.FrameCount == 2, "a game with no code of its own runs its main scene");
    }

    private static void StretchPlaced()
    {
        static DisplayStretch Of(StretchMode mode, uint width, uint height, StretchAspect aspect = StretchAspect.Keep) => new() { Mode = mode, Width = width, Height = height, Aspect = aspect };
        var free = Of(StretchMode.Disabled, 640, 360).AreaIn(1280, 800);
        Check(free is { Width: 1280, Height: 800, Scale: 1 } && free.Fills(1280, 800), "disabled, the game is the window");

        var canvas = Of(StretchMode.Canvas, 640, 360).AreaIn(1600, 720);
        Check(canvas is { Width: 1280, Height: 720, Scale: 2, Shown.X: 160 } && canvas.FromWindow(new Vector2(160, 0)) == Vector2.Zero, "a canvas keeps its shape between two bars, scaled");
        var expanded = Of(StretchMode.Canvas, 640, 360, StretchAspect.Expand).AreaIn(1600, 720);
        Check(expanded is { Width: 1600, Scale: 2 } && expanded.Fills(1600, 720), "expanded, it shows more, with nothing between it and the window");
        var tall = Of(StretchMode.Canvas, 640, 360, StretchAspect.KeepWidth);
        Check(tall.AreaIn(1280, 1000) is { Width: 1280, Height: 1000, Scale: 2 } && tall.AreaIn(1600, 720) is { Width: 1280, Shown.X: 160 }, "keeping its width it grows down only");
        var wide = Of(StretchMode.Canvas, 640, 360, StretchAspect.KeepHeight);
        Check(wide.AreaIn(1600, 720) is { Width: 1600, Height: 720 } && wide.AreaIn(1280, 1000) is { Height: 720, Shown.Y: 140 }, "keeping its height it grows across only");

        var picture = Of(StretchMode.Picture, 320, 180).AreaIn(1280, 800);
        Check(picture is { Width: 320, Height: 180, Scale: 1, Ratio: 0.25f } && picture.Shown == new Fluxion.Rhi.Viewport(0, 40, 1280, 720), "a picture is drawn at its own size and shown larger");
        Check(picture.FromWindow(new Vector2(640, 400)) == new Vector2(160, 90) && picture.ToWindow(new Vector2(160, 90)) == new Vector2(640, 400), "a point there and back");
        Check(Of(StretchMode.Picture, 320, 180, StretchAspect.Expand).AreaIn(1280, 800) is { Width: 320, Height: 200 }, "expanded, a picture has more pixels");
        Check((Of(StretchMode.Picture, 320, 180) with { Scaling = StretchScaling.Integer }).AreaIn(800, 450).Shown is { Width: 640, X: 80 }, "whole steps leave bars all round");
        Check((Of(StretchMode.Picture, 640, 360) with { Scale = 2 }).AreaIn(1280, 720) is { Width: 320, Shown.Width: 1280 }, "twice as big shows half as much");
        Check(Of(StretchMode.Picture, 320, 180) with { Scaling = StretchScaling.Integer } is var small && small.AreaIn(200, 100).Shown.Width is > 170 and < 200, "a window too small for one step still shows it whole");
    }

    /// <summary>Covers what it is given with a picture of the target's size, a colour a pixel.</summary>
    private sealed class PixelLayer(uint width, uint height, byte[] pixels, int order, bool coversWindow) : RenderLayer
    {
        private Texture _texture;

        public (uint Width, uint Height) Given { get; private set; }
        public override int Order => order;
        public override bool CoversWindow => coversWindow;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            Given = (target.Width, target.Height);
            if (_texture.IsNone)
                _texture = graphics.Device.CreateTexture(new TextureDesc { Dimension = Dimension.D2, Width = width, Height = height, Format = GraphicsDevice.ColorFormat, Usage = Usage.Sampled }, pixels);
            if (Given == (width, height)) graphics.CopyPicture(_texture, target);
            else if (target.Clear is not null)
            {
                var clearing = new CommandList();
                clearing.BeginPass(target.Pass());
                clearing.EndPass();
                graphics.Device.Submit(clearing);
            }
        }
    }

    private static void StretchDrawn()
    {
        byte[] Pixel(byte red, byte green) => [red, green, 0, 255];
        var game = new PixelLayer(4, 2, [.. Pixel(255, 0), .. Pixel(0, 255), .. Pixel(255, 0), .. Pixel(0, 255), .. Pixel(0, 255), .. Pixel(255, 0), .. Pixel(0, 255), .. Pixel(255, 0)], RenderOrder.World, false);
        var tools = new PixelLayer(1, 1, Pixel(0, 0), RenderOrder.Tools, true);
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(NewFolder("stretched"), "frame.png"), FrameLimit = 0, UserRoot = TestUserFolder,
            ProjectRoot = ProjectWith("stretched-project", """
                { "display": { "width": 4, "height": 2, "window_width": 44, "window_height": 30, "bar_color": "#ff8000", "stretch_mode": "picture", "stretch_scale_mode": "integer" },
                  "rendering": { "clear_color": "#0000ff" } }
                """),
        });
        var graphics = application.Graphics!;
        graphics.AddLayer(tools);
        graphics.AddLayer(game);
        application.RunFrame();
        Check((graphics.Width, graphics.Height, graphics.WholeWidth, graphics.WholeHeight) == (4, 2, 44, 30) && game.Given == (4, 2) && tools.Given == (44, 30),
              $"the game is drawn at its own size, the tools at the window's: {game.Given}, {tools.Given}");
        var shown = graphics.ReadPixels();
        (byte Red, byte Green, byte Blue) At(int x, int y) => (shown[(y * 44 + x) * 4], shown[(y * 44 + x) * 4 + 1], shown[(y * 44 + x) * 4 + 2]);
        const int Step = 11, Top = 4;
        var sharp = true;
        for (var y = 0; y < 2 * Step; y++)
            for (var x = 0; x < 4 * Step; x++) sharp &= At(x, Top + y) == ((x / Step + y / Step) % 2 == 0 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)255, (byte)0));
        Check(sharp, "each of its pixels is a square of the window's, and sharp");
        Check(At(20, 1) == (255, 128, 0) && At(20, 28) == (255, 128, 0), $"with bars of the project's colour, not the game's own: {At(20, 1)}");

        application.Send(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = 22, Y = 15, Dx = 11, Dy = 0 } });
        application.RunFrame();
        Check(application.Input.Mouse.Position == new Vector2(2, 1) && Vector2.Distance(application.Input.Mouse.Delta, new Vector2(1, 0)) < 1e-5f,
              $"the pointer is on the game's pixels: {application.Input.Mouse.Position}, {application.Input.Mouse.Delta}");

        graphics.Stretch = graphics.Stretch with { Scaling = StretchScaling.Fractional, Width = 5, Height = 3 };
        application.RunFrame();
        Check((graphics.Width, graphics.Height) == (5, 3) && graphics.ReadPixels() is var other && other[(15 * 44 + 22) * 4 + 2] == 255, "another size is taken at the next frame");
        graphics.Stretch = new DisplayStretch();
        application.RunFrame();
        Check(graphics.Width == 44 && graphics.ReadPixels()[2] == 255, "and none is the window again");
    }

    private static void WindowAsAsked()
    {
        var folder = ProjectWith("window", """
            { "application": { "name": "Asked", "icon": "res://icon.png", "splash_image": "res://icon.png", "splash_color": "#204060" },
              "display": { "width": 320, "height": 180, "window_width": 480, "window_height": 300, "min_width": 200, "min_height": 150, "stretch_mode": "picture",
                           "initial_position": "absolute", "position": [120, 90], "mouse_cursor": "res://icon.png", "always_on_top": true } }
            """);
        byte[] icon = new byte[24 * 12 * 4];
        Array.Fill(icon, (byte)255);
        File.WriteAllBytes(Path.Combine(folder, "icon.png"), Fluxion.Image.Image.EncodePng(icon, 24, 12));
        using (var application = new GameApplication(new GameApplicationOptions { ProjectRoot = folder, UserRoot = NewFolder("window-user"), FrameLimit = 1, ShowConsole = false }))
        {
            var window = application.Window!.Value;
            application.RunFrame();
            Check(window.Size == (480, 300) && window.Position == (120, 90) && window.Topmost && application.Context.KeepAwake, $"a window of the size and at the place asked: {window.Size}, {window.Position}");
            Check(application.Graphics is { Width: 320, Height: 180 } && application.Errors.MessageCount == 0, "the game keeps its own size in it, and nothing went wrong");
        }
        var square = GameWindow.FitSquare(Fluxion.Image.Image.DecodeFile(Path.Combine(folder, "icon.png")), 16);
        Check(square[(8 * 16 + 8) * 4 + 3] == 255 && square[3] == 0 && square[(15 * 16 + 8) * 4 + 3] == 0, "an icon wider than it is tall is whole in the middle of its square");
        File.WriteAllText(Path.Combine(folder, ProjectFile.FileName), """{ "display": { "mode": "fullscreen" } }""");
        using (var application = new GameApplication(new GameApplicationOptions { ProjectRoot = folder, UserRoot = NewFolder("window-user"), FrameLimit = 1, ShowConsole = false }))
        {
            var screen = application.Context.Monitors[application.Window!.Value.Monitor].Current;
            application.RunFrame();
            Check((application.Graphics!.Width, application.Graphics.Height) == (screen.Width, screen.Height), $"fullscreen from its first frame: {application.Graphics.Width} x {application.Graphics.Height}");
        }
    }

    /// <summary>A colour is its digits where they say all of it, and else its numbers, so none is another once it is read again.</summary>
    private static void ColoursOfFiles()
    {
        foreach (var (colour, written) in ((Color, string)[]) [(Color.Hex(0xff8000), "\"#ff8000\""), (Color.Hexa(0xff800080), "\"#ff800080\""), (new Color(2, 0.123f, 0, 0.5f), "[2,0.123,0,0.5]")])
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream)) SettingsValues.WriteOne(writer, colour);
            var text = Encoding.UTF8.GetString(stream.ToArray());
            Check(text == written && SettingsValues.TryRead(JsonDocument.Parse(text).RootElement, out Color read) && read == colour, $"a colour is written as it is: {text}");
        }
        foreach (var (said, expected) in ((string, Vector4?)[]) [("true", new(1, 0, 0, 0)), ("false", new(0, 0, 0, 0)), ("0.5", new(0.5f, 0, 0, 0)), ("[1, 2, 3]", new(1, 2, 3, 1)), ("null", null), ("\"true\"", null)])
            Check(SettingsValues.TryReadAny(JsonDocument.Parse(said).RootElement, out var any) == expected.HasValue && (expected is null || any == expected), $"a value of a shader said as {said}: {any}");
        Check(SettingsValues.TryRead(JsonDocument.Parse("[0.5, 1, 0]").RootElement, out Color three) && three == new Color(0.5f, 1, 0), "a colour's alpha may be left out");
        Check(!SettingsValues.TryRead(JsonDocument.Parse("[0.5, 1]").RootElement, out Color _) && !SettingsValues.TryRead(JsonDocument.Parse("\"red\"").RootElement, out Color _), "what is no colour is none");
    }
}
