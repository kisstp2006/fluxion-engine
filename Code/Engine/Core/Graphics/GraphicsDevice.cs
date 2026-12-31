// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Platform;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;
using RhiBackend = Fluxion.Rhi.Backend;

namespace Fluxion.Core.Graphics;

/// <summary>What a layer draws into this frame: the window's surface or a texture, its size, and the colour to clear
/// it to when this layer is the frame's first.</summary>
public readonly record struct RenderTarget(Surface Surface, Texture Texture, uint Width, uint Height, Color4? Clear)
{
    /// <summary>A pass of one colour attachment to the target, cleared when the layer is the first.</summary>
    public PassDesc Pass()
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment
        {
            Surface = Surface, Texture = Texture, Load = Clear is null ? LoadOp.Keep : LoadOp.Clear, ClearColor = Clear ?? Color4.Black,
        };
        return pass;
    }
}

/// <summary>A part of every frame's picture, drawn in <see cref="Order"/>: the 2D world, debug drawing, the game's
/// interface, tool windows. A layer submits its own pass: the first of a frame clears the target, the rest draw over.</summary>
public abstract class RenderLayer
{
    /// <summary>Where it is drawn among the others, lower first.</summary>
    public virtual int Order => RenderOrder.World;

    /// <summary>Whether this layer draws to the frame target and consumes its clear.</summary>
    public virtual bool WritesTarget => true;

    /// <summary>Whether it draws the 3D world, which a headset shows all round the player; the others are flat, and it shows
    /// them on a screen (<see cref="GraphicsDevice.Flat"/>).</summary>
    public virtual bool Surrounds => false;

    /// <summary>Whether, this frame, it reads what the layers before it have drawn: asked before the first of them is
    /// drawn. The window's surface cannot be read, so such a frame is drawn into a texture and then put on the window;
    /// the target's <see cref="RenderTarget.Texture"/> is what is read.</summary>
    public virtual bool ReadsTarget => false;

    /// <summary>Whether it covers the whole window at the window's own pixels, however the game is fitted into it
    /// (<see cref="GraphicsDevice.Stretch"/>), as tools do: drawn after every layer that does not.</summary>
    public virtual bool CoversWindow => false;

    /// <summary>Whether it shows something now that changes while the game is held still, as the windows of a tool do: the frame is then
    /// drawn all the while.</summary>
    public virtual bool MovesOnItsOwn => false;

    public abstract void Render(GraphicsDevice graphics, in RenderTarget target);
}

/// <summary>A 3D world as its layer drew it this frame, for the layers over it to draw in it: the camera's
/// view-projection, without the jitter its frames are gathered with, and the world's depth at the target's size, which
/// is there only while <see cref="GraphicsDevice.WorldDepthWanted"/>. Its depth is reversed where
/// <paramref name="ReversedDepth"/>: one is the nearest.</summary>
public readonly record struct WorldView3D(System.Numerics.Matrix4x4 ViewProjection, Texture Depth, Format DepthFormat, bool ReversedDepth);

/// <summary>The orders the engine's own layers are drawn in.</summary>
public static class RenderOrder
{
    public const int World = 0;
    /// <summary>The 2D world, over a 3D one where a game has both, whichever of their plugins it names first.</summary>
    public const int World2D = 50;
    public const int Debug = 100;
    public const int Interface = 200;
    public const int Tools = 300;
    /// <summary>The engine's own: the errors, over everything.</summary>
    public const int Diagnostics = 400;
}

/// <summary>The GPU the game draws with, through the RHI: a window's surface, or a texture of its own when there is
/// none or when the frames are captured. Each frame it draws its layers in order and presents the picture.</summary>
public sealed class GraphicsDevice : IDisposable
{
    /// <summary>The format every layer's pipelines draw in.</summary>
    public const Format ColorFormat = Format.Rgba8Unorm;

