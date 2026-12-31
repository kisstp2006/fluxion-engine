// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>How the edges of the picture are smoothed.</summary>
public enum Antialiasing3D : byte
{
    /// <summary>Not at all: no jitter, no history.</summary>
    None,
    /// <summary>Frames of a jittered camera gathered over time, at the picture's size or drawn smaller and upscaled to
    /// it as <see cref="SceneRenderer3D.RenderScale"/> says.</summary>
    Temporal,
    /// <summary>SMAA's edges found in the finished picture and blended across: no jitter and no history.</summary>
    Smaa,
    /// <summary>AMD's FSR 3.1 where the device draws with Direct3D 12 or Vulkan, upscaling as
    /// <see cref="SceneRenderer3D.RenderScale"/> says; temporal antialiasing where it does not.</summary>
    Fsr,
}

/// <summary>What the passes after the shading are told, at uniform slot 1 (picture.fxs).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PictureBlock
{
    public const int Size = 224;
    public Vector4 OutputSize, RenderSize, Jitter, Focus, Bokeh, Shutter, Glow, Grading, Balance, ShadowTint, HighlightTint, Smaa, ColorLookup;
    public uint Flags, Frame, MirrorWidth, MirrorHeight;
}

/// <summary>The passes that make the picture from the frame's light, beside temporal antialiasing and the tone pass:
/// depth of field from the physical camera, into the light at the size it was drawn before it is gathered; motion
/// blur along each pixel's motion as the shutter sees it; an energy-conserving glow, a pyramid of the light filtered
/// down and back up (Jimenez 2014); the grading's lookup, made again when its settings change; and SMAA over the
/// finished picture (Jimenez et al. 2012). Each texture only its own passes touch is moved between reading and storage
/// here; those the renderer's other passes read are in the graph.</summary>
internal sealed class PostRenderer3D : IDisposable
{
    /// <summary>What a temperature of one adds to white, before it is made as bright as it was.</summary>
    private static readonly Vector3 Warmth = new(0.16f, 0.02f, -0.16f);
    private const uint PictureSlot = 1;
    /// <summary>The bytes between the block's copies, one for each level the glow draws and the last for the window's
    /// mirror.</summary>
    private const int BlockStride = 256;
    internal const int MostGlowLevels = 7;
    private const int MirrorCopy = MostGlowLevels;
    /// <summary>The block's flag that the tone pass draws the window's mirror (picture.fxs).</summary>
    private const uint MirrorFlag = 64;
    internal const int MostGlowStart = 2;
    private const uint ImageGroup = 8, FocusTile = 8, BlurTile = 16, GradingGroup = 4;
    private const Format LightFormat = Format.Rgba16Float, EdgeFormat = Format.Rgba8Unorm;
    /// <summary>The grading's lookup: texels a side, and the stops round middle grey it holds, from 2^-11 of it up.</summary>
    private const uint GradingSide = 32;
    /// <summary>The texels a side of a colour lookup's volume may have.</summary>
    private const int LeastColorLookupSide = 2, MostColorLookupSide = 128;
    private const float GradingLeastStops = -11, GradingStops = 18;
    /// <summary>SMAA's luma step for an edge, and the share of the largest step round a pixel its own must be.</summary>
    private const float SmaaThreshold = 0.1f, SmaaLocalContrast = 0.5f;
    /// <summary>The longest frame the motion blur takes the shutter's share of, in seconds; and the share at most.</summary>
    private const float LongestFrame = 0.25f, MostShutterShare = 1;
    /// <summary>How much of each coarser level the glow keeps at a spread of one.</summary>
    private const float WidestGlowKeep = 0.85f;
    /// <summary>The nearest a lens may focus, in focal lengths.</summary>
    private const float NearestFocus = 1.01f;

