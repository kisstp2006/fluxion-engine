// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Declaration = Fluxion.RendererCore.UI.Declaration;
using Floating = Fluxion.RendererCore.UI.Floating;
using Sizing = Fluxion.RendererCore.UI.Sizing;

namespace Dials
{
    /// <summary>A plugin with a kind of control of its own.</summary>
    [Plugin("Dials"), DependsOn(typeof(UIPlugin))]
    public sealed class DialsPlugin : GamePlugin;

    /// <summary>A bar that is turned by a click in it and by the keys.</summary>
    [Component(Name = "Dial", SnakeCaseFields = true)]
    public struct Dial
    {
        /// <summary>How far it is turned.</summary>
        [Usual(0, 1)] public float Value;
        public float Step = 0.25f;
        public bool Locked;

        public Dial() { }

        [Message] public readonly record struct Turned(float Value);
    }

    public sealed class DialKind : ControlKind<Dial>
    {
        /// <summary>For how long any has been drawn.</summary>
        public static float Seen;

        protected override bool IsDisabled(in Dial dial) => dial.Locked;
        protected override ControlDirections KeysItUses(in Dial dial) => ControlDirections.Horizontal;

        protected override unsafe void Draw(in ControlDrawing drawing, ref Dial dial)
        {
            Seen += drawing.Seconds;
            var needle = drawing.ColorOf("DialNeedle", Color.Red);
            var floating = new Floating();
            drawing.Ui.Empty(new Declaration
            {
                Width = Sizing.Percent(dial.Value), Height = Sizing.Grow(), Floating = &floating, Passthrough = true,
                BackgroundColor = new(needle.R, needle.G, needle.B, needle.A),
            });
        }

        protected override void Hear(in ControlInput input, ref Dial dial)
        {
            var next = input.Held ? input.Pointer.X : dial.Value + input.Step.X * dial.Step;
            next = Math.Clamp(MathF.Round(next / dial.Step) * dial.Step, 0, 1);
            if (next == dial.Value) return;
            dial.Value = next;
            input.Entity.Send(new Dial.Turned(next));
        }
    }

    public sealed class DialService : GameService
    {
        public DialService(UserInterface userInterface) => userInterface.AddControl(new DialKind());
    }
}

/// <summary>A kind of control that a plugin adds: drawn, with the theme, clicked, reached by the keys, saved in a scene and told to those
/// who ask what there is.</summary>
static class OwnControlTests
{
    private const uint Width = 200, Height = 120;
    private const int Left = 20, Top = 10, DialWidth = 100, DialHeight = 20, Between = Top + DialHeight / 2;

    private const string Screen = """
        { "fluxion_scene": 3, "entities": [
          { "name": "Screen", "uuid": "00000000-0000-4000-8000-000000000001", "Control": { "mouse_filter": "ignore" }, "CanvasLayer": {} },
          { "name": "First", "uuid": "00000000-0000-4000-8000-000000000002", "parent": "00000000-0000-4000-8000-000000000001",
            "Control": { "position": "anchored", "offset_left": 20, "offset_top": 10, "width": { "mode": "fixed", "value": 100 }, "height": { "mode": "fixed", "value": 20 } },
            "Dial": { "value": 0.5 } },
          { "name": "Second", "uuid": "00000000-0000-4000-8000-000000000003", "parent": "00000000-0000-4000-8000-000000000001",
            "Control": { "position": "anchored", "offset_left": 20, "offset_top": 50, "width": { "mode": "fixed", "value": 100 }, "height": { "mode": "fixed", "value": 20 } },
            "Dial": { "value": 1 } },
          { "name": "Shaded", "uuid": "00000000-0000-4000-8000-000000000004", "parent": "00000000-0000-4000-8000-000000000001",
            "Control": { "position": "anchored", "offset_left": 20, "offset_top": 90, "width": { "mode": "fixed", "value": 100 }, "height": { "mode": "fixed", "value": 20 } },
            "Dial": { "value": 0.5 }, "Focus": { "mode": "none" }, "ControlShader": { "shader": "uid://00000000-0000-4000-8000-000000000009" } }
        ] }
        """;

    private sealed class Stage : GameState
    {
        public Entity First, Second;
        public readonly List<float> Heard = [];

        protected override void OnActivated()
        {
            var root = LoadScene("res://dials.json")[0];
            (First, Second) = (root.FindPath("First"), root.FindPath("Second"));
            First.Connect((Entity _, in Dials.Dial.Turned turned) => Heard.Add(turned.Value));
        }
    }

