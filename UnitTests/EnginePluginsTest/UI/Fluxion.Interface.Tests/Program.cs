// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Scripting;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Command = Fluxion.RendererCore.UI.Command;
using Declaration = Fluxion.RendererCore.UI.Declaration;
using Sizing = Fluxion.RendererCore.UI.Sizing;
using Clip = Fluxion.RendererCore.UI.Clip;
using Event = Fluxion.Platform.Event;

if (args is [("--compare" or "--compare-window"), var sceneFolder, var output, var backend])
{
    HudBenchmark.Run(sceneFolder, output, backend, args[0] == "--compare-window");
    return;
}

if (args is ["--shaders", var pictures])
{
    ControlShaderTests.Run(Path.GetFullPath(pictures));
    return;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-game-ui-" + Environment.ProcessId);
Directory.CreateDirectory(folder);
var picture = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(folder, "hud.png");
File.WriteAllText(Path.Combine(folder, "project.fluxion"), """
    {"fluxion_project":2,"plugins":{"enabled":["UI","Renderer2D"]},"gui":{"theme":"res://ui.theme"}}
    """);
File.WriteAllText(Path.Combine(folder, "ui.theme"), """
    { // As people write: a comment, and a comma after the last.
      "fluxion_theme":1,"types":{"Panel":{"styles":{"normal":{"background":"#204060","border":0,"corners":0}}}},}
    """);
byte[] texel = [20, 200, 80, 255];
File.WriteAllBytes(Path.Combine(folder, "picture.png"), Fluxion.Image.Image.EncodePng(texel, 1, 1));
File.WriteAllText(Path.Combine(folder, "menu.json"), Menu.Scene);
if (args.Length > 1) File.Copy(Path.GetFullPath(args[1]), Path.Combine(folder, "HUD.json"), overwrite: true);
using var application = new TestApp(new GameApplicationOptions
{
    Backend = Backend.None, Width = args.Length > 1 ? 1280u : 480u, Height = args.Length > 1 ? 720u : 270u,
    ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    CapturePath = picture, FixedFrameSeconds = 1f / 60, ShowConsole = false,
    GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
});
var game = new Menu(args.Length > 1);
application.SetState(game);
application.RunFrame();

Check.That(game.Customs > 0 && game.LastCustom == 7 && game.CustomTargetWasPreserved && game.CustomWasClipped,
    "custom UI commands run between render passes with the target and clip preserved");
Check.That(game.Button.TryGetUiRect(out var first), "a scene button has a layout");
Check.That(first.X >= 45 && first.Y >= 20, $"the button respects its anchors {first}");
Check.That(game.Button.UiText() == "Play the level", "legacy inline text is available through the C# API");
Check.That(game.Button.Has<Button>() && game.Button.Has<Control>(), "scene components are typed ECS data");
var saved = System.Text.Encoding.UTF8.GetString(Scene.Save(game.World));
Check.That(saved.Contains("Play the level", StringComparison.Ordinal), "inline text survives scene save");
var api = ScriptApiParts.Of("Fluxion.Interface");
Check.That(api?.Components.Any(component => component.Name == "Control") == true, "the scripting host sees scene controls");
Check.That(api?.Functions.Any(function => function.Name.EndsWith("SetUiText", StringComparison.OrdinalIgnoreCase)) == true,
    "the scripting host sees the HUD text setter");
Check.That(api?.Events.Any(message => message.Name == "Button.Pressed") == true, "the scripting host sees button signals");

var shown = application.Graphics!.ReadPixels();
File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(picture)!, "world-surface.png"),
    Fluxion.Image.Image.EncodePng(shown, (int)application.Graphics.Width, (int)application.Graphics.Height));
Check.Pixel(shown, application.Graphics.Width, 18, 188, 32, 64, 96, "a legacy project theme styles the panel");
Check.Pixel(shown, application.Graphics.Width, 78, 188, 20, 200, 80, "a legacy TextureRect samples its image");
Check.Pixel(shown, application.Graphics.Width, 138, 188, 20, 200, 80, "a legacy NinePatchRect samples its image");
Check.Pixel(shown, application.Graphics.Width, 332, 184, 255, 0, 0, "a separate world's interface appears through ViewTexture");
Check.Pixel(shown, application.Graphics.Width, 358, 184, 0, 255, 0, "a separate world's sprites appear beneath its interface");
Check.Pixel(shown, application.Graphics.Width, 416, 184, 255, 0, 0, "a Sprite can show a separate world's image");
Check.That(game.WorldColor.TryGetUiRect(out var worldRect) && worldRect.X == 0 && worldRect.Z == 32,
    "a script can query the UI layout of a separate world");
