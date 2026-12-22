// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Models brought into a project. Turned on by <c>"Import"</c> in <c>plugins.enabled</c>: a
/// <see cref="ModelResource"/> loads from a <c>.glb</c>, <c>.gltf</c>, <c>.vrm</c>, <c>.vrma</c> or <c>.fbx</c>, and
/// its parts are kept by the asset database under the model's UUID.</summary>
[Plugin("Import", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "glTF, VRM, VRM animations and FBX brought in with meshlets, cluster levels, toon data, BC pictures and an .anim library of their clips.")]
[UsesIfPresent(typeof(Fluxion.Animation.AnimationPlugin))]
[UsesIfPresent(typeof(Renderer3DPlugin))]
public sealed class ImportPlugin : GamePlugin;

/// <summary>Reads models through the game's files: what a <see cref="ModelResource"/> handle loads. The import runs
/// on the loading thread; on the game's thread the model's parts are given ids under its own, and its clips are kept as
/// their <c>.anim</c> text at <c>#animations</c>. With <paramref name="animated"/>, when the Animation plugin is on, its
/// skeletons, morphs, person and expressions are kept at theirs too, and its clips as an animation library. With
/// <paramref name="drawn"/>, when the 3D renderer is on, its meshes and pictures are made for it on the loading thread
/// and kept at their parts with their materials.</summary>
public sealed class ModelLoader(GameFiles files, ResourceManager resources, bool animated = false, bool drawn = false,
                                SceneRenderer3D? renderer = null)
    : ResourceLoader<ModelResource, ModelResource>
{
    private const char Folder = '/';

    protected override ModelResource Decode(byte[] bytes, string path)
    {
        var settings = files.TryReadBytes(path + ModelImportSettings.Extension, out var json)
            ? ModelImportSettings.Parse(json) : new ModelImportSettings();
        var folder = path.LastIndexOf(Folder) is var slash and >= 0 ? path[..(slash + 1)] : "";
        var model = ModelImporter.Import(bytes, settings, uri => ReadBeside(folder, uri), path);
        if (!drawn) return model;
        model.Drawing = ModelMeshes3D.Prepare(model.Model);
        renderer?.Ready(model.Drawing);
        // The renderer keeps its own of every picture: the importer's are given back.
        for (var image = 0; image < model.Model.Images.Count; image++) model.Model.ReleaseImage(image);
        return model;
    }

    /// <summary>A file the model names, beside it in the project; a path from the machine it was made on is looked
    /// for by its name alone.</summary>
    private byte[]? ReadBeside(string folder, string uri)
    {
        var relative = Path.IsPathRooted(uri) ? Path.GetFileName(uri) : uri.Replace('\\', Folder);
        return files.TryReadBytes(folder + relative, out var bytes) ? bytes : null;
    }

    protected override ModelResource Create(ModelResource decoded, string path)
    {
        if (files.Assets.TryFindId(path, out var owner)) decoded.AddPartsTo(files.Assets, owner);
        if (animated) decoded.Rig.AddTo(resources, path, decoded);
        else if (decoded.Animations is { } library)
            resources.Add(path + AssetDatabase.PartSeparator + ModelResource.AnimationsPart, new TextResource(library));
        if (decoded.Drawing is { } drawing) ModelDrawings.Keep(decoded, drawing, resources, path + AssetDatabase.PartSeparator);
        return decoded;
    }
}

/// <summary>Makes models loadable, and with the 3D renderer on, gives each world what hands their poses to it.</summary>
public sealed class ModelImports : GameService
{
    private const string AnimationPluginId = "Animation";
    private const string Renderer3DPluginId = "Renderer3D";
    private readonly ResourceManager _resources;
    private readonly bool _drawn;

    public ModelImports(GameApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        _resources = application.Resources;
        _drawn = application.Plugins.IsEnabled(Renderer3DPluginId);
        if (_drawn) _resources.AddLoader(new Fluxion.Animation.MadeInCodeLoader<SkinBinding>());
        _resources.AddLoader(new ModelLoader(application.Files, _resources, application.Plugins.IsEnabled(AnimationPluginId), _drawn,
            _drawn ? application.Plugins.Service<Graphics3D>().Renderer : null));
    }

    protected override void WorldMade(GameWorld world)
    {
        if (_drawn) world.ModuleOrAdd<AnimatedModels3D>().Resources = _resources;
    }
}