    public static void Run(string pictures)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-own-controls-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{ "fluxion_project": 2, "plugins": { "enabled": ["Renderer2D", "UI", "Dials"] }, "ui": { "theme": "res://dials.theme" } }""");
        File.WriteAllText(Path.Combine(folder, "dials.theme"), """
            { "fluxion_theme": 1, "types": {
              "Dial": { "styles": { "normal": { "background": "#204060", "padding": 0 }, "disabled": { "background": "#404040" } } },
              "DialNeedle": { "styles": { "normal": { "background": "#ffc000" } } } } }
            """);
        File.WriteAllText(Path.Combine(folder, "dials.json"), Screen);
        File.WriteAllText(Path.Combine(folder, "blue.shader"), "fragment {\n    target = vec4(0.0, 0.0, 1.0, 1.0) * COLOR;\n}\n");
        File.WriteAllText(Path.Combine(folder, "blue.shader.uid"), "uid://00000000-0000-4000-8000-000000000009\n");
        using var application = new TestApp(new GameApplicationOptions
        {
            Backend = Backend.None, Width = Width, Height = Height, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
            CapturePath = Path.Combine(pictures, "own-controls.png"), FixedFrameSeconds = 1f / 60, ShowConsole = false,
            GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
        });
        var stage = new Stage();
        application.SetState(stage);
        application.RunFrame();
        application.RunFrame();
        void Pixel(int x, int y, byte red, byte green, byte blue, string reason) => Check.Pixel(application.Graphics!.ReadPixels(), Width, x, y, red, green, blue, reason);
        ref Dials.Dial First() => ref stage.First.Get<Dials.Dial>().Value;

        Pixel(Left + 40, Between, 255, 192, 0, "a plugin's control draws itself, in the colour the theme gives its part");
        Pixel(Left + 70, Between, 32, 64, 96, "over the background the theme gives it by its own name");
        Pixel(Left + 70, 100, 0, 0, 255, "a shader paints one freely, in place of its background");
        Pixel(Left + 40, 100, 255, 192, 0, "under what it draws itself");
        Check.That(Dials.DialKind.Seen > 0, "it is told how long a frame took");
        application.Graphics!.SaveCapture(Path.Combine(pictures, "own-controls.png"));

        application.Move(Left + 74, Between);
        application.RunFrame();
        application.Mouse(Left + 74, Between, KeyAction.Press);
        application.RunFrame();
        application.Mouse(Left + 74, Between, KeyAction.Release);
        application.RunFrame();
        application.RunFrame();
        Check.That(First().Value == 0.75f && stage.Heard.SequenceEqual([0.75f]), $"a click in it is told with its place: {First().Value}");
        Pixel(Left + 70, Between, 255, 192, 0, "and shows");
        Check.That(stage.First.UiHasFocus(), "it takes the focus");

        void Press(Key key)
        {
            application.Key(key, KeyAction.Press);
            application.RunFrame();
            application.Key(key, KeyAction.Release);
            application.RunFrame();
        }
        Press(Key.Right);
        Check.That(First().Value == 1 && stage.First.UiHasFocus(), $"the directions it uses are its own: {First().Value}");
        Press(Key.Down);
        Check.That(stage.Second.UiHasFocus(), "the others go on to the next");
        Press(Key.Up);
        Press(Key.Tab);
        Check.That(stage.Second.UiHasFocus(), "and so does Tab");
        Press(Key.Left);
        Check.That(stage.Second.Get<Dials.Dial>().Value.Value == 0.75f && First().Value == 1, "whose keys are then the next one's");

        First().Locked = true;
        application.RunFrame();
        First().Value = 0;
        application.RunFrame();
        Pixel(Left + 70, Between, 64, 64, 64, "one that takes no input shows so");
        application.Mouse(Left + 74, Between, KeyAction.Press);
        application.RunFrame();
        application.Mouse(Left + 74, Between, KeyAction.Release);
        application.RunFrame();
        Press(Key.Right);
        Check.That(First().Value == 0, "and takes neither clicks nor keys");

        First() = new Dials.Dial { Value = 0.25f, Locked = true };
        var saved = Scene.Save(stage.World, new SceneSaveOptions { Resources = application.Resources });
        var other = new GameWorld(new Fluxion.Core.Time.FrameTime(1f / 60));
        var read = Scene.Load(other, saved, new SceneLoadOptions { Resources = application.Resources })[0].FindPath("First").Get<Dials.Dial>().Value;
        Check.That(read is { Value: 0.25f, Step: 0.25f, Locked: true }, "it is saved with the scene: " + Encoding.UTF8.GetString(saved));
        var described = SceneComponents.Find("Dial");
        Check.That(described is { Doc: "A bar that is turned by a click in it and by the keys." } && described.Fields.Select(field => field.Name).SequenceEqual(["value", "step", "locked"])
                   && described.Fields[0].Hints is { Doc: "How far it is turned." } hints && hints.Get<UsualAttribute>() is not null,
              $"and an inspector finds its fields with their words and hints: {described?.Doc}; {string.Join(", ", described?.Fields.Select(field => $"{field.Name}: {field.Hints.Doc} {field.Hints.All.Count}") ?? [])}");

        var graphics = application.Graphics;
        var picture = graphics.CreatePicture(Width, Height, "a tool's window");
        using (var view = new InterfaceView(application.Plugins.Service<UserInterface>(), stage.World))
        {
            view.Draw(new RenderTarget(default, picture, Width, Height, Fluxion.Rhi.Color4.Black), 1f / 60);
            var pixels = new byte[Width * Height * 4];
            graphics.Device.ReadTexture(picture, pixels);
            Check.Pixel(pixels, Width, Left + 10, Between, 255, 192, 0, "a tool's picture of the world has it");
            Check.That(view.ControlAt(new Vector2(Left + 70, Between)) == stage.First, "and finds it under a point");
        }
        graphics.Device.Destroy(picture);

        const int SettleFrames = 300, SteadyFrames = 300;
        for (var frame = 0; frame < SettleFrames; frame++) application.RunFrame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < SteadyFrames; frame++) application.RunFrame();
        Check.That(GC.GetAllocatedBytesForCurrentThread() == before, $"and nothing is allocated for it in a frame ({GC.GetAllocatedBytesForCurrentThread() - before} bytes)");
    }
}