    /// <summary>Whether a frame waits for the screen before it is shown: off draws as fast as the game can, and may
    /// tear.</summary>
    public static readonly BoolCVar VerticalSync = new("renderer.vsync", true, "Wait for the screen between frames.", CVarFlags.Save);
    private const int BytesPerPixel = 4;
    private const string CopyShader = "Fluxion.Core.copy-picture.fxs";
    /// <summary>One triangle that covers a whole target.</summary>
    private const uint CoveringVertices = 3;

    private readonly List<RenderLayer> _layers = [];
    private readonly CommandList _clearOnly = new(capacity: 4);
    private readonly GlContext? _glContext;
    private Surface _surface;
    private Texture _offscreen;
    /// <summary>The size the surface or the texture in its place has, which may be another than the game's while that is shown elsewhere.</summary>
    private (uint Width, uint Height) _madeAt;
    private IFrameTaker? _taker;
    /// <summary>What this frame is drawn into, where <see cref="_taker"/> shows it.</summary>
    private Texture _taken;
    /// <summary>What the game is drawn into in the window's place, while a layer reads it or it is stretched; none
    /// otherwise.</summary>
    private Texture _picture;
    private uint _pictureWidth, _pictureHeight;
    private PlacedPicture? _placed;
    private readonly CommandList _copying = new(capacity: 8);
    private Pipeline _copyPipeline;
    private Sampler _copySampler;
    private bool _sorted = true;

    private GraphicsDevice(Device device, uint width, uint height, GlContext? glContext = null)
    {
        Device = device;
        _glContext = glContext;
        _windowWidth = Math.Max(width, 1);
        _windowHeight = Math.Max(height, 1);
        _madeAt = (_windowWidth, _windowHeight);
        Fit();
        _syncChanged = _ => ApplyPresentMode();
        VerticalSync.Changed += _syncChanged;
    }

    private readonly Action<CVar> _syncChanged;

    /// <summary>Whether something other than the screen sets the pace, as a headset does: the picture is then shown
    /// without waiting for the screen and the game does not pace itself, while the saved <c>renderer.vsync</c> is left as
    /// it is for when the pace comes back.</summary>
    public bool PacedElsewhere
    {
        get => _pacedElsewhere;
        set
        {
            if (_pacedElsewhere == value) return;
            _pacedElsewhere = value;
            ApplyPresentMode();
        }
    }

    private bool _pacedElsewhere;

    /// <summary>How frames wait for the screen while <see cref="VerticalSync"/> is on: at every refresh by default.</summary>
    public PresentMode WaitingMode
    {
        get => _waitingMode;
        set
        {
            if (_waitingMode == value) return;
            _waitingMode = value;
            ApplyPresentMode();
        }
    }

    private PresentMode _waitingMode = PresentMode.Enabled;

    private PresentMode PresentModeNow => !PacedElsewhere && VerticalSync.Value ? WaitingMode : PresentMode.Disabled;
    /// <summary>Whether each frame waits until the one before is shown.</summary>
    public bool WaitsForScreen => PresentModeNow is PresentMode.Enabled or PresentMode.Adaptive;

    private void ApplyPresentMode()
    {
        if (_surface.IsNone) return;
        Device.SetPresentMode(_surface, PresentModeNow);
        _glContext?.SetVerticalSync(WaitsForScreen);
    }

    public Device Device { get; }
    /// <summary>The size the game is laid out and drawn at: the <see cref="Area"/>'s.</summary>
    public uint Width => Area.Width;
    public uint Height => Area.Height;
    /// <summary>All that is shown, any bars beside the game too: the window's size, or the <see cref="Flat"/> picture's.</summary>
    public uint WholeWidth => Flat?.Width ?? _windowWidth;
    public uint WholeHeight => Flat?.Height ?? _windowHeight;

    /// <summary>How the game is fitted into the window; as large as the window until one is set.</summary>
    public DisplayStretch Stretch
    {
        get => _stretch;
        set
        {
            _stretch = value;
            Fit();
        }
    }

    private DisplayStretch _stretch = new();

