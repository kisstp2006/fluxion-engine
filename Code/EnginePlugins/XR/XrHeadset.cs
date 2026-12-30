// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>
/// An OpenXR headset on the game's own graphics device: the instance, system, session, spaces and swapchains, each eye's
/// images wrapped for the renderer, the hands' actions, and the frame loop. <see cref="BeginFrame"/> takes the runtime's
/// events and begins a frame, reading the hands while the game has the focus and acquiring the eyes' images when the
/// headset shows the game; <see cref="EndFrame"/> hands them back and ends it; <see cref="Timing"/> says how the frames
/// came. The head, the hands and the eyes are read in the play space, which <see cref="UseFloor"/> and
/// <see cref="Recenter"/> place. The frame calls never throw for the runtime's answers: a loss shows as
/// <see cref="IsLost"/>.
/// </summary>
public sealed class XrHeadset : IDisposable
{
    public const int Left = 0, Right = 1, EyeCount = 2;

    /// <summary>How far above the floor a standing player's eyes are taken to be where the runtime has no stage, in
    /// metres: the play space is then the local one moved this far down.</summary>
    public const float GuessedEyeHeight = 1.6f;

    /// <summary>The least squared length of the head's facing along the floor that says which way it faces: below it the
    /// head looks less than a tenth of a degree from straight up or down.</summary>
    internal const float LeastLevelFacing = 1e-6f;

    private const double NanosecondsPerSecond = 1e9;

    /// <summary>The eyes' colour formats, best first: sRGB before UNORM.</summary>
    internal static readonly Format[] ColorFormats = [Format.Rgba8UnormSrgb, Format.Bgra8UnormSrgb, Format.Rgba8Unorm, Format.Bgra8Unorm];

    /// <summary>The only depth format handed to the runtime.</summary>
    internal const Format DepthFormat = Format.Depth32Float;

    private const string NoBinding = "headsets require Direct3D 11, Direct3D 12 or Vulkan";
    private const string VulkanRefused = "Vulkan in a headset needs a device made through the runtime; run with --backend d3d12";
    private const string InstanceGoing = "the runtime is going away (instance loss pending)";
    private const string InstanceLost = "the runtime lost the instance";
    private const string SessionGoing = "the runtime is losing the session (loss pending)";
    private const string SessionLost = "the runtime lost the session";
    private const string Exiting = "the runtime asked the game to leave the headset (exiting)";

    /// <summary>What the runtime must vouch for before the eyes, the head and the hands are read: their orientation and
    /// their position. A runtime keeps a position valid while it only infers it, so this misses frames only where the
    /// runtime says the pose must not be read.</summary>
    private const ViewStateFlags ViewsValid = ViewStateFlags.OrientationValid | ViewStateFlags.PositionValid;
    private const SpaceLocationFlags PlacedValid = SpaceLocationFlags.OrientationValid | SpaceLocationFlags.PositionValid;

    private readonly Device _device;
    private readonly XrInstance _instance;
    /// <summary>Each eye's colour swapchain, then each eye's depth one, which are null without depth.</summary>
    private readonly XrImages?[] _chains = new XrImages?[2 * EyeCount];
    private readonly View[] _views = new View[EyeCount];
    private readonly ProjectionView[] _projection = new ProjectionView[EyeCount];
    private readonly StereoEye3D[] _eyes = new StereoEye3D[EyeCount];
    /// <summary>Each eye's visibility mask as the runtime gave it last, and the part of the eye's picture its lens hides,
    /// read from it.</summary>
    private readonly VisibilityMask[] _masks = [new(), new()];
    private readonly HiddenArea3D[] _hidden = [new(), new()];
    private readonly CommandList _clear = new(capacity: 2 * EyeCount);
    private static readonly string[] OwnExtensions = [XrExtensions.Depth, XrExtensions.RefreshRate, XrExtensions.VisibilityMask, XrExtensions.TouchPlus, XrExtensions.HandTracking];
    private readonly XrSettings _settings;
    private readonly XrFrameRecord _record = new();
    private XrSession? _session;
    /// <summary>The play space, where the head, the hands and the eyes are read and the eyes are shown.</summary>
    private XrSpace? _play;
    private XrSpace? _view;
    private XrControllers? _controllers;
    /// <summary>The images of the screen the flat layers are shown on, once there is one, and whether one is drawn into this
    /// frame.</summary>
    private XrImages? _screen;
    private bool _screenDrawn;
    private XrFloor _floor = XrFloor.Seated;
    /// <summary>Where recentring put the play space's origin, in the space its floor is measured from.</summary>
    private Posef _centre = Posef.Identity;
    private EnvironmentBlendMode _blendMode;
    private FrameState _frame;
    private bool _frameBegun;
    private bool _disposed;

