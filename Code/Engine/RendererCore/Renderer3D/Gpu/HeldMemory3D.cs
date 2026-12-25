// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>Counts what the 3D world holds of the computer's memory, for a <see cref="MemoryReport"/>.</summary>
internal static class HeldMemory3D
{
    /// <summary>The pictures and meshes of <paramref name="resources"/>. Texels and corners that several share are counted once.</summary>
    public static void AddTo(MemoryReport report, ResourceManager resources)
    {
        var counted = new HashSet<Array>(ReferenceEqualityComparer.Instance);
        long BytesOf<T>(T[]? array) where T : unmanaged => array is not null && counted.Add(array) ? (long)array.Length * Unsafe.SizeOf<T>() : 0;

        var levels = new HashSet<PictureLevels>(ReferenceEqualityComparer.Instance);
        var (pictures, texels, files, layers) = (0, 0L, 0L, 0L);
        foreach (var picture in resources.Held<Picture>())
        {
            pictures++;
            if (levels.Add(picture.Kept)) texels += picture.Kept.OwnBytes;
            files += BytesOf(picture.Source);
            foreach (var level in picture.Layer ?? []) layers += BytesOf(level);
        }
        report.Add("3D pictures' texels", pictures, texels);
        report.Add("3D pictures' files", files > 0 ? pictures : 0, files);
        report.Add("3D pictures' array layers", layers > 0 ? pictures : 0, layers);

        var (meshes, corners, meshlets) = (0, 0L, 0L);
        foreach (var mesh in resources.Held<Mesh3D>())
        {
            meshes++;
            corners += BytesOf(mesh.Positions) + BytesOf(mesh.Normals) + BytesOf(mesh.Uvs) + BytesOf(mesh.Indices) + BytesOf(mesh.Joints) + BytesOf(mesh.Weights)
                + BytesOf(mesh.LightmapUvs) + BytesOf(mesh.OutlineNormals) + BytesOf(mesh.Tangents);
            foreach (var morph in mesh.Morphs ?? []) corners += BytesOf(morph);
            meshlets += mesh.MeshletBytes;
        }
        report.Add("3D meshes' vertices and triangles", meshes, corners);
        report.Add("3D meshes' meshlets", meshes, meshlets);
    }
}
