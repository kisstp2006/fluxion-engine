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
        /// <summary>Whether the picture shown was drawn at this size.</summary>
        public bool HasPicture;
        /// <summary>The share of the picture shown that stays in the next, for the shader.</summary>
        public GpuBuffer Share;
        /// <summary>The last frames its camera had a view in, and was drawn in.</summary>
        public long AskedFrame, DrawnFrame;
    }

    private readonly Dictionary<EntityId, View> _views = [];
    private readonly List<(EntityId Id, uint Width, uint Height, float Persistence)> _asked = [];
    private readonly List<EntityId> _resting = [];
    private readonly List<EntityId> _gone = [];
    private GraphicsDevice? _graphics;
    /// <summary>The world whose views these are.</summary>
    private GameWorld? _world;
    private KeptPictures3D? _kept;
    private long _frame;

    public IEnumerable<SceneRenderer3D> Renderers => _views.Values.Select(view => view.Renderer);

    public void Render(GraphicsDevice graphics, GameWorld world)
    {
        // The views of one world are not another's, though their entities have the same ids.
        if (!ReferenceEquals(world, _world)) RemoveAll();
        (_graphics, _world) = (graphics, world);
        _frame++;
        _asked.Clear();
        _resting.Clear();
        foreach (var chunk in world.Entities.Query<Camera3D, RenderView3D>())
        {
            var asked = chunk.Column<RenderView3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < asked.Length; row++)
                if (asked[row].Enabled)
                    _asked.Add((entities[row], Math.Max(asked[row].Width, 1), Math.Max(asked[row].Height, 1),
                                Math.Clamp(asked[row].Persistence, 0, RenderView3D.MaxPersistence)));
                else _resting.Add(entities[row]);
        }
        var madeOne = false;
        foreach (var (id, width, height, persistence) in _asked)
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
                graphics.Views.Forget(world.EntityOf(id));
                DestroyPictures(graphics.Device, view);
                (view.Shown, view.Drawn) = (MakePicture(graphics.Device, width, height), MakePicture(graphics.Device, width, height));
                (view.Width, view.Height, view.HasPicture) = (width, height, false);
            }
            view.AskedFrame = view.DrawnFrame = _frame;
            view.Renderer.World = world;
            owner.CopySettingsTo(view.Renderer);
            view.Renderer.Render(graphics, new RenderTarget(default, view.Drawn, width, height, Color4.Black));
            if (persistence > 0 && view.HasPicture) Keep(graphics, view, persistence);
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
            view.HasPicture = true;
            graphics.Views.Publish(_world!.EntityOf(id), view.Shown, view.Width, view.Height);
        }
    }

    /// <summary>Leaves a share of the picture shown in the one just drawn.</summary>
    private void Keep(GraphicsDevice graphics, View view, float persistence)
    {
        _kept ??= new KeptPictures3D(graphics);
        if (view.Share.IsNone) view.Share = _kept.MakeShare();
        _kept.Keep(view.Shown, view.Drawn, view.Width, view.Height, persistence, view.Share);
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
        _graphics?.Views.Forget(_world!.EntityOf(id));
        if (_graphics is { } graphics)
        {
            DestroyPictures(graphics.Device, view);
            if (!view.Share.IsNone) graphics.Device.Destroy(view.Share);
        }
        view.Renderer.Dispose();
        _views.Remove(id);
    }

    private void RemoveAll()
    {
        _gone.Clear();
        _gone.AddRange(_views.Keys);
        foreach (var id in _gone) Remove(id);
    }

    public void Dispose()
    {
        RemoveAll();
        _kept?.Dispose();
    }
}
