// SPDX-License-Identifier: MIT OR Apache-2.0
// The XR plugin through a whole application drawing on WARP: the hook after the draw and the pacing left to the headset,
// the plugin flag of the command line, the swapchain formats picked through the device, a game left on the monitor with
// no runtime or no headset, the simulated headset taking the frames and timing them, the 3D world drawn into its eyes from the VR preset,
// the rig following the head and the hands, seated, standing and recentred, and a lost session handing the game back,
// its own camera and quality included.
using System.Numerics;
using Fluxion.Core.Configuration;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XRBody;
using Fluxion.Plugins.XRInteraction;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Plugins.XR.Testing;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

const int OneFrame = 1;
const int Frames = 3;
const int StartingFrames = 2;
const int FocusedFrames = 5;
const int SteadyFrames = 10;
const long NotAFormat = 999;
const string RuntimeVariable = "XR_RUNTIME_JSON";
const string LeftTrigger = "/user/hand/left/input/trigger/value", RightTrigger = "/user/hand/right/input/trigger/value";
const float HalfEyes = 0.0315f, Near = 0.1f, Far = 200;
const int RecenterFrames = 2;
const float Tolerance = 1e-4f, RigExposure = 1.5f;
// A box of thin fog round the rig.
const float FogAround = 4, FogDensity = 0.1f;
// How many display periods the test waits between frames it wants late.
const double WaitedPeriods = 3;
var rigPlace = new Vector3(2, 0, 0);
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-xr-plugin-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make(params string[] more)
{
    var application = new GameApplication(new GameApplicationOptions
    {
        Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(folder, "frame.png"), SoftwareCapture = true,
        GraphicsBackend = Fluxion.Rhi.Backend.D3D11, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        // The game goes on by the headset's refresh each frame, however slow the computer is.
        FixedFrameSeconds = 1f / 72,
        Plugins = ["Renderer3D", "XR", .. more],
    });
    application.SetState(new Empty());
    return application;
}

// The application, then the simulated runtime on its device, which the plugin finds at the first frame.
HeadsetRun WithHeadset(params string[] more)
{
    var application = Make(more);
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

// The pixel, from the top left, where a point lands for an eye looking down -z through a lens.
(int X, int Y) Expected(Vector3 point, Vector3 eye, Fovf lens)
{
    var tanX = (point.X - eye.X) / (eye.Z - point.Z);
    var tanY = (point.Y - eye.Y) / (eye.Z - point.Z);
    var (tanLeft, tanRight, tanUp, tanDown) = (MathF.Tan(lens.AngleLeft), MathF.Tan(lens.AngleRight), MathF.Tan(lens.AngleUp), MathF.Tan(lens.AngleDown));
    return ((int)((tanX - tanLeft) / (tanRight - tanLeft) * RhiSwapchainImages.EyeSize), (int)((tanUp - tanY) / (tanUp - tanDown) * RhiSwapchainImages.EyeSize));
}

// The rig's checks see a world with a camera at (2, 0, 0), exposed as set.
Entity CameraOf(GameWorld world) => world.Spawn(Transform3D.At(rigPlace), Camera3D.Perspective(MathF.PI / 3, Near, Far), Exposure3D.At(RigExposure));

Entity HeadOf(Entity origin)
{
    foreach (var child in origin.Children)
        if (child.Has<XrCamera3D>()) return child;
    return Entity.None;
}

IEnumerable<Component<MeshInstance3D>> MeshesOf(Entity entity)
{
    if (entity.TryGet<MeshInstance3D>(out var mesh)) yield return mesh;
    foreach (var child in ChildrenOf(entity))
        foreach (var below in MeshesOf(child)) yield return below;
}

string Saved(HeadsetRun run) => System.Text.Encoding.UTF8.GetString(Scene.Save(run.World, new SceneSaveOptions { Resources = run.Application.Resources, Indent = 0 }));

int EntitiesIn(string scene) => System.Text.Json.JsonDocument.Parse(scene).RootElement.GetProperty("entities").GetArrayLength();

List<Entity> ChildrenOf(Entity entity)
{
    var children = new List<Entity>();
    foreach (var child in entity.Children) children.Add(child);
    return children;
}

Transform3D Placed(Entity entity) =>
    entity.World.ModuleOrAdd<Transforms3D>().TryWorldTransform(entity.Id, out var placed) ? placed : throw new Exception($"{entity} has no place");

Transform3D AsTransform(Posef pose) => Transform3D.At(pose.Position) with { Rotation = pose.Orientation };

bool Close(in Transform3D one, in Transform3D other) =>
    Vector3.Distance(one.Position, other.Position) < Tolerance &&
    MathF.Min((one.Rotation - other.Rotation).Length(), (one.Rotation + other.Rotation).Length()) < Tolerance;

// A hand at a place, pointing at another.
Posef AimedAt(Vector3 from, Vector3 at)
{
    var way = Vector3.Normalize(at - from);
    return new Posef { Position = from, Orientation = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(-way.X, -way.Z), MathF.Asin(way.Y), 0) };
}

(byte Red, byte Green, byte Blue, byte Alpha) PixelOf(Device device, Texture image, int x, int y)
{
    var info = device.InfoOf(image);
    var pixels = new byte[info.Width * info.Height * 4];
    device.ReadTexture(image, pixels);
    var at = (y * (int)info.Width + x) * 4;
    var swapped = info.Format is Format.Bgra8UnormSrgb or Format.Bgra8Unorm;
    return (pixels[at + (swapped ? 2 : 0)], pixels[at + 1], pixels[at + (swapped ? 0 : 2)], pixels[at + 3]);
}

Posef Yawed(Vector3 position, float degrees) =>
    new() { Position = position, Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(degrees)) };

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

// ---- TheEyesAreDrawnOnlyFromPosesTheRuntimeVouchesFor ---------------------------------------------

{
    const ViewStateFlags views = ViewStateFlags.OrientationValid | ViewStateFlags.PositionValid;
    const SpaceLocationFlags head = SpaceLocationFlags.OrientationValid | SpaceLocationFlags.PositionValid;
    Check(XrHeadset.Tracked(views, head), "eyes and a head whose orientations and positions are valid are drawn from");
    Check(!XrHeadset.Tracked(ViewStateFlags.PositionValid, head), "eyes whose orientation is not valid are not");
    Check(!XrHeadset.Tracked(views, SpaceLocationFlags.PositionValid), "nor is a head whose orientation is not");
    Check(!XrHeadset.Tracked(ViewStateFlags.OrientationValid, head) && !XrHeadset.Tracked(views, SpaceLocationFlags.OrientationValid),
          "nor eyes or a head whose position is not valid");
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
        var camera = CameraOf(application.State!.World);
        var warned = Fluxion.Core.Diagnostics.Log.WarningCount;
        RunFrames(application, Frames);
        var service = application.Plugins.Service<XrService>();
        Check(service.Headset is null, "with no runtime there is no headset");
        Check(Fluxion.Core.Diagnostics.Log.WarningCount == warned, "which is told and not warned of");
        Check(service.MonitorReason?.Contains(manifest) == true, $"and the reason names the missing manifest: {service.MonitorReason}");
        Check(!application.Graphics!.PacedElsewhere, "and the game keeps its own pace");
        Check(!camera.Has<XrOrigin3D>() && camera.Children.Count == 0, "and its camera as it is, with no rig");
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
    var warned = Fluxion.Core.Diagnostics.Log.WarningCount;
    RunFrames(run.Application, Frames);
    Check(run.Service.Headset is null, "with no headset connected there is none");
    Check(Fluxion.Core.Diagnostics.Log.WarningCount == warned, "which is told and not warned of either");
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
    Check(headset!.RefreshRate == new XrSettings().RefreshRate, $"at the rate asked for: {headset.RefreshRate}");
    var fastest = headset.RefreshRates[^1];
    Check(fastest > headset.RefreshRate && headset.AskForRefreshRate(fastest) && headset.RefreshRate == fastest && !headset.AskForRefreshRate(fastest + 1) && headset.RefreshRate == fastest,
          $"the game has it go to another rate it offers, {fastest}, and not to one it does not");
    headset.AskForRefreshRate(new XrSettings().RefreshRate);
    var frame = run.Simulated.LastFrame;
    Check(frame.LayerCount == 2 && frame.Layers[0].Kind == SimulatedLayerKind.Quad && frame.Layers[1].Kind == SimulatedLayerKind.Projection && frame.Layers[1].ViewCount == XrHeadset.EyeCount,
          $"each frame shows one projection of both eyes over the screen: {frame.LayerCount} layers");
    var views = frame.Layers[1].Views;
    for (var eye = 0; eye < XrHeadset.EyeCount; eye++)
    {
        var view = views[eye];
        var lens = eye == XrHeadset.Left ? RhiSwapchainImages.TestHeadset.LeftFov : RhiSwapchainImages.TestHeadset.RightFov;
        Check(view.ColorRect.Extent.Width == RhiSwapchainImages.EyeSize && view.ColorRect.Extent.Height == RhiSwapchainImages.EyeSize,
              $"eye {eye} shows its whole image: {view.ColorRect.Extent.Width}x{view.ColorRect.Extent.Height}");
        Check(SameFov(view.Fov, lens), $"eye {eye} is shown through its own field of view");
        Check(!view.DepthPresent, $"eye {eye} hands over no depth while nothing is drawn");
    }

    // A steady frame of the headset, the hands read and what it saw handed to the rig, takes no memory.
    var tracking = run.World.ModuleOrAdd<XrTracking3D>();
    for (var warming = 0; warming < SteadyFrames; warming++)
    {
        headset.BeginFrame();
        tracking.Fill(headset);
        headset.EndFrame(drawn: false, 0, 0);
    }
    var allocated = GC.GetAllocatedBytesForCurrentThread();
    for (var steady = 0; steady < SteadyFrames; steady++)
    {
        headset.BeginFrame();
        tracking.Fill(headset);
        headset.EndFrame(drawn: false, 0, 0);
    }
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0 && !headset.IsDrawing && !headset.IsLost, $"a steady headset frame takes no memory: {allocated} bytes");
    Check(headset.Hand(XrHand.Left).GripTracked && tracking.TryHand(XrHand.Right, XrHandPose.Aim, out _),
          "the steady frames read the hands");
}

// ---- TheHeadsetTimesItsFrames --------------------------------------------------------------------

using (var run = WithHeadset())
{
    RunFrames(run.Application, StartingFrames);
    var headset = run.Service.Headset!;
    var before = headset.Timing;
    Check(before.Ended == run.Simulated.EndFrameCalls && before.ToRender > 0, $"the headset counts the frames it ends and those to draw: {before}");
    run.Simulated.Hide();
    RunFrames(run.Application, Frames);
    run.Simulated.Show();
    RunFrames(run.Application, Frames);
    var counted = headset.Timing;
    Check(counted.Ended - before.Ended == 2 * Frames && counted.Ended == run.Simulated.EndFrameCalls && counted.ToRender - before.ToRender == Frames,
          $"every frame is ended, and only those the headset shows are to draw: {counted}");
    // The simulated runtime answers at once, so the frames come as late as the test waits between them.
    var period = 1 / (double)headset.RefreshRate;
    var waited = TimeSpan.FromSeconds(WaitedPeriods * period);
    for (var frame = 0; frame < Frames; frame++)
    {
        Thread.Sleep(waited);
        RunFrames(run.Application, OneFrame);
    }
    var late = headset.Timing;
    Check(late.Late - counted.Late == Frames && late.LongestGapMilliseconds > XrFrameRecord.LatePeriods * period * 1000,
          $"a frame to draw that comes over a refresh after the one before is late: {late}");
    run.Simulated.Hide();
    RunFrames(run.Application, OneFrame);
    Thread.Sleep(waited);
    run.Simulated.Show();
    RunFrames(run.Application, OneFrame);
    Check(headset.Timing.Late == late.Late, $"and the first after frames not to draw is not, however long they took: {headset.Timing}");
}

// ---- TheFramesTimesGiveTheirMedian ---------------------------------------------------------------

{
    var record = new XrFrameRecord();
    Check(record.Read(0) is { FramesTimed: 0, MedianFrameMilliseconds: 0 }, "a headset with no frames timed has no median");
    foreach (var milliseconds in (ReadOnlySpan<double>)[9, 5, 30, 7, 6]) record.FrameTook(milliseconds);
    var median = record.Read(0).MedianFrameMilliseconds;
    Check(Math.Abs(median - 7) <= XrFrameRecord.BucketMilliseconds, $"the frames' times give their median to a bucket's width: {median}");
    var line = record.Read(0).ToString();
    Check(line.Contains(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the frame took {median:0.0} ms of the GPU in the median of 5 frames timed")),
          $"and the line says so: {line}");
}

// ---- TheHeadsetPacesOnlyWhileItsSessionRuns -----------------------------------------------------

using (var run = WithHeadset())
{
    var graphics = run.Application.Graphics!;
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is not null && !graphics.PacedElsewhere,
          "an open headset whose session the runtime has not readied yet leaves the game its own pace");
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset?.State == SessionState.Focused && graphics.PacedElsewhere, "the headset sets the pace once its session runs");
    run.Simulated.Stop();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is { State: SessionState.Idle, IsLost: false } && !graphics.PacedElsewhere,
          $"and gives it back when the runtime stops the session: {run.Service.Headset?.State}");
}

// ---- TheFixedStepRunsAtTheHeadsetsRate -----------------------------------------------------------