    private XrHeadset(Device device, XrInstance instance, XrSettings settings)
    {
        _settings = settings;
        _device = device;
        _instance = instance;
    }

    /// <summary>The state the runtime last told the session; <see cref="SessionState.Unknown"/> once disposed.</summary>
    public SessionState State => _disposed || _session is null ? SessionState.Unknown : _session.State;

    /// <summary>Whether the session runs: begun once the runtime readied it, and not yet ended. Only then are frames waited for,
    /// so only then does the headset set the pace.</summary>
    public bool IsRunning => !_disposed && _session is { IsRunning: true };

    /// <summary>The session or the instance was lost, or the runtime asked the game to stop: the headset is done with.</summary>
    public bool IsLost { get; private set; }

    /// <summary>Why the headset is done with, as first found; null while it is not.</summary>
    public string? LossReason { get; private set; }

    /// <summary>Between <see cref="BeginFrame"/> and <see cref="EndFrame"/>: the four images are acquired and waited for.</summary>
    public bool IsDrawing { get; private set; }

    /// <summary>Whether the eyes have depth images to hand to the runtime.</summary>
    public bool HasDepth { get; private set; }

    /// <summary>The format of the eyes' colour images.</summary>
    public Format EyeFormat { get; private set; }

    /// <summary>The floor the play space is on.</summary>
    public XrFloor Floor => _floor;

    /// <summary>The display's refresh rate now, in hertz; 0 where the runtime does not say.</summary>
    public float RefreshRate => _disposed || _session is null ? 0f : _session.RefreshRate;

    /// <summary>The refresh rates the display has, in hertz, for a game's own menu; none where the runtime does not say.</summary>
    public ReadOnlySpan<float> RefreshRates => _disposed || _session is null ? default : _session.RefreshRates;

    /// <summary>The head in the play space, at the predicted display time of the last frame that showed the game.</summary>
    public Posef Head { get; private set; } = Posef.Identity;

    /// <summary>How the frames came since the headset opened, with the GPU times <see cref="TimeFrame"/> took.</summary>
    public XrFrameTiming Timing => _record.Read(RefreshRate);

    /// <summary>Whether the runtime has a headset, looked for as it is opened.</summary>
    private bool _isThere;

    /// <summary>How many of the swapchains' images are wrapped as the device's textures.</summary>
    internal int LiveWrappers => _chains.Sum(chain => chain?.Wrapped ?? 0) + (_screen?.Wrapped ?? 0);

    /// <summary>One eye: its size from the opening on, what its lens hides from the session's start, and while
    /// <see cref="IsDrawing"/> its pose in the head's space, its lens and this frame's images.</summary>
    public ref readonly StereoEye3D Eye(int eye) => ref _eyes[eye];

    /// <summary>Raised as the runtime begins the session, before its first frame is waited for: the time to make ready
    /// what drawing the eyes needs, which no frame of the headset's then waits on.</summary>
    public event Action? Began;

