// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Reads a model and makes everything a game needs of it, on as many threads as there are parts: each
/// mesh's meshlets, levels and toon data, and each picture decoded, mipped and compressed, at once; then the avatar's
/// head, and the clips as an <c>.anim</c> library.</summary>
public static class ModelImporter
{
    /// <summary>The files it reads.</summary>
    public static readonly string[] Extensions = [".glb", ".gltf", ".vrm", ".vrma", ".fbx"];

    private const ImportFlags MeshletWork = ImportFlags.Meshlets | ImportFlags.ClusterLod;
    private const ImportFlags ImageWork = ImportFlags.DecodeImages | ImportFlags.CompressImages;

    public static bool CanImport(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>A model from its bytes; <paramref name="readBeside"/> reads a file it names - a <c>.gltf</c>'s
    /// buffers and pictures, an FBX's textures - by the path it gives, or null for none; <paramref name="source"/>
    /// names it in what is said of its clips. <paramref name="forRenderer"/> leaves the meshlets and their levels to the
    /// 3D renderer, which keeps its own of them, and does not hold on to <paramref name="bytes"/>: its pictures are copied out
    /// of them, to be given back once the renderer has its own.</summary>
    public static ModelResource Import(byte[] bytes, ModelImportSettings? settings = null, Func<string, byte[]?>? readBeside = null, string source = "model",
                                       bool forRenderer = false)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        settings ??= new ModelImportSettings();
        var options = new ImportOptions
        {
            Flags = (forRenderer ? ImportFlags.None : ImportFlags.BorrowBytes) | (readBeside is null ? ImportFlags.None : ImportFlags.FetchImages),
            Scale = settings.Scale,
            Fetch = readBeside,
        };
        var model = ImportedModel.Read(bytes, options);
        try
        {
            Parallel.For(0, model.Meshes.Count, BackgroundWork.SharedAlike, index => model.ProcessMesh(index, forRenderer ? ImportFlags.Toon : MeshletWork | ImportFlags.Toon));
            var shown = ModelMeshes3D.ImagesOf(model, material => !settings.Materials.ContainsKey(material.Name));
            Parallel.For(0, model.Images.Count, BackgroundWork.SharedAlike, index =>
            {
                if (settings.Materials.Count == 0 || shown[index]) model.ProcessImage(index, ImageWork, settings.MaxImageSize);
            });
            model.FinishToon();
            var humanBones = HumanBonesOf(model, settings);
            var animations = model.Animations.Count == 0 ? null : model.Clips(ClipFlagsOf(model, settings), humanBones);
            // What the file held that is left out or mended, in its author's log rather than nowhere.
            foreach (var note in model.Notes) Log.Warning($"{source}: {note}");
            return new ModelResource(model, animations, new ModelRig(model, animations, settings.Scale, source, humanBones)) { CastShadow = settings.CastShadow };
        }
        catch
        {
            model.Dispose();
            throw;
        }
    }

    private static ClipFlags ClipFlagsOf(ImportedModel model, ModelImportSettings settings)
    {
        var flags = ClipFlags.Thin;
        if (settings.LoopAnimations) flags |= ClipFlags.Loop;
        if (settings.HumanoidAnimations && (model.Avatar is not null || settings.HumanoidBones.Count > 0)) flags |= ClipFlags.Humanoid;
        return flags;
    }

    /// <summary>The nodes <see cref="ModelImportSettings.HumanoidBones"/> names, a node for each of a person's bones;
    /// none where an avatar or a <c>.vrma</c> says its own.</summary>
    private static int[] HumanBonesOf(ImportedModel model, ModelImportSettings settings)
    {
        if (settings.HumanoidBones.Count == 0 || model.Avatar is not null || model.Motion is not null) return [];
        var nodeByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = model.Nodes.Count - 1; index >= 0; index--) nodeByName[model.Nodes[index].Name] = index;
        var bones = new int[ImportedModel.HumanBoneCount];
        for (var bone = 0; bone < bones.Length; bone++)
            bones[bone] = settings.HumanoidBones.TryGetValue(ImportedModel.HumanBoneName(bone), out var name) && nodeByName.TryGetValue(name, out var node)
                ? node : ImportedModel.None;
        return bones;
    }
}
