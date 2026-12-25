// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;

namespace Fluxion.Renderer3D;

/// <summary>A mesh's meshlets as they are kept on disk (<see cref="MeshletCache"/>), their lists one after another at the end of the
/// file: the system reads them as they are looked at and takes their memory back when something else needs it.</summary>
internal sealed unsafe class MeshletsOnDisk(MappedFile file, int meshlets, int vertices, int triangles)
{
    /// <summary>The system brings a file in by parts of so many bytes, or more.</summary>
    private const int PageBytes = 4096;

    private readonly byte* _start = file.Start + file.Length - (long)meshlets * sizeof(Meshlet3D) - ((long)vertices + triangles) * sizeof(uint);

    // A mesh is let go of by the last who draws it, and none knows who that is.
    ~MeshletsOnDisk() => file.Dispose();

    /// <summary>To be read, as the other two, while the mesh is held.</summary>
    public ReadOnlySpan<Meshlet3D> Meshlets => new(_start, meshlets);
    public ReadOnlySpan<uint> Vertices => new(_start + (long)meshlets * sizeof(Meshlet3D), vertices);
    public ReadOnlySpan<uint> Triangles => new(_start + (long)meshlets * sizeof(Meshlet3D) + (long)vertices * sizeof(uint), triangles);

    /// <summary>Has the system bring them in now, on a thread that may wait for the disk.</summary>
    public void BringIn()
    {
        for (long at = 0; at < file.Length; at += PageBytes) _ = Volatile.Read(ref file.Start[at]);
        GC.KeepAlive(this);
    }
}
