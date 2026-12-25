// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

// The world's flat mirrors: what they show drawn between the frame's passes, and their glass; and this renderer drawing what one shows.
public sealed partial class SceneRenderer3D
{
    /// <summary>What the world's mirrors show the eyes this renderer draws, and the second eye it owns; none where it draws a mirror's, a
    /// render view's or a probe's picture itself.</summary>
    private readonly MirrorViews3D? _mirrorViews;
    /// <summary>The viewer mirrored in the glass whose picture this renderer draws, in place of a camera of the world.</summary>
    private MirroredCamera3D? _mirrored;
    /// <summary>Whether the exposure is another renderer's, which lets go of it.</summary>
    private bool _exposedByOwner;
    private int _mirrorDepthPass, _mirrorViewsPass, _mirrorLightPass, _mirroredPass;

    internal Device Device => _device;
    internal MirrorViews3D? MirrorViews => _mirrorViews;

    /// <summary>The next frame is drawn as a first one: this one's camera was elsewhere.</summary>
    internal void StartOver() => ForgetFrames();

    /// <summary>Draws the world of <paramref name="world"/>, which its owner has gathered and uploaded, as <paramref name="camera"/> sees
    /// it in a mirror: <see cref="GatheredLight"/> is what it saw, in its owner's exposure and at rest to be read.</summary>
    internal void DrawMirrored(GraphicsDevice graphics, GameWorld world, in MirroredCamera3D camera, uint width, uint height)
    {
        World = world;
        _owner!.CopySettingsTo(this);
        // The antialiasing says whether frames are gathered; the edges of what is not are smoothed in the picture the glass is part of.
        Antialiasing = _owner.Antialiasing;
        _mirrored = camera;
        Draw(graphics, new RenderTarget(default, default, width, height, null));
    }

    /// <summary>The pipelines that draw mirrors' glass: into the prepass, and over the frame's light.</summary>
    internal (Pipeline Depth, Pipeline Light) MakeGlass(string depth, string light) =>
        (Raster(depth, PrepassFormat, Prepass, default, []), Raster(light, LightFormat, Shading, default, []));

    /// <summary>The mirrors' glass: into the prepass's depth, normals and motion, or over the frame's light where that left it in front,
    /// after the fog, which the light it shows has all of already.</summary>
    private void DrawMirrorGlass(CommandList list, bool prepass)
    {
        if (prepass) list.BeginPass(PrepassTargets(GpuConstants.SecondPhase));
        else
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
            pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
            list.BeginPass(pass);
        }
        list.SetViewport(new Viewport(0, 0, _width, _height));
        MirrorsSeen!.DrawGlass(list, _bindView, prepass ? null : _linear);
        list.EndPass();
    }

    /// <summary>The mirrors this renderer's eye looks into: its own, or for a second eye its owner's.</summary>
    private MirrorViews3D? MirrorsSeen => _mirrorViews ?? (_eyeGi is not null ? _owner!._mirrorViews : null);
}
