// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What light does with a model's materials.</summary>
public enum ModelShading : byte
{
    /// <summary>As the file has them.</summary>
    Project,
    /// <summary>Metal and roughness; an avatar's MToon by the plain material its file gives in its place.</summary>
    Pbr,
    /// <summary>In steps from light to shade, as drawn by hand.</summary>
    Toon,
    /// <summary>OpenPBR, with its coat, fuzz and film.</summary>
    Openpbr,
}

/// <summary>An imported model's meshes, materials and pictures as the 3D renderer draws them, kept in a resource
/// manager under the model's name: each mesh with every level of the meshlets the importer cut, its skin and its
/// morphs; each material's colour, picture, alpha mode and sides; each picture as the importer compressed it, with the
/// file it came from where a device that cannot read that decodes it.</summary>
public static class ModelMeshes3D
{
    /// <summary>glTF's own, for a file that gives none.</summary>
    private const float UsualIor = 1.5f, UsualFilmIor = 1.3f;
    private const int JointsPerVertex = 4;
    /// <summary>The texels a side of a compressed block.</summary>
    private const int BlockSide = 4;

    /// <summary>The meshes of <paramref name="model"/>, in its order, kept in <paramref name="resources"/> as
    /// <c>name/mesh/i</c>, with their materials and pictures beside them.</summary>
    public static Handle<Mesh3D>[] Add(ImportedModel model, ResourceManager resources, string name) => Prepare(model).Keep(model, resources, name + "/");

    /// <summary>The meshes and pictures of <paramref name="model"/> made for the renderer, on any thread: the slow part
    /// of <see cref="Add"/>, which <see cref="ModelDrawing3D.Keep"/> finishes on the game's. <paramref name="given"/> has
    /// the material files drawn in the places of the model's own materials, if any, and <paramref name="givenPictures"/> the
    /// picture files in the places of its own pictures, by their names in a resource manager. <paramref name="kept"/> has those
    /// an earlier run made, and keeps the others for the next; with none every picture is what the importer made of it.
    /// <paramref name="fieldDetail"/> is each mesh's <see cref="Mesh3D.DistanceFieldDetail"/>.</summary>
    public static ModelDrawing3D Prepare(ImportedModel model, IReadOnlyList<MaterialFile?>? given = null, ModelShading shading = ModelShading.Project,
                                         IReadOnlyList<(string Name, Picture Picture)?>? givenPictures = null, ModelPictures? kept = null, bool inMemory = false,
                                         float fieldDetail = 1)
    {
        var pictures = new Picture?[model.Images.Count];
        var names = new string?[pictures.Length];
        var numbers = NumberImages(model);
        Parallel.For(0, pictures.Length, BackgroundWork.SharedAlike, image =>
        {
            if (givenPictures?[image] is var (name, picture)) (names[image], pictures[image]) = (name, picture);
            else pictures[image] = kept is not null ? kept.Of(image) : PictureOf(model.Images[image], default, numbers[image]);
        });
        var meshes = new Mesh3D[model.Meshes.Count];
        Parallel.For(0, meshes.Length, BackgroundWork.SharedAlike, mesh =>
        {
            meshes[mesh] = MeshOf(model.Meshes[mesh], []);
            (meshes[mesh].FromFile, meshes[mesh].DistanceFieldDetail) = (true, fieldDetail);
            if (model.Meshes[mesh].Meshlets.IsEmpty) MeshletCache.Cut(model, mesh, meshes[mesh], inMemory);
            // What its materials need of it besides, which the first frame would wait for.
            var toon = IsToon(model, model.Meshes[mesh]);
            if (toon || NeedsTangents(model, model.Meshes[mesh], given)) meshes[mesh].PrepareTangents();
            if (toon) meshes[mesh].PrepareOutlineNormals();
        });
        return new ModelDrawing3D(pictures, names, meshes, shading);
    }

