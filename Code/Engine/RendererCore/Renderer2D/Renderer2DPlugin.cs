// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer2D;

/// <summary>The 2D world drawn on the GPU: sprites, text, animations and tile maps through a camera. Turned on by
/// <c>"Renderer2D"</c> in <c>plugins.enabled</c>.</summary>
[Plugin("2D renderer", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Sprites, text, sprite animations and tile maps, drawn through a 2D camera in one instanced draw for each texture.")]
public sealed class Renderer2DPlugin : GamePlugin;

/// <summary>What the 2D world is drawn from and with: its textures, fonts, animations and tile sets, held while the
/// game runs, and the layer that draws the running state's world. With no GPU - a server, a test - the textures keep
/// their sizes and nothing is drawn.</summary>
public sealed class Graphics2D : GameService
{
    private readonly GameApplication _application;

    public Graphics2D(GameApplication application, RenderingSettings2D settings)
    {
        _application = application;
        var device = application.Graphics?.Device;
        Textures = new Textures2D(device, application.Files) { DefaultFilter = settings.DefaultTextureFilter };
        application.Resources.AddReloader(Textures);
        Fonts = new Fonts2D(device, application.Files, application.Settings<TextSettings>());
        application.Resources.AddReloader(Fonts);
        SpriteFrames = new SpriteFramesLibrary(Textures, application.Files);
        application.Resources.AddReloader(SpriteFrames);
        application.Resources.AddLoader(new TileSetLoader(Textures, application.Files));
        application.Resources.AddLoader(new Shader2DLoader(application.Graphics));
        application.Resources.AddLoader(new Material2DLoader(application.Files, application.Resources, () => Textures));
        GraphTarget.Add(Graph2D.Target);
        PicturePassLoader.AddTo(application, () => Textures);
        Picker = new Picker2D(this);
        application.Resources.AddEndings(typeof(TextureId), PictureFormats.Endings);
        application.Resources.AddEndings(typeof(FontId), [".ttf", ".otf"]);
        application.Resources.AddEndings(typeof(SpriteFramesId), [SpriteFramesFile.Extension]);
        application.Resources.AddLoader(new PicturesAheadLoader(Textures, application.Files));
        application.Resources.AddSceneKind<PicturesAhead>(typeof(TextureId), Textures.IsWantedAhead);
        application.Resources.AddSceneKind<PicturesAhead>(typeof(SpriteFramesId), SpriteFrames.IsWantedAhead);
        if (application.Graphics is { } graphics) Renderer = new SpriteRenderer(this, graphics);
    }

    public Textures2D Textures { get; }
    public Fonts2D Fonts { get; }
    public SpriteFramesLibrary SpriteFrames { get; }
    /// <summary>What finds the things of any world under a point of its picture.</summary>
    public Picker2D Picker { get; }
    /// <summary>What tile sets and the game's other assets are loaded through.</summary>
    public ResourceManager Resources => _application.Resources;
    /// <summary>The layer that draws the 2D world; null with no GPU.</summary>
    public SpriteRenderer? Renderer { get; }

    /// <summary>A <c>.tileset</c> and its sheets, read now: see <see cref="TileSet"/>.</summary>
    public Handle<TileSet> LoadTileSet(AssetId id) => Resources.Load<TileSet>(id);

    public Handle<TileSet> LoadTileSet(string path) => Resources.Load<TileSet>(path);

    /// <summary>A tile set made in code, or from a file's text, kept under <paramref name="name"/>: a test's, or a
    /// tool's. A name kept already takes the new set.</summary>
    public Handle<TileSet> AddTileSet(string name, TileSet tiles) => Resources.Add(name, tiles);

    public Handle<TileSet> AddTileSet(string name, string json) =>
        Resources.Add(name, TileSet.Parse(name, System.Text.Encoding.UTF8.GetBytes(json), static problem => Log.Warning(problem)));

    public TileSet? TileSetOf(Handle<TileSet> tiles) => Resources.Get(tiles);

    /// <summary>A <c>.mat2d</c> with its shader and pictures, read now: see <see cref="Material2D"/>.</summary>
    public Handle<Material2D> LoadMaterial(AssetId id) => Resources.Load<Material2D>(id);

    public Handle<Material2D> LoadMaterial(string path) => Resources.Load<Material2D>(path);

    /// <summary>A material made in code, kept under <paramref name="name"/>. A name kept already takes the new one.</summary>
    public Handle<Material2D> AddMaterial(string name, Material2D material) => Resources.Add(name, material);

    /// <summary>A shader made in code, for a material's <see cref="Material2D.Shader"/>, kept under <paramref name="name"/>.</summary>
    public Handle<Shader2D> AddShader(string name, string text) => Resources.Add(name, Shader2D.Read(name, text));

    /// <summary>A <c>.matpass</c> with its shader and pictures, read now, for a camera's <see cref="PicturePasses2D"/>: see <see cref="PicturePass"/>.</summary>
    public Handle<PicturePass> LoadPass(AssetId id) => Resources.Load<PicturePass>(id);

    public Handle<PicturePass> LoadPass(string path) => Resources.Load<PicturePass>(path);

    /// <summary>A pass made in code, kept under <paramref name="name"/>. A name kept already takes the new one.</summary>
    public Handle<PicturePass> AddPass(string name, PicturePass pass) => Resources.Add(name, pass);

    /// <summary>A shader made in code, for a pass's <see cref="PicturePass.Shader"/>, kept under <paramref name="name"/>.</summary>
    public Handle<PassShader> AddPassShader(string name, string text) => Resources.Add(name, PassShader.Read(name, text));

    /// <summary>What <paramref name="world"/>'s 2D things are drawn from; null in one no application with the plugin made.</summary>
    internal static Graphics2D? Of(GameWorld world) => world.TryGetModule<Scene2D>(out var scene) ? scene.Library : null;

    /// <summary>The same for a scene being read, which names a picture, a font or frames under <paramref name="key"/>.</summary>
    internal static Graphics2D Of(SceneReader reader, string key)
    {
        if (Of(reader.World) is { } graphics) return graphics;
        reader.Fail(key, "nothing here, as the world has no 2D renderer: turn on the Renderer2D plugin");
        throw new System.Diagnostics.UnreachableException();
    }

    /// <summary>The asset a scene names for a picture, a font or frames. An older scene held the number it had while the
    /// game ran, <c>{ "index": 3 }</c>, which means nothing in another run: none.</summary>
    internal static AssetId AssetIn(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        if (json.TokenType == JsonTokenType.StartObject)
        {
            var fields = json;
            fields.Read();
            if (fields.TokenType == JsonTokenType.EndObject || fields.ValueTextEquals("index"u8))
            {
                json.Skip();
                return AssetId.None;
            }
        }
        return reader.Asset(ref json, key);
    }

    /// <summary>The world being drawn: the running state's.</summary>
    internal GameWorld? World => _application.State?.World;

    protected override void Start()
    {
        if (Renderer is not null) _application.Graphics!.AddLayer(Renderer);
    }

    protected override void WorldMade(GameWorld world)
    {
        var scene = world.ModuleOrAdd<Scene2D>();
        scene.Library = this;
        world.ModuleOrAdd<Core.Spatial.Viewpoint2D>().Things = new PictureThings2D(scene, Picker);
        world.ModuleOrAdd<Texts2D>();
        world.ModuleOrAdd<TileMaps>();
        Fit(scene);
    }

    protected override void Update()
    {
        if (World is not { } world) return;
        if (world.TryGetModule<Scene2D>(out var scene)) Fit(scene);
        if (world.TryGetModule<TileMaps>(out var maps)) maps.Prune();
    }

    /// <summary>The picture's size, for the systems that place things by it before it is drawn.</summary>
    private void Fit(Scene2D scene)
    {
        if (_application.Graphics is { } graphics) (scene.Width, scene.Height, scene.CanvasScale) = (graphics.Width, graphics.Height, graphics.Area.Scale);
        else if (_application.Window is { } window) (scene.Width, scene.Height) = window.FramebufferSize;
    }

    protected override void Stop() => _application.Graphics?.RemoveLayer(Renderer!);

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        Renderer?.Dispose();
        Resources.RemoveReloader(Fonts);
        Fonts.Dispose();
        Resources.RemoveReloader(SpriteFrames);
        Resources.RemoveReloader(Textures);
        Textures.Dispose();
    }
}
