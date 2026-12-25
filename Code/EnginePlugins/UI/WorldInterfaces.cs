// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Renderer2D;
using Fluxion.RendererCore.UI;
using Fluxion.Rhi;

namespace Fluxion.Plugins.UI;

/// <summary>Renders the interfaces of separate 2D worlds before the main view.</summary>
internal sealed class WorldInterfaces(
    GameApplication application, GraphicsDevice graphics, InterfaceRenderer renderer, InterfaceAssets assets, Func<SceneThemes> themes, IReadOnlyList<ControlKind> kinds) : IDisposable
{
    private sealed class Surface(Ui layout, ControlTree controls, Texture texture, uint width, uint height)
    {
        public readonly Ui Layout = layout;
        public readonly ControlTree Controls = controls;
        public Texture Texture = texture;
        public uint Width = width, Height = height;
        public TextureId SpriteTexture;
        public TextureFilter Filter;
        public bool Pressing, WasDown;
        public bool Open;
        public Vector2 Pointer = new(-1, -1);
    }

    private readonly Dictionary<EntityId, Surface> _surfaces = [];
    /// <summary>The textures shown of views drawn elsewhere, by the entity that draws each.</summary>
    private readonly Dictionary<Entity, Texture> _views = [];
    /// <summary>The same, as sprites show them.</summary>
    private readonly Dictionary<Entity, (Texture Drawn, TextureId Sprite)> _spriteViews = [];
    private readonly List<EntityId> _removed = [];
    private GameWorld? _world;
    private Graphics2D? _graphics2D;
    private EntityId _drawing;

    /// <summary>The picture <paramref name="drawer"/> draws: a separate 2D world's, or that of anything else that publishes
    /// one, such as a 3D camera with a picture of its own.</summary>
    public InterfaceAssets.Picture? PictureOf(Entity drawer)
    {
        if (SurfaceOf(drawer) is { } surface) return assets.External(surface.Texture, surface.Width, surface.Height);
        var drawn = graphics.Views.TryGet(drawer, out var view);
        // One drawn at a new size has a new texture.
        if (_views.TryGetValue(drawer, out var before) && (!drawn || before != view.Texture))
        {
            assets.ForgetExternal(before);
            _views.Remove(drawer);
        }
        if (!drawn) return null;
        _views[drawer] = view.Texture;
        return assets.External(view.Texture, view.Width, view.Height);
    }

    /// <summary>The surface of a separate 2D world of the running state's; another world's entity of the same id has none.</summary>
    private Surface? SurfaceOf(Entity drawer) =>
        !drawer.IsNone && ReferenceEquals(drawer.World, _world) ? _surfaces.GetValueOrDefault(drawer.Id) : null;

    public Ui? LayoutOf(Entity entity)
    {
        var root = World2DOwnership.Of(entity);
        return !root.IsNone && _surfaces.TryGetValue(root.Id, out var surface) ? surface.Layout : null;
    }

    /// <summary>What a sprite shows of a separate 2D world, or of a 3D camera with a picture of its own.</summary>
    private TextureId? SpritePicture(Entity drawer)
    {
        if (SurfaceOf(drawer) is { } surface) return drawer.Id != _drawing && !surface.SpriteTexture.IsNone ? surface.SpriteTexture : null;
        var drawn = graphics.Views.TryGet(drawer, out var view);
        if (_spriteViews.TryGetValue(drawer, out var held))
        {
            if (drawn && held.Drawn == view.Texture) return held.Sprite;
            _graphics2D!.Textures.Release(held.Sprite);
            _spriteViews.Remove(drawer);
        }
        if (!drawn) return null;
        var sprite = _graphics2D!.Textures.Attach(view.Texture, view.Width, view.Height);
        _spriteViews[drawer] = (view.Texture, sprite);
        return sprite;
    }

    public void Update(float seconds, Ui screen)
    {
        if (_world is null || application.State?.World != _world) return;
        foreach (var (id, surface) in _surfaces)
        {
            if (surface.Open) { surface.Layout.End(); surface.Open = false; }
            if (!_world.Entities.IsAlive(id)) continue;
            var entity = _world.EntityOf(id);
            if (!entity.TryGet<RenderView2D>(out var component) || !component.Value.Enabled) continue;
            surface.Layout.Tick(seconds);
            FeedPointer(_world, entity, component.Value, surface, screen);
            surface.Layout.Begin(SurfaceSize(surface.Width, surface.Height));
            surface.Open = true;
            surface.Controls.Process(surface.Layout, seconds);
        }
    }

    public unsafe void Render(float seconds, double time, Ui screen)
    {
        var world = application.State?.World;
        if (world != _world)
        {
            Clear();
            _world = world;
        }
        if (world is null) return;
        if (_graphics2D is null && application.Plugins.IsEnabled("Renderer2D"))
        {
            _graphics2D = application.Plugins.Service<Graphics2D>();
            if (_graphics2D.Renderer is { } spriteRenderer) spriteRenderer.ViewTextureOf = SpritePicture;
        }
        _removed.Clear();
        foreach (var id in _surfaces.Keys)
            if (!world.Entities.IsAlive(id) || !world.EntityOf(id).Has<RenderView2D>()) _removed.Add(id);
        foreach (var id in _removed) Remove(id);

        foreach (var chunk in world.Entities.Query<RenderView2D>())
        {
            var worlds = chunk.Column<RenderView2D>(0);
            var entities = chunk.Entities;
            for (var index = 0; index < worlds.Length; index++)
            {
                var component = worlds[index];
                if (!component.Enabled) continue;
                var entity = world.EntityOf(entities[index]);
                var width = Math.Max(component.Width, 1);
                var height = Math.Max(component.Height, 1);
                if (!_surfaces.TryGetValue(entity.Id, out var surface))
                {
                    var layout = new Ui();
                    layout.SetMeasurer(&UserInterface.Measure, &UserInterface.LineHeight, (void*)assets.Context);
                    var controls = new ControlTree(world) { Kinds = kinds, Settings = application.Plugins.Settings<UISettings>(), ViewPicture = PictureOf, CanDraw = renderer.CanDraw };
                    surface = new Surface(layout, controls, MakeTexture(width, height), width, height);
                    _surfaces.Add(entity.Id, surface);
                    graphics.Views.Publish(entity, surface.Texture, width, height);
                }
                else if (surface.Width != width || surface.Height != height)
                {
                    if (surface.Open) { surface.Layout.End(); surface.Open = false; }
                    assets.ForgetExternal(surface.Texture);
                    if (!surface.SpriteTexture.IsNone) _graphics2D?.Textures.Release(surface.SpriteTexture);
                    surface.SpriteTexture = default;
                    graphics.Device.Destroy(surface.Texture);
                    surface.Texture = MakeTexture(width, height);
                    (surface.Width, surface.Height) = (width, height);
                    graphics.Views.Publish(entity, surface.Texture, width, height);
                }
                if (_graphics2D is not null && (surface.SpriteTexture.IsNone || surface.Filter != component.Filter))
                {
                    if (!surface.SpriteTexture.IsNone) _graphics2D.Textures.Release(surface.SpriteTexture);
                    surface.SpriteTexture = _graphics2D.Textures.Attach(surface.Texture, width, height, component.Filter);
                    surface.Filter = component.Filter;
                }
                var target = new RenderTarget(default, surface.Texture, width, height, component.ClearColor);
                if (_graphics2D?.Renderer is { } sprites)
                {
                    _drawing = entity.Id;
                    try { sprites.RenderWorld(entity, target); }
                    finally { _drawing = default; }
                    target = target with { Clear = null };
                }
                if (!surface.Open)
                {
                    surface.Layout.Tick(seconds);
                    FeedPointer(world, entity, component, surface, screen);
                    surface.Layout.Begin(SurfaceSize(width, height));
                }
                surface.Controls.Draw(surface.Layout, new Vector2(width, height), 1, seconds, assets, themes(), entity);
                var commands = surface.Layout.End();
                surface.Open = false;
                assets.Upload();
                renderer.Draw(commands, target, time, surface.Controls.Shaded);
            }
        }
    }

    private void FeedPointer(GameWorld world, Entity worldRoot, RenderView2D component, Surface surface, Ui screen)
    {
        var mouse = world.Input.Mouse;
        var down = mouse.IsDown(MouseButton.Left);
        var met = false;
        var position = mouse.Position;
        if (component.Interactive)
        {
            Span<byte> id = stackalloc byte[ControlTree.IdLength];
            foreach (var chunk in world.Entities.Query<Control, TextureRect, ViewTexture>())
            {
                var rects = chunk.Column<TextureRect>(1);
                var views = chunk.Column<ViewTexture>(2);
                var entities = chunk.Entities;
                for (var index = 0; index < views.Length; index++)
                {
                    if (views[index].View != worldRoot.Id) continue;
                    var control = world.EntityOf(entities[index]);
                    var name = ControlTree.Id(control, id);
                    if (!screen.IsPointerOver(name) || !screen.BoxOf(name, out var box) || box.Width <= 0 || box.Height <= 0) continue;
                    // The picture fills the box (contain and cover size the box itself), showing only its region.
                    var region = rects[index].Region;
                    var pictureX = region.U0 + (position.X - box.X) / box.Width * (region.U1 - region.U0);
                    var pictureY = region.V0 + (position.Y - box.Y) / box.Height * (region.V1 - region.V0);
                    surface.Pointer = new(pictureX * surface.Width, pictureY * surface.Height);
                    met = true;
                }
            }
        }
        // Where a mesh shows the picture, the 3D renderer says where the pointer meets it, by the mesh's UVs.
        if (component.Interactive && !met && world.TryGetModule<World2DPointers>(out var pointers) && pointers.TryGet(worldRoot.Id, out var onMesh))
        {
            surface.Pointer = onMesh;
            met = true;
        }
        if (!down) surface.Pressing = false;
        else if (!surface.WasDown && met) surface.Pressing = true;
        surface.WasDown = down;
        var point = met || surface.Pressing ? surface.Pointer : new Vector2(-1, -1);
        surface.Layout.SetPointer(point.X, point.Y, surface.Pressing);
    }

    private static Fluxion.RendererCore.UI.Surface SurfaceSize(uint width, uint height) =>
        Fluxion.RendererCore.UI.Surface.Of(width, height, 1);

    private Texture MakeTexture(uint width, uint height) => graphics.Device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    }, label: "2D world interface");

    private void Remove(EntityId id)
    {
        var surface = _surfaces[id];
        surface.Controls.ReleaseTouchActions();
        surface.Layout.Dispose();
        if (!surface.SpriteTexture.IsNone) _graphics2D?.Textures.Release(surface.SpriteTexture);
        assets.ForgetExternal(surface.Texture);
        graphics.Views.Forget(_world!.EntityOf(id));
        graphics.Device.Destroy(surface.Texture);
        _surfaces.Remove(id);
    }

    /// <summary>Lets go of what the running state's world drew; what is looked at beside it stays.</summary>
    private void Clear()
    {
        _removed.Clear();
        _removed.AddRange(_surfaces.Keys);
        foreach (var id in _removed) Remove(id);
        if (_world is not null) Forget(_world);
    }

    /// <summary>The pictures of <paramref name="world"/>'s views are shown no more.</summary>
    public void Forget(GameWorld world)
    {
        foreach (var (drawer, texture) in _views)
        {
            if (!ReferenceEquals(drawer.World, world)) continue;
            assets.ForgetExternal(texture);
            _views.Remove(drawer);
        }
        foreach (var (drawer, held) in _spriteViews)
        {
            if (!ReferenceEquals(drawer.World, world)) continue;
            _graphics2D?.Textures.Release(held.Sprite);
            _spriteViews.Remove(drawer);
        }
    }

    public void Dispose()
    {
        Clear();
        foreach (var (_, sprite) in _spriteViews.Values) _graphics2D?.Textures.Release(sprite);
        if (_graphics2D?.Renderer is { } sprites) sprites.ViewTextureOf = null;
    }
}