    /// <summary>Where the game is in the window, and the size it is drawn at.</summary>
    public GameArea Area { get; private set; }

    private void Fit() => Area = _stretch.AreaIn(WholeWidth, WholeHeight);

    private uint _windowWidth, _windowHeight;
    /// <summary>The flat layers' own picture while a headset shows them; null while they are drawn into the window.</summary>
    public FlatPicture? Flat { get; private set; }
    public Color4 ClearColor { get; set; } = Color4.Black;
    /// <summary>What the bars are beside a game of another shape than the window.</summary>
    public Color4 BarColor { get; set; } = Color4.Black;
    /// <summary>Frames drawn into a texture of the device's own, which <see cref="ReadPixels"/> reads, instead of the
    /// window.</summary>
    public bool Capturing => _surface.IsNone;
    public IReadOnlyList<RenderLayer> Layers => _layers;

    /// <summary>Whether a layer shows something that changes while the game is held still.</summary>
    internal bool MovesOnItsOwn
    {
        get
        {
            foreach (var layer in _layers)
                if (layer.MovesOnItsOwn) return true;
            return false;
        }
    }

    /// <summary>The pictures views draw, by the entity that draws each.</summary>
    public ViewPictures Views { get; } = new();
    /// <summary>The 3D world as its layer drew it this frame, for the layers over it; none until one draws, each frame.</summary>
    public WorldView3D? World3D { get; set; }
    /// <summary>Whether a layer over the world wants to be hidden by it: the 3D layer then keeps its depth at the target's
    /// size in <see cref="World3D"/>.</summary>
    public bool WorldDepthWanted { get; set; }

    /// <summary>A device drawing into <paramref name="nativeWindow"/>, <paramref name="width"/> by
    /// <paramref name="height"/> pixels; with <paramref name="capture"/> it draws into a texture instead, for a picture
    /// to save. It draws on <paramref name="adapter"/> where there are two, or on the <paramref name="card"/> of this LUID.</summary>
    public static GraphicsDevice ForWindow(nint nativeWindow, uint width, uint height, RhiBackend backend = RhiBackend.Auto, bool capture = false,
                                           Adapter adapter = Adapter.HighPerformance, ulong card = 0) =>
        ForWindow(OpenDevice(backend, adapter, card), nativeWindow, width, height, capture);

    /// <summary>What <see cref="ForWindow(Device, nint, uint, uint, bool)"/> draws with. It takes a second, and any thread may do it while that of
    /// the window does something else.</summary>
    public static Device OpenDevice(RhiBackend backend = RhiBackend.Auto, Adapter adapter = Adapter.HighPerformance, ulong card = 0) =>
        Device.Open(new DeviceDesc { Backend = backend, Adapter = adapter, AdapterLuid = card, ShaderCache = ShaderCache.Hooks, Debug = IsWatched }, SaysSlowCard);

    /// <summary>A graphics card that does not answer for long, or stopped, is said in the log at once: the program itself may hear of it only later, or never.</summary>
    private static void SaysSlowCard(string said) => Log.Warning($"Graphics card: {said}");

    /// <summary>With <c>FLUXION_WATCH_GPU=1</c> in its surroundings a program's device is watched: the API's own checks are on where they are installed, and
    /// should the card stop, the error says what it was drawing and whose memory it reached for. All drawing is slower for it.</summary>
    private static bool IsWatched { get; } = Environment.GetEnvironmentVariable("FLUXION_WATCH_GPU") is { Length: > 0 } said && said != "0";

    /// <summary>One drawing with a device that is open already, which is its own from now on.</summary>
    public static GraphicsDevice ForWindow(Device device, nint nativeWindow, uint width, uint height, bool capture = false)
    {
        var graphics = new GraphicsDevice(device, width, height);
        try
        {
            if (capture) graphics.MakeOffscreen();
            else graphics._surface = device.CreateSurface(new SurfaceDesc
            {
                NativeWindow = nativeWindow, Width = graphics._windowWidth, Height = graphics._windowHeight, PresentMode = graphics.PresentModeNow,
            });
        }
        catch
        {
            device.Dispose();
            throw;
        }
        return graphics;
    }

