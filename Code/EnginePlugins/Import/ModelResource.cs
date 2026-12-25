// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>A model brought into the project: what fluxion-import read and made of it, and the parts the asset
/// database keeps of it, each by an id made from the model's: <c>mesh/0</c>, <c>material/2</c>, <c>image/1</c>,
/// <c>skeleton/0</c>, <c>morphs/1</c>, an avatar's <c>rig</c> and <c>expressions</c>, and <c>animations</c>, its clips
/// as an <c>.anim</c> library - the same kind of asset as one keyed by hand.
/// <code>
/// var robot = resources.Load&lt;ModelResource&gt;(GameAssets.Models.Robot);
/// var clips = resources.Load&lt;AnimationLibrary&gt;(resources.Get(robot)!.AnimationsId);   // the .anim library
/// </code></summary>
public sealed class ModelResource : IDisposable
{
    public const string MeshPart = "mesh";
    public const string MaterialPart = "material";
    public const string ImagePart = "image";
    public const string SkeletonPart = "skeleton";
    public const string AnimationsPart = "animations";
    private const char Separator = '/';

    internal ModelResource(ImportedModel model, string? animations, ModelRig rig)
    {
        Model = model;
        Animations = animations;
        Rig = rig;
    }

    /// <summary>The scene as it was read, with its meshlets, levels, toon data and compressed pictures; with the 3D
    /// renderer on, the meshlets are in <see cref="DrawnMeshes"/> alone, and its pictures are given back once the renderer
    /// has its own.</summary>
    public ImportedModel Model { get; }

    /// <summary>Its clips as an <c>.anim</c> library's text; null for a model with no animations.</summary>
    public string? Animations { get; }

    /// <summary>What it plays its animations with: its skeletons, morphs, person, expressions and clips.</summary>
    public ModelRig Rig { get; }

    /// <summary>With the 3D renderer on, its mesh for each of the model's, kept as the model's <c>mesh/i</c> parts with
    /// their materials and pictures; empty with it off.</summary>
    public Handle<Mesh3D>[] DrawnMeshes { get; internal set; } = [];

    /// <summary>With the 3D renderer on, how each skin bends its meshes by its skeleton; none for a skin whose
    /// skeleton is not kept, as with the Animation plugin off.</summary>
    public Handle<SkinBinding>[] SkinBindings { get; internal set; } = [];

    /// <summary>The sphere around its meshes as they stand at rest, in its root's space: the middle and the radius.</summary>
    public Vector4 Bounds { get; internal set; }

    /// <summary>How many times that sphere its animations are taken to reach, as its <c>.import</c> says.</summary>
    public float CullMargin { get; internal init; } = ModelBounds3D.UsualCullMargin;

    /// <summary>Whether its meshes keep light from what is behind them, as its <c>.import</c> says.</summary>
    public bool CastShadow { get; internal init; } = true;

    /// <summary>What light does with its materials, as its <c>.import</c> says.</summary>
    public ModelShading Shading { get; internal init; }

    /// <summary>The material files its materials are drawn with, by its materials' places, none for its own; and those
    /// files read with their pictures on the loading thread, until the materials are made.</summary>
    internal (string? Path, MaterialFile? Read)[] GivenMaterials { get; set; } = [];

    /// <summary>Its meshes and pictures made for the 3D renderer on the loading thread, until they are kept.</summary>
    internal ModelDrawing3D? Drawing { get; set; }

    /// <summary>What draws it, told of it before it is in a world (<see cref="ModelSpawning"/>); null with the 3D renderer off.</summary>
    internal SceneRenderer3D? Renderer { get; set; }

    /// <summary>The model's own id; none until the asset database has given it one.</summary>
    public AssetId Id { get; internal set; }

    public AssetId MeshId(int index) => PartId(MeshPart, index, Model.Meshes.Count);
    public AssetId MaterialId(int index) => PartId(MaterialPart, index, Model.Materials.Count);
    public AssetId ImageId(int index) => PartId(ImagePart, index, Model.Images.Count);
    public AssetId SkeletonId(int index) => PartId(SkeletonPart, index, Model.Skins.Count);

    /// <summary>Its <c>.anim</c> library; none for a model with no animations.</summary>
    public AssetId AnimationsId => Animations is null || Id.IsNone ? AssetId.None : Id.Part(AnimationsPart);

    private AssetId PartId(string kind, int index, int count) =>
        (uint)index < (uint)count ? Id.IsNone ? AssetId.None : Id.Part(PartName(kind, index)) : throw new ArgumentOutOfRangeException(nameof(index));

    public static string PartName(string kind, int index) => kind + Separator + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every part's name, as the asset database keeps it after the model's path and a <c>#</c>.</summary>
    public IEnumerable<string> PartNames()
    {
        for (var index = 0; index < Model.Meshes.Count; index++) yield return PartName(MeshPart, index);
        for (var index = 0; index < Model.Materials.Count; index++) yield return PartName(MaterialPart, index);
        for (var index = 0; index < Model.Images.Count; index++) yield return PartName(ImagePart, index);
        for (var index = 0; index < Model.Skins.Count; index++) yield return PartName(SkeletonPart, index);
        if (Animations is not null) yield return AnimationsPart;
        foreach (var name in Rig.PartNames()) yield return name;
    }

    /// <summary>Gives every part an id under <paramref name="owner"/> in <paramref name="assets"/>.</summary>
    public void AddPartsTo(AssetDatabase assets, AssetId owner)
    {
        ArgumentNullException.ThrowIfNull(assets);
        Id = owner;
        foreach (var name in PartNames()) assets.AddPart(owner, name);
    }

    /// <summary>What was kept of it beside it, its meshes, pictures, materials and clips: let go with it.</summary>
    internal HeldResources Parts { get; } = new();

    /// <summary>How many are making entities of it, some of them over many frames: it is freed once the last is done, though
    /// another took its place.</summary>
    private int _makers;
    private bool _isLetGo;

    internal void BeginMaking() => _makers++;

    internal void EndMaking()
    {
        if (--_makers == 0 && _isLetGo) Dispose();
    }

    public void Dispose()
    {
        _isLetGo = true;
        if (_makers > 0) return;
        Parts.LetGo();
        Model.Dispose();
    }
}
