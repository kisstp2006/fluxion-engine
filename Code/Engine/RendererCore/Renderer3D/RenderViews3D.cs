// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The cameras that draw into pictures of their own (<see cref="RenderView3D"/>): a renderer for each, which
/// draws the scene its owner has gathered and uploaded, after the owner's frame, through its camera into its picture,
/// and says so to the graphics device's views. A picture is let go with its view.</summary>
internal sealed class RenderViews3D(SceneRenderer3D owner, ResourceManager resources) : IDisposable
{
    private sealed class View(SceneRenderer3D renderer)
    {
        public readonly SceneRenderer3D Renderer = renderer;
        public Texture Picture;
        public uint Width, Height;
        public long Frame;
    }

    private readonly Dictionary<EntityId, View> _views = [];
    private readonly List<(EntityId Id, uint Width, uint Height)> _asked = [];
    private readonly List<EntityId> _kept = [], _gone = [];
    private GraphicsDevice? _graphics;
    private long _frame;

    public void Render(GraphicsDevice graphics, GameWorld world)
    {
        _graphics = graphics;
        _frame++;
        _asked.Clear();
        _kept.Clear();
        foreach (var chunk in world.Entities.Query<Camera3D, RenderView3D>())
        {
            var asked = chunk.Column<RenderView3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < asked.Length; row++)
                if (asked[row].Active) _asked.Add((entities[row], Math.Max(asked[row].Width, 1), Math.Max(asked[row].Height, 1)));
                else _kept.Add(entities[row]);
        }
        foreach (var (id, width, height) in _asked)
        {
            if (!_views.TryGetValue(id, out var view))
                _views[id] = view = new View(new SceneRenderer3D(graphics, resources, owner.Path, owner) { ViewOf = id });
            if (view.Picture.IsNone || view.Width != width || view.Height != height)
            {
                if (!view.Picture.IsNone) graphics.Device.Destroy(view.Picture);
                view.Picture = graphics.Device.CreateTexture(new TextureDesc
                {
                    Width = width, Height = height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
                }, label: "3D render view");
                (view.Width, view.Height) = (width, height);
                graphics.Views.Publish(id, view.Picture, width, height);
            }
            view.Frame = _frame;
            view.Renderer.World = world;
            view.Renderer.Render(graphics, new RenderTarget(default, view.Picture, width, height, Color4.Black));
        }
        // One that rests keeps the last picture it drew.
        foreach (var id in _kept)
            if (_views.TryGetValue(id, out var resting)) resting.Frame = _frame;
        _gone.Clear();
        foreach (var (id, view) in _views)
            if (view.Frame != _frame) _gone.Add(id);
        foreach (var id in _gone) Remove(id);
    }

    private void Remove(EntityId id)
    {
        var view = _views[id];
        _graphics?.Views.Forget(id);
        if (!view.Picture.IsNone) _graphics?.Device.Destroy(view.Picture);
        view.Renderer.Dispose();
        _views.Remove(id);
    }

    public void Dispose()
    {
        _gone.Clear();
        _gone.AddRange(_views.Keys);
        foreach (var id in _gone) Remove(id);
    }
}