game.WorldColor.Get<ColorRect>().Value.Color = Color.Blue;
application.RunFrame();
Check.Pixel(application.Graphics.ReadPixels(), application.Graphics.Width, 332, 184, 0, 0, 255, "changes to a world's UI reach the displayed texture");
game.WorldRoot.Get<RenderView2D>().Value.Enabled = false;
game.WorldColor.Get<ColorRect>().Value.Color = Color.Red;
application.RunFrame();
Check.Pixel(application.Graphics.ReadPixels(), application.Graphics.Width, 332, 184, 0, 0, 255, "an inactive world keeps its last picture");
game.WorldRoot.Get<RenderView2D>().Value.Enabled = true;
game.WorldRoot.Get<RenderView2D>().Value.Width = 128;
application.RunFrame();
Check.Pixel(application.Graphics.ReadPixels(), application.Graphics.Width, 326, 184, 255, 0, 0, "resizing a world replaces the displayed texture");
game.WorldRoot.Get<RenderView2D>().Value.Width = 64;
application.RunFrame();
application.Move(324, 176);
application.RunFrame();
application.Mouse(324, 176, KeyAction.Press);
application.RunFrame();
application.Mouse(324, 176, KeyAction.Release);
application.RunFrame();
Check.That(game.WorldPresses == 1, "a button in a separate world responds through its TextureRect");
// Showing the world's left half, a press a quarter of the way across its box lands an eighth of the way across the
// world: on the button, which the whole picture would have put it beside.
var worldScreen = game.Root.FindPath("WorldScreen");
worldScreen.Get<TextureRect>().Value.Region = new Region(0, 0, 0.5f, 1);
application.RunFrame();
application.Move(336, 178);
application.RunFrame();
application.Mouse(336, 178, KeyAction.Press);
application.RunFrame();
application.Mouse(336, 178, KeyAction.Release);
application.RunFrame();
Check.That(game.WorldPresses == 2, "a press through a TextureRect lands in the region it shows");
worldScreen.Get<TextureRect>().Value.Region = Region.Full;
var x = first.X + first.Z / 2;
var y = first.Y + first.W / 2;
application.Move(x, y);
application.RunFrame();
Check.That(application.Input.PointerHandled, "the UI owns the click over its button");
application.Mouse(x, y, KeyAction.Press);
application.RunFrame();
application.Mouse(x, y, KeyAction.Release);
application.RunFrame();
Check.That(game.Button.Get<Button>().Value.Checked, "mouse toggles a scene button");
Check.That(game.Presses == 1, "C# subscriptions receive the pressed signal");
Check.That(game.Button.UiHasFocus(), "the button takes focus");
var clicks = game.Presses;
application.Key(Key.Enter, KeyAction.Press);
application.RunFrame();
application.Key(Key.Enter, KeyAction.Release);
application.RunFrame();
Check.That(game.Presses == clicks + 1, "focused button activates through the keyboard");
application.Input.Mouse.Locked = true;
application.Mouse(x, y, KeyAction.Press);
application.RunFrame();
application.Mouse(x, y, KeyAction.Release);
application.RunFrame();
Check.That(game.Presses == clicks + 1 && !application.Input.PointerHandled, "a locked pointer presses nothing in the interface");
application.Input.Mouse.Locked = false;

var threeLines = new ScrollLines { X = 3, Y = 3 };
Check.That(UserInterface.WheelScroll(new Vector2(0, -1), Mods.None, threeLines, 1, 270) == new Vector2(0, 40),
    "a notch towards the reader scrolls on down by three lines, forty pixels");
Check.That(UserInterface.WheelScroll(new Vector2(0, -1), Mods.Shift, threeLines, 2, 270) == new Vector2(80, 0),
    "with Shift the wheel scrolls to the right, at the interface's scale");
