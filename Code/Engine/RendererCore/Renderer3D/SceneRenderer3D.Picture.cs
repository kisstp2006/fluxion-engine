// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

// The passes that make the frame's light into the picture: exposure, tone, what lies over it, and the mirror.
public sealed partial class SceneRenderer3D
{
    /// <summary>The weighted surfaces' light, over their weights, drawn over the frame's as much as they hide it.</summary>
    private void Composite(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_composite);
        list.SetTexture(0, _graph.TextureOf(_gAccumulated), _point);
        list.SetTexture(1, _graph.TextureOf(_gRevealed), _point);
        list.Draw(3);
        list.EndPass();
    }

    /// <summary>The frame's light as temporal antialiasing gathered it, where it ran, at the picture's size.</summary>
    internal Texture GatheredLight => _fsrOn ? _graph.TextureOf(_gFsrLight) : _temporalOn ? _history[_parity] : _graph.TextureOf(_gLight);

    /// <summary>The frame's light as the metering, the glow and the tone pass read it: motion-blurred where it is.</summary>
    private Texture FrameLight => _post.BlurOn ? _post.Blurred : GatheredLight;

    /// <summary>Whether the picture's target holds linear light, which SMAA finds edges in after a square root.</summary>
    private bool LinearTarget() => Toned == Output3D.ScRgb || HoldsLight();

    /// <summary>Whether the eight-bit picture is handed linear values: a target that encodes sRGB itself, and an eye's
    /// linear image, which the headset reads as light.</summary>
    private bool HoldsLight() => ToneOutput() is ToneIntoSrgb or ToneLinear;

    /// <summary>What tone.fxs makes of the picture: the output's kind, or for eight bits the values the target keeps.</summary>
    private float ToneOutput() => Toned != Output3D.Sdr ? (float)Toned
        : ToneFormat() is Format.Rgba8UnormSrgb or Format.Bgra8UnormSrgb ? ToneIntoSrgb
        : _stereo ? ToneLinear : (float)Output3D.Sdr;

    /// <summary>The output the frame is toned for: an eye's, like the window's mirror of it, is eight-bit.</summary>
    private Output3D Toned => _stereo ? Output3D.Sdr : Output;

    /// <summary>The format the tone pass writes: the output's, or the target's.</summary>
    private Format ToneFormat() => Toned switch
    {
        Output3D.ScRgb => Format.Rgba16Float,
        Output3D.Hdr10 => Format.Rgb10A2Unorm,
        _ => !_target.Texture.IsNone ? _device.InfoOf(_target.Texture).Format : GraphicsDevice.ColorFormat,
    };

    private void Histogram(CommandList list)
    {
        list.SetPipeline(_histogram);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, FrameLight, _point);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageBuffer(0, _histogramCounts);
        const uint across = HistogramGroup * HistogramPixels;
        list.Dispatch(ThreadGroups.For(_outWidth, across), ThreadGroups.For(_outHeight, across));
    }

    private void LocalSplat(CommandList list)
    {
        list.SetPipeline(_localSplat);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, FrameLight, _point);
        list.SetStorageBuffer(0, _localCounts);
        list.Dispatch(_localWidth, _localHeight);
    }

    private void LocalBlur(CommandList list)
    {
        list.SetPipeline(_localBlur);
        BindLighting(list);
        list.SetStorageBuffer(0, _localCounts);
        list.SetStorageTexture(0, _localBlurred);
        list.Dispatch(ThreadGroups.For(_localWidth, LocalBlurGroup), ThreadGroups.For(_localHeight, LocalBlurGroup),
            ThreadGroups.For(LocalDepth, LocalBlurGroup));
    }

    private void Adapt(CommandList list)
    {
        list.SetPipeline(_adapt);
        BindLighting(list);
        list.SetStorageBuffer(0, _histogramCounts);
        list.SetStorageBuffer(1, _localCounts);
        list.SetStorageTexture(0, _exposureState);
        list.Dispatch(1);
    }

    /// <summary>Where <paramref name="pointer"/>, in the picture's pixels, meets the 2D worlds shown on meshes, through
    /// the camera of the frame drawn last: for their controls.</summary>
    internal void PointScreens(GameWorld world, Scene3D scene, Vector2 pointer) =>
        _screens?.Point(world, scene.Transforms, _camera, scene.SeenThrough.Place(pointer, scene.SeenSize), _outWidth, _outHeight);

    /// <summary>The "live pictures" pass, where the materials' pictures are layers of an array: each picture a view
    /// drew put into its layer (picture-layer.fxs).</summary>
    private void DrawPictureLayers(CommandList list)
    {
        if (_pictureLayer.IsNone)
        {
            var (shader, _) = _shaders.Create("picture-layer");
            _pictureLayer = _device.CreatePipeline(new PipelineSetup
            {
                Shader = shader, Depth = Everything, Cull = Cull.None, ColorFormats = [MaterialTable.LayerFormat], Label = "picture-layer",
            });
            _device.Destroy(shader);
        }
        Materials.DrawLive(list, _viewPictures!, World!, _pictureLayer, _linear);
    }

    /// <summary>A depth at the picture's size for the layers over the world, made again when the picture's size
    /// changes.</summary>
    private void MakeOverlayDepth()
    {
        if (!_overlayDepth.IsNone)
        {
            var info = _device.InfoOf(_overlayDepth);
            if (info.Width == _outWidth && info.Height == _outHeight) return;
            _device.Destroy(_overlayDepth);
        }
        _overlayDepth = _device.CreateTexture(new TextureDesc
        {
            Width = _outWidth, Height = _outHeight, Format = DepthFormat, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D depth for overlays");
    }

    /// <summary>The "depth for overlays" pass: the world's depth drawn at the picture's size (overlay-depth.fxs).</summary>
    private void OverlayDepth(CommandList list)
    {
        if (_overlayDepthCopy.IsNone)
        {
            var (shader, _) = _shaders.Create("overlay-depth", depthOnly: true);
            _overlayDepthCopy = _device.CreatePipeline(new PipelineSetup
            {
                Shader = shader, Depth = Overwrite, Cull = Cull.None, ColorFormats = [], DepthFormat = DepthFormat, Label = "overlay-depth",
            });
            _device.Destroy(shader);
        }
        var pass = new PassDesc();
        pass.Depth = new DepthAttachment { Texture = _stereo ? _eye.Depth : _overlayDepth, Load = LoadOp.DontCare };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        list.SetPipeline(_overlayDepthCopy);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.Draw(3);
        // What the lens hides is handed to the headset as nothing, as the eye's depth is cleared.
        if (_lens.On) _lens.PaintDepth(list, DepthFormat);
        list.EndPass();
    }

    /// <summary>The picture into the layer's target, or for SMAA into a picture of the target's format that SMAA
    /// draws into the target: the tone pass's pipeline is made for the format the first time it is drawn into.</summary>
    private void Tone(CommandList list)
    {
        var format = ToneFormat();
        if (_lensEffects.On) MakeToneLens(format);
        else MakeTone(format);
        if (_post.SmaaOn)
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _post.TonedFor(format), Load = LoadOp.DontCare };
            list.BeginPass(pass);
        }
        else list.BeginPass(_target.Pass());
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        list.SetPipeline(_lensEffects.On ? _toneLens : _tone);
        BindTone(list);
        if (_lensEffects.On)
        {
            _lensEffects.Bind(list);
            list.SetTexture(0, FrameLight, _linear);
            list.SetTexture(7, _graph.TextureOf(_gDepth), _point);
            list.SetTexture(SlotExposure, _exposureState, _point);
        }
        list.Draw(3);
        if (_lens.On && !_post.SmaaOn) _lens.PaintColour(list, _toneFormat);
        list.EndPass();
        if (!_post.SmaaOn) MarkShadedIn(list);
    }

    /// <summary>The tone pass's pipeline for pictures of <paramref name="format"/>, made where it is not yet.</summary>
    private void MakeTone(Format format)
    {
        if (!_tone.IsNone && format == _toneFormat) return;
        _device.Replace(ref _tone, Raster("tone", format, Everything, default, [], depthTarget: false));
        _toneFormat = format;
        OutputsMade++;
    }

    /// <summary>The same for a camera whose lens changes its picture (tone-lens.fxs).</summary>
    private void MakeToneLens(Format format)
    {
        if (!_toneLens.IsNone && format == _toneLensFormat) return;
        _device.Replace(ref _toneLens, Raster("tone-lens", format, Everything, default, [], depthTarget: false));
        _toneLensFormat = format;
        OutputsMade++;
    }

    /// <summary>Where the frame's picture is done: for the first eye of two, also as that eye's own end. What the lens
    /// hides is left at the clear colour, painted over the picture by the tone pass, or after SMAA drew it.</summary>
    private void MarkShadedIn(CommandList list)
    {
        if (_lens.On && _post.SmaaOn)
        {
            var pass = _target.Pass();
            pass.Colors[0].Load = LoadOp.Keep;
            list.BeginPass(pass);
            list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
            _lens.PaintColour(list, _toneFormat);
            list.EndPass();
        }
        list.Timestamp(MarkShaded);
        if (FirstEye) list.Timestamp(MarkFirstEyeShaded);
    }

    /// <summary>The "mirror" pass: the left eye toned again, into the picture the window shows while a headset shows
    /// the game, of the eye's format and the size the window shows it at, through the tone pass's own pipeline: the
    /// picture holds what the eye does.</summary>
    private void Mirror(CommandList list)
    {
        var size = _device.InfoOf(_mirrorPicture);
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _mirrorPicture, Load = LoadOp.DontCare };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, size.Width, size.Height));
        list.SetPipeline(_tone);
        BindTone(list, mirror: true);
        list.Draw(3);
        // The window shows what the eye does: black where the lens hides it.
        if (_lens.On) _lens.PaintColour(list, _toneFormat);
        list.EndPass();
    }

    /// <summary>What the tone pass reads, for the picture and the mirror alike (tone.fxs): the mirror reads the light
    /// filtered, between its pixels.</summary>
    private void BindTone(CommandList list, bool mirror = false)
    {
        BindView(list);
        BindLighting(list);
        if (mirror) _post.BindMirror(list);
        else _post.Bind(list);
        list.SetTexture(0, FrameLight, mirror ? _linear : _point);
        list.SetTexture(2, _tables.BlueNoise, _point);
        list.SetTexture(3, _localBlurred, _linear);
        list.SetTexture(4, _historyToon[_parity].IsNone ? _nothing : _historyToon[_parity], _point);
        list.SetTexture(5, _post.Glow, _linear);
        list.SetTexture(6, _post.Lookup, _linear);
        list.SetTexture(8, _post.ColorLookup, _linear);
        _toon.BindBlock(list);
    }

    /// <summary>The picture the window mirrors the left eye from, of the eye's <paramref name="format"/> and the size the
    /// window last drawn shows it at, or the eye's before any window was, made again when either changes, and black until
    /// the mirror pass draws it.</summary>
    private void MakeMirrorPicture(Format format)
    {
        var place = MirrorPlace(_windowWidth, _windowHeight, _outWidth, _outHeight);
        var (width, height) = place.Width > 0 && place.Height > 0
            ? ((uint)Math.Max(MathF.Round(place.Width), 1), (uint)Math.Max(MathF.Round(place.Height), 1))
            : (_outWidth, _outHeight);
        if (!_mirrorPicture.IsNone)
        {
            var info = _device.InfoOf(_mirrorPicture);
            if (info.Width == width && info.Height == height && info.Format == format) return;
            _device.Destroy(_mirrorPicture);
        }
        _mirrorPicture = _device.CreateTexture(new TextureDesc
        {
            Width = width, Height = height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D mirror");
        OutputsMade++;
        _clearOnly.Clear();
        _clearOnly.BeginPass(new RenderTarget(default, _mirrorPicture, width, height, Color4.Black).Pass());
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }
}
