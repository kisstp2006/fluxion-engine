// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.MaterialGraphs;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>The 3D world drawn on the GPU: meshes, materials and cameras, culled on the GPU and drawn unlit or as a
/// debug view. Turned on by <c>"Renderer3D"</c> in <c>plugins.enabled</c>. It draws best with Direct3D 12: there every picture
/// keeps its own size, where Direct3D 11 has them all in one array of one size.</summary>
[Plugin("3D renderer", Version = "1.0.0", MinimumEngine = "0.5", Graphics = Rhi.Backend.D3D12,
        Description = "Physically based 3D rendering with lights, shadows, global illumination, post-processing and GPU-driven culling.")]
public sealed class Renderer3DPlugin : GamePlugin
{
    public override void Prepare(PreparedParts parts) => parts.Begin(LightingTables.MakeAhead);
}

/// <summary>What the 3D world is drawn with while the game runs, and the layer that draws the running state's world.
/// With no GPU, or one without compute shaders, nothing is drawn and the meshes are kept all the same.</summary>
public sealed class Graphics3D : GameService, IMemoryHolder, IFilmed
{
    private readonly GameApplication _application;
    private readonly RenderingSettings3D _settings;
    private SceneRenderer3D? _renderer;
    /// <summary>Whether the renderer was tried for, and whether the program runs its layers.</summary>
    private bool _asked, _started;
    /// <summary>Whether every plugin has had its services made, and with them its quality presets; and whether the project's settings name
    /// one that was not there before.</summary>
    private bool _hasEveryPreset, _waitsForPresets;

    public Graphics3D(GameApplication application, RenderingSettings3D settings, RenderingSettings rendering)
    {
        (_application, _settings) = (application, settings);
        Resources3D.MakeKeepable(application.Resources);
        Pictures = new PictureFiles(application.Files, PictureLimits.Of(rendering));
        if (settings.PictureLayerSize is { } side) Pictures.LayerSide = () => MaterialTable.LayerSideFor(side);
        application.Resources.AddLoader(new PictureLoader(Pictures));
        Materials = new MaterialFiles(application.Files, Pictures);
        application.Resources.AddLoader(new SurfaceShaderLoader(Materials.Shaders));
        application.Resources.AddLoader(new MaterialLoader(Materials, application.Resources));
        application.Resources.AddKind<Material>(MaterialFile.Extension);
        application.Resources.AddKind<Material>(MaterialX.Extension);
        GraphTarget.Add(MaterialX.Target);
        PicturePassLoader.AddTo(application, () => PassPictures);
        application.MemoryHolders.Add(this);
        application.Filmed.Add(this);
        SayOfReservedLayers(application.Settings<LayerNames>().Render3D);
        if (application.Graphics is not { } graphics) return;
        Pictures.ForArray = (graphics.Device.Caps.Features & Fluxion.Rhi.Features.Bindless) == 0;
        // A program whose guest the game is draws its worlds into pictures, mostly with renderers of its own.
        if (!settings.MadeWhenAsked && !application.IsGuest) Make(graphics);
    }

    /// <summary>Says of a layer the project named what else it is: what a game puts there is not seen where it looks for it.</summary>
    private static void SayOfReservedLayers(LayerList layers)
    {
        foreach (var (layer, name) in (ReadOnlySpan<(int, string)>)[(LayerNames.OwnEyesLayer, LayerNames.OwnEyesName), (LayerNames.OthersEyesLayer, LayerNames.OthersEyesName)])
            if (layers[layer] is { Length: > 0 } called)
                Log.Warning($"{ProjectFile.FileName}: layer_names.render_3d: Layer {layer + 1} ('{called}') is reserved by the 3D renderer for '{name}'. Use a different layer.");
    }

    /// <summary>The layer that draws the 3D world; null with no GPU that can. With <see cref="RenderingSettings3D.MadeWhenAsked"/>
    /// it is made here, on the game's thread, the first time.</summary>
    public SceneRenderer3D? Renderer
    {
        get
        {
            if (!_asked && _application.Graphics is { } graphics)
            {
                Make(graphics);
                if (_started) Join();
            }
            return _renderer;
        }
    }

    /// <summary>The quality presets there are by name, for a plugin and the game to add theirs to and an options menu to show: the renderer's,
    /// there without one too.</summary>
    public QualityPresets3D Presets { get; } = new();

    /// <summary>The renderer if it was made, for what only readies things for it.</summary>
    public SceneRenderer3D? MadeRenderer => _renderer;

    private void Make(GraphicsDevice graphics)
    {
        _asked = true;
        try
        {
            _renderer = new SceneRenderer3D(graphics, Resources) { Source = () => _application.State?.World, Presets = Presets, PassPictures = () => PassPictures };
            _waitsForPresets = !_hasEveryPreset && !_settings.FindsItsPresets(Presets);
            if (!_waitsForPresets) _settings.ApplyTo(_renderer);
            var renderer = _renderer;
            Pictures.LayerSide = () => renderer.PictureLayerSize;
        }
        catch (NotSupportedException unsupported)
        {
            Log.Warning($"3D rendering is not available: {unsupported.Message}");
        }
    }

