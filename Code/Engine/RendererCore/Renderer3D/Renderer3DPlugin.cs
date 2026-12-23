// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>The 3D world drawn on the GPU: meshes, materials and cameras, culled on the GPU and drawn unlit or as a
/// debug view. Turned on by <c>"Renderer3D"</c> in <c>plugins.enabled</c>.</summary>
[Plugin("Renderer 3D", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Meshes cut into meshlets, culled on the GPU in two phases against a depth pyramid and drawn through mesh shaders or indirect draws.")]
public sealed class Renderer3DPlugin : GamePlugin;

/// <summary>What the 3D world is drawn with while the game runs, and the layer that draws the running state's world.
/// With no GPU, or one without compute shaders, nothing is drawn and the meshes are kept all the same.</summary>
public sealed class Graphics3D : GameService
{
    private readonly GameApplication _application;

    public Graphics3D(GameApplication application, RenderingSettings3D settings)
    {
        _application = application;
        Resources3D.MakeKeepable(application.Resources);
        Pictures = new PictureFiles(application.Files);
        application.Resources.AddLoader(new PictureLoader(Pictures));
        application.Resources.AddLoader(new MaterialLoader(Pictures, application.Files, application.Resources));
        application.Resources.AddKind<Material>(MaterialFile.Extension);
        if (application.Graphics is not { } graphics) return;
        try
        {
            Renderer = new SceneRenderer3D(graphics, application.Resources) { Source = () => _application.State?.World };
            settings.ApplyTo(Renderer);
            Pictures.ForArray = !Renderer.Materials.Bindless;
        }
        catch (NotSupportedException unsupported)
        {
            Log.Warning($"3D is not drawn: {unsupported.Message}");
        }
    }

    /// <summary>The layer that draws the 3D world; null with no GPU that can.</summary>
    public SceneRenderer3D? Renderer { get; }

    public ResourceManager Resources => _application.Resources;

    /// <summary>What reads the project's pictures for materials, on any thread.</summary>
    public PictureFiles Pictures { get; }

    /// <summary>A mesh made in code, kept under <paramref name="name"/>.</summary>
    public Handle<Mesh3D> AddMesh(string name, Mesh3D mesh) => Resources.Add(name, mesh);

    public Handle<Material> AddMaterial(string name, Material material) => Resources.Add(name, material);

    public Handle<Picture> AddPicture(string name, Picture picture) => Resources.Add(name, picture);

    protected override void Start()
    {
        if (Renderer is null) return;
        _application.Graphics!.AddLayer(Renderer);
        _application.SceneReadiers.Add(Renderer);
    }

    protected override void WorldMade(GameWorld world)
    {
        world.ModuleOrAdd<Scene3D>();
        world.ModuleOrAdd<Deformations3D>();
        world.ModuleOrAdd<Particles3DWorld>();
    }

    protected override void Stop()
    {
        if (Renderer is null) return;
        _application.Graphics?.RemoveLayer(Renderer);
        _application.SceneReadiers.Remove(Renderer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Renderer?.Dispose();
    }
}