    private readonly Device _device;
    private readonly Sampler _point, _linear;
    private readonly Pipeline _focusPrepare, _focusTiles, _focusSpreadClose, _focusSpreadWide, _focusGather, _focusApply, _blurTiles, _blurSpread, _blurGather, _glowDown, _glowUp, _grading, _colorLookupMaker;
    private readonly Pipeline _smaaEdges, _smaaWeights;
    private Pipeline _smaaBlend;
    private Format _smaaFormat;
    private readonly GpuBuffer _uniform;
    private readonly byte[] _bytes = new byte[(MirrorCopy + 1) * BlockStride];
    private PictureBlock _block;
    private readonly Texture _lookup;
    /// <summary>The picture the world names to look colours up in, and the volume made of it.</summary>
    private readonly NamedPicture3D _colorPicture;
    private Texture _colorLookup;
    private bool _colorLookupStale;
    /// <summary>What each effect works in, there while it is on; and the fields the passes name them by.</summary>
    private readonly WorkTextures _focusTextures, _blurTextures, _glowTextures, _smaaTextures;
    private readonly Texture _nothing;
    private Texture _focusHalf, _focusTileTexture, _behind, _inFront, _blurTileTexture, _blurReaching, _blurred, _toned, _edges, _weights;
    private readonly Texture[] _glow = new Texture[2];
    private uint _width, _height, _outWidth, _outHeight, _glowLevels;
    private int _glowLevelsAsked, _glowStart = 1;
    private Format _tonedFormat = LightFormat;
    private GraphResource _gBlurred, _gLookup, _gColorLookup, _gToned;
    private readonly GraphResource[] _gGlow = new GraphResource[2];
    private int _focusPass, _blurPass, _glowPass, _gradingPass, _colorLookupPass, _smaaPass;
    private RenderGraph? _graph;
    private (float Saturation, float Contrast, float Temperature, Core.Graphics.Color Shadow, Core.Graphics.Color Highlight)? _gradedWith;

    /// <param name="nothing">A black pixel, for what reads the glow while there is none.</param>
    public PostRenderer3D(Device device, ShaderLibrary3D shaders, ResourceManager resources, Sampler point, Sampler linear, Texture nothing)
    {
        _device = device;
        _colorPicture = new NamedPicture3D(device, resources);
        (_point, _linear, _nothing) = (point, linear, nothing);
        _focusTextures = new WorkTextures(device, () =>
        {
            var (halfWidth, halfHeight) = (Math.Max((_width + 1) / 2, 1), Math.Max((_height + 1) / 2, 1));
            return
            [
                Storage(halfWidth, halfHeight, LightFormat, "3D depth of field, half"),
                Storage(Tiles(halfWidth, FocusTile), Tiles(halfHeight, FocusTile), Format.Rg16Float, "3D depth of field tiles"),
                Storage(halfWidth, halfHeight, LightFormat, "3D depth of field behind"),
                Storage(halfWidth, halfHeight, LightFormat, "3D depth of field in front"),
            ];
        });
        _blurTextures = new WorkTextures(device, () =>
        [
            Storage(Tiles(_width, BlurTile), Tiles(_height, BlurTile), LightFormat, "3D motion blur tiles"),
            Storage(Tiles(_width, BlurTile), Tiles(_height, BlurTile), LightFormat, "3D motions that reach each tile"),
            Storage(_outWidth, _outHeight, LightFormat, "3D motion blurred"),
        ]);
        _glowTextures = new WorkTextures(device, () => [GlowOf(0), GlowOf(1)]);
        _smaaTextures = new WorkTextures(device, () =>
        [
            Storage(_outWidth, _outHeight, EdgeFormat, "3D SMAA edges"), Storage(_outWidth, _outHeight, EdgeFormat, "3D SMAA weights"),
            (new TextureDesc { Width = _outWidth, Height = _outHeight, Format = _tonedFormat, Usage = Usage.RenderTarget | Usage.Sampled }, "3D toned picture"),
        ]);
        using var halfMade = new HalfMade(this);
        _focusPrepare = shaders.CreateCompute("focus-prepare");
        _focusTiles = shaders.CreateCompute("focus-tiles");
        _focusSpreadClose = shaders.CreateCompute("focus-spread-close");
        _focusSpreadWide = shaders.CreateCompute("focus-spread-wide");
        _focusGather = shaders.CreateCompute("focus-gather");
        _focusApply = shaders.CreateCompute("focus-apply");
        _blurTiles = shaders.CreateCompute("blur-tiles");
        _blurSpread = shaders.CreateCompute("blur-spread");
        _blurGather = shaders.CreateCompute("blur-gather");
        _glowDown = shaders.CreateCompute("glow-down");
        _glowUp = shaders.CreateCompute("glow-up");
        _grading = shaders.CreateCompute("grading");
        _colorLookupMaker = shaders.CreateCompute("color-lookup");
        _smaaEdges = shaders.CreateCompute("smaa-edges");
        _smaaWeights = shaders.CreateCompute("smaa-weights");
        _uniform = device.CreateBuffer(BufferKind.Uniform, (nuint)_bytes.Length, true, "3D picture");
        _lookup = device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = GradingSide, Height = GradingSide, DepthOrLayers = GradingSide, Format = LightFormat,
            Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D grading lookup");
        Resize(1, 1, 1, 1);
        halfMade.IsWhole();
    }

