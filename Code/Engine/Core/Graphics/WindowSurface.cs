// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>One more window drawn by a device that has its own already: a tool's panel torn out, a second player's screen.
/// Everything on the device can be drawn into it. Not with OpenGL, whose device draws into the one window it was made with.
/// <code>
/// using var beside = new WindowSurface(graphics, (nint)window.NativeHandle, 640, 480);
/// panels.Draw(commands, beside.Target(Color4.Black), seconds);
/// beside.Present();
/// </code></summary>
public sealed class WindowSurface : IDisposable
{
    private readonly Device _device;
    private readonly Surface _surface;

    /// <param name="graphics">The device that draws into it.</param>
    /// <param name="nativeWindow">The window, as its system names it.</param>
    /// <param name="width">Its inside, in pixels.</param>
    /// <param name="height">Its inside, in pixels.</param>
    /// <param name="waits">Whether showing a frame waits for the screen. Leave it off where another window waits already: each
    /// that does takes a turn of the screen's.</param>
    public WindowSurface(GraphicsDevice graphics, nint nativeWindow, uint width, uint height, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        _device = graphics.Device;
        if (GlContext.IsGlBackend(_device.Backend)) throw new NotSupportedException("OpenGL draws into one window only");
        (Width, Height) = (Math.Max(width, 1), Math.Max(height, 1));
        _surface = _device.CreateSurface(new SurfaceDesc
        {
            NativeWindow = nativeWindow, Width = Width, Height = Height, PresentMode = waits ? PresentMode.Enabled : PresentMode.Disabled,
        });
    }

    public uint Width { get; private set; }
    public uint Height { get; private set; }

    /// <summary>What a layer or a renderer draws a frame of the window into, over <paramref name="clear"/>, or over what this
    /// frame drew before for none.</summary>
    public RenderTarget Target(Color4? clear) => new(_surface, default, Width, Height, clear);

    /// <summary>The window's new size in pixels; nothing changes for one with no inside, as when it is minimised.</summary>
    public void Resize(uint width, uint height)
    {
        if (width == 0 || height == 0 || (width, height) == (Width, Height)) return;
        (Width, Height) = (width, height);
        _device.Resize(_surface, width, height);
    }

    /// <summary>Shows what was drawn.</summary>
    public void Present() => _device.Present(_surface);

    public void Dispose() => _device.Destroy(_surface);
}
