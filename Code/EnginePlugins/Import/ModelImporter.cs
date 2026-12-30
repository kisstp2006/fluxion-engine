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
                                       bool forRenderer = false) =>
        Import(bytes, settings ?? new ModelImportSettings(), readBeside, source, forRenderer, default, null, null, null);

    /// <param name="limits">What the project says of its pictures where the settings do not.</param>
    /// <param name="given">Which of its pictures are files' in place of its own, which are not decoded then.</param>
    /// <param name="keptFor">What finds the pictures an earlier run made, which are not decoded then either; it is given the model and
    /// what its pictures are asked to be.</param>
    /// <param name="clips">The <c>.anim</c> library its root plays instead of its own animations, if any.</param>
    internal static ModelResource Import(byte[] bytes, ModelImportSettings settings, Func<string, byte[]?>? readBeside, string source,
                                         bool forRenderer, PictureLimits limits, Func<ImportedModel, bool[]>? given,
                                         Func<ImportedModel, PictureLimits, ModelPictures>? keptFor, string? clips)
    {
        ArgumentNullException.ThrowIfNull(bytes);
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
            var shown = ModelMeshes3D.ImagesOf(model, material => settings.MaterialFor(material.Name) is null);
            var isGiven = given?.Invoke(model);
            var asked = limits.With(settings.TextureCompression, settings.MaxImageSize);
            var kept = keptFor?.Invoke(model, asked);
            Parallel.For(0, model.Images.Count, BackgroundWork.SharedAlike, index =>
            {
                if ((settings.Materials.Length == 0 || shown[index]) && isGiven?[index] != true && kept?.Find(index) != true)
                    model.ProcessImage(index, asked.Uncompressed ? ImportFlags.DecodeImages : ImageWork, asked.MaxSize);
            });
            model.FinishToon();
            var humanBones = HumanBonesOf(model, settings, source);
            var animations = clips ?? (model.Animations.Count == 0 ? null : model.Clips(ClipFlagsOf(model, settings, humanBones), humanBones));
            // What the file held that is left out or mended, in its author's log rather than nowhere.
            foreach (var note in model.Notes) Log.Warning($"{source}: {note}");
            return new ModelResource(model, animations, new ModelRig(model, animations, settings.Scale, source, humanBones))
            {
                CastShadow = settings.CastShadow, Shading = settings.Shading, CullMargin = settings.CullMargin,
            };
        }
        catch
        {
            model.Dispose();
            throw;
        }
    }

    private static ClipFlags ClipFlagsOf(ImportedModel model, ModelImportSettings settings, int[] humanBones)
    {
        var flags = ClipFlags.Thin;
        if (settings.LoopAnimations) flags |= ClipFlags.Loop;
        if (settings.HumanoidAnimations && (model.Avatar is not null || humanBones.Length > 0)) flags |= ClipFlags.Humanoid;
        return flags;
    }

    /// <summary>The nodes that are a person's bones by what the settings say, a node for each in
    /// <see cref="ImportedModel.HumanBoneName"/>'s order; none for no person, and where an avatar or a <c>.vrma</c> says its
    /// own. A bone or a node there is not is said and passed over.</summary>
    private static int[] HumanBonesOf(ImportedModel model, ModelImportSettings settings, string source)
    {
        if (settings.Humanoid == ModelHumanoid.None || model.Avatar is not null || model.Motion is not null) return [];
        var isMixamo = settings.Humanoid == ModelHumanoid.Mixamo;
        var listed = isMixamo ? MixamoBones.Find(model) : settings.HumanoidBones.Nodes;
        if (listed.Count == 0)
        {
            if (isMixamo) Log.Warning($"{source}: No node has the name of a Mixamo bone. The model is not imported as a humanoid.");
            return [];
        }
        var nodeByName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = model.Nodes.Count - 1; index >= 0; index--) nodeByName[model.Nodes[index].Name] = index;
        var placeOf = Enumerable.Range(0, ImportedModel.HumanBoneCount).ToDictionary(ImportedModel.HumanBoneName, StringComparer.Ordinal);
        var bones = new int[ImportedModel.HumanBoneCount];
        Array.Fill(bones, ImportedModel.None);
        foreach (var (bone, name) in listed)
        {
            if (!placeOf.TryGetValue(bone, out var place)) Log.Warning($"{source}: '{bone}' is not a humanoid bone and is ignored.");
            else if (!nodeByName.TryGetValue(name, out var node)) Log.Warning($"{source}: Node '{name}', assigned to humanoid bone '{bone}', does not exist. The assignment is ignored.");
            else bones[place] = node;
        }
        if (bones[placeOf["hips"]] == ImportedModel.None) Log.Warning($"{source}: A humanoid requires hips, but no node is assigned to them.");
        return bones;
    }
}
