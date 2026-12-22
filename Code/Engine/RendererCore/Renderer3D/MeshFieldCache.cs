// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Fluxion.Core.Files;

namespace Fluxion.Renderer3D;

/// <summary>The distance fields of meshes that came from files, kept on disk between runs: measuring a mesh takes a
/// hundred times as long as reading its field back. Each is kept under all it is made from: the mesh's triangles, its
/// surfaces and which of them show both faces. Any thread uses it.</summary>
internal static class MeshFieldCache
{
    /// <summary>Raised when a field is made or kept otherwise.</summary>
    private const int Version = 1;
    /// <summary>A voxel's surface is kept in one word: the surface's number above, its picture place's fraction below.</summary>
    private const int PlaceBits = 24, MostSurfaces = 1 << 32 - PlaceBits;
    private const uint PlaceMask = (1u << PlaceBits) - 1;

    /// <summary>What a kept file begins with, the voxels' distances and then their surfaces after it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Width, Height, Depth;
        public Vector3 Corner, Voxel;
        public float Deepest;
    }

    internal static DiskCache Disk { get; } = new(DiskCache.SharedFolder("MeshFieldCache"));

    /// <summary>The field of <paramref name="mesh"/>, as <see cref="MeshDistanceField3D.Make"/> makes it: an earlier
    /// run's, or made now.</summary>
    public static MeshDistanceField3D? FieldOf(Mesh3D mesh, bool[] surfaceTwoSided)
    {
        if (!mesh.FromFile || mesh.Surfaces.Length > MostSurfaces) return MeshDistanceField3D.Make(mesh, surfaceTwoSided);
        var key = KeyOf(mesh, surfaceTwoSided);
        if (Disk.Read(key, Read) is { } kept) return kept;
        var made = MeshDistanceField3D.Make(mesh, surfaceTwoSided);
        if (made is not null) Disk.Write(key, file => Write(file, made));
        return made;
    }

    private static byte[] KeyOf(Mesh3D mesh, bool[] surfaceTwoSided)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData([Version]);
        MeshletCache.Add<Vector3>(hash, mesh.Positions);
        MeshletCache.Add<Vector2>(hash, mesh.Uvs);
        MeshletCache.Add<uint>(hash, mesh.Indices);
        MeshletCache.Add<bool>(hash, surfaceTwoSided);
        foreach (var surface in mesh.Surfaces) MeshletCache.Add<int>(hash, [surface.FirstIndex, surface.IndexCount]);
        return hash.GetHashAndReset();
    }

    private static MeshDistanceField3D? Read(FileStream file)
    {
        var header = default(Header);
        file.ReadExactly(MemoryMarshal.AsBytes(new Span<Header>(ref header)));
        var voxels = (long)header.Width * header.Height * header.Depth;
        if (Math.Min(header.Width, Math.Min(header.Height, header.Depth)) <= 0
            || Math.Max(header.Width, Math.Max(header.Height, header.Depth)) > MeshDistanceField3D.MostVoxels
            || voxels * (Marshal.SizeOf<Half>() + sizeof(uint)) != file.Length - file.Position) return null;
        var distances = GC.AllocateUninitializedArray<Half>((int)voxels);
        var words = GC.AllocateUninitializedArray<uint>((int)voxels);
        file.ReadExactly(MemoryMarshal.AsBytes(distances.AsSpan()));
        file.ReadExactly(MemoryMarshal.AsBytes(words.AsSpan()));
        var surfaces = GC.AllocateUninitializedArray<float>(words.Length * 2);
        for (var at = 0; at < words.Length; at++) (surfaces[at * 2], surfaces[at * 2 + 1]) = (words[at] >> PlaceBits, words[at] & PlaceMask);
        return new MeshDistanceField3D(header.Width, header.Height, header.Depth, header.Corner, header.Voxel, header.Deepest, distances, surfaces);
    }

    private static void Write(FileStream file, MeshDistanceField3D field)
    {
        var header = new Header
        {
            Width = field.Width, Height = field.Height, Depth = field.Depth, Corner = field.Corner, Voxel = field.Voxel, Deepest = field.Deepest,
        };
        var words = new uint[field.Distances.Length];
        for (var at = 0; at < words.Length; at++) words[at] = (uint)field.Surfaces[at * 2] << PlaceBits | (uint)field.Surfaces[at * 2 + 1];
        file.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<Header>(in header)));
        file.Write(MemoryMarshal.AsBytes(field.Distances.AsSpan()));
        file.Write(MemoryMarshal.AsBytes(words.AsSpan()));
    }
}
