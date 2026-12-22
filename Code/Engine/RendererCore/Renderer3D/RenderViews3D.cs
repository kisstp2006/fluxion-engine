// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The cameras that draw into pictures of their own (<see cref="RenderView3D"/>): a renderer for each, which
/// draws the scene its owner has gathered and uploaded, after the owner's frame, through its camera into its picture,
/// and says so to the graphics device's views. A picture is let go with its view. The picture shown stays as it is while
/// the next is drawn beside it, so that a headset's two eyes, drawn before and after it, see the same.</summary>
internal sealed class RenderViews3D(SceneRenderer3D owner, ResourceManager resources) : IDisposable
{
    private sealed class View(SceneRenderer3D renderer)
    {
        public readonly SceneRenderer3D Renderer = renderer;
        /// <summary>The picture shown, and the one drawn next.</summary>
        public Texture Shown, Drawn;
        public uint Width, Height;
        /// <summary>The last frames its camera had a view in, and was drawn in.</summary>
        public long AskedFrame, DrawnFrame;
    }

    private readonly Dictionary<EntityId, View> _views = [];
    private readonly List<(EntityId Id, uint Width, uint Height)> _asked = [];
    private readonly List<EntityId> _resting = [];
    private readonly List<EntityId> _gone = [];
    private GraphicsDevice? _graphics;
    private long _frame;

    public IEnumerable<SceneRenderer3D> Renderers => _views.Values.Select(view => view.Renderer);

    public void Render(GraphicsDevice graphics, GameWorld world)
    {
        _graphics = graphics;
        _frame++;
        _asked.Clear();
        _resting.Clear();
        foreach (var chunk in world.Entities.Query<Camera3D, RenderView3D>())
        {
            var asked = chunk.Column<RenderView3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < asked.Length; row++)
                if (asked[row].Active) _asked.Add((entities[row], Math.Max(asked[row].Width, 1), Math.Max(asked[row].Height, 1)));
                else _resting.Add(entities[row]);
        }
        var madeOne = false;
        foreach (var (id, width, height) in _asked)
        {
            if (!_views.TryGetValue(id, out var view))
            {
                // Making a view's renderer takes long: those of a scene with many cameras come one a frame.
                if (madeOne && !SceneRenderer3D.Repeatable) continue;
                madeOne = true;
                _views[id] = view = new View(new SceneRenderer3D(graphics, resources, owner.Path, owner) { ViewOf = id });
            }
            if (view.Width != width || view.Height != height)
            {
                graphics.Views.Forget(id);
                DestroyPictures(graphics.Device, view);
                (view.Shown, view.Drawn) = (MakePicture(graphics.Device, width, height), MakePicture(graphics.Device, width, height));
                (view.Width, view.Height) = (width, height);
            }
            view.AskedFrame = view.DrawnFrame = _frame;
            view.Renderer.World = world;
            owner.CopySettingsTo(view.Renderer);
            view.Renderer.Render(graphics, new RenderTarget(default, view.Drawn, width, height, Color4.Black));
        }
        // One not active keeps its last picture, and its renderer for when it is active again.
        foreach (var id in _resting)
            if (_views.TryGetValue(id, out var resting)) resting.AskedFrame = _frame;
        _gone.Clear();
        foreach (var (id, view) in _views)
            if (view.AskedFrame != _frame) _gone.Add(id);
        foreach (var id in _gone) Remove(id);
    }

    /// <summary>Shows the pictures <see cref="Render"/> drew last.</summary>
    public void Show(GraphicsDevice graphics)
    {
        foreach (var (id, view) in _views)
        {
            if (view.DrawnFrame != _frame) continue;
            (view.Shown, view.Drawn) = (view.Drawn, view.Shown);
            graphics.Views.Publish(id, view.Shown, view.Width, view.Height);
        }
    }

    private static Texture MakePicture(Device device, uint width, uint height) => device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    }, label: "3D render view");

    private static void DestroyPictures(Device device, View view)
    {
        if (!view.Shown.IsNone) device.Destroy(view.Shown);
        if (!view.Drawn.IsNone) device.Destroy(view.Drawn);
    }

    private void Remove(EntityId id)
    {
        var view = _views[id];
        _graphics?.Views.Forget(id);
        if (_graphics is { } graphics) DestroyPictures(graphics.Device, view);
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