    /// <summary>Binds the light the frame drew and the block of the frame's view and lighting: set by the renderer.</summary>
    public required Action<CommandList> BindFrame { get; init; }
    public required Func<Texture> LightOf { get; init; }
    public required Func<Texture> DepthOf { get; init; }
    /// <summary>The prepass's normals and motion, motion in zw.</summary>
    public required Func<Texture> MotionsOf { get; init; }
    /// <summary>The frame's light as temporal antialiasing left it, or as it was drawn where none ran.</summary>
    public required Func<Texture> GatheredOf { get; init; }
    /// <summary>That light once motion blur and the game's passes are done with it, which glows.</summary>
    public required Func<Texture> FrameLightOf { get; init; }

    public bool FocusOn { get; private set; }
    public bool BlurOn { get; private set; }
    public bool GlowOn { get; private set; }
    public bool GradedOn { get; private set; }
    public bool ColorLookupOn { get; private set; }
    public bool SmaaOn { get; private set; }

    /// <summary>Samples each pixel's depth of field and motion blur gather, the levels the glow is spread over, and how
    /// far SMAA follows an edge: what the quality sets.</summary>
    public int FocusSamples { get; set; }
    public int BlurSamples { get; set; }
    public int GlowLevels { get; set; }
    /// <summary>How many halvings of the picture's width and height the glow's finest level is: one, half of them; two, a
    /// quarter, which spreads the least of the glow a little wider for less work.</summary>
    public int GlowStart { get; set; }
    public int SmaaSearch { get; set; }

    /// <summary>The light after motion blur, at the picture's size.</summary>
    public Texture Blurred => _blurred;
    public GraphResource BlurredResource => _gBlurred;
    public Texture Glow => _glow[0].IsNone ? _nothing : _glow[0];
    public GraphResource GlowResource => _gGlow[0];
    public Texture Lookup => _lookup;
    public GraphResource LookupResource => _gLookup;
    /// <summary>The volume of the world's colour lookup picture, or the grading's where there is none, for the tone pass to have one bound.</summary>
    public Texture ColorLookup => _colorLookup.IsNone ? _lookup : _colorLookup;
    public GraphResource ColorLookupResource => _gColorLookup;
    /// <summary>The picture the tone pass draws into for SMAA, in the target's format.</summary>
    public GraphResource TonedResource => _gToned;

    /// <summary>The textures of the effects that are on made for a world drawn <paramref name="width"/> by <paramref name="height"/> pixels and a
    /// picture <paramref name="outWidth"/> by <paramref name="outHeight"/>.</summary>
    public void Resize(uint width, uint height, uint outWidth, uint outHeight)
    {
        (_width, _height, _outWidth, _outHeight) = (width, height, outWidth, outHeight);
        SizeGlow();
        foreach (var textures in (ReadOnlySpan<WorkTextures>)[_focusTextures, _blurTextures, _glowTextures, _smaaTextures]) textures.Reshape();
        TakeTextures();
    }

    /// <summary>The glow's levels, by the picture's size and what is asked of them.</summary>
    private void SizeGlow()
    {
        _glowStart = GlowStart;
        var least = Math.Max(Math.Min(_outWidth >> _glowStart, _outHeight >> _glowStart), 1);
        _glowLevelsAsked = GlowLevels;
        _glowLevels = (uint)Math.Min(GlowLevels, BitOperations.Log2(least) + 1);
    }

    private (TextureDesc, string) GlowOf(int which) => (new TextureDesc
    {
        Width = Math.Max(_outWidth >> _glowStart, 1), Height = Math.Max(_outHeight >> _glowStart, 1), MipLevels = _glowLevels, Format = LightFormat,
        Usage = Usage.Storage | Usage.Sampled,
    }, $"3D glow {which}");