using (var run = WithHeadset())
{
    CameraOf(run.World);
    var own = run.World.Time.FixedDelta;
    RunFrames(run.Application, FocusedFrames);
    Check(run.World.Time.FixedDelta == 1 / run.Service.Headset!.RefreshRate, $"physics steps with the headset: {run.World.Time.FixedDelta} s");
    run.Simulated.Lose();
    RunFrames(run.Application, StartingFrames);
    Check(run.Service.Headset is null && run.World.Time.FixedDelta == own, $"and at the game's own rate after it: {run.World.Time.FixedDelta} s");
}

// ---- TheWindowMirrorsWhileTheSessionRuns ---------------------------------------------------------

using (var run = WithHeadset())
{
    var renderer = run.Application.Plugins.Service<Graphics3D>().Renderer!;
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is not null && !renderer.Mirroring, "an open headset whose session has not begun leaves the world to the window");
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset?.State == SessionState.Focused && renderer.Mirroring, "the window mirrors the eyes once the headset shows the game");
    var (size, resizes) = (renderer.DrawnSize, renderer.Resizes);
    run.Simulated.Hide();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset?.State == SessionState.Synchronized && renderer.Mirroring, "and keeps mirroring while the headset hides the game");
    run.Simulated.Show();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset?.State == SessionState.Visible && renderer.Mirroring, "and while it shows it again");
    Check(renderer.DrawnSize == size && renderer.Resizes == resizes, $"the renderer staying at the eyes' size all the while: {renderer.DrawnSize}, {renderer.Resizes - resizes} resizes");
    run.Simulated.Stop();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is { State: SessionState.Idle } && !renderer.Mirroring, $"and draws the world once the runtime stops the session: {run.Service.Headset?.State}");
    Check(renderer.SecondEye is not null, "keeping the second eye for the headset's return");
}

// ---- TheEyesAreReadyBeforeTheHeadsetsFirstFrame -------------------------------------------------

using (var run = WithHeadset())
{
    var renderer = run.Application.Plugins.Service<Graphics3D>().Renderer!;
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    // Fog round the rig, whose grid the window drew last: its textures are made before the headset's first frame too.
    run.World.Spawn(Transform3D.At(rigPlace), new FogVolume3D { Size = new Vector3(FogAround), Density = FogDensity });
    RunFrames(run.Application, OneFrame);
    var headset = run.Service.Headset!;
    (int Made, int SecondMade) lensesBegan = default;
    headset.Began += () => lensesBegan = (renderer.LensMade, renderer.SecondEye?.LensMade ?? 0);
    // Taken as the session begins, after the plugin has made the renderer ready: the simulated runtime shows the game
    // at once, so the headset's first frame is drawn in the same frame.
    (int Resizes, int Made, Texture Mirror, SceneRenderer3D? Second, int SecondResizes, int SecondMade, int Fog, int SecondFog) began = default;
    headset.Began += () => began = (renderer.Resizes, renderer.OutputsMade, renderer.MirrorPicture, renderer.SecondEye, renderer.SecondEye?.Resizes ?? 0,
                                    renderer.SecondEye?.OutputsMade ?? 0, renderer.FogGridsMade, renderer.SecondEye?.FogGridsMade ?? 0);
    RunFrames(run.Application, OneFrame);
    Check(headset.Timing.Ended == 1 && run.Simulated.LastFrame.LayerCount > 0, $"the session began and its first frame was drawn: {headset.Timing}");
    Check(lensesBegan.Made > 0 && lensesBegan.SecondMade > 0 && renderer.LensMade == lensesBegan.Made && renderer.SecondEye!.LensMade == lensesBegan.SecondMade,
          $"the lenses' hidden areas were placed on the eyes and their pipelines made as the session began, the first frame making none: {lensesBegan}, then {renderer.LensMade - lensesBegan.Made} and {renderer.SecondEye?.LensMade - lensesBegan.SecondMade} more");
    Check(began.Second is not null && !began.Mirror.IsNone, "the second eye and the window's mirror were made as the session began");
    Check(renderer.SecondEye == began.Second && renderer.Resizes == began.Resizes && began.Second!.Resizes == began.SecondResizes,
          $"and the headset's first frame made no renderer and sized none again: {renderer.Resizes - began.Resizes}, {began.Second?.Resizes - began.SecondResizes} resizes");
    Check(renderer.MirrorPicture == began.Mirror && renderer.OutputsMade == began.Made && began.Second!.OutputsMade == began.SecondMade,
          $"nor made a tone or mirror pipeline or the mirror's picture: {renderer.OutputsMade - began.Made} and {began.Second?.OutputsMade - began.SecondMade} made");
    Check(renderer.SecondEye!.Fog.Borrowing && renderer.FogGridsMade == began.Fog && renderer.SecondEye.FogGridsMade == began.SecondFog,
          $"nor the fog's grid, which both eyes integrated from the cells made as the session began: {renderer.FogGridsMade - began.Fog} and {renderer.SecondEye.FogGridsMade - began.SecondFog} made");
}

// ---- TheHeadsetKeepsTheGamesQuality --------------------------------------------------------------

// A game that set a high quality and turned its antialiasing off, which a headset that chose its own would turn on.
using (var run = WithHeadset())
{
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    var renderer = run.Application.Plugins.Service<Graphics3D>().Renderer!;
    renderer.Quality = Quality3D.High;
    renderer.Antialiasing = Antialiasing3D.None;
    var scale = renderer.RenderScale;
    var shadowAtlas = renderer.ShadowAtlasSize;
    var antialiasing = renderer.Antialiasing;
    RunFrames(run.Application, StartingFrames);
    Check(run.Service.Headset?.State == SessionState.Focused && renderer.Mirroring, $"the headset shows the game: {run.Service.MonitorReason}");
    Check(renderer.Quality == Quality3D.High && renderer.RenderScale == scale && renderer.ShadowAtlasSize == shadowAtlas && renderer.Antialiasing == antialiasing,
          $"its eyes are drawn as the game set them, not from a VR preset: {renderer.Quality}, {renderer.RenderScale}, {renderer.Antialiasing}");
    var second = renderer.SecondEye;
    Check(second is not null && second.RenderScale == scale && second.ShadowAtlasSize == shadowAtlas && second.Antialiasing == antialiasing,
          $"the second eye has the settings of the left: {second?.RenderScale}, {second?.Antialiasing}");
    run.Simulated.Lose();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is null && renderer.Quality == Quality3D.High && renderer.RenderScale == scale && renderer.ShadowAtlasSize == shadowAtlas && renderer.Antialiasing == antialiasing,
          $"a lost headset changes nothing: {renderer.Quality}, {renderer.RenderScale}, {renderer.Antialiasing}");
}

// ---- TheServiceDrawsTheWorldIntoTheEyes ----------------------------------------------------------

using (var run = WithHeadset())
{
    var world = run.Application.State!.World;
    world.ModuleOrAdd<Scene3D>();
    var graphics3D = run.Application.Plugins.Service<Graphics3D>();
    var red = graphics3D.AddMaterial("red", new Material { Name = "red", Color = new Vector4(1, 0, 0, 1), Unlit = true });
    var box = new Vector3(0, 0, -0.6f);
    // The camera follows the head, which stands where the camera is.
    run.Simulated.Head = Posef.Identity;
    // Exposed at one, under the default curve.
    world.Spawn(Transform3D.At(0, 0, 0), Camera3D.Perspective(MathF.PI / 3, Near, Far), Exposure3D.At(MathF.Log2(1 / 1.2f)));
    world.Spawn(Transform3D.At(box), MeshInstance3D.Of(graphics3D.AddMesh("red box", Mesh3D.Box(new Vector3(0.1f, 0.1f, 0.001f), red))));
    RunFrames(run.Application, StartingFrames);
    run.Simulated.Show();
    run.Simulated.Focus();
    RunFrames(run.Application, Frames);
    var headset = run.Service.Headset;
    Check(headset is not null, $"the headset is open: {run.Service.MonitorReason}");
    var device = run.Application.Graphics!.Device;
    var image = headset!.Eye(XrHeadset.Left).Color;
    var (redAt, blueAt) = device.InfoOf(image).Format is Format.Bgra8UnormSrgb or Format.Bgra8Unorm ? (2, 0) : (0, 2);
    var pixels = new byte[RhiSwapchainImages.EyeSize * RhiSwapchainImages.EyeSize * 4];
    device.ReadTexture(image, pixels);
    var (x, y) = Expected(box, new Vector3(-HalfEyes, 0, 0), RhiSwapchainImages.TestHeadset.LeftFov);
    var at = (y * (int)RhiSwapchainImages.EyeSize + x) * 4;
    Check(pixels[at + redAt] > 200 && pixels[at + 1] < 60 && pixels[at + blueAt] < 60,
          $"the left eye's image shows the red box at ({x}, {y}): ({pixels[at + redAt]}, {pixels[at + 1]}, {pixels[at + blueAt]})");
    var views = run.Simulated.LastFrame.Layers[0].Views;
    for (var eye = 0; eye < XrHeadset.EyeCount; eye++)
        Check(views[eye].DepthPresent && views[eye].NearZ == Far && views[eye].FarZ == Near,
              $"eye {eye} hands over its depth, reversed between the camera's planes: {views[eye].DepthPresent}, {views[eye].NearZ}, {views[eye].FarZ}");
    Check(graphics3D.Renderer?.Mirroring == true, "the window's 3D layer leaves the world to the eyes");
    // The eyes' times are read without waiting: the image read above waited for the GPU, so the next frame finds them.
    RunFrames(run.Application, OneFrame);
    Check(headset.Timing is { FramesTimed: > 0, MedianFrameMilliseconds: > 0 }, $"and the GPU's time over the frame is read as the frames go: {headset.Timing}");
}

// ---- NoRigMakesOneOnTheCamera --------------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    RunFrames(run.Application, OneFrame);
    Check(camera.Has<XrOrigin3D>() && camera.Get<XrOrigin3D>().Value.Floor == XrFloor.Seated, "a game with no rig gets a seated origin on its camera");
    RunFrames(run.Application, StartingFrames);
    var heads = 0;
    foreach (var child in camera.Children) heads += child.Has<XrCamera3D>() ? 1 : 0;
    var head = HeadOf(camera);
    Check(heads == 1, $"and exactly one head under it: {heads}");
    Check(run.World.Module<Scene3D>().TryFindCamera(out var current, out var lens, out _) && current == head,
          $"which is the current camera: {current}");
    Check(lens.Near == Near && lens.Far == Far && head.Get<Exposure3D>().Value.Ev100 == RigExposure,
          "seeing through the camera's lens, exposed as the camera was");
}

// ---- TheCameraFollowsTheHead ---------------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    var pose = Yawed(new Vector3(0.3f, 0.2f, -0.1f), 30);
    run.Simulated.Head = pose;
    RunFrames(run.Application, StartingFrames);
    var placed = Placed(HeadOf(camera));
    var expected = Transform3D.Compose(Transform3D.At(rigPlace), AsTransform(pose));
    Check(Close(placed, expected), $"the head is the camera's place composed with the head's pose: {placed.Position}, {placed.Rotation}");
    Check(run.World.Module<XrTracking3D>() is { Running: true, HeadsetOpen: true }, "while the headset runs");
}

// ---- ControllersFollowTheHandsWhileFocused -------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    var hand = run.World.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Left, Pose = XrHandPose.Aim });
    hand.SetParent(camera);
    var grip = Yawed(new Vector3(-0.2f, 1.1f, -0.3f), -20);
    var aim = new Posef { Position = new Vector3(-0.25f, 1.15f, -0.4f), Orientation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 1, 0)), 0.5f) };
    run.Simulated.SetHand(left: true, grip, aim);
    RunFrames(run.Application, StartingFrames);
    var placed = Placed(hand);
    Check(hand.Get<XrController3D>().Value.Tracked && Close(placed, Transform3D.Compose(Transform3D.At(rigPlace), AsTransform(aim))),
          $"a controller is where its hand aims, in the origin's space: {placed.Position}");
    run.Simulated.Unfocus();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset?.State == SessionState.Visible && !hand.Get<XrController3D>().Value.Tracked,
          "and no longer tracked once the game loses the focus");
}

// ---- RecenteringPutsTheHeadAtTheOrigin -----------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    run.Simulated.Head = Yawed(new Vector3(0.5f, 0, 0.5f), 90);
    RunFrames(run.Application, StartingFrames);
    Check(!Close(Placed(HeadOf(camera)), Transform3D.At(rigPlace)), "the head is off the origin before recentring");
    camera.Get<XrOrigin3D>().Value.Recenter = true;
    RunFrames(run.Application, RecenterFrames);
    var placed = Placed(HeadOf(camera));
    Check(Close(placed, Transform3D.At(rigPlace)), $"recentring puts the head at the origin, facing its way: {placed.Position}, {placed.Rotation}");
    Check(!camera.Get<XrOrigin3D>().Value.Recenter, "and the request is taken");
}

// ---- StandingPutsTheFloorAtTheOrigin -------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    run.Simulated.Head = new Posef { Position = new Vector3(0, XrHeadset.GuessedEyeHeight, 0), Orientation = Quaternion.Identity };
    RunFrames(run.Application, StartingFrames);
    Check(run.Simulated.LastFrame.Layers[0].Space == ReferenceSpaceType.Local, "a seated origin shows the eyes in the local space");
    camera.Get<XrOrigin3D>().Value.Floor = XrFloor.Standing;
    RunFrames(run.Application, RecenterFrames);
    var placed = Placed(HeadOf(camera));
    Check(MathF.Abs(placed.Position.Y - XrHeadset.GuessedEyeHeight) < Tolerance, $"a standing origin is on the floor, the head above it: {placed.Position}");
    Check(run.Simulated.LastFrame.Layers[0].Space == ReferenceSpaceType.Stage, "in the stage space the runtime offers");
}