    /// <summary>A device drawing into <paramref name="window"/> through the OpenGL or OpenGL ES context the window was
    /// made with (<see cref="GlContext.ConfigFor"/>), as <paramref name="backend"/> says. Neither has compute or
    /// indirect draws: the 2D layers, the interface and debug drawing run on them, the 3D renderer says it cannot.</summary>
    public static GraphicsDevice ForGlWindow(Window window, uint width, uint height, RhiBackend backend, bool capture = false) =>
        OpenGl(GlContext.Of(window), backend, width, height, capture);

    private static GraphicsDevice OpenGl(GlContext context, RhiBackend backend, uint width, uint height, bool capture)
    {
        if (!GlContext.IsGlBackend(backend)) throw new ArgumentException($"{backend} does not draw through an OpenGL context", nameof(backend));
        Device? device = null;
        try
        {
            device = Device.Open(new DeviceDesc { Backend = backend, GlHooks = context.Pointer, ShaderCache = ShaderCache.Hooks }, SaysSlowCard);
            var graphics = new GraphicsDevice(device, width, height, context);
            if (capture) graphics.MakeOffscreen();
            else
            {
                // The device's own surface is the context's default framebuffer, which the window swaps.
                graphics._surface = device.CreateSurface(new SurfaceDesc { Width = graphics._windowWidth, Height = graphics._windowHeight, PresentMode = graphics.PresentModeNow });
                context.SetVerticalSync(graphics.WaitsForScreen);
            }
            return graphics;
        }
        catch
        {
            device?.Dispose();
            context.Dispose();
            throw;
        }
    }

    /// <summary>A device with no window, drawing into a texture: on the CPU when <paramref name="software"/>, the same
    /// picture on any machine; else on <paramref name="adapter"/> where there are two.</summary>
    public static GraphicsDevice Offscreen(uint width, uint height, bool software = true, RhiBackend backend = RhiBackend.D3D11,
                                           Adapter adapter = Adapter.HighPerformance)
    {
        if (GlContext.IsGlBackend(backend)) return OpenGl(GlContext.Hidden(backend, width, height), backend, width, height, capture: true);
        return ForWindow(Device.Open(new DeviceDesc { Backend = backend, Software = software, Adapter = adapter, ShaderCache = ShaderCache.Hooks, Debug = IsWatched }, SaysSlowCard), 0, width, height, capture: true);
    }

    /// <summary>One that draws with the GPU of <paramref name="host"/> beside it, with layers and pictures of its own and without
    /// a place in the host's frame: for a game that is a guest in another program's window. The host outlives it.</summary>
    public static GraphicsDevice Beside(GraphicsDevice host, uint width, uint height)
    {
        var graphics = new GraphicsDevice(host.Device, width, height) { _isGuest = true };
        graphics.MakeOffscreen();
        return graphics;
    }

    /// <summary>Whether the GPU belongs to another one of these.</summary>
    private bool _isGuest;

    private void MakeOffscreen()
    {
        if (!_offscreen.IsNone) Device.Destroy(_offscreen);
        _offscreen = CreatePicture(_windowWidth, _windowHeight, "frame");
    }

    /// <summary>A texture of <see cref="ColorFormat"/> to draw a picture into and show elsewhere, in a tool's window for one; whoever
    /// asks for it destroys it.</summary>
    public Texture CreatePicture(uint width, uint height, string label) => Device.CreateTexture(new TextureDesc
    {
        Dimension = Dimension.D2, Width = width, Height = height, Format = ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    }, label: label);

    /// <summary>The game's own picture, of the size it is drawn at.</summary>
    private void NeedPicture()
    {
        if (!_picture.IsNone && (_pictureWidth, _pictureHeight) == (Area.Width, Area.Height)) return;
        ForgetPicture();
        (_pictureWidth, _pictureHeight) = (Area.Width, Area.Height);
        _picture = CreatePicture(_pictureWidth, _pictureHeight, "game");
    }