    /// <summary>What each of a model's images is read as by its materials.</summary>
    public static PictureUse[] UsesOf(ImportedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var uses = Array.ConvertAll(NumberImages(model), isNumbers => isNumbers ? PictureUse.Data : PictureUse.Colour);
        foreach (var material in model.Materials)
            foreach (var normal in (ReadOnlySpan<TextureRef>)[material.Pbr.NormalTexture, material.Pbr.ClearcoatNormalTexture])
                if (normal.Image >= 0 && normal.Image < uses.Length && uses[normal.Image] == PictureUse.Data) uses[normal.Image] = PictureUse.Normal;
        return uses;
    }

    /// <summary>A model's material made to be drawn by <paramref name="shading"/> where that is not its own.</summary>
    internal static void Shade(Material made, ModelMaterial read, ModelShading shading)
    {
        if (shading == ModelShading.Project) return;
        if (shading == ModelShading.Toon) made.Toon ??= ToonSurface.Of(made);
        else if ((read.Pbr.Extensions & MaterialExtensions.Unlit) != 0) made.Unlit = true;
        else if (shading == ModelShading.Openpbr) made.OpenPbr = OpenPbrSurface.Of(made);
        else made.Shading = Shading3D.Standard;
    }

    private static bool NeedsTangents(ImportedModel model, ModelMesh mesh, IReadOnlyList<MaterialFile?>? given)
    {
        foreach (var surface in mesh.Surfaces)
        {
            if ((uint)surface.Material >= (uint)model.Materials.Count) continue;
            if (surface.Material < given?.Count && given[surface.Material] is { } file ? file.NeedsTangents
                : (model.Materials[surface.Material].Pbr.Extensions & MaterialExtensions.Anisotropy) != 0) return true;
        }
        return false;
    }

    private static bool IsToon(ImportedModel model, ModelMesh mesh)
    {
        foreach (var surface in mesh.Surfaces)
            if ((uint)surface.Material < (uint)model.Materials.Count && model.Materials[surface.Material].HasMtoon) return true;
        return false;
    }

    /// <summary>A mesh of the importer's, its meshlets of every level kept with their triangles packed a word each.</summary>
    public static Mesh3D MeshOf(ModelMesh mesh, ReadOnlySpan<Handle<Material>> materials)
    {
        var surfaces = new MeshSurface3D[mesh.Surfaces.Length];
        for (var at = 0; at < surfaces.Length; at++)
        {
            var surface = mesh.Surfaces[at];
            var material = surface.Material >= 0 && surface.Material < materials.Length ? materials[surface.Material] : default;
            surfaces[at] = new MeshSurface3D((int)surface.FirstIndex, (int)surface.IndexCount, material);
        }
        var uvs = mesh.Uv0.IsEmpty ? new Vector2[mesh.VertexCount] : mesh.Uv0.ToArray();
        var normals = mesh.Normals.IsEmpty ? new Vector3[mesh.VertexCount] : mesh.Normals.ToArray();
        var skinned = !mesh.Joints.IsEmpty && !mesh.Weights.IsEmpty;
        MorphDelta3D[][]? morphs = null;
        if (mesh.Morphs.Count > 0)
        {
            morphs = new MorphDelta3D[mesh.Morphs.Count][];
            for (var morph = 0; morph < morphs.Length; morph++)
            {
                var deltas = mesh.Morphs[morph].Deltas;
                var kept = new MorphDelta3D[deltas.Length];
                for (var at = 0; at < deltas.Length; at++) kept[at] = new MorphDelta3D((int)deltas[at].Vertex, deltas[at].Position, deltas[at].Normal);
                morphs[morph] = kept;
            }
        }
        var made = new Mesh3D(mesh.Positions.ToArray(), normals, uvs, mesh.Indices.ToArray(), surfaces)
        {
            Name = mesh.Name,
            Joints = skinned ? mesh.Joints[..(mesh.VertexCount * JointsPerVertex)].ToArray() : null,
            Weights = skinned ? mesh.Weights.ToArray() : null,
            Morphs = morphs,
            OutlineNormals = mesh.OutlineNormals.IsEmpty ? null : mesh.OutlineNormals.ToArray(),
        };
        if (!mesh.Meshlets.IsEmpty) made.SetMeshlets(mesh);
        return made;
    }

