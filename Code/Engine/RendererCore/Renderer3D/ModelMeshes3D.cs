// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Resources;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>An imported model's meshes, materials and pictures as the 3D renderer draws them, kept in a resource
/// manager under the model's name: each mesh with the meshlets the importer cut (its finest level), its skin and its
/// morphs; each material's colour, picture, alpha mode and sides; each picture as the importer compressed it, with the
/// file it came from for a device that cannot read that.</summary>
public static class ModelMeshes3D
{
    private const int JointsPerVertex = 4;
    private const int FinestLevel = 0;
    private const int TriangleCorners = 3;

    /// <summary>The meshes of <paramref name="model"/>, in its order, kept in <paramref name="resources"/> as
    /// <c>name/mesh/i</c>, with their materials and pictures beside them.</summary>
    public static Handle<Mesh3D>[] Add(ImportedModel model, ResourceManager resources, string name) => Prepare(model).Keep(model, resources, name + "/");

    /// <summary>The meshes and pictures of <paramref name="model"/> made for the renderer, on any thread: the slow part
    /// of <see cref="Add"/>, which <see cref="ModelDrawing3D.Keep"/> finishes on the game's.</summary>
    public static ModelDrawing3D Prepare(ImportedModel model)
    {
        var pictures = new Picture?[model.Images.Count];
        for (var image = 0; image < pictures.Length; image++) pictures[image] = PictureOf(model.Images[image], default);
        var meshes = new Mesh3D[model.Meshes.Count];
        for (var mesh = 0; mesh < meshes.Length; mesh++) meshes[mesh] = MeshOf(model.Meshes[mesh], []);
        return new ModelDrawing3D(pictures, meshes);
    }

    /// <summary>A mesh of the importer's, its finest meshlets kept with their triangles packed a word each.</summary>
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
        if (!mesh.Meshlets.IsEmpty) GiveMeshlets(made, mesh);
        return made;
    }

    /// <summary>The importer's finest meshlets, their vertex lists as they are and their triangles a word each.</summary>
    private static void GiveMeshlets(Mesh3D made, ModelMesh mesh)
    {
        var finest = 0;
        var triangleCount = 0;
        foreach (ref readonly var meshlet in mesh.Meshlets)
        {
            if (meshlet.Level != FinestLevel) continue;
            finest++;
            triangleCount += (int)meshlet.TriangleCount;
        }
        var meshlets = new Meshlet3D[finest];
        var triangles = new uint[triangleCount];
        var bytes = mesh.MeshletTriangles;
        var (at, wordAt) = (0, 0);
        foreach (ref readonly var meshlet in mesh.Meshlets)
        {
            if (meshlet.Level != FinestLevel) continue;
            meshlets[at++] = new Meshlet3D
            {
                VertexOffset = (int)meshlet.VertexOffset, VertexCount = (int)meshlet.VertexCount,
                TriangleOffset = wordAt, TriangleCount = (int)meshlet.TriangleCount, Surface = (int)meshlet.Surface,
                Center = meshlet.Center, Radius = meshlet.Radius, ConeAxis = meshlet.ConeAxis, ConeCutoff = meshlet.ConeCutoff, ConeApex = meshlet.ConeApex,
            };
            for (var triangle = 0; triangle < meshlet.TriangleCount; triangle++)
            {
                var corner = (int)meshlet.TriangleOffset + triangle * TriangleCorners;
                triangles[wordAt++] = bytes[corner] | (uint)bytes[corner + 1] << 8 | (uint)bytes[corner + 2] << 16;
            }
        }
        made.SetMeshlets(meshlets, mesh.MeshletVertices.ToArray(), triangles);
    }

    /// <summary>A material of the importer's as the renderer's: unlit for now, whatever it asks.</summary>
    public static Material MaterialOf(ImportedModel model, ModelMaterial material, ReadOnlySpan<Handle<Picture>> pictures, ResourceManager resources,
                                      string pictureName)
    {
        ref readonly var pbr = ref material.Pbr;
        var picture = default(Handle<Picture>);
        var texture = pbr.BaseColorTexture;
        if (!texture.IsNone && texture.Image < pictures.Length && !pictures[texture.Image].IsNone)
        {
            var sampling = SamplingOf(texture.Sampler);
            picture = pictures[texture.Image];
            // A picture sampled otherwise than as it was first kept is kept again, sharing its levels.
            if (resources.Get(picture) is { } kept && kept.Sampling != sampling)
                picture = resources.Add($"{pictureName}/{texture.Image}/{(int)sampling}",
                    new Picture(kept.Width, kept.Height, kept.Format, kept.Levels) { Name = kept.Name, Sampling = sampling, Source = kept.Source });
        }
        return new Material
        {
            Name = material.Name, Color = pbr.BaseColor, Picture = picture,
            AlphaMode = pbr.AlphaMode == AlphaMode.Mask ? AlphaMode3D.Mask : AlphaMode3D.Opaque,
            AlphaCutoff = pbr.AlphaCutoff, DoubleSided = pbr.DoubleSided != 0, Unlit = (pbr.Extensions & MaterialExtensions.Unlit) != 0,
        };
    }

    private static PictureSampling SamplingOf(SamplerFlags flags)
    {
        var sampling = PictureSampling.Smooth;
        if ((flags & SamplerFlags.MagNearest) != 0) sampling |= PictureSampling.Nearest;
        if ((flags & SamplerFlags.ClampU) != 0) sampling |= PictureSampling.ClampU;
        if ((flags & SamplerFlags.ClampV) != 0) sampling |= PictureSampling.ClampV;
        return sampling;
    }

    /// <summary>A picture of the importer's: its BC7 levels as they are, its RGBA texels with levels made here, or
    /// none when it was neither decoded nor compressed.</summary>
    public static Picture? PictureOf(ModelImage image, PictureSampling sampling)
    {
        if (image.Width <= 0 || image.Height <= 0) return null;
        var source = image.Encoded.IsEmpty ? null : image.Encoded.ToArray();
        switch (image.Format)
        {
            case TextureFormat.Bc7Srgb or TextureFormat.Bc7:
            {
                var levels = new byte[Math.Max(image.MipCount, 1)][];
                for (var level = 0; level < levels.Length; level++) levels[level] = image.Mip(level).ToArray();
                var format = image.Format == TextureFormat.Bc7Srgb ? Format.Bc7RgbaUnormSrgb : Format.Bc7RgbaUnorm;
                return new Picture(image.Width, image.Height, format, levels) { Name = image.Name, Sampling = sampling, Source = source };
            }
            case TextureFormat.Rgba8Srgb or TextureFormat.Rgba8:
                return Picture.FromRgba(image.Width, image.Height, image.Pixels.ToArray(), sampling) is var made
                    ? new Picture(made.Width, made.Height, made.Format, made.Levels) { Name = image.Name, Sampling = sampling, Source = source }
                    : null;
            default:
                return image.Pixels.IsEmpty ? null
                    : new Picture(image.Width, image.Height, Format.Rgba8UnormSrgb, Picture.FromRgba(image.Width, image.Height, image.Pixels.ToArray()).Levels)
                    {
                        Name = image.Name, Sampling = sampling, Source = source,
                    };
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