    /// <summary>The effects' textures as they are now, for the passes and the graph.</summary>
    private void TakeTextures()
    {
        (_focusHalf, _focusTileTexture, _behind, _inFront) = (_focusTextures[0], _focusTextures[1], _focusTextures[2], _focusTextures[3]);
        (_blurTileTexture, _blurReaching, _blurred) = (_blurTextures[0], _blurTextures[1], _blurTextures[2]);
        (_glow[0], _glow[1]) = (_glowTextures[0], _glowTextures[1]);
        (_edges, _weights, _toned) = (_smaaTextures[0], _smaaTextures[1], _smaaTextures[2]);
        if (_graph is not { } graph) return;
        graph.Replace(_gBlurred, _blurred);
        for (var at = 0; at < 2; at++) graph.Replace(_gGlow[at], _glow[at]);
        graph.Replace(_gToned, _toned);
    }

    /// <summary>Has ready at once what the effects that are on in <paramref name="other"/> work in: the first eye's, for a second.</summary>
    public void HoldAs(PostRenderer3D other)
    {
        TonedFor(other._tonedFormat);
        if (_focusTextures.Hold(other._focusTextures.AreMade, now: true) | _blurTextures.Hold(other._blurTextures.AreMade, now: true)
            | _glowTextures.Hold(other._glowTextures.AreMade, now: true) | _smaaTextures.Hold(other._smaaTextures.AreMade, now: true)) TakeTextures();
    }

    /// <summary>The effects whose textures there are, for the tests.</summary>
    internal IEnumerable<string> Held => new[] { ("depth of field", _focusTextures), ("motion blur", _blurTextures), ("glow", _glowTextures), ("SMAA", _smaaTextures) }
        .Where(effect => effect.Item2.AreMade).Select(effect => effect.Item1);

    private static uint Tiles(uint pixels, uint side) => Math.Max(ThreadGroups.For(pixels, side), 1);

    private static (TextureDesc, string) Storage(uint width, uint height, Format format, string label) =>
        (new TextureDesc { Width = width, Height = height, Format = format, Usage = Usage.Storage | Usage.Sampled }, label);

    /// <summary>The picture the tone pass draws into for SMAA, made again in the target's
    /// <paramref name="format"/> when it changes.</summary>
    public Texture TonedFor(Format format)
    {
        if (format != _tonedFormat)
        {
            _tonedFormat = format;
            _smaaTextures.Reshape();
            TakeTextures();
        }
        return _toned;
    }

    /// <summary>Depth of field's pass, which writes the frame's <paramref name="light"/> in place before temporal
    /// antialiasing gathers it.</summary>
    public void BuildFocus(RenderGraph graph, GraphResource light, GraphResource depth)
    {
        _graph = graph;
        _gBlurred = graph.Import(_blurred, "motion blurred light", storage: true);
        for (var at = 0; at < 2; at++) _gGlow[at] = graph.Import(_glow[at], $"glow {at}", storage: true);
        _gLookup = graph.Import(_lookup, "grading lookup", storage: true);
        _gColorLookup = graph.Import(_colorLookup, "colour lookup", storage: true);
        _gToned = graph.Import(_toned, "toned picture");
        _focusPass = graph.AddPass("depth of field", Focus).Reads(depth).Writes(light).Index;
    }

    /// <summary>Motion blur's pass, reading what temporal antialiasing <paramref name="gathered"/> (or the light, where
    /// none ran), the depth and the motion.</summary>
    public void BuildBlur(RenderGraph graph, ReadOnlySpan<GraphResource> gathered, GraphResource depth, GraphResource motions)
    {
        _blurPass = graph.AddPass("motion blur", Blur).ReadsAll(gathered).Reads(depth).Reads(motions).Writes(_gBlurred).Index;
    }

    /// <summary>The glow's and the grading's passes, before the tone pass reads them; the light that glows is one of <paramref name="frameLight"/>.</summary>
    public void BuildGlowAndGrading(RenderGraph graph, ReadOnlySpan<GraphResource> frameLight)
    {
        _glowPass = graph.AddPass("glow", GlowPass).ReadsAll(frameLight).Writes(_gGlow[0]).Writes(_gGlow[1]).Index;
        _gradingPass = graph.AddPass("grading lookup", Grade).Writes(_gLookup).Index;
        _colorLookupPass = graph.AddPass("colour lookup", MakeColorLookup).Writes(_gColorLookup).Index;
    }

    /// <summary>SMAA's pass, over what the tone pass drew, into <paramref name="target"/>'s target.</summary>
    public void BuildSmaa(RenderGraph graph, Func<RenderTarget> target, Action<CommandList> afterwards)
    {
        _smaaPass = graph.AddPass("SMAA", list =>
        {
            Smaa(list, target());
            afterwards(list);
        }).Reads(_gToned).Index;
    }