// ---- ALostHeadsetGivesTheGameItsCameraBack -------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    run.Simulated.Head = Yawed(new Vector3(0.3f, 0.2f, -0.1f), 30);
    RunFrames(run.Application, StartingFrames);
    var scene = run.World.Module<Scene3D>();
    Check(scene.TryFindCamera(out var current, out _, out _) && current == HeadOf(camera), "the head is the camera while the headset runs");
    run.Simulated.Lose();
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Headset is null, $"the lost headset is let go of: {run.Service.MonitorReason}");
    Check(scene.TryFindCamera(out current, out _, out var placed) && current == camera && Close(placed, Transform3D.At(rigPlace)),
          $"and the game's own camera is current again, at its own place: {current}, {placed.Position}");
    Check(!camera.Has<XrOrigin3D>() && camera.Children.Count == 0, "the rig made for it gone");
}

// ---- ASteadyRigFrameAllocatesNothing -------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    XrController3D[] controllers = [new() { Hand = XrHand.Left, Pose = XrHandPose.Grip }, new() { Hand = XrHand.Right, Pose = XrHandPose.Aim }];
    foreach (var controller in controllers) run.World.Spawn(new Transform3D(), controller).SetParent(camera);
    RunFrames(run.Application, StartingFrames);
    var headset = run.Service.Headset!;
    var tracking = run.World.Module<XrTracking3D>();
    var renderer = run.Application.Plugins.Service<Graphics3D>().Renderer!;
    // The world's whole step, the rig's system among its systems, between the headset's frame calls, with the frames
    // timed and their timing read.
    long allocated = 0;
    var timing = headset.Timing;
    for (var frame = 0; frame < 2 * SteadyFrames; frame++)
    {
        if (frame == SteadyFrames) allocated = GC.GetAllocatedBytesForCurrentThread();
        headset.BeginFrame();
        tracking.Fill(headset);
        run.World.Step();
        headset.EndFrame(drawn: false, 0, 0);
        headset.TimeFrame(renderer);
        timing = headset.Timing;
    }
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0, $"a steady frame of a rig with two controllers takes no memory, timed: {allocated} bytes");
    Check(timing.Ended == run.Simulated.EndFrameCalls, $"and its frames are counted: {timing}");
    var tracked = 0;
    foreach (var child in camera.Children) tracked += child.TryGet<XrController3D>(out var held) && held.Value.Tracked ? 1 : 0;
    Check(HeadOf(camera).IsAlive && tracked == controllers.Length, $"while the head and both controllers are followed: {tracked} tracked");
}

// ---- AScaledRigHandsOverItsDepthInMetres ---------------------------------------------------------

using (var run = WithHeadset())
{
    const float WorldPerMetre = 2;
    var world = run.Application.State!.World;
    var origin = world.Spawn(new Transform3D { Scale = new Vector3(WorldPerMetre) }, new XrOrigin3D());
    var head = world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far));
    head.SetParent(origin);
    RunFrames(run.Application, StartingFrames);
    run.Simulated.Show();
    run.Simulated.Focus();
    RunFrames(run.Application, Frames);
    var view = run.Simulated.LastFrame.Layers[0].Views[0];
    Check(view.DepthPresent && Math.Abs(view.NearZ - Far / WorldPerMetre) < 0.001f && Math.Abs(view.FarZ - Near / WorldPerMetre) < 0.0001f,
          $"an eye of a rig twice as large as the room hands its planes over in the room's metres: {view.DepthPresent}, {view.NearZ}, {view.FarZ}");
}

// ---- AGameRigIsFollowedAndLetGo ------------------------------------------------------------------

using (var run = WithHeadset())
{
    var world = run.World;
    var monitor = world.Spawn(Transform3D.At(0, 1, 5), Camera3D.Perspective(MathF.PI / 3, Near, Far));
    var origin = world.Spawn(Transform3D.At(rigPlace), new XrOrigin3D());
    var head = world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far) with { Priority = 1 });
    head.SetParent(origin);
    var pose = Yawed(new Vector3(0.3f, 0.2f, -0.1f), 30);
    run.Simulated.Head = pose;
    RunFrames(run.Application, StartingFrames);
    var scene = world.Module<Scene3D>();
    Check(scene.TryFindCamera(out var current, out _, out _) && current == head && Close(Placed(head), Transform3D.Compose(Transform3D.At(rigPlace), AsTransform(pose))),
          $"a game's own rig is followed, its head the camera: {current}");
    Check(!monitor.Has<XrOrigin3D>() && monitor.Children.Count == 0 && origin.Children.Count == 1, "and no rig is made beside it");
    run.Simulated.Lose();
    RunFrames(run.Application, OneFrame);
    Check(scene.TryFindCamera(out current, out _, out _) && current == monitor, $"once the headset is lost the game's own camera is current again: {current}");
    Check(origin.Has<XrOrigin3D>() && head.Has<XrCamera3D>() && head.Has<Camera3D>() && head.Parent == origin, "and the game's rig keeps its components");
}

// ---- AHeadThatIsOffIsAHeadAllTheSame -------------------------------------------------------------

// As while a game shows a scene of its own: the head is off, or only its component, right under the origin or further down.
foreach (var isFurtherDown in (bool[])[false, true])
    foreach (var isAllOff in (bool[])[false, true])
        using (var run = WithHeadset())
        {
            var world = run.World;
            var shown = world.Spawn(Transform3D.At(0, 1, 5), Camera3D.Perspective(MathF.PI / 3, Near, Far));
            world.Spawn(new Transform3D(), new XrOrigin3D());
            var origin = world.Spawn(new Transform3D(), new XrOrigin3D());
            var head = world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far) with { Priority = 1 });
            var above = origin;
            if (isFurtherDown)
            {
                above = world.Spawn(new Transform3D());
                above.SetParent(origin);
            }
            head.SetParent(above);
            RunFrames(run.Application, StartingFrames);
            if (isAllOff) head.Enabled = false;
            else world.Entities.SetEnabled<XrCamera3D>(head.Id, false);
            RunFrames(run.Application, Frames);
            var heads = world.Entities.Query<XrCamera3D>().Count();
            Check(heads == 0 && world.Module<Scene3D>().TryFindCamera(out var current, out _, out _) && current == (isAllOff ? shown : head),
                  $"further down {isFurtherDown}, all of it off {isAllOff}, no other head takes the picture: {heads}");
        }

// ---- ARecentringAskedEarlyWaitsForTheHead --------------------------------------------------------

using (var run = WithHeadset())
{
    var origin = run.World.Spawn(Transform3D.At(rigPlace), new XrOrigin3D { Recenter = true });
    var head = run.World.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far));
    head.SetParent(origin);
    run.Simulated.Head = Yawed(new Vector3(0.5f, 0, 0.5f), 90);
    // The first frame takes the request before any frame has a time to find the head at; the second finds it; the third
    // recentres.
    RunFrames(run.Application, StartingFrames + OneFrame);
    var placed = Placed(head);
    Check(Close(placed, Transform3D.At(rigPlace)), $"a recentring asked before the first frame is done once the head is found: {placed.Position}, {placed.Rotation}");
}

// ---- RecentringLookingDownKeepsTheTurn -----------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    var down = new Posef { Position = new Vector3(0.5f, 0, 0.5f), Orientation = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2, -MathF.PI / 2, 0) };
    run.Simulated.Head = down;
    RunFrames(run.Application, StartingFrames);
    camera.Get<XrOrigin3D>().Value.Recenter = true;
    RunFrames(run.Application, RecenterFrames);
    var placed = Placed(HeadOf(camera));
    Check(Close(placed, Transform3D.At(rigPlace) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2) }),
          $"recentring while looking straight down moves the origin under the head, turned the way its top points: {placed.Position}, {placed.Rotation}");
}

// ---- A2DGameIsPlayedOnABigScreen -----------------------------------------------------------------

using (var run = WithHeadset())
{
    var settings = run.Application.Plugins.Settings<XrSettings>();
    var graphics = run.Application.Graphics!;
    run.Simulated.Head = Posef.Identity;
    var painted = new Painted(new Color4(1, 0, 0, 1));
    graphics.AddLayer(painted);
    RunFrames(run.Application, OneFrame);
    Check((painted.Width, painted.Height) == (64, 64), $"before the headset shows the game it is drawn at the window's size: {painted.Width}x{painted.Height}");
    RunFrames(run.Application, FocusedFrames);
    var (width, height) = (settings.ScreenPixelsAcross, settings.ScreenPixelsDown);
    Check((painted.Width, painted.Height) == (width, height) && (graphics.Width, graphics.Height) == (width, height),
          $"and then at the screen's: {painted.Width}x{painted.Height}");
    var screen = run.Simulated.LastFrame.Layers[0];
    Check(screen.Kind == SimulatedLayerKind.Quad && screen.QuadSize.X == settings.ScreenWidth && Math.Abs(screen.QuadSize.Y - settings.ScreenWidth * height / width) < Tolerance,
          $"the headset shows it as a screen of its shape: {screen.QuadSize}");
    Check(Vector3.Distance(screen.QuadPose.Position, new Vector3(0, 0, -settings.ScreenDistance)) < Tolerance, $"in front of the player: {screen.QuadPose.Position}");
    var headset = run.Service.Headset!;
    Check(PixelOf(graphics.Device, headset.ScreenImage, width / 4, height / 4) is (> 250, < 5, < 5, 255), $"with the game's picture on it: {PixelOf(graphics.Device, headset.ScreenImage, width / 4, height / 4)}");
    var floor = PixelOf(graphics.Device, headset.Eye(XrHeadset.Left).Color, (int)RhiSwapchainImages.EyeSize / 2, (int)RhiSwapchainImages.EyeSize - 2);
    Check(floor is { Red: > 5 and < 80, Blue: > 5 and < 90, Alpha: 255 }, $"in a dim room: {floor}");
    // The window is square, so the picture leaves bars above and below.
    var window = graphics.ReadPixels();
    Check(window[(32 * 64 + 32) * 4] > 250 && window[32 * 4] < 5, $"and the window shows the same, in its own shape: {window[(32 * 64 + 32) * 4]}, {window[32 * 4]}");
    run.Simulated.Lose();
    RunFrames(run.Application, OneFrame);
    Check((graphics.Width, graphics.Height) == (64, 64) && graphics.Flat is null, "a lost headset gives the game back to the window");
}

// ---- TheHandsAreTheMouse -------------------------------------------------------------------------

using (var run = WithHeadset())
{
    var settings = run.Application.Plugins.Settings<XrSettings>();
    run.Simulated.Head = Posef.Identity;
    var mouse = run.Application.Input.Mouse;
    var size = new Vector2(settings.ScreenPixelsAcross, settings.ScreenPixelsDown);
    void Aim(bool left, Vector3 at)
    {
        var from = new Vector3(left ? -0.2f : 0.2f, -0.3f, -0.2f);
        var aim = AimedAt(from, at);
        run.Simulated.SetHand(left, aim, aim);
    }
    Vector3 OnScreen(float across, float down) =>
        new((across - 0.5f) * settings.ScreenWidth, (0.5f - down) * settings.ScreenWidth * size.Y / size.X, -settings.ScreenDistance);

    Aim(left: false, OnScreen(0.25f, 0.75f));
    Aim(left: true, OnScreen(0.5f, 0.1f));
    RunFrames(run.Application, FocusedFrames);
    Check(Vector2.Distance(mouse.Position, size * new Vector2(0.25f, 0.75f)) < 1, $"the pointer is where the right hand points: {mouse.Position}");
    run.Simulated.SetInput(RightTrigger, 1f);
    RunFrames(run.Application, OneFrame);
    Check(mouse.IsDown(MouseButton.Left) && mouse.JustPressed(MouseButton.Left), "its trigger is the left button");
    run.Simulated.SetInput(RightTrigger, 0.5f);
    RunFrames(run.Application, OneFrame);
    Check(mouse.IsDown(MouseButton.Left), "held while it is let go halfway");
    Aim(left: false, new Vector3(5, 0, -settings.ScreenDistance));
    RunFrames(run.Application, OneFrame);
    Check(mouse.IsDown(MouseButton.Left) && mouse.Position.X == size.X, $"and while the hand drags past the edge, where the pointer stays: {mouse.Position}");
    run.Simulated.SetInput(RightTrigger, 0f);
    RunFrames(run.Application, OneFrame);
    Check(!mouse.IsDown(MouseButton.Left) && mouse.JustReleased(MouseButton.Left), "and let go with it");
    run.Simulated.SetInput(RightTrigger, 1f);
    RunFrames(run.Application, OneFrame);
    Check(!mouse.IsDown(MouseButton.Left), "a trigger pulled past the screen presses nothing");
    run.Simulated.SetInput(RightTrigger, 0f);
    RunFrames(run.Application, OneFrame);
    run.Simulated.SetInput(LeftTrigger, 1f);
    RunFrames(run.Application, OneFrame);
    Check(run.Service.Flat.Pointer.Hand == XrHand.Left && mouse.IsDown(MouseButton.Left) && Vector2.Distance(mouse.Position, size * new Vector2(0.5f, 0.1f)) < 1,
          $"the hand that pulls its trigger is the one that points: {mouse.Position}");
    run.Simulated.SetInput(LeftTrigger, 0f);
    run.Simulated.SetInput("/user/hand/left/input/squeeze/value", 1f);
    RunFrames(run.Application, OneFrame);
    Check(mouse.IsDown(MouseButton.Right) && !mouse.IsDown(MouseButton.Left), "and its grip is the right button");
    run.Simulated.Lose();
    RunFrames(run.Application, StartingFrames);
    Check(mouse.Held == MouseButtons.None, $"a lost headset holds no button: {mouse.Held}");
}

