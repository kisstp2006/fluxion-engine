// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Graphics;

/// <summary>What fluxion-rhi and Fluxion Shader ask to keep through the fx_rhi_shader_cache its <see cref="Hooks"/>
/// point at, under their 32-byte keys: the bytecode Direct3D's HLSL compiler made, the DXIL DXC made, each keyed by
/// what it was made from; and the driver's compiled pipelines (Direct3D 12's pipeline library, Vulkan's pipeline cache,
/// OpenGL's program binaries), keyed by the card and the driver and stored again as they grow. Each is kept for the life
/// of the process, so that a device opened again, or a renderer made again on one, does not compile again what was
/// compiled before; and on disk in <see cref="Folder"/>, so that the next run does not either: a file a key, written
/// whole beside its place and then moved there, so that a process reading the folder never sees part of one. A file
/// read is marked as written then, and once a process, in the background, what no run has read or written for
/// <see cref="KeptUnused"/> is deleted, so that shaders edited away do not pile up.</summary>
internal static unsafe class ShaderCache
{
    private const string Extension = ".bin";
    private const string PartExtension = ".part";
    private const int KeyBytes = 32;
    /// <summary>Where DXBC's header keeps the length of the whole, and how long the header is.</summary>
    private const int DxbcLengthOffset = 24, DxbcHeaderBytes = 32;

    /// <summary>How long a file no run reads or writes is kept, and how long one a process left half written.</summary>
    private static readonly TimeSpan KeptUnused = TimeSpan.FromDays(30), PartLeft = TimeSpan.FromDays(1);

    private static readonly ConcurrentDictionary<(UInt128, UInt128), byte[]> Kept = new();
    private static int _trimmed;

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
    public static string? Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion", "ShaderCache");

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
        bytes.Length > 0 && (!bytes.StartsWith("DXBC"u8)
                             || bytes.Length >= DxbcHeaderBytes && BitConverter.ToUInt32(bytes[DxbcLengthOffset..]) == (uint)bytes.Length);

    /// <summary>The bytes kept under key, in the process or else on disk, copied for fluxion-rhi to hold until it calls
    /// <see cref="Release"/>.</summary>
    [UnmanagedCallersOnly]
    private static byte Load(nint context, byte* key, nint* bytes, nuint* size)
    {
        var name = KeyOf(key);
        if (!Kept.TryGetValue(name, out var kept))
        {
            if (Read(key) is not { } read) return 0;
            kept = Kept.GetOrAdd(name, read);
        }
        var copy = NativeMemory.Alloc((nuint)kept.Length);
        kept.CopyTo(new Span<byte>(copy, kept.Length));
        (*bytes, *size) = ((nint)copy, (nuint)kept.Length);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void Release(nint context, nint bytes) => NativeMemory.Free((void*)bytes);

    /// <summary>From how many bytes on a file is written beside the frame: a driver's pipelines, many megabytes, are
    /// stored again between two frames, which must not wait for the disk.</summary>
    private const int WrittenBesideFrom = 1 << 20;

    private static readonly Lock Beside = new();

    /// <summary>Keeps the bytes under key, in the process and on disk, in place of any kept there before, as fluxion-rhi
    /// stores a pipeline cache again when it grows.</summary>
    [UnmanagedCallersOnly]
    private static void Store(nint context, byte* key, byte* bytes, nuint size)
    {
        var stored = GC.AllocateUninitializedArray<byte>((int)size);
        new ReadOnlySpan<byte>(bytes, stored.Length).CopyTo(stored);
        var name = KeyOf(key);
        Kept[name] = stored;
        if (PathOf(key) is not { } path) return;
        if (stored.Length < WrittenBesideFrom) Write(path, stored);
        else new Thread(() => WriteNewest(name, path, stored)) { Name = "Shader cache", IsBackground = false }.Start();
    }

    /// <summary>Writes what was stored, unless something newer was stored under its name since. The thread is one the
    /// process waits for, as a device stores its pipelines while it closes.</summary>
    private static void WriteNewest((UInt128, UInt128) name, string path, byte[] stored)
    {
        lock (Beside)
            if (!Kept.TryGetValue(name, out var newest) || newest == stored) Write(path, stored);
    }

    private static string? PathOf(byte* key) =>
        Folder is { } folder ? Path.Combine(folder, Convert.ToHexString(new ReadOnlySpan<byte>(key, KeyBytes)) + Extension) : null;

    /// <summary>What is kept on disk under key; null where there is nothing, or what is there is not whole. Nothing may
    /// leave a callback from native code, so a file another process is replacing is read as none.</summary>
    private static byte[]? Read(byte* key)
    {
        if (PathOf(key) is not { } path) return null;
        TrimOnce(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) return null;
        try
        {
            var read = File.ReadAllBytes(path);
            if (!IsWhole(read)) return null;
            MarkUsed(path);
            return read;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Marks a file read as written now, so that <see cref="Trim"/> keeps it; one another process is
    /// replacing is new already.</summary>
    private static void MarkUsed(string path)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Writes the bytes beside their place, under a name of this process and thread, and moves them there
    /// whole. Where the folder cannot be written, what they are is compiled again next run.</summary>
    private static void Write(string path, ReadOnlySpan<byte> bytes)
    {
        var partial = $"{path}.{Environment.ProcessId}.{Environment.CurrentManagedThreadId}{PartExtension}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = File.Create(partial)) file.Write(bytes);
            File.Move(partial, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception deleting) when (deleting is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Starts, the first time the process reads the folder, the deleting of what is kept there unused.</summary>
    private static void TrimOnce(string folder)
    {
        if (Interlocked.Exchange(ref _trimmed, 1) == 0) ThreadPool.QueueUserWorkItem(Trim, folder, preferLocal: false);
    }

    /// <summary>Deletes the files no run has read or written for <see cref="KeptUnused"/>, and those a process stopped
    /// writing more than <see cref="PartLeft"/> ago. One another process is using is left for a later run.</summary>
    internal static void Trim(string folder)
    {
        try
        {
            var now = DateTime.UtcNow;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                var kept = file.Extension switch { Extension => KeptUnused, PartExtension => PartLeft, _ => TimeSpan.MaxValue };
                if (kept == TimeSpan.MaxValue || now - file.LastWriteTimeUtc < kept) continue;
                try
                {
                    file.Delete();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