    /// <summary>
    /// Opens the headset on <paramref name="graphics"/>'s device, or answers null and says why: a backend with no XR binding,
    /// a runtime that refuses, no headset, a headset on another card, no colour format the eyes can be drawn in. Nothing
    /// throws; whatever was made before the failure is let go of. <paramref name="isFault"/> is false when only no headset is
    /// connected. Without <paramref name="sameCard"/> the runtime's card is
    /// not compared with the device's, as for the simulated runtime, which names a card no machine has.
    /// </summary>
    public static XrHeadset? TryOpen(GraphicsDevice graphics, XrRuntime runtime, XrSettings settings, out string why, out bool isFault, bool sameCard = true)
    {
        isFault = true;
        var device = graphics.Device;
        if (device.Native is not { } native || BindingOf(device.Backend, native) is not { } binding)
        {
            why = NoBinding;
            return null;
        }
        XrHeadset? headset = null;
        try
        {
            var instance = XrInstance.Create(runtime, new InstanceOptions
            {
                RequiredExtensions = [binding.Extension],
                Extensions = [.. OwnExtensions.Union(settings.Controllers.Select(profile => profile.Needs).Where(needed => needed.Length > 0))],
            });
            headset = new XrHeadset(device, instance, settings);
            if (headset.Open(binding, native, sameCard) is not { } refused)
            {
                why = "";
                isFault = false;
                return headset;
            }
            why = refused;
            isFault = headset._isThere;
        }
        catch (Exception failure)
        {
            why = failure.Message;
        }
        headset?.Dispose();
        return null;
    }

    /// <summary>The first of <paramref name="wanted"/> whose number on <paramref name="device"/> is among
    /// <paramref name="offered"/>; null when none is.</summary>
    internal static Format? PickFormat(Device device, ReadOnlySpan<long> offered, ReadOnlySpan<Format> wanted)
    {
        foreach (var format in wanted)
            if (offered.Contains(device.NativeFormat(format)))
                return format;
        return null;
    }

    /// <summary>Whether the eyes and the head may be read this frame: the runtime vouches for their orientations and
    /// positions. A frame without draws nothing and shows no layer.</summary>
    internal static bool Tracked(ViewStateFlags views, SpaceLocationFlags head) => (views & ViewsValid) == ViewsValid && (head & PlacedValid) == PlacedValid;

    private static GraphicsBinding? BindingOf(Backend backend, NativeDevice native) => backend switch
    {
        Backend.D3D11 => GraphicsBinding.D3D11(native.Device),
        Backend.D3D12 => GraphicsBinding.D3D12(native.Device, native.Queue),
        Backend.Vulkan => GraphicsBinding.Vulkan(native.Instance, native.PhysicalDevice, native.Device, native.QueueFamily, native.QueueIndex),
        _ => null,
    };

    /// <summary>Everything after the instance, in the order the specification asks; null when it worked, else why not.</summary>
    private string? Open(GraphicsBinding binding, NativeDevice native, bool sameCard)
    {
        if (!_instance.TryGetSystem(FormFactor.HeadMountedDisplay, out var system, out var result))
            return $"the runtime has no headset ({result})";
        _isThere = true;
        var requirements = binding.Api switch
        {
            GraphicsApi.D3D11 => system.D3D11Requirements(),
            GraphicsApi.D3D12 => system.D3D12Requirements(),
            _ => system.VulkanRequirements(),
        };
        if (sameCard && binding.Api == GraphicsApi.Vulkan) return VulkanRefused;
        if (sameCard && requirements.AdapterLuid != native.AdapterLuid)
            return $"the headset is on the card with LUID {requirements.AdapterLuid:X} and the game draws on the one with LUID {native.AdapterLuid:X}";

        var session = _session = system.CreateSession(binding);
        if (PickFormat(_device, session.SwapchainFormats, ColorFormats) is not { } color)
            return $"the runtime offers no colour format the eyes can be drawn in, only {string.Join(", ", session.SwapchainFormats.ToArray())}";
        EyeFormat = color;
        HasDepth = _instance.Has(XrExtensions.Depth) && PickFormat(_device, session.SwapchainFormats, [DepthFormat]) is not null;

        for (var eye = 0; eye < EyeCount; eye++)
        {
            var view = system.Views[eye];
            _chains[eye] = new XrImages(_device, session, color, view.RecommendedWidth, view.RecommendedHeight);
            if (HasDepth) _chains[EyeCount + eye] = new XrImages(_device, session, DepthFormat, view.RecommendedWidth, view.RecommendedHeight);
            _projection[eye].Color = ColorOf(eye).Whole;
            _eyes[eye].Width = view.RecommendedWidth;
            _eyes[eye].Height = view.RecommendedHeight;
        }
        _play = session.CreateReferenceSpace(ReferenceSpaceType.Local, Posef.Identity);
        _view = session.CreateReferenceSpace(ReferenceSpaceType.View, Posef.Identity);
        _blendMode = system.BlendModes[0];
        _controllers = new XrControllers(_instance, session, _settings);
        return null;
    }

