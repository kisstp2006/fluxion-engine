// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Files;

namespace Fluxion.Core.Graphics;

/// <summary>What fluxion-rhi and Fluxion Shader ask to keep through the fx_rhi_shader_cache its <see cref="Hooks"/>
/// point at, under their 32-byte keys: the bytecode Direct3D's HLSL compiler made, the DXIL DXC made, each keyed by
/// what it was made from; and the driver's compiled pipelines (Direct3D 12's pipeline library, Vulkan's pipeline cache,
/// OpenGL's program binaries), keyed by the card and the driver and stored again as they grow. Each small one is kept for the life
/// of the process, so that a device opened again, or a renderer made again on one, does not compile again what was
/// compiled before; and on disk in <see cref="Folder"/>, so that the next run does not either: a file a key, written
/// whole beside its place and then moved there, so that a process reading the folder never sees part of one. A file
/// read is marked as written then, and once a process, in the background, what no run has read or written for
/// <see cref="KeptUnused"/> is deleted, so that shaders edited away do not pile up. What a driver keeps of its pipelines is many megabytes: it is only on disk, and
/// is given to the device as the file itself in memory.</summary>
internal static unsafe class ShaderCache
{
    private const int KeyBytes = 32;
    /// <summary>Where DXBC's header keeps the length of the whole, and how long the header is.</summary>
    private const int DxbcLengthOffset = 24, DxbcHeaderBytes = 32;

    /// <summary>From how many bytes on a file is held as memory rather than read, and written beside the frame: a driver's pipelines are
    /// stored again between two frames, which must not wait for the disk.</summary>
    private const int LargeFrom = 1 << 20;
    /// <summary>The most a driver's pipelines are kept in. The file has those of every program and of every shader there ever was here,
    /// and none can be taken out: past this it is begun anew, for one slower start.</summary>
    internal static long MostKeptPipelines { get; set; } = 64L << 20;

    private static readonly ConcurrentDictionary<(UInt128, UInt128), byte[]> Kept = new();
    /// <summary>The files given out as memory, by where they start.</summary>
    private static readonly ConcurrentDictionary<nint, MappedFile> Mapped = new();
    private static readonly Lock Writing = new();
    /// <summary>The number of the last of what was stored under each name, of all that was given to a thread to write.</summary>
    private static readonly Dictionary<(UInt128, UInt128), int> Newest = [];
    private static Thread? _writer;
    private static int _stored;
    private static readonly DiskCache Disk = DiskCache.Shared("ShaderCache", IsBytecode);

    /// <summary>Whether a file has a shader as Direct3D's compilers made it, which any card's driver takes; a driver's own pipelines
    /// are for the card and the driver they were made by.</summary>
    private static bool IsBytecode(string path)
    {
        Span<byte> start = stackalloc byte[DxbcMark.Length];
        using var file = File.OpenRead(path);
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(DxbcMark);
    }

    private static ReadOnlySpan<byte> DxbcMark => "DXBC"u8;

    /// <summary>A fx_rhi_shader_cache: context, load, release, store and keep_source, the last of which it does
    /// without.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Callbacks
    {
        public nint Context;
        public delegate* unmanaged<nint, byte*, nint*, nuint*, byte> Load;
        public delegate* unmanaged<nint, nint, void> Release;
        public delegate* unmanaged<nint, byte*, byte*, nuint, void> Store;
        public nint KeepSource;
    }

    /// <summary>The fx_rhi_shader_cache to hand a device as it opens; it lives as long as the process.</summary>
    public static nint Hooks { get; } = Made();

    /// <summary>The folder compiled shaders are kept in between runs; null keeps them for the process alone. By default
    /// Fluxion's in the system's folder for programs' local data, which every program on the engine shares: a key says
    /// everything that decides what is under it.</summary>
    public static string? Folder
    {
        get => Disk.Folder;
        set => Disk.Folder = value;
    }

    /// <summary>Lets go of what the process keeps, so that the next load reads the disk.</summary>
    public static void Forget() => Kept.Clear();

    private static nint Made()
    {
        var callbacks = (Callbacks*)NativeMemory.AllocZeroed((nuint)sizeof(Callbacks));
        callbacks->Load = &Load;
        callbacks->Release = &Release;
        callbacks->Store = &Store;
        return (nint)callbacks;
    }