Check.That(UserInterface.WheelScroll(new Vector2(0, 1), Mods.None, threeLines with { Page = true }, 1, 400) == new Vector2(0, -350),
    "a system that scrolls by pages moves all but an eighth of the window");
game.Button.SetUiVisible(false);
application.RunFrame();
Check.That(!game.Button.TryGetUiRect(out _), "hiding via the script API removes the control from the frame");
Check.That(!shown.AsSpan().SequenceEqual(application.Graphics!.ReadPixels()), "visibility changes rendered pixels");

Check.That(game.Edit.TryGetUiRect(out _), "the edit box is laid out");
game.Edit.FocusUi();
application.RunFrame();
application.Feed(new Event { Kind = EventKind.Char, Character = new CharData { Codepoint = 0x0151 } });
application.RunFrame();
Check.That(game.Edit.UiText().Contains('ő'), "text entry updates the scene value with Unicode");
game.Button.SetUiVisible(true);
application.RunFrame();
game.Button.FocusUi();
application.Key(Key.Tab, KeyAction.Press);
application.RunFrame();
Check.That(game.Edit.UiHasFocus(), "an explicit legacy focus neighbor receives Tab");
application.Key(Key.Tab, KeyAction.Release);
void Hold(string action)
{
    application.Input.Actions[action].Press();
    application.RunFrame();
    application.Input.Actions[action].Release();
    application.RunFrame();
}
game.Button.FocusUi();
application.RunFrame();
Hold("ui_next");
Check.That(game.Edit.UiHasFocus(), "and what a controller's button does, once the game gives the action one");
Hold("ui_previous");
Check.That(game.Button.UiHasFocus(), "and back");
void Press(Key key, Mods mods = Mods.None)
{
    application.Key(key, KeyAction.Press, mods);
    application.RunFrame();
    application.Key(key, KeyAction.Release, mods);
    application.RunFrame();
}
Press(Key.Tab);
Press(Key.Tab, Mods.Shift);
Check.That(game.Button.UiHasFocus(), "Tab goes on and with Shift back");
var next = application.Input.Actions["ui_next"];
next.UnbindAll();
next.Bind(InputBinding.OfKey(Key.PageDown));
Press(Key.Tab);
Check.That(game.Button.UiHasFocus(), "a game whose Tab is the player's list keeps it");
Press(Key.PageDown);
Check.That(game.Edit.UiHasFocus(), "and has another key go from control to control");
next.UnbindAll();
next.Bind(InputBinding.OfKey(Key.Tab));

byte[] Hovered(float delay, float width, int frames)
{
    var settings = application.Plugins.Settings<UISettings>();
    (settings.TooltipDelay, settings.TooltipWidth) = (delay, width);
    application.Move(0, 0);
    application.RunFrame();
    application.Move(x, y);
    for (var frame = 0; frame < frames; frame++) application.RunFrame();
    return application.Graphics!.ReadPixels();
}
// A field with the focus blinks: the pictures would differ by that.
game.Button.FocusUi();
var untold = Hovered(100, 360, 3);
game.Button.SetUiTooltip("Begins the level where it was left");
Check.That(untold.AsSpan().SequenceEqual(Hovered(100, 360, 3)), "a tooltip waits as long as the project says");
var told = Hovered(0, 360, 3);
application.Graphics!.SaveCapture(Path.Combine(Path.GetDirectoryName(picture)!, "tooltip.png"));
Check.That(!untold.AsSpan().SequenceEqual(told), "then shows");
Check.That(!told.AsSpan().SequenceEqual(Hovered(0, 120, 3)), "and is as wide as it says");
application.Graphics!.SaveCapture(Path.Combine(Path.GetDirectoryName(picture)!, "tooltip-narrow.png"));
Hovered(0.6f, 360, 1);
game.Button.SetUiTooltip("");

