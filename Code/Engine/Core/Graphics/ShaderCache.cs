// SPDX-License-Identifier: BSD-3-Clause
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Graphics;

/// <summary>What Direct3D's HLSL compiler made, kept for the life of the process under fluxion-rhi's key of the source,
/// the target and the options: a device opened again, or a renderer made again on one, does not compile again what was
/// compiled before. fluxion-rhi asks it through the fx_rhi_shader_cache its <see cref="Hooks"/> point at.</summary>
internal static unsafe class ShaderCache
{
    private static readonly ConcurrentDictionary<(UInt128, UInt128), (nint Bytes, nuint Size)> Kept = new();

    /// <summary>A fx_rhi_shader_cache: context, load, release, store and keep_source, the last two of which it does
    /// without.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Callbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, byte*, nint*, nuint*, byte> Load;
        public nint Release;
        public delegate* unmanaged<nint, byte*, byte*, nuint, void> Store;
        public nint KeepSource;
    }

    /// <summary>The fx_rhi_shader_cache to hand a device as it opens; it lives as long as the process.</summary>
    public static nint Hooks { get; } = Made();

    private static nint Made()
    {
        var callbacks = (Callbacks*)NativeMemory.AllocZeroed((nuint)sizeof(Callbacks));
        callbacks->Load = &Load;
        callbacks->Store = &Store;
        return (nint)callbacks;
    }

    /// <summary>fluxion-rhi's key: 32 bytes.</summary>
    private static (UInt128, UInt128) KeyOf(byte* key) =>
        (Unsafe.ReadUnaligned<UInt128>(key), Unsafe.ReadUnaligned<UInt128>(key + sizeof(UInt128)));

    [UnmanagedCallersOnly]
    private static byte Load(nint context, byte* key, nint* bytes, nuint* size)
    {
        if (!Kept.TryGetValue(KeyOf(key), out var kept)) return 0;
        (*bytes, *size) = kept;
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void Store(nint context, byte* key, byte* bytes, nuint size)
    {
        var copy = NativeMemory.Alloc(size);
        Buffer.MemoryCopy(bytes, copy, size, size);
        if (!Kept.TryAdd(KeyOf(key), ((nint)copy, size))) NativeMemory.Free(copy);
    }
}
