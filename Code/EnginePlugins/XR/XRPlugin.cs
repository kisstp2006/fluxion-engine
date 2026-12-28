// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>The game in an OpenXR headset. Turned on by <c>"XR"</c> in <c>plugins.enabled</c> or by
/// <c>--plugin XR</c>; <see cref="XrService"/> opens the headset and says why when the game stays on the monitor.</summary>
[Plugin("VR headset", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "The game in an OpenXR headset: a 3D world all round the player with its interface on a panel, a 2D game on a big screen, the camera and controllers following the head and hands, and the monitor mirroring it.")]
[DependsOn(typeof(Renderer3DPlugin))]
public sealed class XRPlugin : GamePlugin;

/// <summary>
/// The headset while the game runs: opened at the first frame on the game's own device, which lets the headset set the pace
/// while its session runs, and taken round each frame, begun as the frame starts and ended once the 3D renderer has drawn
/// the eyes. Both eyes are drawn with the quality and antialiasing the game set, as the monitor is, and a game that wants
/// a lighter picture for a headset may choose <see cref="QualityPreset3D.Vr"/>. As each frame starts, the play space is placed as the rig's origin asked,
/// and what the headset saw goes into the world's <see cref="XrTracking3D"/> for the rig to follow. With no runtime, no
/// headset or a session that ends, the game runs on the monitor and <see cref="MonitorReason"/> and the log say why. The
/// renderer is made ready for the eyes as the session begins, the frames are timed on the GPU as they go, and the log says
/// how they came when the headset closes. While the session runs the window only mirrors the left eye: it is black from
/// the session's beginning until the first eye is drawn, and stays black on a runtime that keeps the session from being
/// shown; a session begun again shows the last one's last eye until it draws its own. The game's flat layers are shown
/// on a screen in the headset, where the hands are its mouse, and in every game the hands are a gamepad.
/// </summary>
public sealed class XrService(GameApplication application, XrSettings settings) : GameService
{
    private const string NoGraphics = "the game has no graphics device";
    private const string NoRenderer = "the 3D renderer does not run on the game's graphics device";

    private readonly XrFlatLayers _flat = new(application, settings);
    private readonly XrVignette _vignette = new();
    /// <summary>The time whose fixed step runs at the headset's rate, and the step it gets back.</summary>
    private FrameTime? _paced;
    private float _ownFixedDelta;
    private bool _tried;
    /// <summary>Whether the game has a 3D world to draw this frame.</summary>
    private bool _surrounded;
    /// <summary>The 3D world's renderer, which draws the eyes while the headset is open; null with none.</summary>
    private SceneRenderer3D? _renderer;

    /// <summary>The runtime to open instead of the installed one: the simulated runtime, which names a card no machine has.</summary>
    internal static XrRuntime? RuntimeForTests { get; set; }

    /// <summary>The open headset; null while the game is on the monitor.</summary>
    public XrHeadset? Headset { get; private set; }

    /// <summary>Why the game is on the monitor; null while the headset shows it, and before the first frame.</summary>
    public string? MonitorReason { get; private set; }

    /// <summary>Buzzes a hand's controller for <paramref name="seconds"/> as hard as <paramref name="strength"/> says, from
    /// 0 to 1; nothing without a headset.</summary>
    public void Buzz(XrHand hand, float strength, float seconds) => Headset?.Buzz(hand, strength, seconds);

    /// <summary>The screen of a 2D game goes back in front of the player, and a 3D game's play space is centred on them.</summary>
    public void Recenter()
    {
        _flat.Screen.PlaceAgain();
        if (application.State?.World is { } world) world.ModuleOrAdd<XrTracking3D>().RecenterWanted = true;
    }

    /// <summary>Where the flat layers are shown, for the tests.</summary>
    internal XrFlatLayers Flat => _flat;

    protected override void Start()
    {
        XrComfort.Declare();
        application.FrameStarting += FrameStarting;
        application.FrameDrawn += FrameDrawn;
    }

    protected override void WorldMade(GameWorld world)
    {
        world.AddSystem(new DrawXrControllers(application.Resources));
        world.AddSystem(new DrawXrHands(application.Resources));
    }

    private void FrameStarting()
    {
        var tracking = application.State?.World.ModuleOrAdd<XrTracking3D>();
        if (!_tried)
        {
            _tried = true;
            Open();
        }
        else if (Headset is { } headset) TakeFrame(headset, tracking);
        if (tracking is not null) tracking.Settings = settings;
        tracking?.Fill(Headset);
        if (tracking is not null) tracking.PointingHand = _flat.Pointer.Hand;
        if (settings.ControllersAsGamepad) application.Input.Gamepads.ReadHeadset(Headset?.AsPad() ?? default);
    }