    /// <summary>What the frame's picture passes are told, from the camera's lens, its depth of field and motion blur,
    /// the world's environment and the antialiasing asked for; and which of them run.</summary>
    public void Prepare(in Frame frame)
    {
        var lens = frame.Lens;
        var environment = frame.Environment;
        if (GlowLevels != _glowLevelsAsked || GlowStart != _glowStart)
        {
            SizeGlow();
            _glowTextures.Reshape();
            TakeTextures();
        }
        FocusOn = frame.Lit && frame.Focus is not null && lens.Projection == Projection3D.Perspective;
        // Its textures are kept while the world stands still, when nothing blurs.
        BlurOn = frame.Lit && frame.Blur is { Scale: > 0 };
        GlowOn = frame.Lit && environment.Glow && environment.GlowIntensity > 0;
        GradedOn = frame.Lit && environment.Graded;
        TakeColorLookup(environment.ColorLookup);
        ColorLookupOn = frame.Lit && !_colorLookup.IsNone && environment.ColorLookupStrength > 0;
        SmaaOn = frame.Lit && frame.Smaa;
        // Each begins once there is what it works in.
        if (_focusTextures.Hold(FocusOn, frame.Now) | _blurTextures.Hold(BlurOn, frame.Now) | _glowTextures.Hold(GlowOn, frame.Now) | _smaaTextures.Hold(SmaaOn, frame.Now))
            TakeTextures();
        FocusOn &= _focusTextures.AreMade;
        BlurOn &= _blurTextures.AreMade && frame.Delta > 0;
        GlowOn &= _glowTextures.AreMade;
        SmaaOn &= _smaaTextures.AreMade;
        _block = new PictureBlock
        {
            OutputSize = new Vector4(_outWidth, _outHeight, 1f / _outWidth, 1f / _outHeight),
            RenderSize = new Vector4(_width, _height, (float)_width / _outWidth, (float)_height / _outHeight),
            Jitter = new Vector4(frame.Jitter, (float)_outWidth / _width, (float)_outHeight / _height),
            Grading = new Vector4(GradingSide, GradingLeastStops, GradingStops, 0),
            Smaa = new Vector4(SmaaThreshold, SmaaSearch, SmaaLocalContrast, 0),
            ColorLookup = new Vector4(_colorLookup.IsNone ? 0 : _colorPicture.Picture!.Height, Math.Clamp(environment.ColorLookupStrength, 0, 1),
                _colorPicture.Picture?.Format is Format.Rgba8UnormSrgb or Format.Bc1RgbaUnormSrgb or Format.Bc3RgbaUnormSrgb or Format.Bc7RgbaUnormSrgb ? 1 : 0, 0),
            Flags = (frame.Upscaled ? 1u : 0) | (FocusOn ? 2u : 0) | (GlowOn ? 4u : 0) | (BlurOn ? 8u : 0) | (GradedOn ? 16u : 0)
                | (frame.LinearTarget ? 32u : 0) | (ColorLookupOn ? 128u : 0),
            Frame = (uint)frame.Number,
        };
        if (FocusOn)
        {
            var focus = frame.Focus!.Value;
            var sensor = MathF.Max(focus.SensorHeight, Least.Near);
            var focal = sensor * 0.5f / MathF.Tan(MathF.Max(lens.FieldOfView, Least.Size) * 0.5f);
            var distance = MathF.Max(focus.FocusDistance, focal * NearestFocus);
            // A point at infinity blurs into a circle the aperture's width times the focal length over the distance
            // past it: f^2 / (N (S - f)), on the film, over its height, as a radius in the drawn world's pixels.
            var infinity = focal * focal / (MathF.Max(lens.Aperture, 0.5f) * (distance - focal)) / sensor * _height * 0.5f;
            _block.Focus = new Vector4(distance, infinity, MathF.Max(focus.MaxBlur * _height, 1), FocusSamples);
            _block.Bokeh = new Vector4(focus.Blades >= 3 ? focus.Blades : 0, focus.BladeRotation, 0, 0);
        }
        if (BlurOn)
        {
            var blur = frame.Blur!.Value;
            var share = Math.Clamp(lens.Shutter / MathF.Min(frame.Delta, LongestFrame) * blur.Scale, 0, MostShutterShare);
            _block.Shutter = new Vector4(share, MathF.Max(blur.MaxBlur * _outHeight, 1), BlurSamples, BlurTile);
            BlurOn = share > 0;
        }
        if (GlowOn)
            _block.Glow = new Vector4(Math.Clamp(environment.GlowIntensity, 0, 1), Math.Clamp(environment.GlowSpread, 0, 1) * WidestGlowKeep, _glowStart, 0);
        if (GradedOn)
        {
            var temperature = Math.Clamp(environment.Temperature, -1, 1);
            var white = Vector3.One + Warmth * temperature;
            white /= Color.Luminance(white);
            _block.Balance = new Vector4(white, MathF.Max(environment.Contrast, 0));
            _block.ShadowTint = new Vector4(environment.ShadowTint.LinearRgb, MathF.Max(environment.Saturation, 0));
            _block.HighlightTint = new Vector4(environment.HighlightTint.LinearRgb, 0);
        }
        var grading = (environment.Saturation, environment.Contrast, environment.Temperature, environment.ShadowTint, environment.HighlightTint);
        var regrade = GradedOn && _gradedWith != grading;
        if (regrade) _gradedWith = grading;
        for (var level = 0; level < MostGlowLevels; level++)
        {
            var block = _block;
            block.Glow.W = level;
            MemoryMarshal.Write(_bytes.AsSpan(level * BlockStride), in block);
        }
        var mirror = _block with { Flags = _block.Flags | MirrorFlag, MirrorWidth = frame.MirrorWidth, MirrorHeight = frame.MirrorHeight };
        MemoryMarshal.Write(_bytes.AsSpan(MirrorCopy * BlockStride), in mirror);
        _device.UpdateBuffer<byte>(_uniform, 0, _bytes);
        var graph = _graph!;
        graph.SetEnabled(_focusPass, FocusOn);
        graph.SetEnabled(_blurPass, BlurOn);
        graph.SetEnabled(_glowPass, GlowOn);
        graph.SetEnabled(_gradingPass, regrade);
        graph.SetEnabled(_colorLookupPass, _colorLookupStale);
        _colorLookupStale = false;
        graph.SetEnabled(_smaaPass, SmaaOn);
    }