    /// <summary>Which of a model's images only its materials' numbers are read from (roughness, normals, occlusion):
    /// those are kept linear, every other as sRGB.</summary>
    internal static bool[] NumberImages(ImportedModel model)
    {
        var numbers = new bool[model.Images.Count];
        var colours = new bool[model.Images.Count];
        foreach (var material in model.Materials) MarkImages(material, colours, numbers);
        for (var image = 0; image < numbers.Length; image++) numbers[image] &= !colours[image];
        return numbers;
    }

    /// <summary>Marks the images a material's colours are read from, and those its numbers are.</summary>
    private static void MarkImages(ModelMaterial material, bool[] colours, bool[] numbers)
    {
        ref readonly var pbr = ref material.Pbr;
        Mark(colours, pbr.BaseColorTexture, pbr.EmissiveTexture, pbr.SpecularColorTexture, pbr.SheenColorTexture);
        Mark(numbers, pbr.MetallicRoughnessTexture, pbr.NormalTexture, pbr.OcclusionTexture, pbr.SpecularTexture);
        Mark(numbers, pbr.ClearcoatTexture, pbr.ClearcoatRoughnessTexture, pbr.ClearcoatNormalTexture, pbr.SheenRoughnessTexture);
        Mark(numbers, pbr.TransmissionTexture, pbr.ThicknessTexture, pbr.IridescenceTexture, pbr.IridescenceThicknessTexture);
        Mark(numbers, pbr.AnisotropyTexture, default, default, default);
        if (!material.HasMtoon) return;
        ref readonly var toon = ref material.Mtoon;
        Mark(colours, toon.ShadeMultiplyTexture, toon.MatcapTexture, toon.RimMultiplyTexture, default);
        Mark(numbers, toon.ShadingShiftTexture, toon.OutlineWidthTexture, toon.UvAnimationMaskTexture, default);

        static void Mark(bool[] marks, in TextureRef first, in TextureRef second, in TextureRef third, in TextureRef fourth)
        {
            foreach (var texture in (ReadOnlySpan<TextureRef>)[first, second, third, fourth])
                if (texture.Image >= 0 && texture.Image < marks.Length) marks[texture.Image] = true;
        }
    }