// ---- TheScreenIsMovedByItsHandle -----------------------------------------------------------------

{
    var settings = new XrSettings();
    var screen = new XrScreen(settings);
    screen.Become(big: true);
    screen.Follow(Posef.Identity, 0);
    var from = new Vector3(0.2f, -0.3f, 0);
    Check(!screen.TryHold(AimedAt(from, screen.Middle)), "the screen itself is not taken hold of");
    Check(screen.TryHold(AimedAt(from, screen.HandleMiddle)) && screen.IsHeld, "its handle is");
    var aim = AimedAt(from, screen.HandleMiddle);
    screen.Drag(aim with { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4) * aim.Orientation }, default, 0);
    screen.Follow(Posef.Identity, 0);
    Check(Math.Abs(screen.Middle.X + screen.Distance * MathF.Sin(MathF.PI / 4)) < Tolerance && Math.Abs(screen.Middle.Length() - settings.ScreenDistance) < Tolerance,
          $"turning the hand carries it round the player: {screen.Middle}");
    var (width, distance, shape) = (screen.Size.X, screen.Distance, screen.Size.X / screen.Size.Y);
    screen.Drag(aim, new Vector2(1, -1), 0.5f);
    Check(screen.Size.X > width && screen.Distance < distance && Math.Abs(screen.Size.X / screen.Size.Y - shape) < Tolerance,
          $"and the stick sizes it and brings it nearer, keeping its shape: {screen.Size}, {screen.Distance}");
    screen.LetGo();
    screen.PlaceAgain();
    screen.Follow(Posef.Identity, 0);
    Check(!screen.IsHeld && screen.Middle.X == 0, $"recentring puts it back in front: {screen.Middle}");
    var again = new XrScreen(settings);
    again.Become(big: true);
    Check(again.Size == screen.Size && again.Distance == screen.Distance, $"and the next run starts with the size and distance it was left at: {again.Size}, {again.Distance}");
    CVars.Find("xr.screen_width")!.Reset();
    CVars.Find("xr.screen_distance")!.Reset();
}

// ---- A3DGamesInterfaceFollowsLoosely -------------------------------------------------------------

{
    var settings = new XrSettings();
    var screen = new XrScreen(settings);
    screen.Become(big: false);
    var head = Yawed(new Vector3(0, 1.6f, 0), 0);
    screen.Follow(head, 0);
    var first = screen.Middle;
    Check(Vector3.Distance(first, new Vector3(0, 1.6f - settings.InterfaceDrop, -settings.InterfaceDistance)) < Tolerance, $"the panel starts before the head: {first}");
    const float FrameSeconds = 1 / 72f;
    var turned = Yawed(head.Position, settings.InterfaceTurn / 2);
    for (var frame = 0; frame < 72; frame++) screen.Follow(turned, FrameSeconds);
    Check(screen.Middle == first, $"it waits while the head looks about: {screen.Middle}");
    turned = Yawed(head.Position, 90);
    screen.Follow(turned, FrameSeconds);
    Check(screen.Middle != first && screen.Middle.X > -settings.InterfaceDistance / 2, $"and glides, not jumps, once the head turns away: {screen.Middle}");
    for (var frame = 0; frame < 144; frame++) screen.Follow(turned, FrameSeconds);
    Check(screen.Middle.X < -settings.InterfaceDistance * 0.9f, $"until it is before the head again: {screen.Middle}");
    Check(screen.TryPoint(AimedAt(head.Position, screen.Middle), out var share, out _) && Vector2.Distance(share, new Vector2(0.5f)) < Tolerance, $"facing it: {share}");
}

// ---- A3DGameKeepsItsInterfaceOnAPanel ------------------------------------------------------------

using (var run = WithHeadset())
{
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    run.Simulated.Head = Posef.Identity;
    var graphics = run.Application.Graphics!;
    var settings = run.Application.Plugins.Settings<XrSettings>();
    graphics.AddLayer(new Painted(null));
    RunFrames(run.Application, FocusedFrames);
    var frame = run.Simulated.LastFrame;
    Check(frame.LayerCount == 2 && frame.Layers[1].QuadSize.X == settings.InterfaceWidth && (frame.Layers[1].Flags & CompositionLayerFlags.BlendTextureSourceAlpha) != 0,
          $"the interface is a panel over the world: {frame.Layers[1].QuadSize}, {frame.Layers[1].Flags}");
    var empty = PixelOf(graphics.Device, run.Service.Headset!.ScreenImage, 10, 10);
    Check(empty is (0, 0, 0, 0), $"and is clear where nothing is drawn: {empty}");
}

// ---- AHandPresses2DWorldsOnMeshes ----------------------------------------------------------------

using (var run = WithHeadset())
{
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    run.Simulated.Head = Posef.Identity;
    var graphics3D = run.Application.Plugins.Service<Graphics3D>();
    var panel = Transform3D.At(rigPlace + new Vector3(0, 0, -2));
    var shown = run.World.Spawn(panel, MeshInstance3D.Of(graphics3D.AddMesh("panel", Mesh3D.Box(new Vector3(1, 1, 0.01f), graphics3D.AddMaterial("plain", new Material { Name = "plain" })))), new RenderView2D());
    var aim = AimedAt(new Vector3(0.2f, 0, 0), new Vector3(0.25f, 0.25f, -2));
    run.Simulated.SetHand(left: false, aim, aim);
    RunFrames(run.Application, FocusedFrames);
    Check(run.World.Module<World2DPointers>().TryGet(shown.Id, out var at) && at.X > 320 && at.Y < 200, $"a hand's ray finds the point of the 2D world it meets: {at}");
    run.Simulated.SetHand(left: false, aim, aim with { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) });
    RunFrames(run.Application, StartingFrames);
    Check(!run.World.Module<World2DPointers>().TryGet(shown.Id, out _), "and none where the hand points away");
}

// ---- TheHandsAreAGamepad -------------------------------------------------------------------------

using (var run = WithHeadset())
{
    var pads = run.Application.Input.Gamepads;
    RunFrames(run.Application, FocusedFrames);
    Check(pads.Headset.Connected && pads.Any.Connected && pads[0].Connected, "the hands are the first controller");
    run.Simulated.SetInput("/user/hand/left/input/thumbstick", new Vector2(0, 1));
    run.Simulated.SetInput("/user/hand/right/input/a/click", true);
    run.Simulated.SetInput("/user/hand/left/input/menu/click", true);
    run.Simulated.SetInput(RightTrigger, 1f);
    run.Simulated.SetInput("/user/hand/left/input/squeeze/value", 1f);
    RunFrames(run.Application, OneFrame);
    var pad = pads.Any;
    Check(pad.LeftStick == new Vector2(0, -1), $"their sticks are its sticks, up negative: {pad.LeftStick}");
    Check(pad.JustPressed(GamepadButton.A) && pad.IsDown(GamepadButton.Start) && pad.IsDown(GamepadButton.LeftBumper) && !pad.IsDown(GamepadButton.X),
          "their buttons its buttons, and a squeezed grip a shoulder button");
    Check(pad.Axis(GamepadAxis.RightTrigger) == 1, $"their triggers its triggers: {pad.Axis(GamepadAxis.RightTrigger)}");
    run.Simulated.Lose();
    RunFrames(run.Application, StartingFrames);
    Check(!pads.Any.Connected && !pads.Any.IsDown(GamepadButton.A), "and it is unplugged with the headset");
}

// ---- AHandIsBuzzed -------------------------------------------------------------------------------

using (var run = WithHeadset())
{
    run.Service.Buzz(XrHand.Left, 1, 1);
    RunFrames(run.Application, FocusedFrames);
    run.Service.Buzz(XrHand.Left, 0.5f, 0.25f);
    Check(run.Simulated.LastHaptic(left: true) is (250_000_000, _, 0.5f) && run.Simulated.LastHaptic(left: false) is null,
          $"a hand is buzzed as long and as hard as asked: {run.Simulated.LastHaptic(left: true)}");
}

// ---- AControllerIsDrawnWhereItIsHeld -------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    var hand = run.World.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrControllerModel3D());
    hand.SetParent(camera);
    RunFrames(run.Application, FocusedFrames);
    var shown = ChildrenOf(hand).Count(part => part.TryGet<MeshInstance3D>(out var mesh) && mesh.Value.Visible);
    var parts = hand.Children.Count;
    Check(parts == 6 && shown == parts, $"a tracked controller is drawn in its parts: {shown} of {parts}");
    var trigger = ChildrenOf(hand).First(part => part.Get<XrControllerPart3D>().Value.Part == XrControllerPart.Trigger);
    var rested = trigger.Get<Transform3D>().Value.Rotation;
    run.Simulated.SetInput(RightTrigger, 1f);
    RunFrames(run.Application, OneFrame);
    Check(trigger.Get<Transform3D>().Value.Rotation != rested, "and its trigger moves with the finger");
    run.Simulated.Unfocus();
    RunFrames(run.Application, OneFrame);
    Check(!ChildrenOf(hand).Any(part => part.Get<MeshInstance3D>().Value.Visible) && hand.Children.Count == parts, "and it is not drawn while it is not tracked");
}

// ---- ABareHandStandsInForAController -------------------------------------------------------------

using (var run = WithHeadset())
{
    const float open = 0.05f, closed = 1.1f;
    var camera = CameraOf(run.World);
    var hand = run.World.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrControllerModel3D());
    hand.SetParent(camera);
    var tracking = run.World.ModuleOrAdd<XrTracking3D>();
    var palm = Yawed(new Vector3(0.2f, 1.2f, -0.4f), 0);
    run.Simulated.SetHandJoints(left: false, BareHand.At(left: false, palm, open));
    RunFrames(run.Application, FocusedFrames);
    Check(tracking.Joints(XrHand.Right).Length == XrHandTracker.JointCount && tracking.Joints(XrHand.Left).IsEmpty, "the joints of a hand that is seen are there, and none of one that is not");
    Check(!tracking.Hand(XrHand.Right).Bare, "a hand that holds a controller is no bare one");

    run.Simulated.SetControllerHeld(left: false, false);
    RunFrames(run.Application, OneFrame);
    var bare = tracking.Hand(XrHand.Right);
    Check(bare is { Bare: true, GripTracked: true, AimTracked: true, Trigger: 0, Squeeze: 0 }, $"an open bare hand presses nothing: {bare.Trigger}, {bare.Squeeze}");
    Check(Vector3.Distance(bare.Grip.Position, palm.Position - Vector3.UnitY * 0.025f) < Tolerance, $"it holds things under its palm: {bare.Grip.Position}");
    var (fingers, thumb, outOfBack) = (Vector3.Transform(-Vector3.UnitY, bare.Grip.Orientation), Vector3.Transform(-Vector3.UnitZ, bare.Grip.Orientation), Vector3.Transform(Vector3.UnitX, bare.Grip.Orientation));
    Check(Vector3.Distance(fingers, -Vector3.UnitZ) < Tolerance && Vector3.Distance(thumb, -Vector3.UnitX) < Tolerance && Vector3.Distance(outOfBack, Vector3.UnitY) < Tolerance,
          $"turned as a controller in that hand would be: {fingers}, {thumb}, {outOfBack}");
    Check(Vector3.Transform(-Vector3.UnitZ, bare.Aim.Orientation).Z < -0.5f, "and points ahead");
    var shown = ChildrenOf(hand).Where(part => part.Get<MeshInstance3D>().Value.Visible).ToList();
    Check(shown.Count > 0 && shown.TrueForAll(part => part.Has<XrHandPart3D>()), $"the hand is drawn and the controller is not: {shown.Count} parts");
    var tip = shown.First(part => part.Get<XrHandPart3D>().Value is { From: HandJoint.IndexTip, To: HandJoint.IndexTip });
    Check(Vector3.Distance(Placed(tip).Position, Placed(camera).Apply(tracking.Joints(XrHand.Right)[(int)HandJoint.IndexTip].Pose.Position)) < Tolerance, "with its finger where the player's is");

    run.Simulated.SetHandJoints(left: false, BareHand.At(left: false, palm, open, pinching: true));
    RunFrames(run.Application, OneFrame);
    Check(tracking.Hand(XrHand.Right) is { Trigger: 1, Squeeze: 0 }, "a pinch pulls the trigger alone");
    run.Simulated.SetHandJoints(left: false, BareHand.At(left: false, palm, closed));
    RunFrames(run.Application, OneFrame);
    Check(tracking.Hand(XrHand.Right).Squeeze == 1, $"a closed hand squeezes: {tracking.Hand(XrHand.Right).Squeeze}");

    long allocated = 0;
    for (var frame = 0; frame < 2 * SteadyFrames; frame++)
    {
        if (frame == SteadyFrames) allocated = GC.GetAllocatedBytesForCurrentThread();
        run.World.Step();
    }
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0, $"drawing it takes no memory: {allocated} bytes");

    run.Simulated.SetHandJoints(left: false, null);
    RunFrames(run.Application, OneFrame);
    Check(!tracking.Hand(XrHand.Right).GripTracked && tracking.Joints(XrHand.Right).IsEmpty && !ChildrenOf(hand).Any(part => part.Get<MeshInstance3D>().Value.Visible),
          "and a hand out of sight is gone");
}