    private XrImages ColorOf(int eye) => _chains[eye]!;

    /// <summary>
    /// Takes the runtime's events and, while the session runs, waits for and begins the next frame, noting for
    /// <see cref="Timing"/> when it came and whether it is to draw. While the game has the
    /// focus it reads the hands. When the headset shows the game it locates the eyes and the head, acquires and waits for
    /// the four images and fills <see cref="Eye"/>, and <see cref="IsDrawing"/> turns true. A call the runtime refuses
    /// means no drawing this frame.
    /// </summary>
    public void BeginFrame()
    {
        IsDrawing = false;
        _controllers?.LetGo();
        if (IsLost || _session is not { } session) return;
        TakeEvents(session);
        if (_instance.IsLost) Lose(InstanceLost);
        else if (session.IsLost) Lose(SessionLost);
        if (IsLost || !session.IsRunning || session.WaitFrame(out _frame) < 0)
        {
            _record.Paused();
            return;
        }
        _record.Waited(System.Diagnostics.Stopwatch.GetTimestamp(), _frame.ShouldRender, DisplayPeriod(session));
        if (session.BeginFrame() < 0) return;
        _frameBegun = true;
        if (session.State == SessionState.Focused) _controllers!.Read(_play!, _frame.PredictedDisplayTime, Head);
        if (session.State is not (SessionState.Visible or SessionState.Focused) || !_frame.ShouldRender) return;

        var time = _frame.PredictedDisplayTime;
        if (session.LocateViews(time, _play!, _views, out var viewsFound) < 0 || _view!.Locate(_play!, time, out var head) < 0 ||
            !Tracked(viewsFound, head.Flags)) return;
        Head = head.Pose;
        for (var slot = 0; slot < _chains.Length; slot++)
            if (_chains[slot] is { } chain && !chain.Acquire())
            {
                // The images taken so far go back, so that the next frame finds them.
                for (var taken = 0; taken < slot; taken++) _chains[taken]?.Release();
                return;
            }

        PlaceEyes(Head);
        for (var eye = 0; eye < EyeCount; eye++)
        {
            _eyes[eye].Color = ColorOf(eye).Current;
            _eyes[eye].Depth = _chains[EyeCount + eye]?.Current ?? default;
        }
        IsDrawing = true;
    }

    /// <summary>The eyes where the views the runtime located put them about <paramref name="head"/>, seeing through their
    /// lenses.</summary>
    private void PlaceEyes(in Posef head)
    {
        var toHead = Quaternion.Inverse(head.Orientation);
        for (var eye = 0; eye < EyeCount; eye++)
        {
            ref var drawn = ref _eyes[eye];
            var (pose, fov) = (_views[eye].Pose, _views[eye].Fov);
            drawn.Position = Vector3.Transform(pose.Position - head.Position, toHead);
            drawn.Rotation = toHead * pose.Orientation;
            drawn.Lens = new FieldOfView3D(fov.AngleLeft, fov.AngleRight, fov.AngleUp, fov.AngleDown);
        }
    }

