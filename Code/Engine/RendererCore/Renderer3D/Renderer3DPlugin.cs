// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>The 3D world drawn on the GPU: meshes, materials and cameras, culled on the GPU and drawn unlit or as a
/// debug view. Turned on by <c>"Renderer3D"</c> in <c>plugins.enabled</c>.</summary>
[Plugin("3D renderer", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Meshes cut into meshlets, culled on the GPU in two phases against a depth pyramid and drawn through mesh shaders or indirect draws.")]
public sealed class Renderer3DPlugin : GamePlugin;

/// <summary>What the 3D world is drawn with while the game runs, and the layer that draws the running state's world.
/// With no GPU, or one without compute shaders, nothing is drawn and the meshes are kept all the same.</summary>
public sealed class Graphics3D : GameService, IMemoryHolder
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
        application.MemoryHolders.Add(this);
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
                Log.Warning($"{ProjectFile.FileName}: layer_names.render_3d: \"{called}\" is layer {layer + 1}, which the 3D renderer has for what is seen by \"{name}\": another layer is to be the game's");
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
            _renderer = new SceneRenderer3D(graphics, Resources) { Source = () => _application.State?.World, Presets = Presets };
            _waitsForPresets = !_hasEveryPreset && !_settings.FindsItsPresets(Presets);
            if (!_waitsForPresets) _settings.ApplyTo(_renderer);
            var renderer = _renderer;
            Pictures.LayerSide = () => renderer.PictureLayerSize;
        }
        catch (NotSupportedException unsupported)
        {
            Log.Warning($"3D is not drawn: {unsupported.Message}");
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
        world.ModuleOrAdd<Scene3D>().Text = _application.Settings<TextSettings>();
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
        _renderer?.Dispose();
    }
}
