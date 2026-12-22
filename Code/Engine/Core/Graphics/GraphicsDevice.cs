// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Reflection;
using Fluxion.Core.Configuration;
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
    /// <summary>What a frame that a layer reads is drawn into in the window's place; none while no layer does.</summary>
    private Texture _readable;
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

    private PresentMode PresentModeNow => !PacedElsewhere && VerticalSync.Value ? PresentMode.Enabled : PresentMode.Disabled;

    private void ApplyPresentMode()
    {
        if (_surface.IsNone) return;
        Device.SetPresentMode(_surface, PresentModeNow);
        _glContext?.SetVerticalSync(PresentModeNow == PresentMode.Enabled);
    }

    public Device Device { get; }
    /// <summary>The size the game draws its flat layers at: the window's, or the <see cref="Flat"/> picture's.</summary>
    public uint Width => Flat?.Width ?? _windowWidth;
    public uint Height => Flat?.Height ?? _windowHeight;
    private uint _windowWidth, _windowHeight;
    /// <summary>The flat layers' own picture while a headset shows them; null while they are drawn into the window.</summary>
    public FlatPicture? Flat { get; private set; }
    public Color4 ClearColor { get; set; } = Color4.Black;
    /// <summary>Frames drawn into a texture of the device's own, which <see cref="ReadPixels"/> reads, instead of the
    /// window.</summary>
    public bool Capturing => _surface.IsNone;
    public IReadOnlyList<RenderLayer> Layers => _layers;
    /// <summary>The pictures views draw, by the entity that draws each.</summary>
    public ViewPictures Views { get; } = new();
    /// <summary>The 3D world as its layer drew it this frame, for the layers over it; none until one draws, each frame.</summary>
    public WorldView3D? World3D { get; set; }
    /// <summary>Whether a layer over the world wants to be hidden by it: the 3D layer then keeps its depth at the target's
    /// size in <see cref="World3D"/>.</summary>
    public bool WorldDepthWanted { get; set; }

    /// <summary>A device drawing into <paramref name="nativeWindow"/>, <paramref name="width"/> by
    /// <paramref name="height"/> pixels; with <paramref name="capture"/> it draws into a texture instead, for a picture
    /// to save.</summary>
    public static GraphicsDevice ForWindow(nint nativeWindow, uint width, uint height, RhiBackend backend = RhiBackend.Auto, bool capture = false)
    {
        var device = Device.Open(new DeviceDesc { Backend = backend, ShaderCache = ShaderCache.Hooks });
        var graphics = new GraphicsDevice(device, width, height);
        try
        {
            if (capture) graphics.MakeOffscreen();
            else graphics._surface = device.CreateSurface(new SurfaceDesc
            {
                NativeWindow = nativeWindow, Width = graphics.Width, Height = graphics.Height, PresentMode = graphics.PresentModeNow,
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
            device = Device.Open(new DeviceDesc { Backend = backend, GlHooks = context.Pointer, ShaderCache = ShaderCache.Hooks });
            var graphics = new GraphicsDevice(device, width, height, context);
            if (capture) graphics.MakeOffscreen();
            else
            {
                // The device's own surface is the context's default framebuffer, which the window swaps.
                graphics._surface = device.CreateSurface(new SurfaceDesc { Width = graphics.Width, Height = graphics.Height, PresentMode = graphics.PresentModeNow });
                context.SetVerticalSync(graphics.PresentModeNow == PresentMode.Enabled);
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
        var graphics = new GraphicsDevice(Device.Open(new DeviceDesc { Backend = backend, Software = software, Adapter = adapter, ShaderCache = ShaderCache.Hooks }),
                                          width, height);
        graphics.MakeOffscreen();
        return graphics;
    }

    private void MakeOffscreen()
    {
        if (!_offscreen.IsNone) Device.Destroy(_offscreen);
        _offscreen = MakeFrameTexture("frame");
    }

    private Texture MakeFrameTexture(string label) => Device.CreateTexture(new TextureDesc
    {
        Dimension = Dimension.D2, Width = _windowWidth, Height = _windowHeight, Format = ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    }, label: label);

    private void ForgetReadable()
    {
        if (_readable.IsNone) return;
        Device.Destroy(_readable);
        _readable = default;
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
        ForgetReadable();
        if (_surface.IsNone) MakeOffscreen();
        else Device.Resize(_surface, width, height);
    }

    /// <summary>From the next frame on, the flat layers are drawn into a picture of their own, <paramref name="width"/> by
    /// <paramref name="height"/> pixels, which the window shows too. The game lays itself out for that size.</summary>
    public FlatPicture DrawFlatApart(uint width, uint height)
    {
        if (Flat is { } made && made.Width == width && made.Height == height) return made;
        DrawFlatInWindow();
        return Flat = new FlatPicture(this, width, height);
    }

    /// <summary>The flat layers go back into the window.</summary>
    public void DrawFlatInWindow()
    {
        Flat?.Dispose();
        Flat = null;
    }

    /// <summary>A point of the window, in its pixels, where the game draws its flat layers.</summary>
    public Vector2 FromWindow(Vector2 point)
    {
        if (Flat is not { } flat || flat.PlaceIn(_windowWidth, _windowHeight) is not { Width: > 0 } place) return point;
        return (point - new Vector2(place.X, place.Y)) * (flat.Width / place.Width);
    }

    /// <summary>The window, or the texture drawn into instead of one.</summary>
    private RenderTarget WindowTarget(Color4? clear) => new(_surface, _offscreen, _windowWidth, _windowHeight, clear);

    /// <summary>The frame: each layer in order, the first clearing the target, then the picture shown. A window that is not
    /// <paramref name="windowShown"/> gets nothing, and the flat layers are drawn only into their own picture.</summary>
    public void DrawFrame(bool windowShown = true)
    {
        if (!_sorted)
        {
            // Stable, so layers of one order keep the order they were added in.
            var ordered = _layers.Select((layer, index) => (layer, index)).OrderBy(entry => entry.layer.Order).ThenBy(entry => entry.index).Select(entry => entry.layer).ToList();
            _layers.Clear();
            _layers.AddRange(ordered);
            _sorted = true;
        }
        World3D = null;
        // Flat layers with a picture of their own, and a capture, are drawn into a texture already.
        if (Flat is null && !_surface.IsNone && _layers.Exists(static layer => layer.ReadsTarget))
        {
            if (_readable.IsNone) _readable = MakeFrameTexture("frame to read");
        }
        else ForgetReadable();
        var window = WindowTarget(ClearColor);
        if (!_readable.IsNone) window = window with { Surface = default, Texture = _readable };
        var flat = window;
        if (Flat is { } apart) flat = new RenderTarget(default, apart.Texture, apart.Width, apart.Height, apart.ClearColor(ClearColor));
        foreach (var layer in _layers)
        {
            // Without a picture of their own, the flat layers and the world share the window and its one clear.
            var surrounds = layer.Surrounds && Flat is not null;
            if (surrounds && !windowShown) continue;
            ref var target = ref surrounds ? ref window : ref flat;
            layer.Render(this, target);
            if (layer.WritesTarget) target = target with { Clear = null };
        }
        ClearIfUntouched(flat);
        if (!windowShown) return;
        if (Flat is not null)
        {
            ClearIfUntouched(window);
            Flat.Show(window);
        }
        if (!_readable.IsNone) CopyPicture(_readable, WindowTarget(null));
        if (!_surface.IsNone) Device.Present(_surface);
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
        layer.Render(this, WindowTarget(Color4.Black));
        if (!_surface.IsNone) Device.Present(_surface);
    }

    /// <summary>A black frame, for a window about to be shown: until its first frame the system would show it white.</summary>
    internal void DrawBlack()
    {
        ClearIfUntouched(WindowTarget(Color4.Black));
        if (!_surface.IsNone) Device.Present(_surface);
    }

    /// <summary>The last frame's pixels, RGBA, top row first; only while <see cref="Capturing"/>.</summary>
    public byte[] ReadPixels()
    {
        if (_offscreen.IsNone) throw new InvalidOperationException("only a device drawing into a texture of its own can read its frame");
        var pixels = new byte[(int)(_windowWidth * _windowHeight * BytesPerPixel)];
        Device.ReadTexture(_offscreen, pixels);
        return pixels;
    }

    /// <summary>Writes the last frame as a PNG.</summary>
    public void SaveCapture(string path)
    {
        var png = Fluxion.Image.Image.EncodePng(ReadPixels(), (int)_windowWidth, (int)_windowHeight);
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
        var compiled = Fluxion.ShaderCompiler.ShaderCompiler.Compile(source, new ShaderOptions { Targets = TargetsOf(Device.Backend) });
        if (!compiled.Ok) throw new ShaderException(compiled.Status, $"{label}:\n{compiled.Log}");
        ShaderOutput glsl = compiled[ShaderTarget.Glsl330], es = compiled[ShaderTarget.GlslEs300], hlsl = compiled[ShaderTarget.Hlsl50], spirv = compiled[ShaderTarget.SpirvVulkan];
        var shader = Device.CreateShader(new ShaderSources
        {
            GlslVertex = glsl.VertexText, GlslFragment = glsl.FragmentText,
            GlslEsVertex = es.VertexText, GlslEsFragment = es.FragmentText,
            HlslVertex = hlsl.VertexText, HlslFragment = hlsl.FragmentText,
            SpirvVertex = spirv.VertexWords, SpirvFragment = spirv.FragmentWords,
            Label = label,
        });
        return (shader, compiled);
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
        ForgetReadable();
        if (!_copyPipeline.IsNone)
        {
            Device.Destroy(_copyPipeline);
            Device.Destroy(_copySampler);
        }
        if (!_offscreen.IsNone) Device.Destroy(_offscreen);
        if (!_surface.IsNone) Device.Destroy(_surface);
        Device.Dispose();
        _glContext?.Dispose();
    }
}