var action = application.Input.Actions["touch_demo"];
application.Touch(1, 203, 188, TouchPhase.Down);
application.Touch(2, 263, 188, TouchPhase.Down);
application.RunFrame();
Check.That(action.IsDown && game.Touches == 2, "two scene touch buttons hold their shared action");
application.Touch(1, 203, 188, TouchPhase.Up);
application.RunFrame();
Check.That(action.IsDown && game.Releases == 1, "the second touch still holds the action");
action.Press();
application.Touch(2, 263, 188, TouchPhase.Up);
application.RunFrame();
Check.That(action.IsDown && game.Releases == 2, "touch release preserves a scripted hold");
action.Release();
Check.That(!action.IsDown, "the touch action releases when its final source lets go");

game.Modal.Get<Popup>().Value.Open = true;
application.RunFrame();
application.RunFrame();
Check.That(game.Modal.TryGetUiRect(out _), "the popup opens from script");
game.Modal.Get<Popup>().Value.Open = false;
application.RunFrame();
Check.That(!game.Modal.TryGetUiRect(out _) && game.Closures == 1, "closing a popup from script emits its signal once");

if (args.Length > 1)
{
    Check.That(saved.Contains("res://UI/HUD.flux", StringComparison.Ordinal), "saving keeps the legacy HUD script asset for future loads");
    Check.That(game.Hud.FindByName("HealthText").UiText() == "ÉLET  42", "the fps-starter HUD was updated by its attached C# script");
    Check.That(game.Hud.FindByName("Crosshair").FindPath("Left").TryGetUiRect(out var left), "the HUD crosshair is laid out");
    Check.That(MathF.Abs(left.X - (application.Graphics.Width / 2f - 13)) < 0.1f, $"legacy crosshair placement matches the scene {left}");
    game.HudScript.Health = 24;
    game.HudScript.Reloading = true;
    game.HudScript.Hit = true;
    application.RunFrame();
    Check.That(game.Hud.FindByName("HealthText").UiText() == "ÉLET  24", "the unchanged HUD updates after damage");
    Check.That(game.Hud.FindByName("AmmoText").UiText().Contains("TÖLTÉS", StringComparison.Ordinal), "the HUD displays the reload state");
    Check.That(game.Hud.FindByName("HitMarker").TryGetUiRect(out _), "a C# script can show the authored hit marker");
    Check.That(game.Hud.FindByName("DamageOverlay").Get<ColorRect>().Value.Color.A > 0, "a C# script changes the authored damage overlay");
    game.HudScript.Health = 42;
    game.HudScript.Reloading = game.HudScript.Hit = false;
}
// Two characters no font has are drawn alike.
byte[] Drawn(string text)
{
    game.Button.SetUiText(text);
    application.RunFrame();
    return application.Graphics!.ReadPixels();
}
var worded = game.Button.UiText();
Check.That(Drawn("\uF7FE").AsSpan().SequenceEqual(Drawn("\uF7FF")) && !Drawn(Icons.Home).AsSpan().SequenceEqual(Drawn(Icons.Rocket)), "a control's text can have the engine's icons");
Drawn(worded);
Check.That(application.Plugins.Service<UserInterface>().DrawCalls > 0, "RHI submitted UI batches");
// While a headset shows the game, the interface has a size of its own, and the player another over it.
application.RunFrame();
game.Button.TryGetUiRect(out var flat);
var layer = game.World.Module<Interface>();
var uiSettings = application.Plugins.Settings<UISettings>();
(uiSettings.HeadsetScale, layer.PlayerHeadsetScale) = (2, 1.5f);
float PixelsAUnit() => application.Plugins.Service<UserInterface>().Scale;
var plainScale = PixelsAUnit();
application.RunFrame();
Check.That(PixelsAUnit() == plainScale, "the headset's size is not the window's");
application.Graphics!.DrawFlatApart(application.Graphics.Width, application.Graphics.Height);
application.RunFrame();
Check.That(MathF.Abs(PixelsAUnit() - plainScale * 3) < 0.001f, $"in a headset the project's and the player's scale are both taken: {PixelsAUnit()}");
(uiSettings.HeadsetScale, layer.PlayerHeadsetScale, uiSettings.LeastHeadsetFontSize) = (1, 1, 0);
application.RunFrame();
application.RunFrame();
var plainLetters = application.Graphics.ReadPixels();
uiSettings.LeastHeadsetFontSize = 24;
application.RunFrame();
application.RunFrame();
Check.That(!plainLetters.AsSpan().SequenceEqual(application.Graphics.ReadPixels()) && layer.LeastFontSize == 24, "its letters are no smaller than the least");
application.Graphics.DrawFlatInWindow();
uiSettings.LeastHeadsetFontSize = 0;
layer.PlayerScale = 2;
application.RunFrame();
Check.That(PixelsAUnit() == plainScale * 2 && layer.LeastFontSize == 0, "on a screen the player has a size too");
layer.PlayerScale = 1;
application.RunFrame();
application.RunFrame();
Check.That(game.Button.TryGetUiRect(out var again) && again == flat, "and back as it was");
// Not with the HUD: its fixture script formats new strings every frame, as the game's own script does.
if (args.Length <= 1)
{
    // Past the first frames, where caches fill and laid-out text is let go once.
    const int SettleFrames = 300, SteadyFrames = 600;
    for (var frame = 0; frame < SettleFrames; frame++) application.RunFrame();
    var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    for (var frame = 0; frame < SteadyFrames; frame++) application.RunFrame();
    var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
    Check.That(allocated == 0, $"a steady frame of controls, a separate world and its pictures allocates nothing ({allocated} bytes in {SteadyFrames} frames)");
}
if (args.Length > 1)
{
    game.Root.SetUiVisible(false);
    game.WorldSpriteScreen.Enabled = false;
    application.Graphics.ClearColor = Color.Hex(0x0E1013);
    application.RunFrame();
}
application.Graphics.SaveCapture(picture);
LetterWeightTests.Run(application);
ViewTests.Run(application, Path.GetDirectoryName(picture)!);
StretchTests.Run(folder);
ReadAgainTests.Run(Path.GetDirectoryName(picture)!);
ControlShaderTests.Run(Path.GetDirectoryName(picture)!);
OwnControlTests.Run(Path.GetDirectoryName(picture)!);
Console.WriteLine($"Passed {Check.Count} checks. Capture {picture}");

