// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Models brought into a project. Turned on by <c>"Import"</c> in <c>plugins.enabled</c>: a
/// <see cref="ModelResource"/> loads from a <c>.glb</c>, <c>.gltf</c>, <c>.vrm</c>, <c>.vrma</c> or <c>.fbx</c>, and
/// its parts are kept by the asset database under the model's UUID.</summary>
[Plugin("Asset import", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Imports glTF, VRM and FBX models with their materials, textures and animations.")]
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
                                SceneRenderer3D? renderer = null, MaterialFiles? materials = null, bool meshletsInMemory = false)
    : ResourceLoader<ModelResource, ModelResource>
{
    private readonly PictureFiles? pictures = materials?.Pictures;

    /// <summary>A model is read again when its file changes or how it is brought in; its parts, which are named in it, with it.</summary>
    public override bool Reloads(string part) => part.Length == 0;

    protected override ModelResource Decode(byte[] bytes, string path)
    {
        var settings = ImportFile.Read<ModelImportSettings>(files, path);
        var given = new (string Name, Picture Picture)?[0];
        bool[] GiveTo(ImportedModel read)
        {
            given = drawn && pictures is not null && settings.Textures.Length > 0 ? PicturesFor(read, settings, pictures, path) : new (string, Picture)?[read.Images.Count];
            return Array.ConvertAll(given, picture => picture is not null);
        }
        ModelPictures? kept = null;
        var model = ModelImporter.Import(bytes, settings, uri => ReadBeside(files, path, uri), path, forRenderer: drawn, pictures?.Limits ?? default, GiveTo,
            drawn ? (read, asked) => kept = new ModelPictures(read, asked) : null, ClipsOf(settings, path));
        if (!drawn) return model;
        if (materials is not null && settings.Materials.Length > 0) model.GivenMaterials = GivenTo(model.Model, settings, materials, path);
        if (settings.Shading == ModelShading.Toon && model.Model.Materials.Count(IsMoreThanToonShows) is > 0 and var count)
            Log.Warning($"{path}: The model uses toon shading. Metallic, clear coat and transmission of {count} materials are not displayed.");
        model.Drawing = ModelMeshes3D.Prepare(model.Model, Array.ConvertAll(model.GivenMaterials, material => material.Read), settings.Shading, given, kept, meshletsInMemory, settings.DistanceFieldDetail);
        BodyShape.Fit(model.Rig, model.Model, model.Drawing.Meshes);
        renderer?.Ready(model.Drawing);
        model.Renderer = renderer;
        // The renderer keeps its own of every picture: the importer's are given back.
        for (var image = 0; image < model.Model.Images.Count; image++) model.Model.ReleaseImage(image);
        return model;
    }

    private static bool IsMoreThanToonShows(ModelMaterial material) =>
        !material.HasMtoon && (material.Pbr.Metallic > 0 || (material.Pbr.Extensions & (MaterialExtensions.Clearcoat | MaterialExtensions.Transmission | MaterialExtensions.Iridescence)) != 0);

    /// <summary>The <c>.anim</c> library the settings give the model instead of its own; null for its own.</summary>
    private string? ClipsOf(ModelImportSettings settings, string path)
    {
        if (settings.Animations.Length == 0) return null;
        if (files.TryReadText(settings.Animations, out var text)) return text;
        Log.Warning($"{path}: Animation library '{settings.Animations}' from the import settings does not exist. The model's own animations are used.");
        return null;
    }

    /// <summary>The picture files the settings give in the places of the model's own pictures, by the names they are kept by, so
    /// that every model given one shares it; none for its own.</summary>
    private (string Name, Picture Picture)?[] PicturesFor(ImportedModel model, ModelImportSettings settings, PictureFiles pictures, string path)
    {
        var given = new (string Name, Picture Picture)?[model.Images.Count];
        var uses = ModelMeshes3D.UsesOf(model);
        Parallel.For(0, given.Length, BackgroundWork.SharedAlike, image =>
        {
            if (settings.PictureFor(model.Images[image].Name, image) is not { } named) return;
            var file = files.Assets.PathOf(named) ?? named;
            try
            {
                given[image] = (PictureFiles.NameOf(file, uses[image]), pictures.Read(file, uses[image]));
            }
            catch (Exception problem) when (problem is IOException or Fluxion.Image.ImageException or Fluxion.Vfs.VfsException)
            {
                Log.Warning($"{path}: Texture '{file}' from the import settings could not be loaded. The model's own texture is used: {problem.Message}");
            }
        });
        return given;
    }

    /// <summary>The material files the settings give the model's materials, read here with their pictures so that the
    /// game's thread finds them ready.</summary>
    private (string? Path, MaterialFile? Read)[] GivenTo(ImportedModel model, ModelImportSettings settings, MaterialFiles materials, string path)
    {
        var given = new (string? Path, MaterialFile? Read)[model.Materials.Count];
        for (var material = 0; material < given.Length; material++)
        {
            if (settings.MaterialFor(model.Materials[material].Name) is not { } named) continue;
            try
            {
                given[material] = (named, materials.Read(named));
            }
            catch (Exception problem) when (problem is IOException or InvalidDataException or Fluxion.Vfs.VfsException)
            {
                Log.Warning($"{path}: Material '{files.Assets.PathOf(named) ?? named}', assigned to '{model.Materials[material].Name}' in the import settings, could not be loaded. The model's own material is used: {problem.Message}");
            }
        }
        return given;
    }

    /// <summary>A file that the model at <paramref name="path"/> names, beside it in the project.</summary>
    internal static byte[]? ReadBeside(GameFiles files, string path, string uri) => files.TryReadBytes(PathBeside(path, uri), out var bytes) ? bytes : null;

    /// <summary>The path of such a file; one from the machine the model was made on is looked for by its name alone.</summary>
    internal static string PathBeside(string path, string uri)
    {
        const char Folder = '/';
        return path[..(path.LastIndexOf(Folder) + 1)] + (Path.IsPathRooted(uri) ? Path.GetFileName(uri) : uri.Replace('\\', Folder));
    }

    protected override ModelResource Create(ModelResource decoded, string path) => decoded.Parts.While(resources, () => Kept(decoded, path));

    private ModelResource Kept(ModelResource decoded, string path)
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
public sealed class ModelImports : GameService, IMemoryHolder
{
    private readonly ResourceManager _resources;
    private readonly bool _drawn;
    private readonly AssetDatabase _assets;
    private readonly List<IMemoryHolder> _holders;

    public ModelImports(GameApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        _resources = application.Resources;
        _drawn = application.Plugins.TryGetService<Graphics3D>(out var graphics);
        if (_drawn) _resources.AddLoader(new Fluxion.Animation.MadeInCodeLoader<SkinBinding>());
        _resources.AddLoader(new ModelLoader(application.Files, _resources, application.Plugins.TryGetService<Fluxion.Animation.AnimationResources>(out _), _drawn,
            _drawn ? graphics.MadeRenderer : null, _drawn ? graphics.Materials : null,
            application.Settings<RenderingSettings>().KeepMeshletsInMemory));
        foreach (var extension in ModelImporter.Extensions)
        {
            _resources.AddWhole(extension, path => _resources.Load<ModelResource>(path));
            _resources.AddKind<ModelResource>(extension);
        }
        _assets = application.Files.Assets;
        (_holders = application.MemoryHolders).Add(this);
    }

    /// <summary>What the importer keeps of the models that are here, beside what the renderer made of them.</summary>
    void IMemoryHolder.AddTo(MemoryReport report)
    {
        static long BytesOf<T>(ReadOnlySpan<T> part) where T : unmanaged => System.Runtime.InteropServices.MemoryMarshal.AsBytes(part).Length;
        var (count, bytes) = (0, 0L);
        foreach (var resource in _resources.Held<ModelResource>())
        {
            count++;
            foreach (var mesh in resource.Model.Meshes)
            {
                bytes += BytesOf(mesh.Positions) + BytesOf(mesh.Normals) + BytesOf(mesh.Tangents) + BytesOf(mesh.Uv0) + BytesOf(mesh.Uv1) + BytesOf(mesh.Colors) + BytesOf(mesh.Joints)
                    + BytesOf(mesh.Weights) + BytesOf(mesh.Indices) + BytesOf(mesh.Meshlets) + BytesOf(mesh.MeshletVertices) + BytesOf(mesh.MeshletTriangles) + BytesOf(mesh.OutlineNormals);
                foreach (var morph in mesh.Morphs) bytes += BytesOf(morph.Deltas);
            }
            foreach (var image in resource.Model.Images) bytes += BytesOf(image.Encoded) + BytesOf(image.Pixels) + BytesOf(image.Data);
        }
        report.Add("models as they were imported", count, bytes);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _holders.Remove(this);
    }

    /// <summary>A model as a scene's entity names it for its instance.</summary>
    private static IEnumerable<float> Instance(GameWorld world, ResourceManager resources, string path, Entity root)
    {
        var handle = resources.Load<ModelResource>(path);
        var model = resources.Get(handle) ?? throw new InvalidOperationException(resources.ErrorOf(handle));
        return ModelScenes.Fill(world, model, root, Path.GetFileNameWithoutExtension(resources.PathOf(handle)!));
    }

    /// <summary>The triangles of a model's mesh, by the part's id.</summary>
    private MeshShape? ShapeOf(AssetId id)
    {
        if (!_assets.TryGetPart(id, out var owner, out var part) || _assets.PathOf(owner) is not { } path || !ModelImporter.CanImport(path)) return null;
        var handle = _resources.Load<ModelResource>(path);
        try
        {
            if (_resources.Get(handle) is not { } resource) return null;
            for (var index = 0; index < resource.Model.Meshes.Count; index++)
                if (part == ModelResource.PartName(ModelResource.MeshPart, index))
                {
                    var mesh = resource.Model.Meshes[index];
                    return new MeshShape(mesh.Positions.ToArray(), mesh.Indices.ToArray());
                }
            return null;
        }
        // The shape is a copy of its own.
        finally { _resources.Release(handle); }
    }

    protected override void WorldMade(GameWorld world)
    {
        if (_drawn) world.ModuleOrAdd<AnimatedModels3D>().Resources = _resources;
        world.ModuleOrAdd<MeshShapes>().Find = ShapeOf;
        var instancers = world.ModuleOrAdd<SceneInstancers>();
        foreach (var extension in ModelImporter.Extensions) instancers.Add(extension, Instance);
    }
}
