// SPDX-License-Identifier: MIT OR Apache-2.0
// The tool interface with no window: drawn over the frame on the CPU, its
// windows opened, a command run from its console, the developer console with
// the log in it, a frame with every window shut taking no memory, a script's
// windows drawn through the scripting API's Gui, and the menu's way to the
// About window, whose credits and links it goes through with the mouse.
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.Credits;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Platform;
using Fluxion.Plugins.ImmediateUI;
using Gui = Fluxion.Gui.Gui;

const int Width = 960;
const int Height = 640;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-immediate-ui-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);
var capture = Path.Combine(folder, "tools.png");
var options = new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, CapturePath = capture, FrameLimit = 4, Width = Width, Height = Height,
    ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["ImmediateUI", "Animation"],
    GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
};
var said = new IntCVar("test_said", 0, "What the test set from the console");
try
{
    using var application = new KeyedApplication(options);
    var tools = application.Plugins.Service<ToolInterface>();
    application.SetState(new Empty());
    Check(application.Graphics!.Layers.Count == 2, "the interface and the engine's own errors are layers of the frame");

    // Code runs its first frames slower and lays things out once.
    for (var warm = 0; warm < 30; warm++) application.RunFrame();
    var closed = GC.GetAllocatedBytesForCurrentThread();
    application.RunFrame();
    var closedBytes = GC.GetAllocatedBytesForCurrentThread() - closed;
    Check(closedBytes == 0, $"a frame with every tool window shut takes no memory, and this took {closedBytes} bytes");

    // A script's window, as a graph draws it: in the frame open while the world updates, left open for the tool
    // interface to end.
    var slider = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.ImmediateUI").Functions.Single(function => function.Name == "Gui.Slider");
    Check(slider.Parameters.Select(parameter => parameter.Default).SequenceEqual([null, null, 0f, 1f]), "the scripts' Gui is in the scripting API, with its defaults");
    var scripted = new Scripted();
    application.SetState(scripted);
    application.RunFrame();
    Check(scripted.Shown == 0, "nothing is drawn before the frame a script asked for");
    for (var warm = 0; warm < 30; warm++) application.RunFrame();
    Check(scripted.Shown == 30 && scripted.Value == 0.5f, $"then each frame: {scripted.Shown} of 30");
    var drawing = GC.GetAllocatedBytesForCurrentThread();
    application.RunFrame();
    var drawingBytes = GC.GetAllocatedBytesForCurrentThread() - drawing;
    Check(drawingBytes == 0, $"a frame a script draws in takes no memory, and this took {drawingBytes} bytes");
    application.SetState(new Empty());
    for (var settle = 0; settle < 3; settle++) application.RunFrame();
    Check(!tools.Showing, "and no frame is made once it stops");

    About(application, tools);

    var keys = application.Plugins.Settings<ImmediateUISettings>();
    bool Opened(Key key)
    {
        application.Press(key);
        var opened = tools.ConsoleOpen;
        tools.ConsoleOpen = false;
        return opened;
    }
    Check(Opened(Key.F1) && Opened(Key.GraveAccent), "the console opens by its two keys");
    Check(tools.ConsoleKeyName == "F1", $"the menu says the first of them: {tools.ConsoleKeyName}");
    keys.SecondConsoleKey = Key.Unknown;
    Check(Opened(Key.F1) && !Opened(Key.GraveAccent), "a game with something else on the second goes without it");
    keys.SecondConsoleKey = Key.F10;
    Check(Opened(Key.F10), "or has another");
    keys.ConsoleKey = Key.Unknown;
    Check(tools.ConsoleKeyName == "F10", $"the menu says the second where there is no first: {tools.ConsoleKeyName}");
    keys.SecondConsoleKey = Key.Unknown;
    Check(tools.ConsoleKeyName is null, $"and nothing where there is neither: {tools.ConsoleKeyName}");
    keys.ConsoleKey = Key.PageUp;
    Check(tools.ConsoleKeyName == "Page Up", $"in words: {tools.ConsoleKeyName}");
    (keys.ConsoleKey, keys.SecondConsoleKey) = (Key.F1, Key.F10);

    tools.Console.Open = tools.Metrics.Open = tools.Profile.Open = true;
    CommandWindow.Run(application.Console, "test_said 7");
    Check(said.Value == 7, "a command run from the console");

    tools.ConsoleOpen = true;
    Check(application.Console.Shown, "the developer console is open, and the errors on screen hide");
    Log.Error("a test error");
    Check(application.Console.Lines.Any(line => line is { Kind: ConsoleLineKind.Error, Text: "a test error" }), "the log is in the console's lines");
    Check(application.Errors.MessageCount == 1, "the error is kept for the screen");
    application.Errors.Clear();
    // An animator as it plays, in its own window.
    application.Resources.Add("moves.anim", AnimationFile.Read("""
        { "fluxion_animation": 1, "animations": [ { "name": "idle", "length": 1, "loop": "repeat", "tracks": [
          { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 1, "value": [0, 1, 0] } ] } ] } ] }
        """, "moves.anim"));
    var controller = application.Resources.Add("look.animator", AnimatorFile.Read("""
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ], "parameters": [ { "name": "speed", "type": "float" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Idle", "states": [ { "name": "Idle", "motion": "idle" } ] } } ] }
        """, "look.animator"));
    application.State!.World.Spawn(Fluxion.Core.Spatial.Transform3D.At(0, 0, 0), Animator.Of(controller)).Name = "Looked";
    tools.Animators!.Open = true;
    var drawn = false;
    tools.Draw += () => drawn = true;
    application.Run();
    Check(drawn, "the game's own windows are drawn each frame");
    Check(application.State!.World.TryGetModule<AnimatorWorld>(out var animators) && animators.At(0)?.CurrentState().IsName("Idle") == true,
          "the animator played while its window showed it");
}
finally
{
    CVars.Unregister(said);
}

