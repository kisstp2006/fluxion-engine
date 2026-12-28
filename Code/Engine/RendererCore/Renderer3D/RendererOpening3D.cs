// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// A 3D renderer on its way, made by <see cref="SceneRenderer3D.Begin"/>, for a program whose window must not stand still
/// meanwhile: its shaders are compiled and its tables worked out beside the frames, and then it is made on the thread that
/// asks, a time at a go, and has drawn one empty picture, so that the first real one is as quick as those after it.
/// <code>
/// opening ??= SceneRenderer3D.Begin(graphics, resources);
/// // Each frame, until it is there:
/// if (opening.Continue(TimeSpan.FromMilliseconds(8))) renderer = opening.Renderer;
/// </code>
/// </summary>
public sealed class RendererOpening3D : IDisposable
{
    /// <summary>The side of the empty picture, in pixels: enough for every pass to run.</summary>
    private const uint FirstPictureSide = 64;

    private readonly GraphicsDevice _graphics;
    private readonly Task _beside;
    private readonly WorkInTurns _making;
    /// <summary>The renderer from when it is made, and whether it has drawn its empty picture too.</summary>
    private SceneRenderer3D? _made;
    private bool _isThere;

    internal RendererOpening3D(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path)
    {
        _graphics = graphics;
        _beside = SceneRenderer3D.CompileAhead(graphics);
        _making = new WorkInTurns(() =>
        {
            _made = new SceneRenderer3D(graphics, resources, path) { NeverWaits = true };
            DrawNothing(_made);
            _isThere = true;
        });
    }

    /// <summary>Whether what is done beside the frames goes on still: a minute, the first time on a computer.</summary>
    public bool IsCompiling => !_beside.IsCompleted;

    /// <summary>The renderer once <see cref="Continue"/> said it is there, and from then on its asker's to dispose; null before.</summary>
    public SceneRenderer3D? Renderer => _making.Finished && _isThere ? _made : null;

    /// <summary>Goes on for about <paramref name="time"/>, on the thread the graphics device belongs to: true once
    /// <see cref="Renderer"/> is there. <see cref="Timeout.InfiniteTimeSpan"/> waits for it. Throws
    /// <see cref="NotSupportedException"/> where the device draws nothing in 3D, and
    /// whatever else went wrong, each time it is asked.</summary>
    public bool Continue(TimeSpan time)
    {
        if (time == Timeout.InfiniteTimeSpan) Task.WaitAny(_beside);
        // What did not compile beside is said by the renderer as it asks for it.
        return _beside.IsCompleted && _making.Continue(time);
    }

    private void DrawNothing(SceneRenderer3D renderer)
    {
        using var nothing = new GameWorld(new FrameTime(0));
        nothing.ModuleOrAdd<Scene3D>();
        var picture = _graphics.Device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2, Width = FirstPictureSide, Height = FirstPictureSide, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget,
        }, label: "3D first picture");
        try
        {
            renderer.Render(nothing, new ViewCamera3D(), new RenderTarget(default, picture, FirstPictureSide, FirstPictureSide, default(Color4)));
        }
        finally
        {
            _graphics.Device.Destroy(picture);
        }
    }

    /// <summary>Lets go of a renderer that never came to be, half-made or failed, at once: what is left to make of it is not made. One that is
    /// there already is left to who asked.</summary>
    public void Dispose()
    {
        if (Renderer is not null) return;
        _making.GiveUp();
        _made?.Dispose();
        _made = null;
    }
}