    private void ForgetPicture()
    {
        if (_picture.IsNone) return;
        Device.Destroy(_picture);
        _picture = default;
    }

    public void AddLayer(RenderLayer layer)
    {
        if (!_layers.Contains(layer)) _layers.Add(layer);
        _sorted = false;
    }

    public bool RemoveLayer(RenderLayer layer) => _layers.Remove(layer);

    /// <summary>The window's new size in pixels.</summary>
    public void Resize(uint width, uint height)
    {
        if (width == 0 || height == 0 || (width == _windowWidth && height == _windowHeight)) return;
        (_windowWidth, _windowHeight) = (width, height);
        Fit();
        if (_taker is null) FitSurface();
    }

    private void FitSurface()
    {
        if (_madeAt == (_windowWidth, _windowHeight)) return;
        _madeAt = (_windowWidth, _windowHeight);
        if (_surface.IsNone) MakeOffscreen();
        else Device.Resize(_surface, _windowWidth, _windowHeight);
    }

    /// <summary>Has the frames go to <paramref name="taker"/> instead of the window from the next one on; null shows them in the window again. Their size
    /// is still that of <see cref="Resize"/>.</summary>
    public void ShowInto(IFrameTaker? taker)
    {
        (_taker, _taken) = (taker, default);
        if (taker is null) FitSurface();
    }

    /// <summary>From the next frame on, the flat layers are drawn into a picture of their own, <paramref name="width"/> by
    /// <paramref name="height"/> pixels, which the window shows too. The game lays itself out for that size.</summary>
    public FlatPicture DrawFlatApart(uint width, uint height)
    {
        if (Flat is { } made && made.Width == width && made.Height == height) return made;
        DrawFlatInWindow();
        Flat = new FlatPicture(this, width, height);
        Fit();
        return Flat;
    }

    /// <summary>The flat layers go back into the window.</summary>
    public void DrawFlatInWindow()
    {
        Flat?.Dispose();
        Flat = null;
        Fit();
    }

    /// <summary>A point of the window, in its pixels, on the whole of what is shown there: the <see cref="Flat"/> picture's
    /// pixels while there is one. <see cref="Area"/> says where in that the game is.</summary>
    public Vector2 FromWindow(Vector2 point)
    {
        if (Flat is not { } flat || flat.PlaceIn(_windowWidth, _windowHeight) is not { Width: > 0 } place) return point;
        return (point - new Vector2(place.X, place.Y)) * (flat.Width / place.Width);
    }

    /// <summary>The window, or what is drawn into instead of one.</summary>
    private RenderTarget WindowTarget(Color4? clear) => _taker is null
        ? new(_surface, _offscreen, _windowWidth, _windowHeight, clear)
        : new(default, _taken, _windowWidth, _windowHeight, clear);

    /// <summary>Whether there is something to draw this frame into that is shown.</summary>
    private bool HasTarget()
    {
        if (_taker is not { } taker) return true;
        var began = Stopwatch.GetTimestamp();
        _taken = taker.Next();
        SecondsToShow = Stopwatch.GetElapsedTime(began).TotalSeconds;
        return !_taken.IsNone;
    }

    /// <summary>Shows what was drawn: on the screen, or wherever else it is taken to.</summary>
    private void Show()
    {
        var began = Stopwatch.GetTimestamp();
        using (FrameParts.Of("the picture shown"))
            if (_taker is { } taker) taker.Take(WaitsForScreen);
            else if (!_surface.IsNone) Device.Present(_surface);
        SecondsToShow += Stopwatch.GetElapsedTime(began).TotalSeconds;
    }