// Without the Animation plugin there are no animators to look at.
using (var plain = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = Width, Height = Height, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["ImmediateUI"],
    GraphicsBackend = options.GraphicsBackend,
}))
{
    var tools = plain.Plugins.Service<ToolInterface>();
    Check(tools.Animators is null && tools.Windows.All(window => window.Title != "Animators") && tools.Windows.Contains(tools.Profile), "a game without animation has every window but the animators'");
    plain.SetState(new Empty());
    tools.ConsoleOpen = true;
    for (var frame = 0; frame < 3; frame++) plain.RunFrame();
}

// The menu bar's last menu opens the About window, which has the credits, and a click on a link opens it.
void About(GameApplication application, ToolInterface tools)
{
    const float barMiddle = 10, step = 6;
    void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++) application.RunFrame();
    }
    void Click(float x, float y)
    {
        var io = Gui.GetIO();
        io.AddMousePosEvent(x, y);
        Frames(2);
        io.AddMouseButtonEvent(0, true);
        Frames(2);
        io.AddMouseButtonEvent(0, false);
        Frames(2);
    }

    Check(!tools.About.Open && !tools.About.ShownWithConsole, "the About window comes only when it is asked for");
    tools.MenuOpen = true;
    Frames(3);
    for (float x = Width / 2; x > 0 && !tools.About.Open; x -= step)
    {
        Click(x, barMiddle);
        Click(x + step, 3 * barMiddle + step);
        Gui.GetIO().AddMousePosEvent(Width - 1, Height - 1);
    }
    Check(tools.About.Open, "the last menu's entry opens it");
    Check(Gui.GetFont().HasGlyph(Icons.InfoCircle[0]), "with its icon, from the engine's own font");
    var drewRocket = 0;
    void Rocket()
    {
        Gui.Text(Icons.Rocket);
        drewRocket++;
    }
    tools.Draw += Rocket;
    Frames(3);
    tools.Draw -= Rocket;
    Check(drewRocket == 3 && Gui.GetFont().HasGlyph(Icons.Rocket[0]), "a game's windows have every other icon too");

    Frames(30);
    var open = GC.GetAllocatedBytesForCurrentThread();
    application.RunFrame();
    var openBytes = GC.GetAllocatedBytesForCurrentThread() - open;
    Check(openBytes == 0, $"a frame with the About window open takes no memory, and this took {openBytes} bytes");
    application.Graphics!.SaveCapture(Path.Combine(folder, "about.png"));
    var (place, size) = (tools.About.Place, tools.About.Size);
    var pixels = application.Graphics.ReadPixels();
    var bright = 0;
    for (var y = (int)place.Y + 24; y < place.Y + size.Y / 3; y++)
        for (var x = (int)place.X; x < place.X + size.X; x++)
            if (pixels.AsSpan((y * Width + x) * 4, 3).IndexOfAnyExceptInRange((byte)200, byte.MaxValue) < 0) bright++;
    Check(bright > 2000, $"it has the logo: {bright} bright pixels");

    string? followed = null;
    Gui.GetIO().PlatformOpenInShellFn = link =>
    {
        followed = link;
        return true;
    };
    var at = place.Y + 24;
    for (; followed is null && at < place.Y + size.Y; at += step) Click(place.X + 20, at);
    Check(followed == EngineCredits.Engine.Link, $"its first link is the engine's own: {followed}");
    var before = Gui.GetDrawData().TotalVtxCount;
    for (; Gui.GetDrawData().TotalVtxCount < before + 1000 && at < place.Y + size.Y; at += step) Click(place.X + 20, at);
    Check(Gui.GetDrawData().TotalVtxCount >= before + 1000, "and a click on a licence opens its text");
    application.Graphics.SaveCapture(Path.Combine(folder, "licence.png"));
    tools.About.Open = tools.MenuOpen = false;
    Frames(3);
}

var picture = Fluxion.Image.Image.DecodeFile(capture);
var lit = 0;
for (var at = 0; at < picture.Pixels.Length; at += 4)
    if (picture.Pixels[at] + picture.Pixels[at + 1] + picture.Pixels[at + 2] > 0) lit++;
Check(picture.Width == Width && lit > Width * Height / 20, $"the windows are in the picture: {lit} pixels lit");
Console.WriteLine($"Fluxion.ImmediateUI: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

internal sealed class KeyedApplication(GameApplicationOptions options) : GameApplication(options)
{
    public void Press(Key key)
    {
        foreach (var action in (KeyAction[])[KeyAction.Press, KeyAction.Release])
            HandleEvent(new Event { Kind = EventKind.Key, Key = new KeyData { Key = key, Action = action } });
    }
}

/// <summary>Draws a window through the scripts' Gui after each world update, leaving it open.</summary>
internal sealed class Scripted : GameState
{
    public int Shown;
    public float Value = 0.5f;
    private bool _ticked;

    protected override void AfterWorldUpdate()
    {
        if (Fluxion.Plugins.ImmediateUI.Scripting.Gui.Begin("Scripted")) Shown++;
        Fluxion.Plugins.ImmediateUI.Scripting.Gui.Text("drawn by a script");
        Fluxion.Plugins.ImmediateUI.Scripting.Gui.Button("Press");
        Fluxion.Plugins.ImmediateUI.Scripting.Gui.SameLine();
        _ticked = Fluxion.Plugins.ImmediateUI.Scripting.Gui.Checkbox("Tick", _ticked);
        Fluxion.Plugins.ImmediateUI.Scripting.Gui.Separator();
        Value = Fluxion.Plugins.ImmediateUI.Scripting.Gui.Slider("Value", Value);
    }
}