    /// <summary>Which of a model's images the materials <paramref name="counted"/> says are drawn with.</summary>
    public static bool[] ImagesOf(ImportedModel model, Func<ModelMaterial, bool> counted)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(counted);
        var (colours, numbers) = (new bool[model.Images.Count], new bool[model.Images.Count]);
        foreach (var material in model.Materials)
            if (counted(material)) MarkImages(material, colours, numbers);
        for (var image = 0; image < colours.Length; image++) colours[image] |= numbers[image];
        return colours;
    }

    /// <summary>A material of the importer's as the renderer's, with every extension the renderer draws. Every picture
    /// is read where the base colour's transform puts it.</summary>
    public static Material MaterialOf(ImportedModel model, ModelMaterial material, ReadOnlySpan<Handle<Picture>> pictures, ResourceManager resources,
                                      string pictureName)
    {
        ref readonly var pbr = ref material.Pbr;
        var extensions = pbr.Extensions;
        var placing = pbr.BaseColorTexture.IsNone ? pbr.NormalTexture : pbr.BaseColorTexture;
        var has = (MaterialExtensions extension) => (extensions & extension) != 0;
        return new Material
        {
            Name = material.Name, Color = pbr.BaseColor, Picture = PictureFor(pbr.BaseColorTexture, pictures, resources, pictureName),
            AlphaMode = pbr.AlphaMode switch { AlphaMode.Mask => AlphaMode3D.Mask, AlphaMode.Blend => AlphaMode3D.Blend, _ => AlphaMode3D.Opaque },
            AlphaCutoff = pbr.AlphaCutoff, DoubleSided = pbr.DoubleSided != 0, Unlit = has(MaterialExtensions.Unlit) && !material.HasMtoon,
            Metallic = pbr.Metallic, Roughness = pbr.Roughness,
            MetalRoughPicture = PictureFor(pbr.MetallicRoughnessTexture, pictures, resources, pictureName),
            NormalPicture = PictureFor(pbr.NormalTexture, pictures, resources, pictureName), NormalScale = pbr.NormalScale,
            OcclusionPicture = PictureFor(pbr.OcclusionTexture, pictures, resources, pictureName), OcclusionStrength = pbr.OcclusionStrength,
            // Import reads a missing KHR_materials_emissive_strength as one, so a strength of nought turns the emission off.
            Emission = pbr.Emissive * pbr.EmissiveStrength,
            EmissionPicture = PictureFor(pbr.EmissiveTexture, pictures, resources, pictureName),
            Ior = pbr.Ior > 0 ? pbr.Ior : UsualIor,
            Specular = has(MaterialExtensions.Specular) ? pbr.Specular : 1,
            SpecularColor = has(MaterialExtensions.Specular) ? pbr.SpecularColor : Vector3.One,
            SpecularPicture = PictureFor(pbr.SpecularTexture, pictures, resources, pictureName),
            SpecularColorPicture = PictureFor(pbr.SpecularColorTexture, pictures, resources, pictureName),
            Clearcoat = has(MaterialExtensions.Clearcoat) ? pbr.Clearcoat : 0, ClearcoatRoughness = pbr.ClearcoatRoughness,
            ClearcoatPicture = PictureFor(pbr.ClearcoatTexture, pictures, resources, pictureName),
            ClearcoatRoughnessPicture = PictureFor(pbr.ClearcoatRoughnessTexture, pictures, resources, pictureName),
            ClearcoatNormalPicture = PictureFor(pbr.ClearcoatNormalTexture, pictures, resources, pictureName),
            SheenColor = has(MaterialExtensions.Sheen) ? pbr.SheenColor : Vector3.Zero, SheenRoughness = pbr.SheenRoughness,
            SheenColorPicture = PictureFor(pbr.SheenColorTexture, pictures, resources, pictureName),
            SheenRoughnessPicture = PictureFor(pbr.SheenRoughnessTexture, pictures, resources, pictureName),
            Transmission = has(MaterialExtensions.Transmission) ? pbr.Transmission : 0,
            TransmissionPicture = PictureFor(pbr.TransmissionTexture, pictures, resources, pictureName),
            Thickness = has(MaterialExtensions.Volume) ? pbr.Thickness : 0, ThicknessPicture = PictureFor(pbr.ThicknessTexture, pictures, resources, pictureName),
            AttenuationColor = has(MaterialExtensions.Volume) ? pbr.AttenuationColor : Vector3.One, AttenuationDistance = pbr.AttenuationDistance,
            Iridescence = has(MaterialExtensions.Iridescence) ? pbr.Iridescence : 0, IridescenceIor = pbr.IridescenceIor > 0 ? pbr.IridescenceIor : UsualFilmIor,
            IridescenceThicknessMinimum = pbr.IridescenceThicknessMin, IridescenceThicknessMaximum = pbr.IridescenceThicknessMax,
            IridescencePicture = PictureFor(pbr.IridescenceTexture, pictures, resources, pictureName),
            IridescenceThicknessPicture = PictureFor(pbr.IridescenceThicknessTexture, pictures, resources, pictureName),
            Anisotropy = has(MaterialExtensions.Anisotropy) ? pbr.Anisotropy : 0, AnisotropyRotation = pbr.AnisotropyRotation,
            AnisotropyPicture = PictureFor(pbr.AnisotropyTexture, pictures, resources, pictureName),
            Dispersion = has(MaterialExtensions.Dispersion) ? pbr.Dispersion : 0,
            PictureOffset = placing.IsNone ? Vector2.Zero : placing.Offset,
            PictureScale = placing.IsNone || placing.Scale == Vector2.Zero ? Vector2.One : placing.Scale,
            PictureRotation = placing.IsNone ? 0 : placing.Rotation,
            Toon = material.HasMtoon ? ToonOf(material.Mtoon, pictures, resources, pictureName) : null,
        };
    }

    /// <summary>An avatar's MToon as the toon model draws it; a 0.x's numbers the importer has made a 1.0's.</summary>
    private static ToonSurface ToonOf(in MtoonMaterial toon, ReadOnlySpan<Handle<Picture>> pictures, ResourceManager resources, string pictureName) => new()
    {
        ShadeColor = toon.ShadeColor, ShadeMultiplyPicture = PictureFor(toon.ShadeMultiplyTexture, pictures, resources, pictureName),
        ShadingShift = toon.ShadingShift, ShadingShiftPicture = PictureFor(toon.ShadingShiftTexture, pictures, resources, pictureName),
        ShadingShiftPictureScale = toon.ShadingShiftTextureScale, ShadingToony = toon.ShadingToony, GiEqualization = toon.GiEqualization,
        MatcapColor = toon.MatcapColor, MatcapPicture = PictureFor(toon.MatcapTexture, pictures, resources, pictureName),
        ParametricRimColor = toon.RimColor, ParametricRimFresnelPower = toon.RimFresnelPower, ParametricRimLift = toon.RimLift,
        RimLightingMix = toon.RimLightingMix, RimMultiplyPicture = PictureFor(toon.RimMultiplyTexture, pictures, resources, pictureName),
        OutlineWidthMode = toon.OutlineMode switch { OutlineMode.World => OutlineWidth3D.World, OutlineMode.Screen => OutlineWidth3D.Screen, _ => OutlineWidth3D.None },
        OutlineWidth = toon.OutlineWidth, OutlineWidthPicture = PictureFor(toon.OutlineWidthTexture, pictures, resources, pictureName),
        OutlineColor = toon.OutlineColor, OutlineLightingMix = toon.OutlineLightingMix,
        UvAnimationMaskPicture = PictureFor(toon.UvAnimationMaskTexture, pictures, resources, pictureName),
        UvAnimationScrollXSpeed = toon.UvScroll.X, UvAnimationScrollYSpeed = toon.UvScroll.Y, UvAnimationRotationSpeed = toon.UvRotation,
    };

    /// <summary>The toon part of each toon material, from the first surface that draws it with one.</summary>
    internal static void MarkToonParts(ImportedModel model, Material?[] materials)
    {
        foreach (var mesh in model.Meshes)
            foreach (var surface in mesh.Surfaces)
                if (surface.ToonPart != ToonPart.None && surface.Material >= 0 && surface.Material < materials.Length
                    && materials[surface.Material]?.Toon is { Part: ToonPart3D.Body } toon)
                    toon.Part = surface.ToonPart switch
                    {
                        ToonPart.Face => ToonPart3D.Face, ToonPart.FaceDetail => ToonPart3D.FaceDetail, ToonPart.Hair => ToonPart3D.Hair, _ => ToonPart3D.Body,
                    };
    }

    /// <summary>A texture's picture as the material reads it; a picture sampled otherwise than as it was first kept is
    /// kept again, sharing its levels.</summary>
    private static Handle<Picture> PictureFor(in TextureRef texture, ReadOnlySpan<Handle<Picture>> pictures, ResourceManager resources, string pictureName)
    {
        if (texture.IsNone || texture.Image >= pictures.Length || pictures[texture.Image].IsNone) return default;
        var sampling = SamplingOf(texture.Sampler);
        var picture = pictures[texture.Image];
        // A picture file says itself how it is read.
        if (resources.Get(picture) is { } kept && !kept.IsOfFile && kept.Sampling != sampling)
            picture = resources.Add($"{pictureName}/{texture.Image}/{(int)sampling}",
                new Picture(kept.Width, kept.Height, kept.Format, kept.Kept) { Name = kept.Name, Sampling = sampling, Source = kept.Source });
        return picture;
    }

    private static PictureSampling SamplingOf(SamplerFlags flags)
    {
        var sampling = PictureSampling.Smooth;
        if ((flags & SamplerFlags.MagNearest) != 0) sampling |= PictureSampling.Nearest;
        if ((flags & SamplerFlags.ClampU) != 0) sampling |= PictureSampling.ClampU;
        if ((flags & SamplerFlags.ClampV) != 0) sampling |= PictureSampling.ClampV;
        return sampling;
    }

    /// <summary>Whether the format is one of those the importer leaves a picture's blocks in.</summary>
    internal static bool IsCompressed(TextureFormat format) =>
        format is TextureFormat.Bc7Srgb or TextureFormat.Bc7 or TextureFormat.Bc5 or TextureFormat.Bc1 or TextureFormat.Bc1Srgb
            or TextureFormat.Bc3 or TextureFormat.Bc3Srgb or TextureFormat.Bc4;

    /// <summary>A picture of the importer's: its BC7 or BC5 levels as they are, and a DDS picture's BC1, BC3 or BC4
    /// ones, from the first level that is whole blocks, with the file it came from where that can be decoded for the
    /// Direct3D 11 picture array; its RGBA texels with levels made here, linear where only numbers are read from it; or
    /// none when it was neither decoded nor compressed, or has been given back.</summary>
    public static Picture? PictureOf(ModelImage image, PictureSampling sampling, bool numbers = false)
    {
        if (image.Width <= 0 || image.Height <= 0) return null;
        switch (image.Format)
        {
            case var blocks when IsCompressed(blocks):
            {
                if (image.MipCount == 0) return null;
                // Kept from the first level that is whole blocks of four by four, as GPUs ask of a compressed texture.
                var first = 0;
                while (first < image.MipCount - 1 && (((image.Width >> first) | (image.Height >> first)) & (BlockSide - 1)) != 0) first++;
                var (width, height) = (Math.Max(image.Width >> first, 1), Math.Max(image.Height >> first, 1));
                if (((width | height) & (BlockSide - 1)) != 0) return null;
                var levels = new byte[Math.Max(image.MipCount - first, 1)][];
                for (var level = 0; level < levels.Length; level++) levels[level] = image.Mip(first + level).ToArray();
                var format = image.Format switch
                {
                    TextureFormat.Bc5 => Format.Bc5RgUnorm,
                    TextureFormat.Bc4 => Format.Bc4RUnorm,
                    // A DDS picture's blocks, kept as they were written.
                    TextureFormat.Bc1Srgb when !numbers => Format.Bc1RgbaUnormSrgb,
                    TextureFormat.Bc1 or TextureFormat.Bc1Srgb => Format.Bc1RgbaUnorm,
                    TextureFormat.Bc3Srgb when !numbers => Format.Bc3RgbaUnormSrgb,
                    TextureFormat.Bc3 or TextureFormat.Bc3Srgb => Format.Bc3RgbaUnorm,
                    TextureFormat.Bc7Srgb when !numbers => Format.Bc7RgbaUnormSrgb,
                    _ => Format.Bc7RgbaUnorm,
                };
                // A DDS is not a file the picture array decodes: it would only be kept to be refused.
                var source = Fluxion.Image.Image.KindOf(image.Encoded) == Fluxion.Image.ImageKind.None ? null : image.Encoded.ToArray();
                return new Picture(width, height, format, levels) { Name = image.Name, Sampling = sampling, Source = source };
            }
            case TextureFormat.Rgba8 or TextureFormat.Rgba8Srgb when image.Pixels.IsEmpty && image.MipCount > 0:
            {
                // Not compressed, with the levels the importer made: its texels are what the picture array reads of it.
                var levels = new byte[image.MipCount][];
                for (var level = 0; level < levels.Length; level++) levels[level] = image.Mip(level).ToArray();
                return new Picture(image.Width, image.Height, numbers ? Format.Rgba8Unorm : Format.Rgba8UnormSrgb, levels) { Name = image.Name, Sampling = sampling };
            }
            default:
                if (image.Pixels.IsEmpty) return null;
                // Its texels are what the picture array reads of it, so the file is not kept.
                var made = Picture.FromRgba(image.Width, image.Height, image.Pixels.ToArray(), sampling, numbers);
                return new Picture(made.Width, made.Height, made.Format, made.Kept) { Name = image.Name, Sampling = sampling };
        }
    }
}