    /// <summary>The frame: each layer in order, the first clearing the target, then the picture shown. A window that is not
    /// <paramref name="windowShown"/> gets nothing, and the flat layers are drawn only into their own picture.</summary>
    public void DrawFrame(bool windowShown = true)
    {
        if (!_sorted)
        {
            // Stable, so layers of one order keep the order they were added in.
            var ordered = _layers.Select((layer, index) => (layer, index)).OrderBy(entry => entry.layer.CoversWindow).ThenBy(entry => entry.layer.Order).ThenBy(entry => entry.index).Select(entry => entry.layer).ToList();
            _layers.Clear();
            _layers.AddRange(ordered);
            _sorted = true;
        }
        World3D = null;
        SecondsToShow = 0;
        windowShown = windowShown && HasTarget();
        if (!windowShown && Flat is null) return;
        var window = WindowTarget(ClearColor);
        var whole = Flat is { } apart ? new RenderTarget(default, apart.Texture, apart.Width, apart.Height, apart.ClearColor(ClearColor)) : window;
        // Flat layers with a picture of their own, and a capture, are drawn into a texture already.
        var readFromWindow = Flat is null && whole.Texture.IsNone && _layers.Exists(static layer => layer.ReadsTarget);
        if (readFromWindow || !Area.Fills(whole.Width, whole.Height)) NeedPicture();
        else ForgetPicture();
        var inPicture = !_picture.IsNone;
        var flat = inPicture ? new RenderTarget(default, _picture, Area.Width, Area.Height, whole.Clear) : whole;
        foreach (var layer in _layers)
        {
            if (inPicture && layer.CoversWindow)
            {
                ShowPicture(flat, whole);
                (flat, inPicture) = (whole with { Clear = null }, false);
            }
            // Without a picture of their own, the flat layers and the world share the window and its one clear.
            var surrounds = layer.Surrounds && Flat is not null;
            if (surrounds && !windowShown) continue;
            ref var target = ref surrounds ? ref window : ref flat;
            using (FrameParts.Of(layer)) layer.Render(this, target);
            if (layer.WritesTarget) target = target with { Clear = null };
        }
        if (inPicture) ShowPicture(flat, whole);
        else ClearIfUntouched(flat);
        if (!windowShown) return;
        if (Flat is not null)
        {
            ClearIfUntouched(window);
            Flat.Show(window);
        }
        Show();
    }

    /// <summary>How long the last <see cref="DrawFrame"/> took to hand its picture to the screen, or to who else shows it: it waits there for the card and the screen.</summary>
    public double SecondsToShow { get; private set; }

    /// <summary>The game's picture put where it is shown, with bars round it: in their colour, or nothing where the 3D world is behind.</summary>
    private void ShowPicture(in RenderTarget game, in RenderTarget whole)
    {
        ClearIfUntouched(game);
        if (Area.Fills(whole.Width, whole.Height))
        {
            CopyPicture(_picture, whole);
            return;
        }
        _placed ??= new PlacedPicture(this);
        _placed.Draw(_picture, Area.Width, Area.Height, whole, Area.Shown, Flat is { Opaque: false } ? default : BarColor);
    }