// ---- ASavedGameHoldsNothingThatIsMadeAnew --------------------------------------------------------

// Saved in the middle of the game and loaded again, as it is and as older versions saved it, with the parts in the file.
foreach (var isOlder in (bool[])[false, true])
    using (var run = WithHeadset())
    {
        var hand = run.World.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrControllerModel3D());
        hand.SetParent(CameraOf(run.World));
        run.Simulated.SetHandJoints(left: false, BareHand.At(left: false, Yawed(new Vector3(0.2f, 1.2f, -0.4f), 0), 0.05f));
        RunFrames(run.Application, FocusedFrames);
        run.Simulated.SetControllerHeld(left: false, false);
        RunFrames(run.Application, OneFrame);
        var (made, handParts) = (hand.Children.Count, ChildrenOf(hand).Count(part => part.Has<XrHandPart3D>()));
        Check(made == 6 + handParts && handParts > 0, $"a controller has the parts of both: {made}, {handParts}");
        if (isOlder)
            foreach (var thing in ChildrenOf(hand).Append(HeadOf(hand.Parent))) thing.IsSaved = true;
        var saved = Saved(run);
        Check(isOlder || EntitiesIn(saved) == 2, $"the camera and the controller are all that is saved, not {EntitiesIn(saved)} things");

        run.Application.SetState(new Empty());
        run.Simulated.SetControllerHeld(left: false, true);
        Scene.Load(run.World, System.Text.Encoding.UTF8.GetBytes(saved), new SceneLoadOptions { Resources = run.Application.Resources, Files = run.Application.Files });
        RunFrames(run.Application, FocusedFrames);
        foreach (var chunk in run.World.Entities.Query<XrController3D>()) hand = run.World.EntityOf(chunk.Entities[0]);
        var parts = ChildrenOf(hand);
        Check(parts.Count == 6 && parts.TrueForAll(part => !part.IsSaved), $"loaded with the controller held, older {isOlder}, nothing is left of a bare hand in the file: {parts.Count} parts");
        run.Simulated.SetControllerHeld(left: false, false);
        RunFrames(run.Application, OneFrame);
        parts = ChildrenOf(hand);
        Check(parts.Count == made && parts.Count(part => part.Has<XrHandPart3D>()) == handParts && parts.TrueForAll(part => !part.IsSaved),
              $"loaded again, older {isOlder}, it has its parts once: {parts.Count} of {made}");
        Check(parts.Count(part => part.Get<MeshInstance3D>().Value is { Visible: true, Mesh.IsNone: false }) == handParts, "and the bare hand is drawn");
        run.Simulated.SetControllerHeld(left: false, true);
        RunFrames(run.Application, OneFrame);
        Check(parts.Count(part => part.Get<MeshInstance3D>().Value is { Visible: true, Mesh.IsNone: false }) == 6, "and the controller once it is held");
        var heads = ChildrenOf(hand.Parent).Count(child => child.Has<XrCamera3D>());
        Check(heads == 1 && run.World.Module<Scene3D>().TryFindCamera(out var current, out _, out _) && current == HeadOf(hand.Parent), $"and one head, which is the camera: {heads}");
    }

// ---- TheVignetteDarkensTheEdges ------------------------------------------------------------------

using (var run = WithHeadset())
{
    CameraOf(run.World);
    run.World.Spawn(new Background3D { Color = Vector4.One });
    var tracking = run.World.ModuleOrAdd<XrTracking3D>();
    const int size = (int)RhiSwapchainImages.EyeSize;
    (byte, byte, byte, byte)[] Look()
    {
        RunFrames(run.Application, FocusedFrames);
        var image = run.Service.Headset!.Eye(XrHeadset.Left).Color;
        return [PixelOf(run.Application.Graphics!.Device, image, size / 2, size / 2), PixelOf(run.Application.Graphics!.Device, image, size / 2, size / 10)];
    }
    var bare = Look();
    tracking.Vignette = 1;
    var tunnel = Look();
    Check(bare[0] == bare[1] && bare[0].Item1 > 0, $"without a vignette the view is bright to its edges: {bare[0]} and {bare[1]}");
    Check(tunnel[0] == bare[0] && tunnel[1] is (0, 0, 0, _), $"with one the middle stays and the edge is black: {tunnel[0]} and {tunnel[1]}");
    (tracking.Vignette, tracking.Fade) = (0, 0.5f);
    var dimmed = Look();
    Check(dimmed[0] == dimmed[1] && dimmed[0].Item1 > 0 && dimmed[0].Item1 < bare[0].Item1, $"a fade by half dims all of it: {dimmed[0]} and {dimmed[1]}");
    tracking.Fade = 1;
    var dark = Look();
    Check(dark[0] is (0, 0, 0, _) && dark[1] is (0, 0, 0, _), $"and a whole one leaves nothing to see: {dark[0]} and {dark[1]}");
}

// ---- ThePlayerMoves ------------------------------------------------------------------------------

// A floor a hundred metres across, and a rig standing on it that moves by the rules given.
(Entity Origin, GameWorld World) Playground(HeadsetRun run, XrLocomotion3D rules)
{
    var world = run.World;
    world.Spawn(Transform3D.At(0, -0.5f, 0), new Collider3D { Shape = ColliderShape3D.Box, Extents = new Vector3(50, 0.5f, 50) });
    var origin = world.Spawn(new Transform3D(), new XrOrigin3D { Floor = XrFloor.Standing }, rules);
    world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far)).SetParent(origin);
    run.Simulated.Head = Yawed(new Vector3(0, 1.7f, 0), 0);
    RunFrames(run.Application, FocusedFrames);
    return (origin, world);
}

const string LeftStick = "/user/hand/left/input/thumbstick", RightStick = "/user/hand/right/input/thumbstick", RightSqueeze = "/user/hand/right/input/squeeze/value";
string[] interaction = ["Physics3D", "XRInteraction"];
const float NearEnough = 0.02f;

using (var run = WithHeadset(interaction))
{
    var (origin, world) = Playground(run, new XrLocomotion3D { Moving = XrMoving.Walk });
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    var time = world.Time.Elapsed;
    RunFrames(run.Application, SteadyFrames);
    var walked = -Placed(origin).Position.Z / (float)(world.Time.Elapsed - time);
    Check(MathF.Abs(walked - 2) < NearEnough && MathF.Abs(Placed(origin).Position.Y) < NearEnough, $"a stick pushed forward walks where the head looks: {walked} m/s");
    Check(world.Module<XrTracking3D>().Vignette > 0, "and the view's edges darken");

    // A wall a metre ahead stops the walk a body's width before it, and a slanted push slides along it.
    var wallAt = Placed(origin).Position.Z - 0.6f;
    world.Spawn(Transform3D.At(0, 1, wallAt - 0.1f), new Collider3D { Shape = ColliderShape3D.Box, Extents = new Vector3(20, 1, 0.1f) });
    RunFrames(run.Application, 60);
    var stopped = Placed(origin).Position.Z - wallAt;
    Check(stopped is > 0.19f and < 0.25f, $"a wall stops the player: {stopped} m from it");
    run.Simulated.SetInput(LeftStick, new Vector2(0.7f, 0.7f));
    RunFrames(run.Application, SteadyFrames);
    Check(Placed(origin).Position.X > 0.1f && Placed(origin).Position.Z - wallAt > 0.18f, $"and a slanted push slides along it: {Placed(origin).Position}");

    // A kerb is climbed.
    run.Simulated.SetInput(LeftStick, default(Vector2));
    world.Spawn(Transform3D.At(0, 0.1f, wallAt + 6), new Collider3D { Shape = ColliderShape3D.Box, Extents = new Vector3(20, 0.1f, 4) });
    run.Simulated.SetInput(LeftStick, new Vector2(0, -1));
    RunFrames(run.Application, 100);
    Check(MathF.Abs(Placed(origin).Position.Y - 0.2f) < NearEnough, $"a kerb is climbed: {Placed(origin).Position}");
    run.Simulated.SetInput(LeftStick, default(Vector2));
    RunFrames(run.Application, 60);
    Check(world.Module<XrTracking3D>().Vignette == 0, "and the edges clear once the player stands");
}

// ---- ThePlayerTurns ------------------------------------------------------------------------------

using (var run = WithHeadset(interaction))
{
    var (origin, _) = Playground(run, new XrLocomotion3D());
    run.Simulated.Head = Yawed(new Vector3(1, 1.7f, 0), 0);
    run.Simulated.SetInput(RightStick, new Vector2(1, 0));
    RunFrames(run.Application, FocusedFrames);
    var turned = Placed(origin);
    Check(Vector3.Distance(turned.Forward, Vector3.Normalize(new Vector3(1, 0, -1))) < Tolerance, $"a stick held right snaps once, an eighth to the right: {turned.Forward}");
    Check(Vector3.Distance(turned.Apply(new Vector3(1, 1.7f, 0)), new Vector3(1, 1.7f, 0)) < Tolerance, "about the head, which stays where it is");
    Check(run.Simulated.LastHaptic(left: false) is not null, "and the hand feels it");
}

// ---- ThePlayerTeleports --------------------------------------------------------------------------

using (var run = WithHeadset(interaction))
{
    var (origin, world) = Playground(run, new XrLocomotion3D());
    var hand = new Posef { Position = new Vector3(-0.2f, 1.2f, -0.3f), Orientation = Quaternion.Identity };
    run.Simulated.SetHand(left: true, hand, hand);
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    RunFrames(run.Application, FocusedFrames);
    var aim = world.Module<TeleportAim3D>();
    // Falling 1.2 m from a level throw at 7 m/s.
    var reach = 7 * MathF.Sqrt(2 * 1.2f / 9.8f);
    var target = new Vector3(-0.2f, 0, -0.3f - reach);
    Check(aim.Aiming && aim.CanLand && Vector3.Distance(aim.Target, target) < 0.1f, $"a stick pushed forward aims where a throw lands: {aim.Target}, reckoned {target}");
    Check(Placed(origin).Position == Vector3.Zero, "and nobody moves yet");
    Check(world.Entities.Query<Material3D, MeshInstance3D>().Count() == 33, "the arc and its ring are drawn");
    Check(EntitiesIn(Saved(run)) == 3, $"and are no part of what is saved: {EntitiesIn(Saved(run))} things");
    run.Simulated.SetInput(LeftStick, default(Vector2));
    var landing = aim.Target;
    Vector3? told = null;
    world.Messages.Handle<XrLocomotion3D.Teleported>((Entity _, in XrLocomotion3D.Teleported message) => told = message.Floor);
    RunFrames(run.Application, FocusedFrames);
    var feet = Placed(origin).Apply(new Vector3(0, 0, 0));
    Check(Vector3.Distance(feet, landing) < Tolerance && !aim.Aiming && told == landing, $"let go, the player stands there: {feet}");

    // Too steep and too low places are refused.
    world.Spawn(Transform3D.At(landing + new Vector3(-0.2f, 1.4f, -0.3f - reach)), new Collider3D { Shape = ColliderShape3D.Box, Extents = new Vector3(1, 0.1f, 1) });
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    RunFrames(run.Application, FocusedFrames);
    Check(aim.Aiming && !aim.CanLand, "a place with no room to stand is refused");
    run.Simulated.SetInput(LeftStick, default(Vector2));
    RunFrames(run.Application, FocusedFrames);
    Check(Vector3.Distance(Placed(origin).Position, landing) < Tolerance, "and the player stays");
}

HeadsetRun WithControllers(string profile)
{
    var application = Make();
    var images = new RhiSwapchainImages(application.Graphics!.Device);
    var simulated = new SimulatedRuntime(RhiSwapchainImages.TestHeadset with { InteractionProfile = profile }, images);
    XrService.RuntimeForTests = simulated.Runtime;
    return new HeadsetRun(application, simulated, images);
}

// ---- AProjectHasControllersOfItsOwn --------------------------------------------------------------