    private void TakeFrame(XrHeadset headset, XrTracking3D? tracking)
    {
        // The play space is placed as the origin asked, before this frame locates anything in it. A recentring waits
        // until the head can be found.
        if (tracking is not null)
        {
            headset.UseFloor(tracking.FloorWanted);
            if (tracking.RecenterWanted && headset.Recenter()) tracking.RecenterWanted = false;
        }
        headset.BeginFrame();
        if (headset.IsLost)
        {
            var why = headset.LossReason!;
            Close();
            OnMonitor(why, isFault: true);
            return;
        }
        // Frames are waited for only while the session runs: before the runtime readies it, and once it is stopped, the
        // game paces itself. The window mirrors the eyes while the session runs, so that the renderer stays at the eyes'
        // size, and draws the world itself before and once the session stops.
        application.Graphics!.PacedElsewhere = headset.IsRunning;
        _renderer!.Mirroring = headset.IsRunning;
        StepWith(headset.IsRunning ? headset.RefreshRate : 0);
        _surrounded = HasWorld3D();
        _flat.Begin(headset, _surrounded, (float)application.LastFrameSeconds);
    }

    /// <summary>Runs the world's fixed step <paramref name="rate"/> times a second; at its own rate again with nought.</summary>
    private void StepWith(float rate)
    {
        var time = settings.StepWithHeadset && rate > 0 ? application.State?.World.Time : null;
        if (time != _paced)
        {
            if (_paced is not null) _paced.FixedDelta = _ownFixedDelta;
            _paced = time;
            if (time is not null) _ownFixedDelta = time.FixedDelta;
        }
        if (time is not null) time.FixedDelta = 1 / rate;
    }

    private bool HasWorld3D() =>
        application.State is { } state && state.World.TryGetModule<Scene3D>(out var scene) && scene.TryFindCamera(out _, out _, out _);

    /// <summary>The renderer made ready for the eyes as the session begins, before its first frame, where there is a world
    /// for it to draw.</summary>
    private void Began()
    {
        if (HasWorld3D() && Headset is { } headset && _renderer is { } renderer && application.Graphics is { } graphics)
            renderer.PrepareEyes(graphics, headset.Eye(XrHeadset.Left), headset.Eye(XrHeadset.Right), headset.EyeFormat);
    }

    private void FrameDrawn()
    {
        if (Headset is not { } headset) return;
        float near = 0, far = 0;
        var world = false;
        if (headset.IsDrawing && _renderer is { } renderer && application.Graphics is { } graphics)
        {
            world = _surrounded && renderer.RenderEyes(graphics, headset.Eye(XrHeadset.Left), headset.Eye(XrHeadset.Right), out near, out far);
            if (world && application.State!.World.ModuleOrAdd<XrTracking3D>() is var tracking) _vignette.Draw(graphics, headset, tracking);
            if (!_surrounded) _flat.DrawRoom(headset, headset.Floor);
            _flat.DrawScreen(headset);
        }
        headset.EndFrame(world || !_surrounded, near, far, _flat.Screen);
        if (world) headset.TimeFrame(_renderer!);
    }

    private void Open()
    {
        // A program that only shows the game's worlds, as an editor, does not take the headset.
        if (application.IsGuest) return;
        if (application.Graphics is not { } graphics)
        {
            OnMonitor(NoGraphics, isFault: false);
            return;
        }
        if (application.Plugins.Service<Graphics3D>().Renderer is not { } renderer)
        {
            OnMonitor(NoRenderer, isFault: true);
            return;
        }
        var runtime = RuntimeForTests;
        if (runtime is null && !XrRuntime.TryLoad(out runtime, out var missing))
        {
            OnMonitor(missing, isFault: false);
            return;
        }
        Headset = XrHeadset.TryOpen(graphics, runtime, settings, out var why, out var isFault, sameCard: RuntimeForTests is null);
        if (Headset is null)
        {
            OnMonitor(why, isFault);
            return;
        }
        _renderer = renderer;
        Headset.Began += Began;
        MonitorReason = null;
        Log.Info("The game shows in the headset, which sets the pace while its session runs.");
    }

    /// <summary>Says why the game is on the monitor: as a warning when a headset should have shown it, and as a plain
    /// line when there is none to show it, which is how such a game is mostly built and tried.</summary>
    private void OnMonitor(string why, bool isFault)
    {
        MonitorReason = why;
        var said = $"The game runs on the monitor: {why}";
        if (isFault) Log.Warning(said);
        else Log.Info(said);
    }

    /// <summary>Says in the log how the headset's frames came, lets go of the headset, its images first, and of what the
    /// renderer made to draw for it, and gives the pace and the window's world back to the game.</summary>
    private void Close()
    {
        if (Headset is { } headset) Log.Info(headset.Timing.ToString());
        _flat.End();
        Headset?.Dispose();
        Headset = null;
        if (application.Graphics is { } graphics) graphics.PacedElsewhere = false;
        StepWith(0);
        if (_renderer is not null)
        {
            _renderer.Mirroring = false;
            _renderer.ReleaseEyes();
        }
        _renderer = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        application.FrameStarting -= FrameStarting;
        application.FrameDrawn -= FrameDrawn;
        Close();
        _flat.Dispose();
        _vignette.Dispose();
    }
}