sealed class TestApp(GameApplicationOptions options) : GameApplication(OnADevice(options))
{
    /// <summary>On the CPU, or on the graphics card for Vulkan, which has no device on the CPU.</summary>
    private static GameApplicationOptions OnADevice(GameApplicationOptions options)
    {
        if (options.GraphicsBackend == Fluxion.Rhi.Backend.Vulkan) options.SoftwareCapture = false;
        return options;
    }

    public void Feed(in Event e) => HandleEvent(e);
    public void Move(float x, float y) => Feed(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = x, Y = y } });
    public void Mouse(float x, float y, KeyAction action) => Feed(new Event
    {
        Kind = EventKind.MouseButton, Button = new ButtonData { X = x, Y = y, Button = MouseButton.Left, Action = action },
    });
    public void Touch(uint finger, float x, float y, TouchPhase phase) => Feed(new Event
    {
        Kind = EventKind.Touch, Touch = new TouchData { Finger = finger, X = x, Y = y, Phase = phase, Pressure = 1 },
    });
    public void Key(Key key, KeyAction action, Mods mods = Mods.None) => Feed(new Event { Kind = EventKind.Key, Key = new KeyData { Key = key, Action = action, Mods = mods } });
}

sealed class Menu(bool loadHud) : GameState
{
    public Entity Root, Button, Edit, Hud, Modal, WorldRoot, WorldColor, WorldSpriteScreen;
    public int Presses, Touches, Releases, Closures, Customs, WorldPresses;
    public uint LastCustom;
    public bool CustomTargetWasPreserved, CustomWasClipped;
    public FixtureHud HudScript => Hud.GetScript<FixtureHud>()!;

