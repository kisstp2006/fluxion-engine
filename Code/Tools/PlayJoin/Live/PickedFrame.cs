// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Color = Fluxion.DebugDraw.Color;

namespace Fluxion.PlayJoin.Live;

/// <summary>The lines round what is picked, over the game's picture. They are there only while the game is held still or seen by a free camera, as they would be
/// in the way of who plays.</summary>
internal sealed class PickedFrame(GameApplication application, LiveThings things) : RenderLayer, IDisposable
{
    /// <summary>At 96 dots an inch.</summary>
    private const float Width = 1.5f, ShadowWidth = 3.5f;
    private static readonly Color Shadow = Color.Black.WithAlpha(0.45f);

    private readonly Canvas _canvas = new();
    private readonly List<Entity> _picked = [];
    private readonly List<(Vector2 From, Vector2 To)> _edges = [];
    private Renderer? _renderer;
    private bool _isThere;

    public uint Accent { get; set; } = 0xFFA028;

    public override int Order => RenderOrder.Tools;

    /// <summary>Has the lines be there, or not.</summary>
    public void Show(bool wanted)
    {
        if (wanted == _isThere || application.Graphics is not { } graphics) return;
        _isThere = wanted;
        if (wanted) graphics.AddLayer(this);
        else graphics.RemoveLayer(this);
        application.DrawAgain();
    }

    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        _edges.Clear();
        things.PickedNow(_picked);
        foreach (var thing in _picked)
        {
            if (thing.World.TryGetModule<Viewpoint3D>(out var space)) space.Things?.EdgesOf(thing, _edges);
            if (thing.World.TryGetModule<Viewpoint2D>(out var flat)) flat.Things?.EdgesOf(thing, _edges);
        }
        _canvas.Clear();
        var scale = application.Window?.ContentScale.X ?? 1;
        // Seen on what is as bright as they are, too.
        Draw(ShadowWidth * scale, Shadow);
        Draw(Width * scale, Color.Hex(Accent));
        _renderer ??= new(graphics.Device, new RendererOptions(GraphicsDevice.ColorFormat));
        _renderer.Draw(_canvas, new Target(target.Texture, target.Surface, default, target.Clear), new View(Matrix4x4.Identity, target.Width, target.Height));
    }

    private void Draw(float width, Color color)
    {
        var pen = _canvas.Pen().Screen().With(width: width);
        foreach (var (from, to) in _edges) pen.Line2D(from, to, color);
    }

    public void Dispose()
    {
        Show(false);
        _renderer?.Dispose();
        _renderer = null;
    }
}