    /// <summary>fluxion-rhi's key: 32 bytes.</summary>
    private static (UInt128, UInt128) KeyOf(byte* key) =>
        (Unsafe.ReadUnaligned<UInt128>(key), Unsafe.ReadUnaligned<UInt128>(key + sizeof(UInt128)));

    /// <summary>Whether the bytes are whole as far as can be told here: a DXBC container (DXIL's too) says its length;
    /// what the drivers keep, they check themselves.</summary>
    private static bool IsWhole(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 0 && (!bytes.StartsWith(DxbcMark)
                             || bytes.Length >= DxbcHeaderBytes && BitConverter.ToUInt32(bytes[DxbcLengthOffset..]) == (uint)bytes.Length);

    /// <summary>The bytes kept under key, in the process or else on disk, copied for fluxion-rhi to hold until it calls
    /// <see cref="Release"/>.</summary>
    [UnmanagedCallersOnly]
    private static byte Load(nint context, byte* key, nint* bytes, nuint* size)
    {
        var name = KeyOf(key);
        if (!Kept.TryGetValue(name, out var kept))
        {
            WaitForWriter(name);
            if (Disk.Map(new(key, KeyBytes), LargeFrom) is { } file)
            {
                if (file.Length > MostKeptPipelines || !IsWhole(new(file.Start, (int)file.Length)))
                {
                    file.Dispose();
                    return 0;
                }
                (*bytes, *size) = ((nint)file.Start, (nuint)file.Length);
                Mapped[*bytes] = file;
                return 1;
            }
            if (Read(key) is not { } read) return 0;
            kept = Kept.GetOrAdd(name, read);
        }
        var copy = NativeMemory.Alloc((nuint)kept.Length);
        kept.CopyTo(new Span<byte>(copy, kept.Length));
        (*bytes, *size) = ((nint)copy, (nuint)kept.Length);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void Release(nint context, nint bytes)
    {
        if (Mapped.TryRemove(bytes, out var file)) file.Dispose();
        else NativeMemory.Free((void*)bytes);
    }

    /// <summary>Keeps the bytes under key, in the process and on disk, or on disk alone where they are many, in place of any kept there
    /// before, as fluxion-rhi stores a pipeline cache again when it grows.</summary>
    [UnmanagedCallersOnly]
    private static void Store(nint context, byte* key, byte* bytes, nuint size)
    {
        var name = KeyOf(key);
        if (size >= LargeFrom && Folder is not null)
        {
            WriteBeside(name, new ReadOnlySpan<byte>(key, KeyBytes).ToArray(), bytes, size);
            return;
        }
        // What was many before is few now: the thread must not come after this.
        WaitForWriter(name);
        var stored = GC.AllocateUninitializedArray<byte>((int)size);
        new ReadOnlySpan<byte>(bytes, stored.Length).CopyTo(stored);
        Kept[name] = stored;
        Disk.Write(new ReadOnlySpan<byte>(key, KeyBytes), stored);
    }

    /// <summary>Writes a copy of the bytes on a thread of its own, unless something newer is stored under the name before it comes to
    /// that. It is a thread the process waits for, as a device stores its pipelines while it closes.</summary>
    private static void WriteBeside((UInt128, UInt128) name, byte[] key, byte* bytes, nuint size)
    {
        var copy = (nint)NativeMemory.Alloc(size);
        NativeMemory.Copy(bytes, (void*)copy, size);
        lock (Writing)
        {
            Kept.TryRemove(name, out _);
            var (number, before) = (++_stored, _writer);
            Newest[name] = number;
            _writer = new Thread(() =>
            {
                before?.Join();
                bool isNewest;
                lock (Writing) isNewest = Newest[name] == number;
                if (isNewest) Disk.Write(key, file => file.Write(new ReadOnlySpan<byte>((void*)copy, (int)size)));
                NativeMemory.Free((void*)copy);
            }) { Name = "Shader cache", IsBackground = false };
            _writer.Start();
        }
    }

    /// <summary>Until what was stored under the name is on disk, where a device opens again right after another closed.</summary>
    private static void WaitForWriter((UInt128, UInt128) name)
    {
        Thread? writer;
        lock (Writing) writer = Newest.ContainsKey(name) ? _writer : null;
        writer?.Join();
    }

    /// <summary>What is kept on disk under key; null where there is nothing, or what is there is not whole.</summary>
    private static byte[]? Read(byte* key) => Disk.Read(new ReadOnlySpan<byte>(key, KeyBytes)) is { } read && IsWhole(read) ? read : null;
}