    /// <summary>
    /// Ends the frame <see cref="BeginFrame"/> began, and nothing when it began none. While drawing, the colour images are
    /// cleared black unless <paramref name="drawn"/>, the device's work is handed to the GPU once, the images go back to the
    /// runtime and the eyes are shown as a projection layer, with their depth when drawn, the camera's planes
    /// <paramref name="near"/> and <paramref name="far"/> metres away; a <paramref name="far"/> of 0 says there is none. The
    /// flat layers, where <see cref="BeginScreen"/> took an image for them, lie where <paramref name="screen"/> is: over the
    /// eyes, or, on a 2D game's big screen, under them, seen where the eyes are clear.
    /// </summary>
    internal void EndFrame(bool drawn, float near, float far, XrScreen? screen = null)
    {
        if (!_frameBegun || _session is not { } session) return;
        _frameBegun = false;
        session.Layers.Clear();
        if (IsDrawing)
        {
            IsDrawing = false;
            if (!drawn) ClearColor();
            _device.Flush();
            var released = true;
            foreach (var chain in _chains)
                if (chain is not null)
                    released &= chain.Release();
            var screenShown = _screenDrawn && _screen!.Release() && screen is not null;
            _screenDrawn = false;
            var under = screenShown && screen!.IsBig;
            if (under) AddScreen(session, screen!);
            if (released) AddProjection(session, drawn && HasDepth && far > 0, near, far, under ? CompositionLayerFlags.BlendTextureSourceAlpha : default);
            if (screenShown && !under) AddScreen(session, screen!);
        }
        session.EndFrame(_frame.PredictedDisplayTime, _blendMode);
        _record.Ended();
    }

    /// <summary>The image the flat layers' screen was last drawn into, for the tests.</summary>
    internal Texture ScreenImage => _screen?.Current ?? default;

    /// <summary>While <see cref="IsDrawing"/>, the image of <see cref="EyeFormat"/> to draw the flat layers' screen into,
    /// <paramref name="width"/> by <paramref name="height"/> pixels; none where the runtime refuses one.</summary>
    internal Texture BeginScreen(uint width, uint height)
    {
        if (!IsDrawing || _session is not { } session) return default;
        if (_screen?.Width != width || _screen.Height != height)
        {
            _screen?.Dispose();
            _screen = null;
            _screen = new XrImages(_device, session, EyeFormat, width, height);
        }
        _screenDrawn = _screen.Acquire();
        return _screenDrawn ? _screen.Current : default;
    }

    /// <summary>The display's period in seconds, from the session's refresh rate, or as the runtime predicted it for this
    /// frame where it says no rate.</summary>
    private double DisplayPeriod(XrSession session)
    {
        var rate = session.RefreshRate;
        return rate > 0 ? 1d / rate : _frame.PredictedDisplayPeriod / NanosecondsPerSecond;
    }

    /// <summary>Adds to <see cref="Timing"/> the GPU's time over the newest frame <paramref name="renderer"/> drew for the
    /// eyes that the GPU has finished, read without waiting: called once after each frame whose eyes were drawn.</summary>
    public void TimeFrame(SceneRenderer3D renderer)
    {
        if (renderer.TryReadStereoMilliseconds(out var frame, out _)) _record.FrameTook(frame);
    }

    /// <summary>What a hand's controller holds and where it is this frame; nothing unless the game has the focus.</summary>
    public XrHandInput Hand(XrHand hand) => _controllers is null ? default : _controllers[hand];

    /// <summary>A hand's joints in the play space this frame, by <see cref="HandJoint"/>; empty while the headset does not
    /// follow them.</summary>
    public ReadOnlySpan<HandJointPlace> Joints(XrHand hand) => _controllers is null ? default : _controllers.Joints(hand);

    /// <summary>The hands' controllers as one gamepad, connected while the session runs.</summary>
    internal PadReading AsPad() => _controllers?.AsPad(IsRunning) ?? default;

    /// <summary>Buzzes a hand for <paramref name="seconds"/> as hard as <paramref name="strength"/> says, from 0 to 1.</summary>
    public void Buzz(XrHand hand, float strength, float seconds)
    {
        if (IsRunning) _controllers?.Buzz(hand, strength, seconds);
    }

