// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Resources;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>An imported model's meshes, materials and pictures as the 3D renderer draws them, kept in a resource
/// manager under the model's name: each mesh with every level of the meshlets the importer cut, its skin and its
/// morphs; each material's colour, picture, alpha mode and sides; each picture as the importer compressed it, with the
/// file it came from for a device that cannot read that.</summary>
public static class ModelMeshes3D
{
    private const int JointsPerVertex = 4;
    /// <summary>The texels a side of a compressed block.</summary>
    private const int BlockSide = 4;

    /// <summary>The meshes of <paramref name="model"/>, in its order, kept in <paramref name="resources"/> as
    /// <c>name/mesh/i</c>, with their materials and pictures beside them.</summary>
    public static Handle<Mesh3D>[] Add(ImportedModel model, ResourceManager resources, string name) => Prepare(model).Keep(model, resources, name + "/");

    /// <summary>The meshes and pictures of <paramref name="model"/> made for the renderer, on any thread: the slow part
    /// of <see cref="Add"/>, which <see cref="ModelDrawing3D.Keep"/> finishes on the game's.</summary>
    public static ModelDrawing3D Prepare(ImportedModel model)
    {
        var pictures = new Picture?[model.Images.Count];
        var numbers = NumberImages(model);
        for (var image = 0; image < pictures.Length; image++) pictures[image] = PictureOf(model.Images[image], default, numbers[image]);
        var meshes = new Mesh3D[model.Meshes.Count];
        for (var mesh = 0; mesh < meshes.Length; mesh++) meshes[mesh] = MeshOf(model.Meshes[mesh], []);
        return new ModelDrawing3D(pictures, meshes);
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
        };
        if (!mesh.Meshlets.IsEmpty) made.SetMeshlets(mesh);
        return made;
    }

    /// <summary>Which of a model's images only its materials' numbers are read from (roughness, normals, occlusion):
    /// those are kept linear, every other as sRGB.</summary>
    private static bool[] NumberImages(ImportedModel model)
    {
        var numbers = new bool[model.Images.Count];
        var colours = new bool[model.Images.Count];
        foreach (var material in model.Materials)
        {
            ref readonly var pbr = ref material.Pbr;
            Mark(colours, pbr.BaseColorTexture, pbr.EmissiveTexture, pbr.SpecularColorTexture, pbr.SheenColorTexture);
            Mark(numbers, pbr.MetallicRoughnessTexture, pbr.NormalTexture, pbr.OcclusionTexture, pbr.SpecularTexture);
            Mark(numbers, pbr.ClearcoatTexture, pbr.ClearcoatRoughnessTexture, pbr.ClearcoatNormalTexture, pbr.SheenRoughnessTexture);
            Mark(numbers, pbr.TransmissionTexture, pbr.ThicknessTexture, pbr.IridescenceTexture, pbr.IridescenceThicknessTexture);
            Mark(numbers, pbr.AnisotropyTexture, default, default, default);
        }
        for (var image = 0; image < numbers.Length; image++) numbers[image] &= !colours[image];
        return numbers;

        static void Mark(bool[] marks, in TextureRef first, in TextureRef second, in TextureRef third, in TextureRef fourth)
        {
            foreach (var texture in (ReadOnlySpan<TextureRef>)[first, second, third, fourth])
                if (texture.Image >= 0 && texture.Image < marks.Length) marks[texture.Image] = true;
        }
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
            AlphaCutoff = pbr.AlphaCutoff, DoubleSided = pbr.DoubleSided != 0, Unlit = has(MaterialExtensions.Unlit),
            Metallic = pbr.Metallic, Roughness = pbr.Roughness,
            MetalRoughPicture = PictureFor(pbr.MetallicRoughnessTexture, pictures, resources, pictureName),
            NormalPicture = PictureFor(pbr.NormalTexture, pictures, resources, pictureName), NormalScale = pbr.NormalScale,
            OcclusionPicture = PictureFor(pbr.OcclusionTexture, pictures, resources, pictureName), OcclusionStrength = pbr.OcclusionStrength,
            Emission = pbr.Emissive * (pbr.EmissiveStrength > 0 ? pbr.EmissiveStrength : 1),
            EmissionPicture = PictureFor(pbr.EmissiveTexture, pictures, resources, pictureName),
            Ior = pbr.Ior > 0 ? pbr.Ior : 1.5f,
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
            Iridescence = has(MaterialExtensions.Iridescence) ? pbr.Iridescence : 0, IridescenceIor = pbr.IridescenceIor > 0 ? pbr.IridescenceIor : 1.3f,
            IridescenceThicknessMinimum = pbr.IridescenceThicknessMin, IridescenceThicknessMaximum = pbr.IridescenceThicknessMax,
            IridescencePicture = PictureFor(pbr.IridescenceTexture, pictures, resources, pictureName),
            IridescenceThicknessPicture = PictureFor(pbr.IridescenceThicknessTexture, pictures, resources, pictureName),
            Anisotropy = has(MaterialExtensions.Anisotropy) ? pbr.Anisotropy : 0, AnisotropyRotation = pbr.AnisotropyRotation,
            AnisotropyPicture = PictureFor(pbr.AnisotropyTexture, pictures, resources, pictureName),
            Dispersion = has(MaterialExtensions.Dispersion) ? pbr.Dispersion : 0,
            PictureOffset = placing.IsNone ? Vector2.Zero : placing.Offset,
            PictureScale = placing.IsNone || placing.Scale == Vector2.Zero ? Vector2.One : placing.Scale,
            PictureRotation = placing.IsNone ? 0 : placing.Rotation,
        };
    }

    /// <summary>A texture's picture as the material reads it; a picture sampled otherwise than as it was first kept is
    /// kept again, sharing its levels.</summary>
    private static Handle<Picture> PictureFor(in TextureRef texture, ReadOnlySpan<Handle<Picture>> pictures, ResourceManager resources, string pictureName)
    {
        if (texture.IsNone || texture.Image >= pictures.Length || pictures[texture.Image].IsNone) return default;
        var sampling = SamplingOf(texture.Sampler);
        var picture = pictures[texture.Image];
        if (resources.Get(picture) is { } kept && kept.Sampling != sampling)
            picture = resources.Add($"{pictureName}/{texture.Image}/{(int)sampling}",
                new Picture(kept.Width, kept.Height, kept.Format, kept.Levels) { Name = kept.Name, Sampling = sampling, Source = kept.Source });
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

    /// <summary>A picture of the importer's: its BC7 or BC5 levels as they are, and a DDS picture's BC1, BC3 or BC4
    /// ones, from the first level that is whole blocks; its RGBA texels with levels made here, linear where only numbers
    /// are read from it; or none when it was neither decoded nor compressed.</summary>
    public static Picture? PictureOf(ModelImage image, PictureSampling sampling, bool numbers = false)
    {
        if (image.Width <= 0 || image.Height <= 0) return null;
        var source = image.Encoded.IsEmpty ? null : image.Encoded.ToArray();
        switch (image.Format)
        {
            case TextureFormat.Bc7Srgb or TextureFormat.Bc7 or TextureFormat.Bc5 or TextureFormat.Bc1 or TextureFormat.Bc1Srgb
                or TextureFormat.Bc3 or TextureFormat.Bc3Srgb or TextureFormat.Bc4:
            {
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
                return new Picture(width, height, format, levels) { Name = image.Name, Sampling = sampling, Source = source };
            }
            default:
                if (image.Pixels.IsEmpty) return null;
                var made = Picture.FromRgba(image.Width, image.Height, image.Pixels.ToArray(), sampling, numbers);
                return new Picture(made.Width, made.Height, made.Format, made.Levels) { Name = image.Name, Sampling = sampling, Source = source };
        }
    }
}

