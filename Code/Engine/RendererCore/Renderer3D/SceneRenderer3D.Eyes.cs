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

// The renderer's frame into the window or a headset's two eyes, and the window's mirror of an eye.
public sealed partial class SceneRenderer3D
{
    /// <summary>The frame into the window, or its mirror of the left eye while <see cref="Mirroring"/>: the window's size
    /// and format kept for the mirror to be made for.</summary>
    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        (_windowWidth, _windowHeight) = (target.Width, target.Height);
        _windowFormat = !target.Texture.IsNone ? _device.InfoOf(target.Texture).Format : GraphicsDevice.ColorFormat;
        if (Mirroring) DrawMirror(target);
        else Draw(graphics, target);
    }

    /// <summary>The largest rectangle of the eye's shape centred in the window; empty when either has no area.</summary>
    internal static Viewport MirrorPlace(uint windowWidth, uint windowHeight, uint eyeWidth, uint eyeHeight)
    {
        if (windowWidth == 0 || windowHeight == 0 || eyeWidth == 0 || eyeHeight == 0) return default;
        // As wide as the window where the window is the taller in shape, else as tall.
        var (width, height) = (ulong)windowWidth * eyeHeight <= (ulong)windowHeight * eyeWidth
            ? ((float)windowWidth, (float)((double)windowWidth * eyeHeight / eyeWidth))
            : ((float)((double)windowHeight * eyeWidth / eyeHeight), (float)windowHeight);
        return new Viewport((windowWidth - width) / 2, (windowHeight - height) / 2, width, height);
    }

    /// <summary>The window cleared black and the left eye last drawn shown in it, keeping its shape (mirror.fxs).</summary>
    private void DrawMirror(in RenderTarget target)
    {
        _clearOnly.Clear();
        var pass = target.Pass();
        (pass.Colors[0].Load, pass.Colors[0].ClearColor) = (LoadOp.Clear, Color4.Black);
        _clearOnly.BeginPass(pass);
        var info = _mirrorPicture.IsNone ? default : _device.InfoOf(_mirrorPicture);
        var place = MirrorPlace(target.Width, target.Height, info.Width, info.Height);
        if (place.Width > 0 && place.Height > 0)
        {
            MakeMirrorPipeline(_windowFormat);
            _clearOnly.SetViewport(place);
            _clearOnly.SetPipeline(_mirror);
            _clearOnly.SetTexture(0, _mirrorPicture, _linear);
            _clearOnly.Draw(3);
        }
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    /// <summary>The pipeline that draws the mirror into a window of <paramref name="format"/>, made where it is not yet.</summary>
    private void MakeMirrorPipeline(Format format)
    {
        if (!_mirror.IsNone && format == _mirrorFormat) return;
        var (shader, _) = _shaders.Create("mirror");
        _device.Replace(ref _mirror, _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Depth = Everything, Cull = Cull.None, ColorFormats = [format], Label = "mirror",
        }));
        _device.Destroy(shader);
        _mirrorFormat = format;
        OutputsMade++;
    }

    /// <summary>Draws the current camera's scene for two eyes, this renderer the left, <see cref="SecondEye"/> the
    /// right; false with no world or camera, when the eyes are cleared. <paramref name="near"/> and
    /// <paramref name="far"/> are the planes the eyes were projected with, in metres of
    /// their play space, whatever the scale of the rig the camera hangs from.</summary>
    public bool RenderEyes(GraphicsDevice graphics, in StereoEye3D left, in StereoEye3D right, out float near, out float far)
    {
        // The second eye first: the left eye works out what both read, once it is known how large both are.
        var second = MakeSecondEye(graphics);
        SizeToEye(left, MakesNow);
        second.SizeToEye(right, second.MakesNow);
        var drawn = DrawEye(graphics, left, right);
        (near, far) = (_camera.Near / _worldPerMetre, _camera.Far / _worldPerMetre);
        drawn &= second.DrawEye(graphics, right);
        _views!.Show(graphics);
        return drawn;
    }

    /// <summary>Makes ready what <see cref="RenderEyes"/> draws eyes of <paramref name="left"/>'s and
    /// <paramref name="right"/>'s sizes, in images of <paramref name="format"/>, with, so that the first frame drawn for
    /// them waits on none of it: the second eye; both renderers sized to their eyes with their passes' targets made and
    /// their tone pass's pipeline for the eyes' format; the fog's grid where the world drew one last; and, for the window
    /// last drawn, the mirror's picture, black until an eye is drawn, and its pipeline. The eyes' images are not read.</summary>
    public void PrepareEyes(GraphicsDevice graphics, in StereoEye3D left, in StereoEye3D right, Format format)
    {
        var second = MakeSecondEye(graphics);
        SizeForEye(left, format);
        second.SizeForEye(right, format);
        second.HoldAs(this);
        // The fog's grid, where the world drew one last: each eye's integrated grid and the cells both read, or each eye's
        // own grid whole.
        if (_fog.GridOn && second._fog.HasPartner && SharedFogCells(left, right) is { } cells)
        {
            _fog.MakeIntegratedFor(_width, _height);
            second._fog.MakeIntegratedFor(second._width, second._height);
            _fog.HoldCells(cells.Across, cells.Down);
        }
        else if (_fog.GridOn)
        {
            _fog.MakeFor(_width, _height);
            second._fog.MakeFor(second._width, second._height);
        }
        if (_windowWidth == 0 || _windowHeight == 0) return;
        MakeMirrorPicture(format);
        MakeMirrorPipeline(_windowFormat);
    }

    /// <summary><see cref="SecondEye"/>, made the first time, with this renderer's world and settings.</summary>
    private SceneRenderer3D MakeSecondEye(GraphicsDevice graphics)
    {
        if (SecondEye is null)
        {
            SecondEye = new SceneRenderer3D(graphics, _resources, Path, this, secondEye: true);
        }
        SecondEye.World = World;
        CopySettingsTo(SecondEye);
        // The antialiasing says whether frames are gathered too: TemporalAntialiasing is read from it.
        SecondEye.Antialiasing = Antialiasing;
        SecondEye.Output = Output;
        SecondEye.PaperWhite = PaperWhite;
        SecondEye.Peak = Peak;
        return SecondEye;
    }

    /// <summary>The cells of the fog both eyes read, made ahead of their frames: those of their view where the runtime has
    /// said what <paramref name="left"/> and <paramref name="right"/> see, and none where that view is too wide to share;
    /// before it has, as many as a headset's eyes are likely to want, the view worked out once all the same for eyes that
    /// look ahead and see a right angle, so that the first frame runs none of it for the first time.</summary>
    private (uint Across, uint Down)? SharedFogCells(in StereoEye3D left, in StereoEye3D right)
    {
        var seen = FogView.Sees(left) && FogView.Sees(right);
        var view = FogView.Between(new Camera3D(), Core.Spatial.Transform3D.At(Vector3.Zero), seen ? left : left with { Lens = RightAngle, Rotation = Quaternion.Identity },
            seen ? right : right with { Lens = RightAngle, Rotation = Quaternion.Identity }, DrawnShare, _frame, _fog.WorkedCells, _fog.CellPixels);
        return seen ? view?.Cells : FogView.Likely(_width, _height, _fog.CellPixels);
    }

    /// <summary>A lens that sees a right angle across and down.</summary>
    private static readonly FieldOfView3D RightAngle = new(-MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, -MathF.PI / 4);

    /// <summary>The renderer sized as <see cref="Draw"/> sizes it for <paramref name="eye"/>, its graph's targets made
    /// where that changed them, and the tone pass's pipeline for images of <paramref name="format"/>.</summary>
    private void SizeForEye(in StereoEye3D eye, Format format)
    {
        SizeToEye(eye, now: true);
        if (!_graph.Compiled) _graph.Compile();
        MakeTone(format);
        // The lens's hidden area placed on the eye's picture, and its pipelines.
        _lens.Ready(eye, _width, _height, DepthFormat, format);
    }

    /// <summary>The renderer sized as <see cref="Draw"/> sizes it for <paramref name="eye"/>, what its frames are gathered in made at once
    /// if <paramref name="now"/>.</summary>
    private void SizeToEye(in StereoEye3D eye, bool now)
    {
        var scene = World is { } world && world.TryGetModule<Scene3D>(out var found) ? found : null;
        // An eye's frames are always jittered, so they are upscaled wherever the antialiasing gathers them.
        var gathers = HoldHistory(TemporalAntialiasing && (scene?.DebugView ?? DebugView3D.None) == DebugView3D.None, now);
        SizeTo(eye.Width, eye.Height, gathers && _renderScale < 1);
    }

    /// <summary>Sizes the frame for a picture <paramref name="outWidth"/> by <paramref name="outHeight"/>, the world drawn
    /// smaller by the render scale where <paramref name="upscaled"/>; nothing is made again for the same sizes.</summary>
    private void SizeTo(uint outWidth, uint outHeight, bool upscaled)
    {
        _upscaled = upscaled;
        var (width, height) = upscaled
            ? ((uint)Math.Max(MathF.Round(outWidth * _renderScale), 1), (uint)Math.Max(MathF.Round(outHeight * _renderScale), 1))
            : (outWidth, outHeight);
        if (width != _width || height != _height || outWidth != _outWidth || outHeight != _outHeight)
            Resize(width, height, outWidth, outHeight);
    }

    /// <summary>Lets go of what <see cref="RenderEyes"/> made: the second eye's renderer and the window's mirror
    /// picture. Drawing eyes again makes them again.</summary>
    public void ReleaseEyes()
    {
        SecondEye?.Dispose();
        SecondEye = null;
        _mirrorViews?.ReleaseSecondEye();
        _device.Release(ref _mirrorPicture);
    }

    /// <summary>The frame for <paramref name="eye"/>; its shadows and its fog's grid seen around both it and
    /// <paramref name="paired"/> where that is given.</summary>
    private bool DrawEye(GraphicsDevice graphics, in StereoEye3D eye, StereoEye3D? paired = null)
    {
        (_stereo, _eye, _pairedEye) = (true, eye, paired);
        try
        {
            return Draw(graphics, new RenderTarget(default, eye.Color, eye.Width, eye.Height, Color4.Black));
        }
        finally
        {
            (_stereo, _eye, _pairedEye) = (false, default, null);
        }
    }

    /// <summary>How much of the picture's size the world is drawn at, across and down.</summary>
    private Vector2 DrawnShare => new((float)_width / Math.Max(_outWidth, 1), (float)_height / Math.Max(_outHeight, 1));

    /// <summary>Reads <paramref name="owner"/>'s exposure in place of this renderer's own, as a second eye does and what draws
    /// a mirror's picture: they show the world alike.</summary>
    private void ReadExposureOf(SceneRenderer3D owner)
    {
        _device.Destroy(_exposureState);
        (_exposureState, _exposedByOwner) = (owner._exposureState, true);
    }

    /// <summary>Gives <paramref name="other"/>, a second eye or a render view, what <see cref="Use"/> sets, but for the
    /// light from everywhere's, which it reads from this renderer: a setter that makes something again does so only on a
    /// change.</summary>
    internal void CopySettingsTo(SceneRenderer3D other)
    {
        other.RenderScale = RenderScale;
        other.ShadowAtlasSize = ShadowAtlasSize;
        other.ShadowFilter = ShadowFilter;
        other.ShadowMomentsWanted = ShadowMomentsWanted;
        other.MostShadowedLights = MostShadowedLights;
        other.MostSunCascades = MostSunCascades;
        other.ContactShadows = ContactShadows;
        other._fog.CellPixels = _fog.CellPixels;
        other._post.FocusSamples = _post.FocusSamples;
        other._post.BlurSamples = _post.BlurSamples;
        other._post.GlowLevels = _post.GlowLevels;
        other._post.GlowStart = _post.GlowStart;
        other._post.SmaaSearch = _post.SmaaSearch;
    }
}