    /// <summary>The renderer draws the running state's world from the next frame on.</summary>
    private void Join()
    {
        if (_renderer is null) return;
        _application.Graphics!.AddLayer(_renderer);
        _application.SceneReadiers.Add(_renderer);
    }

    void IMemoryHolder.AddTo(MemoryReport report)
    {
        HeldMemory3D.AddTo(report, Resources);
        if (_renderer is { } renderer) report.Add("3D meshes as the card has them", renderer.Pool.Entries.Count, renderer.Pool.ComputerBytes);
    }

    /// <summary>Every picture of a film has all that it needs, however long that takes.</summary>
    void IFilmed.BeginFilm(string quality)
    {
        if (_renderer is null) return;
        SceneRenderer3D.Repeatable = true;
        if (quality.Length == 0) return;
        if (Presets.TryGet(quality, out _)) _renderer.Use(quality);
        else Log.Warning($"{Presets.None(quality)} The film uses the project's settings.");
    }

    bool IFilmed.IsReadyForFilm => _renderer?.Settled != false;

    /// <summary>Each step looks through another place of the pixels. A picture of one step alone is as the game's.</summary>
    void IFilmed.BeginStep(int step, int steps)
    {
        if (_renderer is not null) _renderer.PixelShift = steps > 1 && step < steps ? CameraView3D.WithinPixel(step) : default;
    }

    public ResourceManager Resources => _application.Resources;

    /// <summary>What finds the meshes of any world a ray meets.</summary>
    public Picker3D Picker => field ??= new Picker3D(Resources);

    /// <summary>What reads the project's pictures for materials, on any thread.</summary>
    public PictureFiles Pictures { get; }
    /// <summary>Reads the project's materials, with the pictures and the shaders they name.</summary>
    public MaterialFiles Materials { get; }

    /// <summary>A mesh made in code, kept under <paramref name="name"/>.</summary>
    public Handle<Mesh3D> AddMesh(string name, Mesh3D mesh) => Resources.Add(name, mesh);

    public Handle<Material> AddMaterial(string name, Material material) => Resources.Add(name, material);

    public Handle<Picture> AddPicture(string name, Picture picture) => Resources.Add(name, picture);

    /// <summary>A <c>.matpass</c> with its shader and pictures, read now, for a camera's <see cref="PicturePasses3D"/>: see <see cref="PicturePass"/>.</summary>
    public Handle<PicturePass> LoadPass(AssetId id) => Resources.Load<PicturePass>(id);

    public Handle<PicturePass> LoadPass(string path) => Resources.Load<PicturePass>(path);

    /// <summary>A pass made in code, kept under <paramref name="name"/>. A name kept already takes the new one.</summary>
    public Handle<PicturePass> AddPass(string name, PicturePass pass) => Resources.Add(name, pass);

    /// <summary>A shader made in code, for a pass's <see cref="PicturePass.Shader"/>, kept under <paramref name="name"/>.</summary>
    public Handle<PassShader> AddPassShader(string name, string text) => Resources.Add(name, PassShader.Read(name, text));

    private Textures2D? _ownPassPictures;

    /// <summary>What the passes' own pictures are kept in: the 2D renderer's textures where the game has one, whose passes are the same.</summary>
    private Textures2D PassPictures
    {
        get
        {
            if (_application.Plugins.TryGetService<Graphics2D>(out var flat)) return flat.Textures;
            if (_ownPassPictures is null) Resources.AddReloader(_ownPassPictures = new Textures2D(_application.Graphics?.Device, _application.Files));
            return _ownPassPictures;
        }
    }

    protected override void Start()
    {
        _started = true;
        Join();
    }

    protected override void WorldMade(GameWorld world)
    {
        _hasEveryPreset = true;
        if (_waitsForPresets) _settings.ApplyTo(_renderer!);
        _waitsForPresets = false;
        var scene = world.ModuleOrAdd<Scene3D>();
        scene.Text = _application.Settings<TextSettings>();
        world.ModuleOrAdd<Core.Spatial.Viewpoint3D>().Things = new PictureThings3D(scene, Picker);

        world.ModuleOrAdd<Deformations3D>();
        world.ModuleOrAdd<Particles3DWorld>();
    }

    protected override void Stop()
    {
        _started = false;
        if (_renderer is null) return;
        _application.Graphics?.RemoveLayer(_renderer);
        _application.SceneReadiers.Remove(_renderer);
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        _application.MemoryHolders.Remove(this);
        _application.Filmed.Remove(this);
        _renderer?.Dispose();
        if (_ownPassPictures is null) return;
        Resources.RemoveReloader(_ownPassPictures);
        _ownPassPictures.Dispose();
    }
}
