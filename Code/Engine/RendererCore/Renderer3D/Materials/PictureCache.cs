// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Fluxion.Core.Files;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Pictures as they were made from their files, kept on disk between runs: compressing one takes far longer than
/// reading it back. Each is kept under what decides it: its file's bytes, what is made of them and <see cref="Version"/>.
/// Any thread uses it.</summary>
internal static class PictureCache
{
    /// <summary>Raised when the same file would be made another picture: by another compressor, or other smaller levels.</summary>
    private const int Version = 1;
    /// <summary>More levels than a picture can have: what says so is no picture of ours.</summary>
    private const int MostLevels = 32;

    /// <summary>What a kept picture begins with, its levels after it, finest first.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public int Width, Height, Levels;
        public Format Format;
    }

    internal static DiskCache Disk { get; } = DiskCache.Shared("PictureCache");

    /// <summary>What <paramref name="make"/> makes of a file's bytes as <paramref name="madeAs"/> says, or what an earlier
    /// run made.</summary>
    public static Picture Of(ReadOnlySpan<byte> file, string madeAs, Func<Picture> make)
    {
        var key = KeyOf(file, madeAs);
        if (Read(key) is { } kept) return kept;
        var made = make();
        Write(key, made);
        return made;
    }

    /// <summary>What an earlier run made of a file's bytes as <paramref name="madeAs"/> says; null where none did.</summary>
    public static Picture? Find(ReadOnlySpan<byte> file, string madeAs) => Read(KeyOf(file, madeAs));

    /// <summary>Keeps <paramref name="made"/> as what is made of a file's bytes so.</summary>
    public static void Keep(ReadOnlySpan<byte> file, string madeAs, Picture made) => Write(KeyOf(file, madeAs), made);

    private static byte[] KeyOf(ReadOnlySpan<byte> file, string madeAs)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(file);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{madeAs} {Version}"));
        return hash.GetHashAndReset();
    }

    /// <summary>The levels are read straight into their own arrays; a file that is not as long as they are is not
    /// whole.</summary>
    private static Picture? Read(byte[] key) => Disk.Read(key, static file =>
    {
        var header = default(Header);
        file.ReadExactly(MemoryMarshal.AsBytes(new Span<Header>(ref header)));
        if (header.Width <= 0 || header.Height <= 0 || header.Levels is <= 0 or > MostLevels) return null;
        var lengths = new int[header.Levels];
        file.ReadExactly(MemoryMarshal.AsBytes(lengths.AsSpan()));
        if (lengths.Any(length => length <= 0) || lengths.Sum(length => (long)length) != file.Length - file.Position) return null;
        var levels = new byte[lengths.Length][];
        for (var level = 0; level < levels.Length; level++)
            file.ReadExactly(levels[level] = GC.AllocateUninitializedArray<byte>(lengths[level]));
        return new Picture(header.Width, header.Height, header.Format, levels);
    });

    private static void Write(byte[] key, Picture picture) => Disk.Write(key, file =>
    {
        var header = new Header { Width = picture.Width, Height = picture.Height, Levels = picture.Levels.Length, Format = picture.Format };
        file.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<Header>(in header)));
        file.Write(MemoryMarshal.AsBytes<int>(Array.ConvertAll(picture.Levels, level => level.Length)));
        foreach (var level in picture.Levels) file.Write(level);
    });
}