    /// <summary>Places the play space on <paramref name="floor"/>, forgetting any recentring, between frames. Seated, it is
    /// the local space, whose origin is where the head started; standing, the stage, whose origin is on the room's floor,
    /// where the runtime offers one, and otherwise the local space moved <see cref="GuessedEyeHeight"/> down.</summary>
    public void UseFloor(XrFloor floor)
    {
        if (floor == _floor || IsLost || _session is null) return;
        _floor = floor;
        _centre = Posef.Identity;
        PlaceThePlaySpace();
    }

    /// <summary>Remakes the play space, between frames, so that the point on its floor under the head is its origin and
    /// the way the head faces, turned level, is its -z; looking straight down or up, it faces where its top or its chin
    /// points. False, with nothing done, before the first frame and while the runtime cannot say where the head is.</summary>
    public bool Recenter()
    {
        var time = _frame.PredictedDisplayTime;
        if (IsLost || _session is null || time <= 0 || _view!.Locate(_play!, time, out var head) < 0 || (head.Flags & PlacedValid) != PlacedValid) return false;
        var level = new Posef { Position = head.Pose.Position with { Y = 0 }, Orientation = Turning.Level(head.Pose.Orientation) };
        _centre = Compose(_centre, level);
        PlaceThePlaySpace();
        return true;
    }

    /// <summary>The play space made again where <see cref="_floor"/> and <see cref="_centre"/> put it; one the runtime
    /// refuses leaves it where it was.</summary>
    private void PlaceThePlaySpace()
    {
        var standing = _floor == XrFloor.Standing;
        var stage = standing && _session!.ReferenceSpaces.Contains(ReferenceSpaceType.Stage);
        var floor = standing && !stage ? new Posef { Orientation = Quaternion.Identity, Position = new Vector3(0, -GuessedEyeHeight, 0) } : Posef.Identity;
        try
        {
            var placed = _session!.CreateReferenceSpace(stage ? ReferenceSpaceType.Stage : ReferenceSpaceType.Local, Compose(floor, _centre));
            _play!.Dispose();
            _play = placed;
        }
        catch (XrException refused)
        {
            Log.Warning($"The play space could not be moved: {refused.Message}");
        }
    }

    /// <summary><paramref name="inner"/>, a pose in the space <paramref name="outer"/> places, in the space outer is in.</summary>
    private static Posef Compose(in Posef outer, in Posef inner) => new()
    {
        Orientation = Quaternion.Normalize(outer.Orientation * inner.Orientation),
        Position = outer.Position + Vector3.Transform(inner.Position, outer.Orientation),
    };