    protected override void OnActivated()
    {
        Application.Plugins.Service<UserInterface>().CustomDraw = (in Command command, Fluxion.Rhi.Rect? scissor, in RenderTarget target) =>
        {
            Customs++;
            LastCustom = command.As.Custom.Data;
            CustomTargetWasPreserved = target.Clear is null;
            CustomWasClipped = scissor is not null;
        };
        var roots = LoadScene("res://menu.json");
        var menu = Root = roots[0];
        WorldRoot = roots[1];
        WorldSpriteScreen = roots[2];
        WorldColor = WorldRoot.FindByName("WorldColor");
        WorldRoot.FindByName("WorldButton").Connect((Entity _, in Button.Pressed _) => WorldPresses++);
        Button = menu.FindPath("Play");
        Edit = menu.FindPath("Edit");
        Modal = menu.FindPath("Modal");
        Modal.Connect((Entity _, in Popup.Closed _) => Closures++);
        World.Input.Actions.Add(new InputActionDefinition("touch_demo", []));
        foreach (var name in new[] { "Touch1", "Touch2" })
        {
            var touch = menu.FindPath(name);
            touch.Connect((Entity _, in TouchButton.Pressed _) => Touches++);
            touch.Connect((Entity _, in TouchButton.Released _) => Releases++);
        }
        Button.Connect((Entity _, in Button.Pressed _) => Presses++);
        if (loadHud)
        {
            World.ModuleOrAdd<SceneScriptSources>().Map("res://UI/HUD.flux", _ => new FixtureHud { Pause = PauseBehavior.Always });
            Hud = LoadScene("res://HUD.json")[0];
        }
    }

    protected override void AfterWorldUpdate()
    {
        var ui = World.Module<Fluxion.Plugins.UI.Interface>().Ui;
        if (ui is null) return;
        ui.Open(new Declaration
        {
            Width = Sizing.Fixed(10), Height = Sizing.Fixed(10), Clip = new Clip { Horizontal = true, Vertical = true },
        });
        ui.Empty(new Declaration
        {
            Width = Sizing.Fixed(1), Height = Sizing.Fixed(1), Custom = 7, Passthrough = true,
        });
        ui.Close();
    }

    public const string Scene = """
        {
          "fluxion_scene":3,
          "entities":[
            {"name":"Menu","uuid":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e","Control":{},"CanvasLayer":{"layer":20}},
            {"name":"Play","uuid":"d9a3530c-bc35-4d60-a9ce-5c0e81585900","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","anchor_left":0.1,"anchor_top":0.1,"anchor_right":0.1,"anchor_bottom":0.1,
                        "width":{"mode":"fixed","value":132},"height":{"mode":"fixed","value":32}},
             "Button":{"text":"Play the level","toggle_mode":true},"Focus":{"next":"fa58eb87-9402-4c26-a761-48c6a93c7349"}},
            {"name":"Edit","uuid":"fa58eb87-9402-4c26-a761-48c6a93c7349","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","anchor_top":0.1,"offset_left":48,"offset_top":44,
                        "width":{"mode":"fixed","value":170},"height":{"mode":"fixed","value":32}},
             "LineEdit":{"text":"Player ","placeholder_text":"Name","max_length":16}},
            {"name":"Panel","uuid":"414f18d6-f95f-4efb-89b1-29d88b0e69cd","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":8,"offset_top":172,"width":{"mode":"fixed","value":35},"height":{"mode":"fixed","value":35}},"PanelContainer":{}},
            {"name":"Picture","uuid":"1ada42d9-1988-4828-af8a-7fd72068f596","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":68,"offset_top":172,"width":{"mode":"fixed","value":35},"height":{"mode":"fixed","value":35}},"TextureRect":{"texture":"res://picture.png"}},
            {"name":"Patch","uuid":"5d75aeac-4120-4b89-9d6d-97499079287a","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":128,"offset_top":172,"width":{"mode":"fixed","value":35},"height":{"mode":"fixed","value":35}},"NinePatchRect":{"texture":"res://picture.png"}},
            {"name":"Touch1","uuid":"8f4bb2f1-c855-4e16-a4cc-b57a619edf25","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":188,"offset_top":172,"width":{"mode":"fixed","value":35},"height":{"mode":"fixed","value":35}},"TouchButton":{"action":"touch_demo","passby_press":true}},
            {"name":"Touch2","uuid":"7ea27afc-dee0-47a5-bfec-e223ba2da1c3","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":248,"offset_top":172,"width":{"mode":"fixed","value":35},"height":{"mode":"fixed","value":35}},"TouchButton":{"action":"touch_demo","passby_press":true}},
            {"name":"Modal","uuid":"d196ab47-5457-44b3-aa96-46fb42ed5122","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"width":{"mode":"fixed","value":120},"height":{"mode":"fixed","value":60}},"Popup":{}},
            {"name":"World","uuid":"57187924-3644-4163-af26-d4afac0e2e9a","World2D":{"width":64,"height":32}},
            {"name":"WorldSprite","uuid":"064a9e22-4db4-49e2-90af-2511673c43ef","parent":"57187924-3644-4163-af26-d4afac0e2e9a",
             "Transform2D":{"x":48,"y":16},"Sprite":{"width":32,"height":32,"tint":{"r":0,"g":1,"b":0,"a":1}}},
            {"name":"WorldCanvas","uuid":"26b10f6d-f14e-435b-a41d-9a7d7a3993b9","parent":"57187924-3644-4163-af26-d4afac0e2e9a",
             "Control":{},"CanvasLayer":{}},
            {"name":"WorldColor","uuid":"5538c292-8e78-4174-9f8c-faa8f5edbd27","parent":"26b10f6d-f14e-435b-a41d-9a7d7a3993b9",
             "Control":{"position":"anchored","width":{"mode":"fixed","value":32},"height":{"mode":"fixed","value":32}},
             "ColorRect":{"color":{"r":1,"g":0,"b":0,"a":1}}},
            {"name":"WorldButton","uuid":"732e63ff-f5a9-4134-a248-39001c4328fd","parent":"5538c292-8e78-4174-9f8c-faa8f5edbd27",
             "Control":{"position":"anchored","offset_left":2,"offset_top":2,"width":{"mode":"fixed","value":8},"height":{"mode":"fixed","value":8}},
             "Button":{}},
            {"name":"WorldScreen","uuid":"c3272ab9-80e9-4bf8-9d8c-a85c2cc1123a","parent":"e21a9cdb-bb8b-46c9-bc0d-e99bc11e7b6e",
             "Control":{"position":"anchored","offset_left":320,"offset_top":172,"width":{"mode":"fixed","value":64},"height":{"mode":"fixed","value":32}},
             "TextureRect":{},"ViewTexture":{"view":"57187924-3644-4163-af26-d4afac0e2e9a"}},
            {"name":"WorldSpriteScreen","uuid":"77073060-8457-4e4b-bcd0-f5b11d3840ed",
             "Transform2D":{"x":436,"y":188},"Sprite":{"width":64,"height":32},
             "ViewTexture":{"view":"57187924-3644-4163-af26-d4afac0e2e9a"}}
          ]
        }
        """;
}

