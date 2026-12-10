// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.Import;

/// <summary>Models brought into a project. Turned on by <c>"Import"</c> in <c>plugins.enabled</c>: a
/// <see cref="ModelResource"/> loads from a <c>.glb</c>, <c>.gltf</c>, <c>.vrm</c>, <c>.vrma</c> or <c>.fbx</c>, and
/// its parts are kept by the asset database under the model's UUID.</summary>
[Plugin("Import", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "glTF, VRM, VRM animations and FBX brought in with meshlets, cluster levels, toon data, BC pictures and an .anim library of their clips.")]
public sealed class ImportPlugin : GamePlugin;

/// <summary>Reads models through the game's files: what a <see cref="ModelResource"/> handle loads. The import runs
/// on the loading thread; on the game's thread the model's parts are given ids under its own, and its clips are kept as
/// the <c>.anim</c> library at <c>#animations</c>, which loads as any <c>.anim</c> file's text does.</summary>
public sealed class ModelLoader(GameFiles files, ResourceManager resources) : ResourceLoader<ModelResource, ModelResource>
{
    private const char Folder = '/';

    protected override ModelResource Decode(byte[] bytes, string path)
    {
        var settings = files.TryReadBytes(path + ModelImportSettings.Extension, out var json)
            ? ModelImportSettings.Parse(json) : new ModelImportSettings();
        var folder = path.LastIndexOf(Folder) is var slash and >= 0 ? path[..(slash + 1)] : "";
        return ModelImporter.Import(bytes, settings, uri => ReadBeside(folder, uri));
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
        if (!files.Assets.TryFindId(path, out var owner)) return decoded;
        decoded.AddPartsTo(files.Assets, owner);
        if (decoded.Animations is { } library)
            resources.Add(path + AssetDatabase.PartSeparator + ModelResource.AnimationsPart, new TextResource(library));
        return decoded;
    }
}

/// <summary>Makes models loadable.</summary>
public sealed class ModelImports : GameService
{
    public ModelImports(GameApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.Resources.AddLoader(new ModelLoader(application.Files, application.Resources));
    }
}
