// SPDX-License-Identifier: BSD-3-Clause
// The XR plugin through a whole application drawing on WARP: the hook after the draw and the pacing left to the headset,
// the plugin flag of the command line, the swapchain formats picked through the device, a game left on the monitor with
// no runtime or no headset, the simulated headset taking the frames, and a lost session handing the game back.
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XR.Testing;
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

const int Frames = 3;
const int StartingFrames = 2;
const int FocusedFrames = 5;
const int SteadyFrames = 10;
const long NotAFormat = 999;
const string RuntimeVariable = "XR_RUNTIME_JSON";
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-xr-plugin-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make()
{
    var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(folder, "frame.png"), SoftwareCapture = true,
        GraphicsBackend = Fluxion.Rhi.Backend.D3D11, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        Plugins = ["Renderer3D", "XR"],
    });
    application.SetState(new Empty());
    return application;
}

// The application, then the simulated runtime on its device, which the plugin finds at the first frame.
HeadsetRun WithHeadset()
{
    var application = Make();
    var images = new RhiSwapchainImages(application.Graphics!.Device);
    var simulated = new SimulatedRuntime(RhiSwapchainImages.TestHeadset, images);
    XrService.RuntimeForTests = simulated.Runtime;
    return new HeadsetRun(application, simulated, images);
}

void RunFrames(GameApplication application, int count)
{
    for (var frame = 0; frame < count; frame++) Check(application.RunFrame(), "a frame runs on");
}

bool SameFov(Fovf one, Fovf other) =>
    one.AngleLeft == other.AngleLeft && one.AngleRight == other.AngleRight && one.AngleUp == other.AngleUp && one.AngleDown == other.AngleDown;

// ---- FrameDrawnFollowsTheDraw --------------------------------------------------------------------

using (var run = WithHeadset())
{
    var heard = new List<string>();
    run.Application.FrameStarting += () => heard.Add("starting");
    run.Application.FrameDrawn += () => heard.Add("drawn");
    RunFrames(run.Application, Frames);
    Check(string.Join(", ", heard) == "starting, drawn, starting, drawn, starting, drawn", $"each frame is drawn after it starts: {string.Join(", ", heard)}");
}

// ---- PacedElsewhereKeepsTheSavedSetting ----------------------------------------------------------

using (var application = Make())
{
    var graphics = application.Graphics!;
    var waits = GraphicsDevice.VerticalSync.Value;
    graphics.PacedElsewhere = true;
    Check(graphics.PacedElsewhere && GraphicsDevice.VerticalSync.Value == waits, "a headset's pace leaves the saved vsync setting alone");
    graphics.PacedElsewhere = false;
    Check(!graphics.PacedElsewhere && GraphicsDevice.VerticalSync.Value == waits, "and so does giving the pace back");
}

// ---- ThePluginFlagTurnsAPluginOn -----------------------------------------------------------------

{
    var options = GameApplicationOptions.FromArguments(["--plugin", "XR", "--plugin", "Physics3D"]);
    Check(options.Plugins.SequenceEqual(["XR", "Physics3D"]), $"--plugin turns plugins on, each time it is given: {string.Join(", ", options.Plugins)}");
}

// ---- FormatsArePickedThroughTheDevice ------------------------------------------------------------

using (var application = Make())
{
    var device = application.Graphics!.Device;
    Check(XrHeadset.PickFormat(device, [device.NativeFormat(Format.Rgba8Unorm), device.NativeFormat(Format.Rgba8UnormSrgb)], XrHeadset.ColorFormats)
          == Format.Rgba8UnormSrgb, "sRGB is picked before UNORM");
    Check(XrHeadset.PickFormat(device, [device.NativeFormat(Format.Bgra8Unorm), NotAFormat], XrHeadset.ColorFormats) == Format.Bgra8Unorm,
          "a format is found among numbers the device does not know");
    Check(XrHeadset.PickFormat(device, [NotAFormat], XrHeadset.ColorFormats) is null, "none is picked when none is offered");
}

// ---- NoRuntimeLeavesTheGameOnTheMonitor ----------------------------------------------------------

{
    var manifest = Path.Combine(folder, "no-runtime", "openxr_runtime.json");
    var before = Environment.GetEnvironmentVariable(RuntimeVariable);
    Environment.SetEnvironmentVariable(RuntimeVariable, manifest);
    try
    {
        XrService.RuntimeForTests = null;
        using var application = Make();
        RunFrames(application, Frames);
        var service = application.Plugins.Service<XrService>();
        Check(service.Headset is null, "with no runtime there is no headset");
        Check(service.MonitorReason?.Contains(manifest) == true, $"and the reason names the missing manifest: {service.MonitorReason}");
        Check(!application.Graphics!.PacedElsewhere, "and the game keeps its own pace");
    }
    finally
    {
        Environment.SetEnvironmentVariable(RuntimeVariable, before);
    }
}

// ---- NoHeadsetLeavesTheGameOnTheMonitor ----------------------------------------------------------

