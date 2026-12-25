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
    /// <param name="inMemory">Whether its levels are read into the program's own memory rather than left to the system
    /// (<see cref="PictureLevels"/>).</param>
    public static Picture Of(ReadOnlySpan<byte> file, string madeAs, bool inMemory, Func<Picture> make) => Find(file, madeAs, inMemory) ?? Keep(file, madeAs, inMemory, make());

    /// <summary>What an earlier run made of a file's bytes as <paramref name="madeAs"/> says; null where none did.</summary>
    public static Picture? Find(ReadOnlySpan<byte> file, string madeAs, bool inMemory) => Read(KeyOf(file, madeAs), inMemory);

    /// <summary>Keeps <paramref name="made"/> as what is made of a file's bytes so; the picture as it is kept.</summary>
    public static Picture Keep(ReadOnlySpan<byte> file, string madeAs, bool inMemory, Picture made)
    {
        var key = KeyOf(file, madeAs);
        Write(key, made);
        return inMemory ? made : Read(key, inMemory) ?? made;
    }

    private static byte[] KeyOf(ReadOnlySpan<byte> file, string madeAs)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(file);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{madeAs} {Version}"));
        return hash.GetHashAndReset();
    }

    /// <summary>A file that is not as long as its levels are is not whole.</summary>
    private static Picture? Read(byte[] key, bool inMemory) => Disk.Read(key, file =>
    {
        var header = default(Header);
        file.ReadExactly(MemoryMarshal.AsBytes(new Span<Header>(ref header)));
        if (header.Width <= 0 || header.Height <= 0 || header.Levels is <= 0 or > MostLevels) return null;
        var lengths = new int[header.Levels];
        file.ReadExactly(MemoryMarshal.AsBytes(lengths.AsSpan()));
        if (lengths.Any(length => length <= 0) || lengths.Sum(length => (long)length) != file.Length - file.Position) return null;
        if (inMemory)
        {
            var levels = new byte[lengths.Length][];
            for (var level = 0; level < levels.Length; level++)
                file.ReadExactly(levels[level] = GC.AllocateUninitializedArray<byte>(lengths[level]));
            return new Picture(header.Width, header.Height, header.Format, levels);
        }
        var kept = new PictureLevels(new MappedFile(file), lengths);
        kept.BringIn();
        return new Picture(header.Width, header.Height, header.Format, kept);
    });

    private static void Write(byte[] key, Picture picture) => Disk.Write(key, file =>
    {
        var header = new Header { Width = picture.Width, Height = picture.Height, Levels = picture.Kept.Count, Format = picture.Format };
        file.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<Header>(in header)));
        for (var level = 0; level < picture.Kept.Count; level++) file.Write(BitConverter.GetBytes(picture.Kept.LengthOf(level)));
        for (var level = 0; level < picture.Kept.Count; level++) file.Write(picture.Kept[level]);
    });
}