    /// <summary>What <see cref="Prepare"/> is given of a frame: with the size the window's mirror of it is toned at,
    /// where it has one, and whether an effect that begins with it has its textures made <paramref name="Now"/>, and not beside the frames.</summary>
    public readonly record struct Frame(
        Camera3D Lens, DepthOfField3D? Focus, MotionBlur3D? Blur, Environment3D Environment, Vector2 Jitter, float Delta, long Number,
        bool Lit, bool Now, bool Upscaled, bool Smaa, bool LinearTarget, uint MirrorWidth = 0, uint MirrorHeight = 0);

    /// <summary>The Picture block, the copy for the glow's <paramref name="level"/>.</summary>
    public void Bind(CommandList list, int level = 0) =>
        list.SetUniformBuffer(PictureSlot, _uniform, (uint)(level * BlockStride), PictureBlock.Size);

    /// <summary>The Picture block's copy the tone pass draws the window's mirror with.</summary>
    public void BindMirror(CommandList list) => Bind(list, MirrorCopy);

    private static uint Groups(uint pixels, uint group = ImageGroup) => Math.Max(ThreadGroups.For(pixels, group), 1);

    private void Begin(CommandList list, Pipeline pipeline)
    {
        list.SetPipeline(pipeline);
        BindFrame(list);
        Bind(list);
    }