{
    const string Index = "/interaction_profiles/valve/index_controller";
    const string Section = """
        {
          "fluxion_project": 2,
          "xr": {
            "pressed_at": 0.9,
            "released_at": 0.2,
            "controllers": [
              {
                "path": "/interaction_profiles/valve/index_controller",
                "inputs": {
                  "aim": "/input/aim/pose",
                  "trigger": "/input/trigger/value",
                  "primary": "/input/a/click",
                  "secondary": ["", "/input/b/click"]
                }
              },
              { "path": "/interaction_profiles/other/one", "needs": "XR_OTHER_one", "inputs": { "aim": "/input/aim/pose" } }
            ]
          }
        }
        """;
    var written = Path.Combine(folder, "project.fluxion");
    File.WriteAllText(written, Section);
    using (var run = WithControllers(Index))
    {
        run.Simulated.SetInput("/user/hand/right/input/trigger/value", 0.85f);
        run.Simulated.SetInput("/user/hand/left/input/a/click", true);
        run.Simulated.SetInput("/user/hand/left/input/b/click", true);
        run.Simulated.SetInput("/user/hand/right/input/b/click", true);
        RunFrames(run.Application, FocusedFrames);
        var (left, right) = (run.Service.Headset!.Hand(XrHand.Left), run.Service.Headset!.Hand(XrHand.Right));
        Check(right.Trigger == 0.85f && left.Primary && !right.Primary && right.Secondary && !left.Secondary, $"controllers the project tells of are read by its rows: {right.Trigger}, {left.Primary}, {right.Primary}, {right.Secondary}, {left.Secondary}");
        Check(!run.Application.Input.Mouse.IsDown(MouseButton.Left), "and a trigger is not pulled before the project says so");
        var settings = run.World.Module<XrTracking3D>().Settings;
        Check(!settings.IsPressed(0.8f, false) && settings.IsPressed(0.9f, false) && settings.IsPressed(0.2f, true) && !settings.IsPressed(0.19f, true), "a trigger is pressed as far as the project says");
        using var project = Fluxion.Core.Project.ProjectFile.FromText(Section);
        var again = project.Settings<XrSettings>().Controllers;
        Check(again.Length == 2 && again[0].Path == Index && again[0].Bound["secondary"] == ("", "/input/b/click") && again[1].Needs == "XR_OTHER_one", "each row is read whole");
    }
    File.WriteAllText(written, """{ "fluxion_project": 2, "xr": { "controllers": [{ "path": "/interaction_profiles/oculus/touch_controller", "inputs": { "trigger": "/input/trigger/value" } }] } }""");
    using (var run = WithHeadset())
    {
        run.Simulated.SetInput(RightTrigger, 1f);
        run.Simulated.SetInput("/user/hand/right/input/a/click", true);
        RunFrames(run.Application, FocusedFrames);
        Check(run.Service.Headset!.Hand(XrHand.Right) is { Trigger: 1, Primary: false }, "a row of the engine's path takes its place");
    }
    File.WriteAllText(written, Section);
    var warned = Fluxion.Core.Diagnostics.Log.WarningCount;
    using (var run = WithHeadset())
    {
        RunFrames(run.Application, FocusedFrames);
        Check(run.Service.Headset is not null && Fluxion.Core.Diagnostics.Log.WarningCount == warned + 1, "and one the runtime does not know is said, and the headset opens all the same");
    }
    File.Delete(written);
    var standard = new XrSettings();
    Check(!standard.IsPressed(0.59f, false) && standard.IsPressed(0.6f, false) && standard.IsPressed(0.4f, true) && !standard.IsPressed(0.39f, true), "and nothing said, as it always was");
}

// ---- TheProjectsScreenMayBeLargerStill -----------------------------------------------------------

{
    var settings = new XrSettings { ScreenWidth = 20, ScreenDistance = 15 };
    var screen = new XrScreen(settings);
    screen.Become(big: true);
    screen.Follow(Posef.Identity, 0);
    var aim = AimedAt(new Vector3(0.2f, -0.3f, 0), screen.HandleMiddle);
    Check(screen.TryHold(aim), "a cinema's screen is taken hold of");
    screen.Drag(aim, default, 0.01f);
    Check(screen.Size.X == 20 && screen.Distance == 15, $"and stays as large and as far as the project has it: {screen.Size.X}, {screen.Distance}");
    screen.Drag(aim, new Vector2(1, 1), 10);
    Check(screen.Size.X == 20 && screen.Distance == 15, "at the most");
    screen.LetGo();
    var again = new XrScreen(settings);
    again.Become(big: true);
    Check(again.Size.X == 20 && again.Distance == 15, $"in the next run too: {again.Size.X}, {again.Distance}");
    var usual = new XrScreen(new XrSettings());
    usual.Become(big: true);
    Check(usual.Size.X == 8 && usual.Distance == 8, "where a game with a usual screen is back at the usual most");
    CVars.Find("xr.screen_width")!.Reset();
    CVars.Find("xr.screen_distance")!.Reset();
}

// ---- TheGameAndThePlayerSayHowMovingFeels --------------------------------------------------------

// What is held in degrees has no unit of an angle, which is held in radians: a tool would show thirty degrees as 1719.
Check(SceneComponents.Find("XrLocomotion3D")!.Fields.All(field => field.Hints.Get<UnitAttribute>()?.Unit is not "\u00b0"), "no angle of moving about is taken for radians");

using (var run = WithHeadset(interaction))
{
    var (origin, world) = Playground(run, new XrLocomotion3D
    {
        Moving = XrMoving.Walk, Vignette = 0.4f, VignetteOpening = 30, VignetteColor = new Color(1, 0, 0), StickRest = 0.5f, StickPushed = 0.95f, StickLetGo = 0.9f, Buzz = 2,
    });
    var tracking = world.Module<XrTracking3D>();
    run.Simulated.SetInput(LeftStick, new Vector2(0, 0.45f));
    RunFrames(run.Application, SteadyFrames);
    Check(Placed(origin).Position == Vector3.Zero, "a stick that rests far off its middle does not walk");
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    RunFrames(run.Application, 2 * SteadyFrames);
    Check(Placed(origin).Position.Z < 0 && MathF.Abs(tracking.Vignette - 0.4f) < Tolerance && tracking is { VignetteOpening: 30, VignetteColor.R: 1, VignetteColor.G: 0 }, $"one pushed does, darkened as the game says: {tracking.Vignette}");
    XrComfort.Vignette.Value = 0.9f;
    RunFrames(run.Application, 2 * SteadyFrames);
    Check(MathF.Abs(tracking.Vignette - 0.9f) < Tolerance, $"and as the player does, who has the last word: {tracking.Vignette}");
    run.Simulated.SetInput(LeftStick, default(Vector2));
    RunFrames(run.Application, SteadyFrames * 4);

    run.Simulated.SetInput(RightStick, new Vector2(0.9f, 0));
    RunFrames(run.Application, OneFrame);
    Check(Placed(origin).Rotation == Quaternion.Identity, "a stick turns no sooner than the game has it");
    run.Simulated.SetInput(RightStick, new Vector2(1, 0));
    RunFrames(run.Application, OneFrame);
    Check(run.Simulated.LastHaptic(left: false) is (_, _, 0.5f), $"and buzzes as many times harder: {run.Simulated.LastHaptic(left: false)}");
    XrComfort.Buzz.Value = 0.5f;
    run.Service.Buzz(XrHand.Left, 0.5f, 0.1f);
    Check(run.Simulated.LastHaptic(left: true) is (_, _, 0.25f), "less for a player who wants less");
    XrComfort.Buzz.Value = 0;
    run.Service.Buzz(XrHand.Left, 1, 0.1f);
    Check(run.Simulated.LastHaptic(left: true) is (_, _, 0.25f), "and none for one who wants none");
    XrComfort.Vignette.Reset();
    XrComfort.Buzz.Reset();
}

using (var run = WithHeadset(interaction))
{
    var gold = Color.FromLinear(1, 0.6f, 0.1f);
    var (origin, world) = Playground(run, new XrLocomotion3D { ArcColor = gold });
    var hand = new Posef { Position = new Vector3(-0.2f, 1.2f, -0.3f), Orientation = Quaternion.Identity };
    run.Simulated.SetHand(left: true, hand, hand);
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    RunFrames(run.Application, FocusedFrames);
    int Shown()
    {
        var shown = 0;
        foreach (var chunk in world.Entities.Query<Material3D, MeshInstance3D>())
            for (var row = 0; row < chunk.Length; row++)
                if (chunk.Column<MeshInstance3D>(1)[row].Visible)
                {
                    shown++;
                    Check(run.Application.Resources.TryGet(chunk.Column<Material3D>(0)[row].Material, out var made) && made.Color == gold.Linear, "an arc is of the game's colour");
                }
        return shown;
    }
    Check(Shown() == 33, "all of it");
    origin.Get<XrLocomotion3D>().Value.ShowArc = false;
    RunFrames(run.Application, OneFrame);
    Check(Shown() == 0 && world.Module<TeleportAim3D>() is { Aiming: true, CanLand: true, Arc.Length: > 2 }, "and none is drawn for a game that draws its own by where it is aimed");
}

// ---- AGamesOwnControllerIsDrawn ------------------------------------------------------------------

using (var run = WithHeadset())
{
    var camera = CameraOf(run.World);
    var sword = run.Application.Resources.Add("sword", Mesh3D.Box(new Vector3(0.05f, 0.05f, 1)));
    var glove = run.Application.Resources.Add("glove", new Material { Name = "glove" });
    var hand = run.World.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrControllerModel3D { Mesh = sword, HandMaterial = glove });
    hand.SetParent(camera);
    RunFrames(run.Application, FocusedFrames);
    MeshInstance3D[] Drawn() => [.. ChildrenOf(hand).Select(part => part.Get<MeshInstance3D>().Value).Where(mesh => mesh.Visible)];
    Check(Drawn() is [var held] && held.Mesh == sword, "a mesh of the game's is held in place of the controller");
    hand.Get<XrControllerModel3D>().Value.Mesh = default;
    RunFrames(run.Application, OneFrame);
    Check(Drawn().Length == 6 && Drawn().All(mesh => mesh.Mesh != sword), "and the engine's again without it");
    run.Simulated.SetHandJoints(left: false, BareHand.At(left: false, Yawed(new Vector3(0.2f, 1.2f, -0.4f), 0), 0.05f));
    run.Simulated.SetControllerHeld(left: false, false);
    RunFrames(run.Application, FocusedFrames);
    var skins = ChildrenOf(hand).Where(part => part.Has<XrHandPart3D>()).Select(part => part.Get<Material3D>().Value.Material).ToArray();
    Check(skins.Length > 0 && skins.All(skin => skin == glove), "a bare hand is made of what the game says");
    hand.Get<XrControllerModel3D>().Value.HandMaterial = default;
    RunFrames(run.Application, OneFrame);
    Check(ChildrenOf(hand).Where(part => part.Has<XrHandPart3D>()).All(part => part.Get<Material3D>().Value.Material is { IsNone: false } skin && skin != glove), "and the engine's grey without it");
}

// ---- AHandGrabsAndThrows -------------------------------------------------------------------------

using (var run = WithHeadset(interaction))
{
    var (origin, world) = Playground(run, new XrLocomotion3D { Moving = XrMoving.Walk });
    var controller = world.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrGrabber3D());
    controller.SetParent(origin);
    var at = new Vector3(0.2f, 1.2f, -0.4f);
    void Hold(Vector3 place) => run.Simulated.SetHand(left: false, Yawed(place, 0), Yawed(place, 0));
    Hold(at);
    var ball = world.Spawn(Transform3D.At(at + new Vector3(0.05f, 0, 0)), new RigidBody3D(), new Collider3D { Shape = ColliderShape3D.Sphere, Radius = 0.05f }, new XrGrabbable3D());
    RunFrames(run.Application, OneFrame);
    run.Simulated.SetInput(RightSqueeze, 1f);
    RunFrames(run.Application, FocusedFrames);
    Check(ball.TryGet<XrHeld3D>(out var held) && held.Value.Controller == controller.Id, "a squeezed hand picks up what it reaches");
    Hold(at + new Vector3(0, 0.3f, 0));
    RunFrames(run.Application, SteadyFrames);
    var carried = Vector3.Distance(Placed(ball).Position, Placed(controller).Position);
    Check(carried is > 0.03f and < 0.07f, $"and carries it as it was held: {carried} m from the hand");

    // The player walks on with the thing before them, which is no wall to them.
    var start = Placed(origin).Position.Z;
    Hold(new Vector3(0, 1.2f, -0.25f));
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    var began = world.Time.Elapsed;
    RunFrames(run.Application, SteadyFrames);
    var speedHeld = (start - Placed(origin).Position.Z) / (float)(world.Time.Elapsed - began);
    Check(MathF.Abs(speedHeld - 2) < NearEnough && ball.Has<XrHeld3D>(), $"what is held is no wall: {speedHeld} m/s");
    run.Simulated.SetInput(LeftStick, default(Vector2));

    var thrown = new Vector3(0, 2, -5);
    run.Simulated.SetHandVelocity(left: false, thrown, default);
    run.Simulated.SetInput(RightSqueeze, 0f);
    Vector3? speed = null;
    world.Messages.Handle<XrGrabbable3D.Released>((Entity _, in XrGrabbable3D.Released message) => speed = message.Velocity);
    RunFrames(run.Application, StartingFrames);
    Check(!ball.Has<XrHeld3D>() && speed == thrown && ball.Get<RigidBody3D>().Value is { GravityScale: 1, LinearVelocity.Z: < -4 },
          $"an opened hand throws it with its own speed: {speed}, then {ball.Get<RigidBody3D>().Value.LinearVelocity}");
}

// ---- ABodyOfTheGamesCarriesThePlayer -------------------------------------------------------------

// A floor, and the game's own character on it, 1.8 m tall to the player, with a play space of any scale that stands
// elsewhere until the body carries it. Nothing draws the world: these are many frames, and none is looked at.
(Entity Origin, Entity Body, GameWorld World) CarriedPlayground(HeadsetRun run, float scale, XrLocomotion3D rules, Vector3? head = null)
{
    var world = run.World;
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(200, 0.5f, 200)));
    var body = world.Spawn(Transform3D.At(0, 0.9f * scale, 0), new CharacterBody3D { MaxStepHeight = 0.3f * scale }, Collider3D.Capsule(0.25f * scale, 1.8f * scale));
    var origin = world.Spawn(Transform3D.At(3, 1, 3) with { Scale = new Vector3(scale) }, new XrOrigin3D { Floor = XrFloor.Standing }, rules with { Body = body.Id });
    run.Simulated.Head = Yawed(head ?? new Vector3(0.5f, 1.7f, 0), 0);
    RunFrames(run.Application, FocusedFrames);
    return (origin, body, world);
}

