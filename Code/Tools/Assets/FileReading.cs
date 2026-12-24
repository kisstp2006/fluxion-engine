// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using Fluxion.Core.Assets;

namespace Fluxion.Assets;

/// <summary>What was read in a file: no names for one that is no text.</summary>
/// <param name="Content">A number made from all its bytes; zero for one that is no text.</param>
/// <param name="IsData">Whether it begins as JSON does or is a MaterialX document, so that what it names is meant to be there.</param>
internal sealed record ReadFile(UInt128 Content, bool IsData, AssetName[] Names)
{
    /// <summary>For one that is no text a number made from pieces of it, by which it is told from others of its size; else zero.</summary>
    public UInt128 Sample { get; init; }
}

/// <summary>Reads files for the names of assets in them, of any size, a piece at a time.</summary>
internal static class FileReading
{
    public const string ImportExtension = ImportFile.Extension, CodeExtension = ".cs";
    private const int PieceLength = 1024 * 1024;
    /// <summary>A file with a zero among so many first bytes is no text.</summary>
    private const int LookedAt = 512;
    /// <summary>A file that is no text may be very large, and only so much of it is read: pieces of it, from its start to its end.</summary>
    private const int SamplePieces = 8, SamplePieceLength = 8 * 1024;
    /// <summary>Kinds that are known to be no text.</summary>
    private static readonly HashSet<string> NoTexts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi", ".hdr", ".exr", ".dds", ".ktx2", ".webp", ".glb", ".fbx", ".ogg", ".wav", ".mp3", ".flac", ".opus",
        ".ttf", ".otf", ".mp4", ".webm", ".zip", ".dll", ".exe", ".pdb", ".ico", ".blend",
    };

    public static bool IsCode(string path) => Path.GetExtension(path.AsSpan()).Equals(CodeExtension, StringComparison.OrdinalIgnoreCase);

    public static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);

    /// <param name="path">Of the file, in the project.</param>
    public static ReadFile Read(string file, string path)
    {
        using var stream = Open(file);
        if (NoTexts.Contains(Path.GetExtension(file))) return ReadSample(stream);
        // Room for more than it says it has, so that it is read at once.
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(stream.Length + 1, BesideNames.IsReadWhole(path) ? Array.MaxLength / 2 : PieceLength) + NameFinder.Longest * 3);
        try
        {
            var (found, names) = (new List<FoundName>(), new HashSet<AssetName>());
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var (from, held, isData, isFirst) = (0, 0, false, true);
            while (true)
            {
                var read = stream.ReadAtLeast(buffer.AsSpan(held), buffer.Length - held, throwOnEndOfStream: false);
                var isLast = held + read < buffer.Length;
                var text = buffer.AsSpan(0, held + read);
                if (isFirst)
                {
                    if (text[..Math.Min(text.Length, LookedAt)].Contains((byte)0)) return ReadSample(stream);
                    isData = BesideNames.IsReadWhole(path) || !IsCode(file) && BeginsAsJson(text);
                }
                hash.AppendData(text[held..]);
                // A name that may not be whole is looked for again in the next piece, with the letter before it.
                var until = isLast ? text.Length : text.Length - NameFinder.Longest * 2;
                NameFinder.Find(text, from, until, path, found);
                foreach (var name in found) names.Add(name.Name);
                found.Clear();
                if (isLast) break;
                text[(until - 1)..].CopyTo(buffer);
                (held, from, isFirst) = (text.Length - until + 1, 1, false);
            }
            return new(NumberOf(hash), isData, [.. names]);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static ReadFile ReadSample(FileStream stream)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var piece = new byte[SamplePieceLength];
        var length = stream.Length;
        var isWhole = length <= SamplePieces * SamplePieceLength;
        for (var at = 0; at < SamplePieces; at++)
        {
            var place = isWhole ? at * SamplePieceLength : (length - SamplePieceLength) * at / (SamplePieces - 1);
            hash.AppendData(piece, 0, RandomAccess.Read(stream.SafeFileHandle, piece, place));
        }
        return new(0, false, []) { Sample = NumberOf(hash) };
    }

    private static UInt128 NumberOf(IncrementalHash hash) => BinaryPrimitives.ReadUInt128LittleEndian(hash.GetHashAndReset());

    private static bool BeginsAsJson(ReadOnlySpan<byte> text)
    {
        if (text.StartsWith("\uFEFF"u8)) text = text["\uFEFF"u8.Length..];
        text = text[NameFinder.SkipSpace(text, 0)..];
        return text.StartsWith("{"u8) || text.StartsWith("["u8) || text.StartsWith("//"u8) || text.StartsWith("/*"u8);
    }

    /// <summary>The id in a <c>.uid</c> file; none where it holds something else.</summary>
    public static AssetId ReadId(string file)
    {
        using var stream = Open(file);
        using var text = new StreamReader(stream);
        return AssetId.TryParse(text.ReadToEnd(), out var id) ? id : AssetId.None;
    }
}