    /// <summary>The light at half its size with each texel's circle, the largest circles in its tiles, the light spread as far as a
    /// sample stands for, gathered over the aperture behind the focus and in front of it, and laid back over the light.</summary>
    private void Focus(CommandList list)
    {
        var light = LightOf();
        var depth = DepthOf();
        var (halfWidth, halfHeight) = (Math.Max((_width + 1) / 2, 1), Math.Max((_height + 1) / 2, 1));
        list.Barrier(light, Access.Read);
        list.Barrier(_focusHalf, Access.Storage);
        Begin(list, _focusPrepare);
        list.SetTexture(0, light, _point);
        list.SetTexture(1, depth, _point);
        list.SetStorageTexture(0, _focusHalf);
        list.Dispatch(Groups(halfWidth), Groups(halfHeight));
        list.Barrier(_focusHalf, Access.Read);
        list.Barrier(_focusTileTexture, Access.Storage);
        Begin(list, _focusTiles);
        list.SetTexture(0, _focusHalf, _point);
        list.SetStorageTexture(0, _focusTileTexture);
        list.Dispatch(Groups(halfWidth, FocusTile), Groups(halfHeight, FocusTile));
        list.Barrier(_focusTileTexture, Access.Read);
        // There and back again, by way of what the gathering writes afterwards.
        Spread(_focusSpreadClose, _focusHalf, _behind);
        Spread(_focusSpreadWide, _behind, _focusHalf);
        list.Barrier(_focusHalf, Access.Read);
        list.Barrier(_behind, Access.Storage);
        list.Barrier(_inFront, Access.Storage);
        Begin(list, _focusGather);
        list.SetTexture(0, _focusHalf, _point);
        list.SetTexture(1, _focusTileTexture, _point);
        list.SetStorageTexture(0, _behind);
        list.SetStorageTexture(1, _inFront);
        list.Dispatch(Groups(halfWidth), Groups(halfHeight));
        list.Barrier(_behind, Access.Read);
        list.Barrier(_inFront, Access.Read);
        list.Barrier(light, Access.Storage);
        Begin(list, _focusApply);
        list.SetTexture(0, depth, _point);
        list.SetTexture(1, _behind, _linear);
        list.SetTexture(2, _inFront, _linear);
        list.SetStorageTexture(0, light);
        list.Dispatch(Groups(_width), Groups(_height));

        void Spread(Pipeline pipeline, Texture from, Texture to)
        {
            list.Barrier(from, Access.Read);
            list.Barrier(to, Access.Storage);
            Begin(list, pipeline);
            list.SetTexture(0, from, _point);
            list.SetStorageTexture(0, to);
            list.Dispatch(Groups(halfWidth), Groups(halfHeight));
        }
    }

    /// <summary>The longest motion in each tile, the longest whose smears come to each tile, then each pixel gathered along those.</summary>
    private void Blur(CommandList list)
    {
        var motions = MotionsOf();
        list.Barrier(_blurTileTexture, Access.Storage);
        Begin(list, _blurTiles);
        list.SetTexture(0, motions, _point);
        list.SetStorageTexture(0, _blurTileTexture);
        list.Dispatch(Groups(_width, BlurTile), Groups(_height, BlurTile));
        list.Barrier(_blurTileTexture, Access.Read);
        list.Barrier(_blurReaching, Access.Storage);
        Begin(list, _blurSpread);
        list.SetTexture(0, _blurTileTexture, _point);
        list.SetStorageTexture(0, _blurReaching);
        list.Dispatch(Groups(Tiles(_width, BlurTile)), Groups(Tiles(_height, BlurTile)));
        list.Barrier(_blurReaching, Access.Read);
        Begin(list, _blurGather);
        list.SetTexture(0, GatheredOf(), _linear);
        list.SetTexture(1, DepthOf(), _point);
        list.SetTexture(2, motions, _point);
        list.SetTexture(3, _blurReaching, _point);
        list.SetStorageTexture(0, _blurred);
        list.Dispatch(Groups(_outWidth), Groups(_outHeight));
    }

    /// <summary>The glow's levels, each from the one before, alternating between the two textures; then back up, each
    /// mixed with the one below it.</summary>
    private void GlowPass(CommandList list)
    {
        var source = FrameLightOf();
        for (var level = 0; level < _glowLevels; level++)
        {
            var into = _glow[level & 1];
            var from = level == 0 ? source : _glow[(level - 1) & 1];
            if (level > 0) list.Barrier(from, Access.Read);
            list.Barrier(into, Access.Storage);
            list.SetPipeline(_glowDown);
            BindFrame(list);
            Bind(list, level);
            list.SetTexture(0, from, _linear);
            list.SetStorageTexture(0, into, (uint)level);
            list.Dispatch(Groups(LevelSide(_outWidth, level + _glowStart)), Groups(LevelSide(_outHeight, level + _glowStart)));
        }
        for (var level = (int)_glowLevels - 2; level >= 0; level--)
        {
            var into = _glow[level & 1];
            var from = _glow[(level + 1) & 1];
            list.Barrier(from, Access.Read);
            list.Barrier(into, Access.Storage);
            list.SetPipeline(_glowUp);
            BindFrame(list);
            Bind(list, level);
            list.SetTexture(0, from, _linear);
            list.SetStorageTexture(0, into, (uint)level);
            list.Dispatch(Groups(LevelSide(_outWidth, level + _glowStart)), Groups(LevelSide(_outHeight, level + _glowStart)));
        }
        list.Barrier(_glow[0], Access.Read);
    }

