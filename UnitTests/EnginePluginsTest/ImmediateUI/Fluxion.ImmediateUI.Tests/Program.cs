// SPDX-License-Identifier: MIT OR Apache-2.0
// The tool interface with no window: drawn over the frame on the CPU, its
// windows opened, a command run from its console, the developer console with
// the log in it, a frame with every window shut taking no memory, and a
// script's windows drawn through the scripting API's Gui.
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Plugins.ImmediateUI;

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
    using var application = new GameApplication(options);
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
    tools.Animators.Open = true;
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
var picture = Fluxion.Image.Image.DecodeFile(capture);
var lit = 0;
for (var at = 0; at < picture.Pixels.Length; at += 4)
    if (picture.Pixels[at] + picture.Pixels[at + 1] + picture.Pixels[at + 2] > 0) lit++;
Check(picture.Width == Width && lit > Width * Height / 20, $"the windows are in the picture: {lit} pixels lit");
Console.WriteLine($"Fluxion.ImmediateUI: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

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