    /// <summary>Lets go of the wrapped images, then the swapchains, the spaces, the session, the hands' actions and the
    /// instance. Disposing again does nothing.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsDrawing = false;
        _controllers?.LetGo();
        // Every wrapped image goes before the first swapchain does.
        XrImages?[] all = [.. _chains, _screen];
        foreach (var images in all) images?.Unwrap();
        foreach (var images in all) images?.Dispose();
        _controllers?.Dispose();
        _view?.Dispose();
        _play?.Dispose();
        _session?.Dispose();
        _controllers?.DisposeActions();
        _instance.Dispose();
    }

    /// <summary>Begins the session when the runtime is ready for it and ends it when told to stop; an exit, a loss or the
    /// instance's loss announced is the end of the headset.</summary>
    private void TakeEvents(XrSession session)
    {
        try
        {
            while (_instance.PollEvent(out var happened))
            {
                if (happened.Kind == XrEventKind.InstanceLossPending) Lose(InstanceGoing);
                if (happened.Kind == XrEventKind.VisibilityMaskChanged && happened.Session == session && happened.ViewConfiguration == ViewConfigurationType.PrimaryStereo)
                    ReadHiddenArea(session, happened.ViewIndex);
                if (happened.Kind != XrEventKind.SessionStateChanged || happened.Session != session) continue;
                switch (happened.State)
                {
                    case SessionState.Ready:
                        session.Begin();
                        AskForRefreshRate(_settings.RefreshRate);
                        ReadLenses(session, happened.Time);
                        for (var eye = 0; eye < EyeCount; eye++) ReadHiddenArea(session, eye);
                        Began?.Invoke();
                        break;
                    case SessionState.Stopping:
                        session.End();
                        break;
                    case SessionState.Exiting:
                        Lose(Exiting);
                        break;
                    case SessionState.LossPending:
                        Lose(SessionGoing);
                        break;
                }
            }
        }
        catch (XrException failure)
        {
            // The session was begun or ended just as the runtime lost it: it is done with all the same.
            Lose($"a call to the runtime failed: {failure.Message}");
        }
    }

    /// <summary>The eyes and their lenses where the runtime puts them at <paramref name="time"/>, into <see cref="Eye"/>
    /// before their first frame, so that what is drawn through them can be made ready; each frame puts them again.</summary>
    private void ReadLenses(XrSession session, long time)
    {
        if (time > 0 && session.LocateViews(time, _play!, _views, out var viewsFound) >= 0 && _view!.Locate(_play!, time, out var head) >= 0 &&
            Tracked(viewsFound, head.Flags))
            PlaceEyes(head.Pose);
    }

    /// <summary>What <paramref name="eye"/>'s lens hides, read again from the runtime into <see cref="Eye"/>: none where the
    /// runtime offers no visibility mask, and nothing where it has none for the eye or fails to give it.</summary>
    private void ReadHiddenArea(XrSession session, int eye)
    {
        if ((uint)eye >= EyeCount) return;
        if (!session.HasVisibilityMask)
        {
            _eyes[eye].Hidden = null;
            return;
        }
        var (mask, hidden) = (_masks[eye], _hidden[eye]);
        if (session.GetVisibilityMask(eye, VisibilityMaskType.HiddenTriangleMesh, mask) >= 0) hidden.Set(mask.Vertices, mask.Indices);
        else hidden.Clear();
        _eyes[eye].Hidden = hidden;
    }

    /// <summary>The headset done with, for <paramref name="why"/> unless it already was for another reason.</summary>
    private void Lose(string why)
    {
        LossReason ??= why;
        IsLost = true;
    }

    /// <summary>Asks for <paramref name="rate"/>, one of <see cref="RefreshRates"/>: whether the runtime took it. A rate it does not
    /// offer, or a refusal, leaves the display at the rate it has and the session as it is.</summary>
    public bool AskForRefreshRate(float rate)
    {
        if (!RefreshRates.Contains(rate)) return false;
        try
        {
            _session!.RequestRefreshRate(rate);
            return true;
        }
        catch (XrException refused)
        {
            Log.Warning($"The refresh rate could not be changed. The headset keeps the rate of its runtime: {refused.Message}");
            return false;
        }
    }

    private void ClearColor()
    {
        _clear.Clear();
        for (var eye = 0; eye < EyeCount; eye++)
        {
            _clear.BeginPass(PassDesc.To(ColorOf(eye).Current));
            _clear.EndPass();
        }
        _device.Submit(_clear);
    }

    private void AddScreen(XrSession session, XrScreen screen) =>
        session.Layers.AddQuad(_play!, _screen!.Whole, screen.Pose, screen.Size, flags: CompositionLayerFlags.BlendTextureSourceAlpha);

    private void AddProjection(XrSession session, bool withDepth, float near, float far, CompositionLayerFlags flags)
    {
        for (var eye = 0; eye < EyeCount; eye++)
        {
            ref var view = ref _projection[eye];
            view.Pose = _views[eye].Pose;
            view.Fov = _views[eye].Fov;
            view.Depth = withDepth ? _chains[EyeCount + eye]!.Whole : default;
            view.MaxDepth = 1f;
            // Depth is reversed, one at the near plane, so the runtime's near end of the range is the camera's far plane.
            view.NearZ = far;
            view.FarZ = near;
        }
        session.Layers.AddProjection(_play!, _projection, flags);
    }
}