    /// <summary>A side of the glow's level that many halvings below the picture's.</summary>
    private static uint LevelSide(uint picture, int halvings) => Math.Max(picture >> halvings, 1);

    private void Grade(CommandList list)
    {
        Begin(list, _grading);
        list.SetStorageTexture(0, _lookup);
        var groups = Groups(GradingSide, GradingGroup);
        list.Dispatch(groups, groups, groups);
    }

    /// <summary>Has the volume of the picture <paramref name="named"/> names: another's is made by the frame's passes.</summary>
    private void TakeColorLookup(Handle<Picture> named)
    {
        if (!_colorPicture.Follow(named)) return;
        if (!_colorLookup.IsNone) _device.Destroy(_colorLookup);
        _colorLookup = default;
        if (_colorPicture.Picture is { } picture)
        {
            if (picture.Height is >= LeastColorLookupSide and <= MostColorLookupSide && picture.Width == picture.Height * picture.Height)
                _colorLookup = _device.CreateTexture(new TextureDesc
                {
                    Dimension = Dimension.D3, Width = (uint)picture.Height, Height = (uint)picture.Height, DepthOrLayers = (uint)picture.Height, Format = LightFormat,
                    Usage = Usage.Storage | Usage.Sampled,
                }, label: "3D colour lookup");
            else
                Log.Warning($"{picture.Name} ({picture.Width} x {picture.Height} pixels) is not a colour lookup texture and is ignored. Expected a strip of squares, {LeastColorLookupSide} to {MostColorLookupSide} pixels high, with as many squares as its height.");
        }
        _colorLookupStale = !_colorLookup.IsNone;
        _graph!.Replace(_gColorLookup, _colorLookup);
    }

    private void MakeColorLookup(CommandList list)
    {
        Begin(list, _colorLookupMaker);
        list.SetTexture(0, _colorPicture.TextureOr(_nothing), _point);
        list.SetStorageTexture(0, _colorLookup);
        var groups = Groups((uint)_colorPicture.Picture!.Height, GradingGroup);
        list.Dispatch(groups, groups, groups);
    }

    /// <summary>SMAA: the edges, their blending weights, and the picture blended by them into the target.</summary>
    private void Smaa(CommandList list, RenderTarget target)
    {
        var format = _tonedFormat;
        if (_smaaBlend.IsNone || format != _smaaFormat)
        {
            if (!_smaaBlend.IsNone) _device.Destroy(_smaaBlend);
            _smaaBlend = SmaaBlendFor(format);
            _smaaFormat = format;
        }
        list.Barrier(_edges, Access.Storage);
        Begin(list, _smaaEdges);
        list.SetTexture(0, _toned, _point);
        list.SetStorageTexture(0, _edges);
        list.Dispatch(Groups(_outWidth), Groups(_outHeight));
        list.Barrier(_edges, Access.Read);
        list.Barrier(_weights, Access.Storage);
        Begin(list, _smaaWeights);
        list.SetTexture(0, _edges, _point);
        list.SetStorageTexture(0, _weights);
        list.Dispatch(Groups(_outWidth), Groups(_outHeight));
        list.Barrier(_weights, Access.Read);
        list.BeginPass(target.Pass());
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        Begin(list, _smaaBlend);
        list.SetTexture(0, _toned, _point);
        list.SetTexture(1, _weights, _point);
        list.Draw(3);
        list.EndPass();
    }

    /// <summary>Made by the renderer, which knows how its raster pipelines are made.</summary>
    public required Func<Format, Pipeline> SmaaBlendFor { get; init; }

    public void Dispose()
    {
        foreach (var textures in (ReadOnlySpan<WorkTextures>)[_focusTextures, _blurTextures, _glowTextures, _smaaTextures]) textures.LetGo();
        _device.Destroy(_lookup);
        if (!_colorLookup.IsNone) _device.Destroy(_colorLookup);
        _colorPicture.Dispose();
        _device.Destroy(_uniform);
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)
                 [_focusPrepare, _focusTiles, _focusSpreadClose, _focusSpreadWide, _focusGather, _focusApply, _blurTiles, _blurSpread, _blurGather, _glowDown, _glowUp, _grading, _colorLookupMaker, _smaaEdges, _smaaWeights, _smaaBlend])
            if (!pipeline.IsNone) _device.Destroy(pipeline);
    }
}
