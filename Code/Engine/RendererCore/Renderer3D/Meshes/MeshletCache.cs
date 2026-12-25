// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Fluxion.Core.Files;
using Fluxion.Import;

namespace Fluxion.Renderer3D;

/// <summary>The meshlets of large imported meshes and their coarser levels, kept on disk between runs: simplifying a mesh
/// takes far longer than reading them back. Each mesh's are kept under everything they are made from: its vertices,
/// triangles, surfaces and morphs, and who cut them. Any thread uses it.</summary>
internal static class MeshletCache
{
    /// <summary>Raised when the renderer keeps them otherwise; another version of the importer raises the key itself.</summary>
    private const int Version = 1;
    /// <summary>A smaller mesh is cut again as fast as it would be read.</summary>
    private const int LeastTriangles = 1024;
    private const int TriangleCorners = 3;

    /// <summary>What a kept file begins with, the three lists after it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Meshlets, Vertices, Triangles;
    }

    internal static DiskCache Disk { get; } = DiskCache.Shared("MeshletCache");

    /// <summary>Gives <paramref name="made"/>, which is <paramref name="model"/>'s mesh <paramref name="index"/>, its
    /// meshlets of every level: an earlier run's, or cut now by the importer.</summary>
    /// <param name="inMemory">Whether they are read into the program's own memory rather than left to the system
    /// (<see cref="MeshletsOnDisk"/>).</param>
    public static void Cut(ImportedModel model, int index, Mesh3D made, bool inMemory = false)
    {
        var mesh = model.Meshes[index];
        if (mesh.Indices.Length < TriangleCorners) return;
        var key = mesh.Meshlets.IsEmpty && mesh.Indices.Length >= LeastTriangles * TriangleCorners ? KeyOf(mesh) : null;
        if (key is not null && TryRead(key, made, inMemory)) return;
        if (mesh.Meshlets.IsEmpty) model.ProcessMesh(index, ImportFlags.Meshlets | ImportFlags.ClusterLod);
        made.SetMeshlets(model.Meshes[index]);
        if (key is null) return;
        Write(key, made);
        if (!inMemory) TryRead(key, made, inMemory);
    }

    private static byte[] KeyOf(in ModelMesh mesh)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(hash, mesh.Positions);
        Add(hash, mesh.Normals);
        Add(hash, mesh.Uv0);
        Add(hash, mesh.Joints);
        Add(hash, mesh.Weights);
        Add(hash, mesh.Indices);
        Add(hash, mesh.Surfaces);
        foreach (var morph in mesh.Morphs) Add(hash, morph.Deltas);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{typeof(ImportedModel).Assembly.GetName().Version} {Version}"));
        return hash.GetHashAndReset();
    }

    /// <summary>A list and how long it is, so that no two meshes' lists run into the same bytes.</summary>
    internal static void Add<T>(IncrementalHash hash, ReadOnlySpan<T> list) where T : unmanaged
    {
        var length = list.Length;
        hash.AppendData(MemoryMarshal.AsBytes(new ReadOnlySpan<int>(in length)));
        hash.AppendData(MemoryMarshal.AsBytes(list));
    }

    private static unsafe bool TryRead(byte[] key, Mesh3D made, bool inMemory) => Disk.Read(key, file =>
    {
        var header = default(Header);
        file.ReadExactly(MemoryMarshal.AsBytes(new Span<Header>(ref header)));
        if (header.Meshlets <= 0 || header.Vertices <= 0 || header.Triangles <= 0
            || (long)header.Meshlets * sizeof(Meshlet3D) + ((long)header.Vertices + header.Triangles) * sizeof(uint) != file.Length - file.Position) return null;
        if (inMemory) made.SetMeshlets(ReadList<Meshlet3D>(file, header.Meshlets), ReadList<uint>(file, header.Vertices), ReadList<uint>(file, header.Triangles));
        else
        {
            var kept = new MeshletsOnDisk(new MappedFile(file), header.Meshlets, header.Vertices, header.Triangles);
            kept.BringIn();
            made.SetMeshlets(kept);
        }
        return made;
    }) is not null;

    private static T[] ReadList<T>(FileStream file, int length) where T : unmanaged
    {
        var list = GC.AllocateUninitializedArray<T>(length);
        file.ReadExactly(MemoryMarshal.AsBytes(list.AsSpan()));
        return list;
    }

    private static void Write(byte[] key, Mesh3D made) => Disk.Write(key, file =>
    {
        var header = new Header { Meshlets = made.Meshlets.Length, Vertices = made.MeshletVertices.Length, Triangles = made.MeshletTriangles.Length };
        file.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<Header>(in header)));
        file.Write(MemoryMarshal.AsBytes<Meshlet3D>(made.Meshlets));
        file.Write(MemoryMarshal.AsBytes<uint>(made.MeshletVertices));
        file.Write(MemoryMarshal.AsBytes<uint>(made.MeshletTriangles));
    });
}