const float Slight = 0.02f;
foreach (var scale in (float[])[1, 2.25f])
{
    var near = Slight * scale;
    using (var run = WithHeadset(interaction))
    {
        var head = new Vector3(0.5f, 1.7f, 0);
        var (origin, body, world) = CarriedPlayground(run, scale, new XrLocomotion3D { Moving = XrMoving.Walk });
        var tracking = world.Module<XrTracking3D>();
        Vector3 Head() => Placed(origin).Apply(tracking.Head.Position);
        float Apart() => ((Head() - Placed(body).Position) with { Y = 0 }).Length();
        void Look(Vector3 at, float degrees = 0) => run.Simulated.Head = Yawed(head = at, degrees);
        // A walk about the room, as a person walks: a little each frame.
        void WalkInRoom(Vector3 to, int frames = 30)
        {
            var from = head;
            for (var frame = 1; frame <= frames; frame++)
            {
                Look(Vector3.Lerp(from, to, (float)frame / frames));
                RunFrames(run.Application, OneFrame);
            }
        }
        ref Collider3D Shape() => ref body.Get<Collider3D>().Value;

        Check(Apart() < near && MathF.Abs(Placed(origin).Position.Y) < near, $"x{scale}: the player begins where the body stands: {Head()}, {Placed(origin).Position}");
        Check(body.Get<CharacterBody3D>().Value.OnFloor && tracking.Fade == 0, "on its floor, seeing");

        // The stick, by the head and by the hand.
        run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
        RunFrames(run.Application, StartingFrames);
        var (from, began) = (Placed(body).Position, world.Time.Elapsed);
        RunFrames(run.Application, SteadyFrames);
        var went = (Placed(body).Position - from) / (float)(world.Time.Elapsed - began);
        Check(Vector3.Distance(went, new Vector3(0, 0, -2 * scale)) < near, $"the stick walks the body where the head looks, in the player's own metres: {went}");
        Check(Apart() < near && tracking.Vignette > 0, $"and the play space goes with it: {Apart()}");
        Look(head, 90);
        RunFrames(run.Application, StartingFrames);
        from = Placed(body).Position;
        RunFrames(run.Application, SteadyFrames);
        Check(Placed(body).Position.X < from.X - 0.2f * scale && MathF.Abs(Placed(body).Position.Z - from.Z) < near, $"a head turned left walks left: {Placed(body).Position - from}");
        origin.Get<XrLocomotion3D>().Value.WalkingWay = XrWalkingWay.Hand;
        var hand = Yawed(new Vector3(0.3f, 1.2f, -0.3f), -90);
        run.Simulated.SetHand(left: true, hand, hand);
        RunFrames(run.Application, StartingFrames);
        from = Placed(body).Position;
        RunFrames(run.Application, SteadyFrames);
        Check(Placed(body).Position.X > from.X + 0.2f * scale && MathF.Abs(Placed(body).Position.Z - from.Z) < near, $"or the hand that points right walks right: {Placed(body).Position - from}");
        run.Simulated.SetInput(LeftStick, default(Vector2));
        Look(head);
        RunFrames(run.Application, SteadyFrames);

        // Walking about the room.
        var (rigFrom, bodyFrom) = (Placed(origin).Position, Placed(body).Position);
        WalkInRoom(new Vector3(0.5f, 1.7f, 0.8f));
        Check(Vector3.Distance(Placed(body).Position - bodyFrom, new Vector3(0, 0, 0.8f * scale)) < near, $"the body follows the head about the room: {Placed(body).Position - bodyFrom}");
        Check(Vector3.Distance(Placed(origin).Position, rigFrom) < near, $"and the play space stays: {Placed(origin).Position - rigFrom}");

        // Turning, about a head that is not in the middle of its room.
        run.Simulated.SetInput(RightStick, new Vector2(1, 0));
        var (headFrom, stood) = (Head(), Placed(body).Position);
        RunFrames(run.Application, SteadyFrames);
        Check(Vector3.Distance(Placed(origin).Forward, Vector3.Normalize(new Vector3(1, 0, -1))) < 1e-3f, $"the stick turns the player: {Placed(origin).Forward}");
        Check(Vector3.Distance(Head(), headFrom) < near && Vector3.Distance(Placed(body).Position, stood) < near, $"about the head: {Head() - headFrom}, {Placed(body).Position - stood}");
        run.Simulated.SetInput(RightStick, default(Vector2));
        RunFrames(run.Application, StartingFrames);
        run.Simulated.SetInput(RightStick, new Vector2(-1, 0));
        RunFrames(run.Application, StartingFrames);
        run.Simulated.SetInput(RightStick, default(Vector2));
        RunFrames(run.Application, StartingFrames);
        Check(Vector3.Distance(Placed(origin).Forward, -Vector3.UnitZ) < 1e-3f, "and back");

        // A thin wall, half a metre from the player's middle: the body cannot be carried through it by a head that can.
        var wallAt = Placed(body).Position.Z - 0.5f * scale;
        var wall = world.Spawn(Transform3D.At(Placed(body).Position.X, 2 * scale, wallAt - 0.05f), Collider3D.Box(new Vector3(20, 2 * scale, 0.05f)));
        RunFrames(run.Application, StartingFrames);
        var inRoom = head;
        WalkInRoom(inRoom - new Vector3(0, 0, 0.35f));
        Check(tracking.Fade == 0 && Head().Z > wallAt + 0.1f * scale, $"a head before a wall sees: {tracking.Fade}");
        WalkInRoom(inRoom - new Vector3(0, 0, 0.45f));
        Check(tracking.Fade is > 0.3f and < 0.7f, $"one that leans into it sees less: {tracking.Fade}");
        WalkInRoom(inRoom - new Vector3(0, 0, 1.5f));
        var gap = (Placed(body).Position.Z - wallAt) / scale;
        Check(gap is > 0.24f and < 0.28f && Head().Z < wallAt - 0.5f * scale, $"the body stays on its side of a wall the head goes through: {gap}");
        Check(tracking.Fade == 1, $"and the view is dark: {tracking.Fade}");
        run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
        RunFrames(run.Application, FocusedFrames);
        run.Simulated.SetInput(LeftStick, default(Vector2));
        Check((Placed(body).Position.Z - wallAt) / scale > 0.24f, "nor does the stick push it through");
        WalkInRoom(inRoom);
        RunFrames(run.Application, 20);
        Check(tracking.Fade == 0 && Apart() < near, $"back on this side the player sees and the body is under them: {tracking.Fade}, {Apart()}");
        wall.Despawn();

        // Crouching, under a beam too low to stand under.
        Check(MathF.Abs(Shape().Height - 1.8f * scale) < near, $"the body is as tall as the player stands: {Shape().Height / scale}");
        WalkInRoom(head with { Y = 1.0f });
        var feet = Placed(body).Position.Y + Shape().Offset.Y - Shape().Height / 2;
        Check(MathF.Abs(Shape().Height / scale - 1.1f) < 0.06f && MathF.Abs(feet) < near, $"and as they crouch: {Shape().Height / scale}, feet at {feet}");
        Check(MathF.Abs(Head().Y - 1.0f * scale) < near && tracking.Fade == 0, $"with their eyes where they hold them: {Head().Y / scale}");
        var beam = world.Spawn(Transform3D.At(Placed(body).Position with { Y = 1.8f * scale }), Collider3D.Box(new Vector3(20, 0.5f * scale, 0.5f * scale)));
        RunFrames(run.Application, StartingFrames);
        WalkInRoom(head with { Y = 1.5f });
        Check(Shape().Height / scale is > 1.1f and < 1.31f, $"it rises no higher than there is room: {Shape().Height / scale}");
        Check(tracking.Fade == 1, $"and a head in the beam sees nothing: {tracking.Fade}");
        WalkInRoom(head with { Y = 1.0f });
        beam.Despawn();
        WalkInRoom(head with { Y = 1.7f });
        RunFrames(run.Application, 20);
        Check(MathF.Abs(Shape().Height - 1.8f * scale) < near && tracking.Fade == 0, $"it stands up again: {Shape().Height / scale}, {tracking.Fade}");

        // A jump is the game's: a speed upward.
        body.Get<CharacterBody3D>().Value.Velocity.Y = 3;
        RunFrames(run.Application, SteadyFrames);
        Check(Placed(origin).Position.Y > 0.2f && MathF.Abs(Placed(body).Position.Y - 0.9f * scale - Placed(origin).Position.Y) < near, $"the player jumps with the body: {Placed(origin).Position.Y}");
        RunFrames(run.Application, 60);
        Check(MathF.Abs(Placed(origin).Position.Y) < near, $"and lands with it: {Placed(origin).Position.Y}");

        // The game puts the body elsewhere.
        var offset = Head() - Placed(body).Position;
        body.Get<Transform3D>().Value.Position += new Vector3(30, 0, 10);
        RunFrames(run.Application, StartingFrames);
        Check(Vector3.Distance(Head() - Placed(body).Position, offset) < near && Placed(body).Position.X > 29, "where the game puts the body the player is");

        // The runtime finds the head elsewhere in the room, as after a recentring: nobody walked there.
        stood = Placed(body).Position;
        Look(new Vector3(-1, 1.7f, 1.2f));
        RunFrames(run.Application, StartingFrames);
        Check(Vector3.Distance(Placed(body).Position, stood) < near && Apart() < near, $"a head found elsewhere takes the play space, not the body: {Placed(body).Position - stood}, {Apart()}");

        long allocated = 0;
        run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
        for (var frame = 0; frame < 2 * SteadyFrames; frame++)
        {
            if (frame == SteadyFrames) allocated = GC.GetAllocatedBytesForCurrentThread();
            world.Step();
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(allocated == 0, $"being carried takes no memory: {allocated} bytes");
        run.Simulated.SetInput(LeftStick, default(Vector2));

        // Let go, crouched.
        WalkInRoom(head with { Y = 1.0f });
        origin.Get<XrLocomotion3D>().Value.Body = default;
        RunFrames(run.Application, StartingFrames);
        Check(Shape().Height == 1.8f * scale && Shape().Offset == Vector3.Zero, "a body that carries nobody is as the game made it");
        stood = Placed(body).Position;
        WalkInRoom(head + new Vector3(0.5f, 0, 0));
        Check(Vector3.Distance(Placed(body).Position, stood) < near, "and stays where it is");
    }

    // Floors that move, with the player a little off the body's middle and the play space's.
    using (var run = WithHeadset(interaction))
    {
        var (origin, body, world) = CarriedPlayground(run, scale, new XrLocomotion3D { Moving = XrMoving.Walk });
        var tracking = world.Module<XrTracking3D>();
        var lift = world.Spawn(Transform3D.At(40, 0.25f, 0), Collider3D.Box(new Vector3(3 * scale, 0.25f, 3 * scale)));
        body.Get<Transform3D>().Value.Position = new Vector3(40, 0.52f + 0.9f * scale, 0);
        RunFrames(run.Application, SteadyFrames);
        Check(body.Get<CharacterBody3D>().Value.Floor == lift.Id, "the body stands on the lift");
        var above = Placed(origin).Position - Placed(lift).Position;
        var worst = 0f;
        for (var frame = 0; frame < 60; frame++)
        {
            lift.Get<Transform3D>().Value.Position += new Vector3(1, 2, 0) / 72;
            RunFrames(run.Application, OneFrame);
            worst = MathF.Max(worst, Vector3.Distance(Placed(origin).Position - Placed(lift).Position, above));
        }
        Check(worst < near, $"x{scale}: a lift takes the player along with no frame's delay: {worst}");
        Check(Placed(origin).Position.Y > 2, "up it goes");
        for (var frame = 0; frame < 60; frame++)
        {
            lift.Get<Transform3D>().Value.RotateY(MathF.PI / 2 / 60);
            RunFrames(run.Application, OneFrame);
        }
        Check(Vector3.Distance(Placed(origin).Forward, -Vector3.UnitX) < 0.03f, $"and a turning one turns them: {Placed(origin).Forward}");
        var head = Placed(origin).Apply(tracking.Head.Position);
        Check(((head - Placed(body).Position) with { Y = 0 }).Length() < near, "with the head still over the body");
    }

    // A thing held before the body is no wall to it, and a wall behind that still is.
    using (var run = WithHeadset(interaction))
    {
        var (origin, body, world) = CarriedPlayground(run, scale, new XrLocomotion3D { Moving = XrMoving.Walk }, new Vector3(0, 1.7f, 0));
        var controller = world.Spawn(new Transform3D(), new XrController3D { Hand = XrHand.Right, Pose = XrHandPose.Grip }, new XrGrabber3D());
        controller.SetParent(origin);
        var at = Yawed(new Vector3(0, 1.2f, -0.35f), 0);
        run.Simulated.SetHand(left: false, at, at);
        var ball = world.Spawn(Transform3D.At(at.Position * scale), new RigidBody3D { GravityScale = 0 }, Collider3D.Sphere(0.06f * scale), new XrGrabbable3D());
        RunFrames(run.Application, OneFrame);
        run.Simulated.SetInput(RightSqueeze, 1f);
        RunFrames(run.Application, FocusedFrames);
        Check(ball.Has<XrHeld3D>(), $"x{scale}: the hand holds the ball");
        var wallAt = -2 * scale;
        world.Spawn(Transform3D.At(0, 2 * scale, wallAt - 0.1f), Collider3D.Box(new Vector3(20, 2 * scale, 0.1f)));
        run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
        var (from, began) = (Placed(body).Position.Z, world.Time.Elapsed);
        RunFrames(run.Application, 30);
        var speed = (from - Placed(body).Position.Z) / (float)(world.Time.Elapsed - began) / scale;
        Check(MathF.Abs(speed - 2) < 0.1f, $"what is held is no wall to the body: {speed} m/s");
        RunFrames(run.Application, 60);
        var gap = (Placed(body).Position.Z - wallAt) / scale;
        Check(gap is > 0.24f and < 0.28f, $"and hides none: {gap}");
    }

    // A teleport puts the body there, and an arc as large as the player.
    using (var run = WithHeadset(interaction))
    {
        var (origin, body, world) = CarriedPlayground(run, scale, new XrLocomotion3D());
        var hand = Yawed(new Vector3(0.3f, 1.2f, -0.3f), 0);
        run.Simulated.SetHand(left: true, hand, hand);
        run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
        RunFrames(run.Application, FocusedFrames);
        var aim = world.Module<TeleportAim3D>();
        var reach = (0.3f + 7 * MathF.Sqrt(2 * 1.2f / 9.8f)) * scale;
        Check(aim.CanLand && MathF.Abs(-aim.Target.Z - reach) < 0.1f * scale, $"x{scale}: the arc lands as far as it looks to the player: {aim.Target}, reckoned {reach}");
        var landing = aim.Target;
        run.Simulated.SetInput(LeftStick, default(Vector2));
        RunFrames(run.Application, FocusedFrames);
        Check(Vector3.Distance(Placed(body).Position, landing with { Y = 0.9f * scale }) < near, $"the body stands there: {Placed(body).Position}");
        var head = Placed(origin).Apply(world.Module<XrTracking3D>().Head.Position);
        Check(Vector3.Distance(head, landing with { Y = 1.7f * scale }) < near, $"with the head over it: {head}");
    }
}

// A seated player's floor is the body's too, a floating body goes where the head looks, and a game may move its body itself.
using (var run = WithHeadset(interaction))
{
    const float scale = 2.25f;
    var (origin, body, world) = CarriedPlayground(run, scale, new XrLocomotion3D { Moving = XrMoving.Walk });
    origin.Get<XrOrigin3D>().Value.Floor = XrFloor.Seated;
    RunFrames(run.Application, SteadyFrames);
    Check(MathF.Abs(Placed(origin).Position.Y - XrHeadset.GuessedEyeHeight * scale) < 0.05f, $"a seated player's eyes are as high as they would stand: {Placed(origin).Position.Y}");
    origin.Get<XrOrigin3D>().Value.Floor = XrFloor.Standing;
    ref var character = ref body.Get<CharacterBody3D>().Value;
    character.MotionMode = MotionMode3D.Floating;
    run.Simulated.Head = new Posef { Position = new Vector3(0, 1.7f, 0), Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 4) };
    RunFrames(run.Application, StartingFrames);
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    var from = Placed(body).Position;
    RunFrames(run.Application, SteadyFrames);
    var went = Placed(body).Position - from;
    Check(went.Y > 0.3f && MathF.Abs(went.Y + went.Z) < 0.05f, $"a floating body goes where the head looks: {went}");
    run.Simulated.SetInput(LeftStick, default(Vector2));
    character = ref body.Get<CharacterBody3D>().Value;
    character.MotionMode = MotionMode3D.Grounded;
    RunFrames(run.Application, 60);

    origin.Get<XrLocomotion3D>().Value.Moving = XrMoving.None;
    run.Simulated.SetInput(LeftStick, new Vector2(0, 1));
    from = Placed(body).Position;
    var rigFrom = Placed(origin).Position;
    for (var frame = 0; frame < SteadyFrames; frame++)
    {
        body.Get<CharacterBody3D>().Value.Velocity = new Vector3(1, 0, 0);
        body.MoveAndSlide();
        RunFrames(run.Application, OneFrame);
    }
    went = Placed(body).Position - from;
    Check(went.X > 0.1f && MathF.Abs(went.Z) < 0.01f && Vector3.Distance(Placed(origin).Position - rigFrom, went) < 0.01f, $"a body the game moves carries the player, whatever the stick does: {went}");
}