/// <summary>A model's pictures and meshes made for the 3D renderer where the model was read, waiting to be kept with
/// the materials between them on the game's thread.</summary>
public sealed class ModelDrawing3D
{
    private readonly Picture?[] _pictures;
    /// <summary>The names of the pictures that are files' of their own, none for the model's.</summary>
    private readonly string?[] _names;
    private readonly Mesh3D[] _meshes;
    private readonly ModelShading _shading;

    internal ModelDrawing3D(Picture?[] pictures, string?[] names, Mesh3D[] meshes, ModelShading shading) =>
        (_pictures, _names, _meshes, _shading) = (pictures, names, meshes, shading);

    public IReadOnlyList<Mesh3D> Meshes => _meshes;
    internal IReadOnlyList<Picture?> Pictures => _pictures;

    /// <summary>Each picture kept in <paramref name="resources"/> as <c>image/i</c> after <paramref name="prefix"/>,
    /// each of <paramref name="model"/>'s materials as <c>material/i</c> and each mesh as <c>mesh/i</c>, its surfaces
    /// given their materials, or the ones <paramref name="given"/> has in their places; the meshes' handles in the model's
    /// order.</summary>
    public Handle<Mesh3D>[] Keep(ImportedModel model, ResourceManager resources, string prefix, ReadOnlySpan<Handle<Material>> given = default)
    {
        var pictures = new Handle<Picture>[_pictures.Length];
        for (var image = 0; image < pictures.Length; image++)
            pictures[image] = _pictures[image] is { } picture ? resources.Add(_names[image] ?? $"{prefix}image/{image}", picture) : default;
        var made = new Material?[model.Materials.Count];
        for (var material = 0; material < made.Length; material++)
        {
            var one = ModelMeshes3D.MaterialOf(model, model.Materials[material], pictures, resources, $"{prefix}image");
            ModelMeshes3D.Shade(one, model.Materials[material], _shading);
            made[material] = one;
        }
        ModelMeshes3D.MarkToonParts(model, made);
        var materials = new Handle<Material>[made.Length];
        for (var material = 0; material < materials.Length; material++)
            materials[material] = material < given.Length && !given[material].IsNone ? given[material] : resources.Add($"{prefix}material/{material}", made[material]!);
        var meshes = new Handle<Mesh3D>[_meshes.Length];
        for (var mesh = 0; mesh < meshes.Length; mesh++)
        {
            var surfaces = _meshes[mesh].Surfaces;
            var read = model.Meshes[mesh].Surfaces;
            for (var at = 0; at < surfaces.Length; at++)
                if (read[at].Material is var material and >= 0 && material < materials.Length)
                    surfaces[at] = surfaces[at] with { Material = materials[material], Name = model.Materials[material].Name };
            meshes[mesh] = resources.Add($"{prefix}mesh/{mesh}", _meshes[mesh]);
        }
        return meshes;
    }
}