sealed class FixtureHud : Script
{
    public int Health = 42;
    public bool Hit, Reloading;
    private Entity _health, _ammo, _overlay, _marker;

    protected override void OnStart()
    {
        _health = Entity.FindByName("HealthText");
        _ammo = Entity.FindByName("AmmoText");
        _overlay = Entity.FindByName("DamageOverlay");
        _marker = Entity.FindByName("HitMarker");
        Entity.FindByName("EnemyText").SetUiText("Leszedve: 1 / 5");
        Entity.FindByName("WeaponList").SetUiText("   [1 PISZTOLY]");
    }

    protected override void OnUpdate(float delta)
    {
        _health.SetUiText($"ÉLET  {Health}");
        _ammo.SetUiText(Reloading ? "PISZTOLY   TÖLTÉS..." : "PISZTOLY   7 / 30");
        _overlay.Get<ColorRect>().Value.Color = new Color(0.8f, 0, 0, Hit ? 0.35f : 0);
        _marker.SetUiVisible(Hit);
    }
}

static class Check
{
    public static int Count { get; private set; }

    public static void Pixel(byte[] image, uint width, int x, int y, byte red, byte green, byte blue, string reason)
    {
        var pixel = image.AsSpan((int)((y * width + x) * 4), 3);
        That(Math.Abs(pixel[0] - red) < 3 && Math.Abs(pixel[1] - green) < 3 && Math.Abs(pixel[2] - blue) < 3,
            $"{reason} ({pixel[0]}, {pixel[1]}, {pixel[2]})");
    }

    public static void That(bool actual, string reason)
    {
        if (!actual) throw new InvalidOperationException(reason);
        Count++;
        Console.WriteLine("OK " + reason);
    }
}
