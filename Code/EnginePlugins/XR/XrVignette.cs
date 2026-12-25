// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Plugins.XR;

/// <summary>The darkened edge of the view while the player is moved without walking (<see cref="XrTracking3D.Vignette"/>),
/// and the dark over all of it (<see cref="XrTracking3D.Fade"/>), laid over the eyes' pictures.</summary>
internal sealed class XrVignette : IDisposable
{
    /// <summary>Where the dark is full, in degrees from straight ahead, at the least vignette, and over how many degrees it fades in.</summary>
    private const float WidestOpening = 60, Fade = 12;
    /// <summary>The vignette by which the dark is black; less only dims the edge.</summary>
    private const float BlackFrom = 0.25f;

    private readonly CommandList _commands = new(capacity: 8);
    /// <summary>One for each eye, whose blocks are both read by the same frame.</summary>
    private readonly XrPicture<Block>[] _eyes = [new("vignette", over: true), new("vignette", over: true)];

    public void Draw(GraphicsDevice graphics, XrHeadset headset, XrTracking3D view)
    {
        var (strength, fade) = (Math.Clamp(view.Vignette, 0, 1), Math.Clamp(view.Fade, 0, 1));
        if (strength == 0 && fade == 0) return;
        var full = float.DegreesToRadians(float.Lerp(WidestOpening, Math.Clamp(view.VignetteOpening, Fade, WidestOpening), strength));
        var opening = new Vector4(MathF.Tan(full - float.DegreesToRadians(Fade)), MathF.Tan(full), Math.Min(strength / BlackFrom, 1), fade);
        var colour = view.VignetteColor.LinearRgb;
        _commands.Clear();
        for (var eye = 0; eye < XrHeadset.EyeCount; eye++)
        {
            ref readonly var seen = ref headset.Eye(eye);
            var lens = new Vector4(MathF.Tan(seen.Lens.Left), MathF.Tan(seen.Lens.Right), MathF.Tan(seen.Lens.Up), MathF.Tan(seen.Lens.Down));
            _eyes[eye].Draw(graphics, _commands, seen.Color, headset.EyeFormat, new Block { Lens = lens, Opening = opening, Colour = new Vector4(colour, 0) });
        }
        graphics.Device.Submit(_commands);
    }

    public void Dispose()
    {
        foreach (var eye in _eyes) eye.Dispose();
    }

    /// <summary>The block vignette.fxs reads.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public Vector4 Lens, Opening, Colour;
    }
}