    /// <summary>Copies <paramref name="picture"/> over the whole of <paramref name="into"/>, which is of its size.</summary>
    public void CopyPicture(Texture picture, in RenderTarget into)
    {
        if (_copyPipeline.IsNone)
        {
            _copyPipeline = CreatePicturePipeline(typeof(GraphicsDevice).Assembly, CopyShader, ColorFormat);
            _copySampler = Device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest });
        }
        var pass = into.Pass();
        pass.Colors[0].Load = LoadOp.DontCare;
        _copying.Clear();
        _copying.BeginPass(pass);
        _copying.SetViewport(new Viewport(0, 0, into.Width, into.Height));
        _copying.SetPipeline(_copyPipeline);
        _copying.SetTexture(0, picture, _copySampler);
        _copying.Draw(CoveringVertices);
        _copying.EndPass();
        Device.Submit(_copying);
    }

    /// <summary>Clears a target no layer drew into.</summary>
    private void ClearIfUntouched(in RenderTarget target)
    {
        if (target.Clear is null) return;
        _clearOnly.Clear();
        _clearOnly.BeginPass(target.Pass());
        _clearOnly.EndPass();
        Device.Submit(_clearOnly);
    }

    /// <summary>A frame of <paramref name="layer"/> alone on black: what the engine shows when the game's own layers
    /// can no longer draw.</summary>
    public void DrawOnly(RenderLayer layer)
    {
        World3D = null;
        if (!HasTarget()) return;
        layer.Render(this, WindowTarget(Color4.Black));
        Show();
    }

    /// <summary>What a window about to be shown has until the game's first frame, as the system would show it white: a
    /// colour, and a picture in the middle of it, made smaller where it does not fit.</summary>
    internal void DrawSplash(Color4 color, Fluxion.Image.DecodedImage? picture)
    {
        if (picture is null) ClearIfUntouched(WindowTarget(color));
        else
        {
            var (width, height) = ((uint)picture.Width, (uint)picture.Height);
            var texture = Device.CreateTexture(new TextureDesc { Dimension = Dimension.D2, Width = width, Height = height, Format = ColorFormat, Usage = Usage.Sampled },
                picture.Pixels, label: "splash");
            using (var placed = new PlacedPicture(this, BlendState.Alpha))
            {
                var scale = Math.Min(1, Math.Min((float)_windowWidth / width, (float)_windowHeight / height));
                var size = new Vector2(width, height) * scale;
                var corner = Vector2.Round((new Vector2(_windowWidth, _windowHeight) - size) / 2);
                placed.Draw(texture, width, height, WindowTarget(null), new Viewport(corner.X, corner.Y, size.X, size.Y), color);
            }
            Device.Destroy(texture);
        }
        if (!_surface.IsNone) Device.Present(_surface);
    }

    /// <summary>The last frame's pixels, RGBA, top row first; only while <see cref="Capturing"/>.</summary>
    public byte[] ReadPixels()
    {
        var pixels = new byte[(int)(_madeAt.Width * _madeAt.Height * BytesPerPixel)];
        ReadPixels(pixels);
        return pixels;
    }

    /// <summary>The same into memory that is there, four bytes for each pixel: for who reads every frame.</summary>
    public void ReadPixels(Span<byte> into)
    {
        if (_offscreen.IsNone) throw new InvalidOperationException("only a device drawing into a texture of its own can read its frame");
        Device.ReadTexture(_offscreen, into);
    }

    /// <summary>Writes the last frame as a PNG.</summary>
    public void SaveCapture(string path)
    {
        var png = Fluxion.Image.Image.EncodePng(ReadPixels(), (int)_madeAt.Width, (int)_madeAt.Height);
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder) Directory.CreateDirectory(folder);
        File.WriteAllBytes(path, png);
    }

    private const string IncludeMark = "#include \"";

    /// <summary>The text of a shader file built into <paramref name="assembly"/>, with the files it includes, which are
    /// built in under names that start alike.</summary>
    public static string ReadShader(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"no {resource} in {assembly.GetName().Name}");
        using var reader = new StreamReader(stream);
        var text = new System.Text.StringBuilder();
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith(IncludeMark, StringComparison.Ordinal))
            {
                text.AppendLine(line);
                continue;
            }
            var folder = resource[..(resource.LastIndexOf('.', resource.LastIndexOf('.') - 1) + 1)];
            text.Append(ReadShader(assembly, folder + line[IncludeMark.Length..line.LastIndexOf('"')]));
        }
        return text.ToString();
    }

    /// <summary>A pipeline that covers a picture of <paramref name="format"/> with one triangle, coloured by the shader
    /// built into <paramref name="assembly"/> as <paramref name="resource"/>.</summary>
    public Pipeline CreatePicturePipeline(Assembly assembly, string resource, Format format, BlendState blend = default)
    {
        var (shader, module) = CreateShader(ReadShader(assembly, resource), resource);
        var pipeline = Device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Cull = Cull.None, Blend = blend, ColorFormats = [format], Label = resource,
            UniformBlocks = [.. module.Blocks.Select(block => block.Name)], Textures = [.. module.Textures.Select(texture => texture.Name)],
        });
        // An OpenGL pipeline draws with its shader's own program: there the shader is left to the device to let go.
        if (!GlContext.IsGlBackend(Device.Backend)) Device.Destroy(shader);
        return pipeline;
    }

    /// <summary>A shader of the engine's language (<c>.fxs</c>), compiled for this device's backend.</summary>
    public (Fluxion.Rhi.Shader Shader, CompiledShader Module) CreateShader(string source, string label)
    {
        var compiled = Compile(source, label);
        return (CreateShader(compiled, label), compiled);
    }

    private CompiledShader Compile(string source, string label)
    {
        var compiled = Fluxion.ShaderCompiler.ShaderCompiler.Compile(source, new ShaderOptions { Targets = TargetsOf(Device.Backend) });
        return compiled.Ok ? compiled : throw new ShaderException(compiled.Status, $"{label}:\n{compiled.Log}");
    }

    /// <summary>Compiles a shader before it is made, for the driver too where that has a compiler of its own, and keeps what comes of it where the device looks
    /// for it. Unlike the rest it may be called on any thread: no frame waits for a compiler then.</summary>
    public CompiledShader CompileAhead(string source, string label, HlslOptimization optimization = HlslOptimization.Full)
    {
        var compiled = Compile(source, label);
        if (compiled[ShaderTarget.Hlsl50] is { VertexText: { } vertex, FragmentText: { } fragment })
        {
            Device.PrecompileHlsl(HlslTarget.Vertex, vertex, optimization);
            Device.PrecompileHlsl(HlslTarget.Fragment, fragment, optimization);
        }
        return compiled;
    }

    /// <summary>A shader of what was compiled for this device's backend.</summary>
    /// <param name="optimization">As it was compiled ahead with.</param>
    public Fluxion.Rhi.Shader CreateShader(CompiledShader compiled, string label, HlslOptimization optimization = HlslOptimization.Full)
    {
        ShaderOutput glsl = compiled[ShaderTarget.Glsl330], es = compiled[ShaderTarget.GlslEs300], hlsl = compiled[ShaderTarget.Hlsl50], spirv = compiled[ShaderTarget.SpirvVulkan];
        return Device.CreateShader(new ShaderSources
        {
            GlslVertex = glsl.VertexText, GlslFragment = glsl.FragmentText,
            GlslEsVertex = es.VertexText, GlslEsFragment = es.FragmentText,
            HlslVertex = hlsl.VertexText, HlslFragment = hlsl.FragmentText,
            SpirvVertex = spirv.VertexWords, SpirvFragment = spirv.FragmentWords,
            Label = label, HlslOptimization = optimization,
        });
    }

    private static ShaderTargets TargetsOf(RhiBackend backend) => backend switch
    {
        RhiBackend.Gl => ShaderTargets.Glsl330,
        RhiBackend.Gles or RhiBackend.WebGl => ShaderTargets.GlslEs300,
        RhiBackend.D3D11 or RhiBackend.D3D12 => ShaderTargets.Hlsl50,
        RhiBackend.Vulkan => ShaderTargets.SpirvVulkan,
        _ => ShaderTargets.All,
    };

    public void Dispose()
    {
        VerticalSync.Changed -= _syncChanged;
        foreach (var layer in _layers.OfType<IDisposable>().ToList()) layer.Dispose();
        _layers.Clear();
        Flat?.Dispose();
        ForgetPicture();
        _placed?.Dispose();
        if (!_copyPipeline.IsNone)
        {
            Device.Destroy(_copyPipeline);
            Device.Destroy(_copySampler);
        }
        if (!_offscreen.IsNone) Device.Destroy(_offscreen);
        if (!_surface.IsNone) Device.Destroy(_surface);
        if (!_isGuest) Device.Dispose();
        _glContext?.Dispose();
    }
}