/// <summary>A model's pictures and meshes made for the 3D renderer where the model was read, waiting to be kept with
/// the materials between them on the game's thread.</summary>
public sealed class ModelDrawing3D
{
    private readonly Picture?[] _pictures;
    private readonly Mesh3D[] _meshes;

    internal ModelDrawing3D(Picture?[] pictures, Mesh3D[] meshes) => (_pictures, _meshes) = (pictures, meshes);

    public IReadOnlyList<Mesh3D> Meshes => _meshes;

    /// <summary>Each picture kept in <paramref name="resources"/> as <c>image/i</c> after <paramref name="prefix"/>,
    /// each of <paramref name="model"/>'s materials as <c>material/i</c> and each mesh as <c>mesh/i</c>, its surfaces
    /// given their materials; the meshes' handles in the model's order.</summary>
    public Handle<Mesh3D>[] Keep(ImportedModel model, ResourceManager resources, string prefix)
    {
        var pictures = new Handle<Picture>[_pictures.Length];
        for (var image = 0; image < pictures.Length; image++)
            pictures[image] = _pictures[image] is { } picture ? resources.Add($"{prefix}image/{image}", picture) : default;
        var materials = new Handle<Material>[model.Materials.Count];
        for (var material = 0; material < materials.Length; material++)
            materials[material] = resources.Add($"{prefix}material/{material}", ModelMeshes3D.MaterialOf(model, model.Materials[material], pictures, resources, $"{prefix}image"));
        var meshes = new Handle<Mesh3D>[_meshes.Length];
        for (var mesh = 0; mesh < meshes.Length; mesh++)
        {
            var surfaces = _meshes[mesh].Surfaces;
            var given = model.Meshes[mesh].Surfaces;
            for (var at = 0; at < surfaces.Length; at++)
                if (given[at].Material is var material and >= 0 && material < materials.Length) surfaces[at] = surfaces[at] with { Material = materials[material] };
            meshes[mesh] = resources.Add($"{prefix}mesh/{mesh}", _meshes[mesh]);
        }
        return meshes;
    }
}