// ---- TheAvatarIsWorn -----------------------------------------------------------------------------

BodyTests.Run(Check);

// A game's own avatar, read again while it is worn.
using (var run = WithHeadset("Animation", "Import", "XRBody"))
{
    const string Person = "res://person.gltf";
    File.WriteAllText(Path.Combine(folder, "person.gltf"), BodyTests.PersonFile());
    var resources = run.Application.Resources;
    var world = run.World;
    var origin = world.Spawn(new Transform3D(), new XrOrigin3D { Floor = XrFloor.Standing }, new XrBody3D { Avatar = resources.Load<Fluxion.Plugins.Import.ModelResource>(Person) });
    world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far)).SetParent(origin);
    run.Simulated.Head = Posef.Identity with { Position = new Vector3(0, 1.6f, 0) };
    // How high the head bone is over the hips as the avatar stands in the world.
    float Torso()
    {
        var avatar = world.EntityOf(origin.Get<XrBody3D>().Value.Worn);
        Check(avatar.IsAlive, "the game's avatar is worn");
        Check(EntitiesIn(Saved(run)) == 2, "and is no part of what is saved");
        var rig = resources.Get(avatar.Get<Avatar3D>().Value.Rig)!;
        var (head, hips) = (rig.PlaceOf(HumanBone.Head)!.Value, rig.PlaceOf(HumanBone.Hips)!.Value);
        var pose = world.Module<SkeletonPoses>().Of(avatar.FindPath(hips.Path).Id)!;
        Vector3 At(string bone) => BoneTransform.FromMatrix(pose.Globals[pose.Skeleton.Find(bone)]).Translation;
        return At(head.Bone).Y - At(hips.Bone).Y;
    }
    RunFrames(run.Application, FocusedFrames);
    foreach (var isReadAgain in new[] { false, true })
    {
        if (isReadAgain)
        {
            File.WriteAllText(Path.Combine(folder, "person.gltf"), BodyTests.PersonFile() + "\n");
            resources.Reload([Person]);
            resources.FinishAll();
        }
        run.Simulated.Head = Posef.Identity with { Position = new Vector3(0, 1.6f, 0) };
        RunFrames(run.Application, SteadyFrames);
        var stands = Torso();
        run.Simulated.Head = Posef.Identity with { Position = new Vector3(0, 1.1f, 0) };
        RunFrames(run.Application, SteadyFrames);
        Check(Torso() < stands - 0.01f && run.World.ModuleOrAdd<XrTracking3D>().HandsDrawn, $"it bends as the player crouches, read again {isReadAgain}: {stands} to {Torso()}");
    }
}

// The player's own avatar: any whole VRM will do, and none is in the repository.
if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is { Length: > 0 } avatarFile)
{
    var profile = Path.Combine(folder, "vr-player");
    XrBodyService.ProfileFolderForTests = profile;
    using var run = WithHeadset("Animation", "Import", "XRBody");
    run.Application.Plugins.Service<XrBodyService>().ChooseAvatar(avatarFile);
    var world = run.World;
    var origin = world.Spawn(Transform3D.At(1, 0, 2), new XrOrigin3D { Floor = XrFloor.Standing }, new XrBody3D());
    world.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(MathF.PI / 3, Near, Far)).SetParent(origin);
    var eyes = new Vector3(0, 1.7f, 0);
    run.Simulated.Head = Yawed(eyes, 0);
    var (left, right) = (Yawed(new Vector3(-0.2f, 1.2f, -0.35f), 0), Yawed(new Vector3(0.25f, 1.4f, -0.3f), 0));
    run.Simulated.SetHand(left: true, left, left);
    run.Simulated.SetHand(left: false, right, right);
    RunFrames(run.Application, StartingFrames);
    run.Application.Resources.FinishAll();
    for (var frame = 0; frame < 400 && !(origin.Get<XrBody3D>().Value.Worn is { IsNone: false } made && MeshesOf(world.EntityOf(made)).Any(mesh => mesh.Value.Visible && mesh.Value.RenderLayers == RenderLayers3D.OwnEyes)); frame++)
    {
        RunFrames(run.Application, OneFrame);
        Thread.Sleep(5);
    }
    RunFrames(run.Application, 90);
    var avatar = world.EntityOf(origin.Get<XrBody3D>().Value.Worn);
    Check(avatar.IsAlive, "the player wears the avatar they chose");
    var pose = world.Module<SkeletonPoses>().Of(avatar.Id)!;
    var rig = run.Application.Resources.Get(avatar.Get<Avatar3D>().Value.Rig)!;
    Vector3 BoneAt(HumanBone bone) => Placed(avatar).Apply(BoneTransform.FromMatrix(pose.Globals[pose.Skeleton.Find(rig.PlaceOf(bone)!.Value.Bone)]).Translation);
    var between = (BoneAt(HumanBone.LeftEye) + BoneAt(HumanBone.RightEye)) / 2;
    Check(Vector3.Distance(between, new Vector3(1, 1.7f, 2)) < 0.01f, $"its eyes are where the player's are: {between}");
    Check(MathF.Abs(Placed(avatar).Scale.Y * 1.0f - PlayerProfile.Read(profile).EyeHeight / 1.4927f) < 0.05f, $"it is as tall as the player: {Placed(avatar).Scale.Y}");
    foreach (var (bone, grip) in new[] { (HumanBone.LeftHand, left), (HumanBone.RightHand, right) })
        Check(Vector3.Distance(BoneAt(bone), grip.Position + new Vector3(1, 0, 2)) < 0.12f, $"its {bone} holds what the player holds: {BoneAt(bone)}");
    Check(BoneAt(HumanBone.LeftFoot).Y is > 0 and < 0.15f && BoneAt(HumanBone.RightFoot).Y is > 0 and < 0.15f, "it stands on the floor");
    Check(BoneAt(HumanBone.LeftHand).X < BoneAt(HumanBone.RightHand).X && BoneAt(HumanBone.LeftToes).Z < BoneAt(HumanBone.LeftFoot).Z, "and faces as the player does");
    var layers = MeshesOf(avatar).Select(mesh => mesh.Value.RenderLayers).ToList();
    Check(layers.Contains(RenderLayers3D.OwnEyes) && layers.Contains(RenderLayers3D.OthersEyes), $"the wearer sees it without its head: {string.Join(", ", layers)}");
    long allocated = 0;
    for (var frame = 0; frame < 2 * SteadyFrames; frame++)
    {
        if (frame == SteadyFrames) allocated = GC.GetAllocatedBytesForCurrentThread();
        world.Step();
    }
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0, $"wearing it takes no memory once it is on: {allocated} bytes");
    origin.Remove<XrBody3D>();
    RunFrames(run.Application, OneFrame);
    Check(!avatar.IsAlive, "and it is taken off again");
    XrBodyService.ProfileFolderForTests = null;
}

// ---- ALostSessionReturnsTheGameToTheMonitor ------------------------------------------------------

using (var run = WithHeadset())
{
    run.World.ModuleOrAdd<Scene3D>();
    CameraOf(run.World);
    run.Images.LiveWrappers = () => run.Service.Headset?.LiveWrappers ?? 0;
    RunFrames(run.Application, StartingFrames);
    run.Simulated.Show();
    run.Simulated.Focus();
    RunFrames(run.Application, Frames);
    Check(run.Service.Headset is { LiveWrappers: > 0 }, "the headset keeps its images wrapped while it is open");
    var renderer = run.Application.Plugins.Service<Graphics3D>().Renderer!;
    Check(renderer.SecondEye is not null, "the renderer draws the second eye while the headset is open");
    run.Simulated.Lose();
    RunFrames(run.Application, StartingFrames);
    Check(run.Service.Headset is null && run.Service.MonitorReason?.Contains("loss pending") == true, $"a lost session lets the headset go, saying so: {run.Service.MonitorReason}");
    Check(!run.Application.Graphics!.PacedElsewhere, "and gives the pace back to the game");
    Check(!renderer.Mirroring, "and the world back to the window");
    Check(renderer.SecondEye is null && renderer.MirrorPicture.IsNone, "and the renderer lets go of the second eye and the mirror's picture");
    Check(run.Simulated.LiveSessionCount == 0 && run.Simulated.LiveInstanceCount == 0, "and leaves no session or instance behind");
    Check(run.Images.MostWrappersAtDestroy == 0, $"its wrappers went before their swapchains: {run.Images.MostWrappersAtDestroy} were alive");
}

// ---- ALostInstanceSaysSo -------------------------------------------------------------------------

using (var run = WithHeadset())
{
    RunFrames(run.Application, StartingFrames);
    run.Simulated.LoseInstance();
    RunFrames(run.Application, StartingFrames);
    Check(run.Service.Headset is null && run.Service.MonitorReason?.Contains("instance") == true, $"a lost instance lets the headset go, saying so: {run.Service.MonitorReason}");
}

Console.WriteLine($"Fluxion.XRPlugin: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

/// <summary>A flat layer of one colour, or of nothing, that says what size it was drawn at.</summary>
internal sealed class Painted(Color4? color) : RenderLayer
{
    private readonly CommandList _commands = new();
    public uint Width, Height;

    public override int Order => RenderOrder.Interface;

    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        (Width, Height) = (target.Width, target.Height);
        _commands.Clear();
        _commands.BeginPass((color is { } all ? target with { Clear = all } : target).Pass());
        _commands.EndPass();
        graphics.Device.Submit(_commands);
    }
}

/// <summary>An application with the simulated runtime on its device, let go of in that order.</summary>
internal sealed class HeadsetRun(GameApplication application, SimulatedRuntime simulated, RhiSwapchainImages images) : IDisposable
{
    public GameApplication Application => application;
    public SimulatedRuntime Simulated => simulated;
    public RhiSwapchainImages Images => images;
    public XrService Service => application.Plugins.Service<XrService>();
    public GameWorld World => application.State!.World;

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