using (var run = WithHeadset())
{
    run.Simulated.HeadsetConnected = false;
    RunFrames(run.Application, Frames);
    Check(run.Service.Headset is null, "with no headset connected there is none");
    Check(run.Service.MonitorReason?.Contains("FormFactorUnavailable") == true,
          $"and the reason names the runtime's answer: {run.Service.MonitorReason}");
    Check(run.Simulated.LiveSessionCount == 0 && run.Simulated.LiveInstanceCount == 0 && !run.Application.Graphics!.PacedElsewhere,
          "and nothing of the runtime is left behind");
}

// ---- TheHeadsetTakesTheFrames --------------------------------------------------------------------

using (var run = WithHeadset())
{
    RunFrames(run.Application, StartingFrames);
    run.Simulated.Show();
    run.Simulated.Focus();
    RunFrames(run.Application, FocusedFrames);
    var headset = run.Service.Headset;
    Check(headset is not null && run.Service.MonitorReason is null, $"the headset opens at the first frame: {run.Service.MonitorReason}");
    Check(run.Simulated.EndFrameCalls >= FocusedFrames && run.Application.Graphics!.PacedElsewhere,
          $"it takes every frame and sets the pace: {run.Simulated.EndFrameCalls} frames ended");
    Check(headset!.RefreshRate == XrHeadset.WantedRefreshRate, $"at the rate asked for: {headset.RefreshRate}");
    var frame = run.Simulated.LastFrame;
    Check(frame.LayerCount == 1 && frame.Layers[0].Kind == SimulatedLayerKind.Projection && frame.Layers[0].ViewCount == XrHeadset.EyeCount,
          $"each frame shows one projection of both eyes: {frame.LayerCount} layers");
    var views = frame.Layers[0].Views;
    for (var eye = 0; eye < XrHeadset.EyeCount; eye++)
    {
        var view = views[eye];
        var lens = eye == XrHeadset.Left ? RhiSwapchainImages.TestHeadset.LeftFov : RhiSwapchainImages.TestHeadset.RightFov;
        Check(view.ColorRect.Extent.Width == RhiSwapchainImages.EyeSize && view.ColorRect.Extent.Height == RhiSwapchainImages.EyeSize,
              $"eye {eye} shows its whole image: {view.ColorRect.Extent.Width}x{view.ColorRect.Extent.Height}");
        Check(SameFov(view.Fov, lens), $"eye {eye} is shown through its own field of view");
        Check(!view.DepthPresent, $"eye {eye} hands over no depth while nothing is drawn");
    }

    // A steady frame of the headset takes no memory.
    for (var warming = 0; warming < SteadyFrames; warming++)
    {
        headset.BeginFrame();
        headset.EndFrame(drawn: false, 0, 0);
    }
    var allocated = GC.GetAllocatedBytesForCurrentThread();
    for (var steady = 0; steady < SteadyFrames; steady++)
    {
        headset.BeginFrame();
        headset.EndFrame(drawn: false, 0, 0);
    }
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0 && !headset.IsDrawing && !headset.IsLost, $"a steady headset frame takes no memory: {allocated} bytes");
}

// ---- ALostSessionReturnsTheGameToTheMonitor ------------------------------------------------------

using (var run = WithHeadset())
{
    run.Images.LiveWrappers = () => run.Service.Headset?.LiveWrappers ?? 0;
    RunFrames(run.Application, StartingFrames);
    run.Simulated.Show();
    run.Simulated.Focus();
    RunFrames(run.Application, Frames);
    Check(run.Service.Headset is { LiveWrappers: > 0 }, "the headset keeps its images wrapped while it is open");
    run.Simulated.Lose();
    RunFrames(run.Application, StartingFrames);
    Check(run.Service.Headset is null && run.Service.MonitorReason is not null, $"a lost session lets the headset go: {run.Service.MonitorReason}");
    Check(!run.Application.Graphics!.PacedElsewhere, "and gives the pace back to the game");
    Check(run.Simulated.LiveSessionCount == 0 && run.Simulated.LiveInstanceCount == 0, "and leaves no session or instance behind");
    Check(run.Images.MostWrappersAtDestroy == 0, $"its wrappers went before their swapchains: {run.Images.MostWrappersAtDestroy} were alive");
}

Console.WriteLine($"Fluxion.XRPlugin: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

/// <summary>An application with the simulated runtime on its device, let go of in that order.</summary>
internal sealed class HeadsetRun(GameApplication application, SimulatedRuntime simulated, RhiSwapchainImages images) : IDisposable
{
    public GameApplication Application => application;
    public SimulatedRuntime Simulated => simulated;
    public RhiSwapchainImages Images => images;
    public XrService Service => application.Plugins.Service<XrService>();

    public void Dispose()
    {
        try
        {
            application.Dispose();
        }
        finally
        {
            simulated.Dispose();
            XrService.RuntimeForTests = null;
        }
    }
}
