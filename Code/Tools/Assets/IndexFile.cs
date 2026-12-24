// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Id;

namespace Fluxion.Assets;

/// <summary>What an index knows, as it is kept on the disk.</summary>
internal sealed class KeptIndex
{
    public List<IndexEntry> Entries { get; init; } = [];
    /// <summary>Which file keeps an id that several have.</summary>
    public List<(AssetId Id, string Path)> Keepers { get; init; } = [];
    /// <summary>Ids several files have, of which nobody knows whose it is.</summary>
    public List<AssetId> Undecided { get; init; } = [];
    public int Comparison { get; init; }
    public bool HasSeenAll { get; init; }
}

/// <summary>Reads and writes the kept file. It is whole or it counts as none, as all in it can be found again.</summary>
internal static class IndexFile
{
    public const string Name = "assets.index";
    private const uint Mark = 0x49415846; // "FXAI"
    private const int Version = 3;
    private const int IdLength = 16;

    public static KeptIndex? Read(string file)
    {
        try
        {
            var bytes = File.ReadAllBytes(file);
            var length = bytes.Length - SHA256.HashSizeInBytes;
            if (length < 0 || !SHA256.HashData(bytes.AsSpan(0, length)).AsSpan().SequenceEqual(bytes.AsSpan(length))) return null;
            using var from = new BinaryReader(new MemoryStream(bytes, 0, length), Encoding.UTF8);
            return from.ReadUInt32() == Mark && from.ReadInt32() == Version ? Read(from) : null;
        }
        catch (Exception missing) when (missing is IOException or UnauthorizedAccessException) { return null; }
    }

    public static void Write(string file, KeptIndex kept)
    {
        var bytes = new MemoryStream();
        using (var to = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
        {
            to.Write(Mark);
            to.Write(Version);
            Write(to, kept);
        }
        bytes.Write(SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length)));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var beside = $"{file}.{Guid.NewGuid():N}.new";
        try
        {
            File.WriteAllBytes(beside, bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
            File.Move(beside, file, overwrite: true);
        }
        catch
        {
            File.Delete(beside);
            throw;
        }
    }

    /// <summary>Takes away what a program that ended while writing left behind.</summary>
    public static void DropLeftOver(string folder)
    {
        try
        {
            foreach (var left in Directory.GetFiles(folder, Name + ".*.new"))
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(left) > TimeSpan.FromMinutes(1)) File.Delete(left);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
    }

    private static KeptIndex Read(BinaryReader from)
    {
        var kept = new KeptIndex { Comparison = from.ReadInt32(), HasSeenAll = from.ReadBoolean() };
        for (var left = from.ReadInt32(); left > 0; left--)
            kept.Entries.Add(new(from.ReadString())
            {
                File = ReadMark(from), Uid = ReadMark(from), Import = ReadMark(from), Id = ReadId(from), Content = ReadNumber(from), Sample = ReadNumber(from),
                IsData = from.ReadBoolean(), Names = ReadNames(from), ImportNames = ReadNames(from), Last = ReadMark(from), Since = from.ReadInt32(),
            });
        for (var left = from.ReadInt32(); left > 0; left--) kept.Keepers.Add((ReadId(from), from.ReadString()));
        for (var left = from.ReadInt32(); left > 0; left--) kept.Undecided.Add(ReadId(from));
        return kept;
    }

    private static void Write(BinaryWriter to, KeptIndex kept)
    {
        to.Write(kept.Comparison);
        to.Write(kept.HasSeenAll);
        to.Write(kept.Entries.Count);
        foreach (var entry in kept.Entries)
        {
            to.Write(entry.Path);
            foreach (var mark in (ReadOnlySpan<FileMark>)[entry.File, entry.Uid, entry.Import]) Write(to, mark);
            Write(to, entry.Id);
            Write(to, entry.Content);
            Write(to, entry.Sample);
            to.Write(entry.IsData);
            Write(to, entry.Names);
            Write(to, entry.ImportNames);
            Write(to, entry.Last);
            to.Write(entry.Since);
        }
        to.Write(kept.Keepers.Count);
        foreach (var (id, path) in kept.Keepers)
        {
            Write(to, id);
            to.Write(path);
        }
        to.Write(kept.Undecided.Count);
        foreach (var id in kept.Undecided) Write(to, id);
    }

    private static FileMark ReadMark(BinaryReader from) => new(from.ReadInt64(), from.ReadInt64(), from.ReadBoolean());

    private static void Write(BinaryWriter to, FileMark mark)
    {
        to.Write(mark.Size);
        to.Write(mark.Time);
        to.Write(mark.IsUnsure);
    }

    private static UInt128 ReadNumber(BinaryReader from) => new(from.ReadUInt64(), from.ReadUInt64());

    private static void Write(BinaryWriter to, UInt128 number)
    {
        to.Write((ulong)(number >> 64));
        to.Write((ulong)number);
    }

    private static AssetId ReadId(BinaryReader from)
    {
        Span<byte> bytes = stackalloc byte[IdLength];
        from.BaseStream.ReadExactly(bytes);
        return new(new Uuid(bytes));
    }

    private static void Write(BinaryWriter to, AssetId id)
    {
        Span<byte> bytes = stackalloc byte[IdLength];
        id.Uuid.WriteBytes(bytes);
        to.Write(bytes);
    }

    private static AssetName[] ReadNames(BinaryReader from)
    {
        var names = new AssetName[from.ReadInt32()];
        foreach (ref var name in names.AsSpan())
        {
            var kind = (UseKind)from.ReadByte();
            name = kind == UseKind.Link ? new(kind, ReadId(from), "") : new(kind, default, from.ReadString());
        }
        return names;
    }

    private static void Write(BinaryWriter to, AssetName[] names)
    {
        to.Write(names.Length);
        foreach (var name in names)
        {
            to.Write((byte)name.Kind);
            if (name.Kind == UseKind.Link) Write(to, name.Id);
            else to.Write(name.Text);
        }
    }
}
