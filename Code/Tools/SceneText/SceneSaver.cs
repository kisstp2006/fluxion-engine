// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Security.Cryptography;

namespace Fluxion.SceneText;

/// <summary>What became of a scene's file since it was read or saved here.</summary>
public enum OnDisk { Same, Changed, Gone }

/// <summary>Puts a scene on the disk so that its file is at every moment either the old one or the new one, whole.</summary>
public static class SceneSaver
{
    private const int MostKept = 10;
    private const string TimeFormat = "yyyy-MM-dd HH-mm-ss-fffffff";

    /// <summary>Saves a scene. The version before goes to <c>olderFolder/file name/time.json</c>, the time in UTC, where the last
    /// <paramref name="keep"/> stay; none is kept without such a folder. Scenes of one name in different folders need
    /// different folders for it too.</summary>
    /// <exception cref="IOException">The disk is full, or the file is locked or read-only. The old file is as it was,
    /// and the scene is still open with all its changes.</exception>
    public static void Save(SceneFile file, string path, string? olderFolder, int keep = MostKept)
    {
        var bytes = file.ToBytes();
        var older = Replace(bytes, path, olderFolder);
        file.DiskHash = SHA256.HashData(bytes);
        if (older is not null) DropOldest(older, keep);
    }

    /// <summary>Saves any file so, as a <see cref="JsonText"/>'s.</summary>
    public static void Save(ReadOnlyMemory<byte> bytes, string path, string? olderFolder, int keep = MostKept)
    {
        if (Replace(bytes, path, olderFolder) is { } older) DropOldest(older, keep);
    }

    /// <summary>Puts a new file there, whole or not at all.</summary>
    /// <exception cref="IOException">The disk is full, or a file is there already, which stays as it is.</exception>
    public static void SaveNew(ReadOnlyMemory<byte> bytes, string path) => Replace(bytes, path, olderFolder: null, isNew: true);

    /// <summary>Has what another program made of the file be known here, so that only a further change of it counts as one.</summary>
    public static void Accept(SceneFile file, string path) => file.DiskHash = HashOf(path) ?? file.DiskHash;

    /// <summary>All that was read from the file is in the scene by now: only what another program makes of it from then on is seen as a change.</summary>
    public static void Accept(SceneFile file, SceneFile read) => file.DiskHash = read.DiskHash;

    /// <summary>Puts the bytes in the file's place, and gives the folder its version before was kept in; null for none.</summary>
    private static string? Replace(ReadOnlyMemory<byte> bytes, string path, string? olderFolder, bool isNew = false)
    {
        path = Path.GetFullPath(path);
        var beside = $"{path}.{Guid.NewGuid():N}.saving";
        var older = olderFolder is null ? null : Path.Combine(olderFolder, Path.GetFileName(path));
        string? former = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(beside, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(bytes.Span);
                stream.Flush(flushToDisk: true);
            }
            if (older is not null && File.Exists(path))
            {
                Directory.CreateDirectory(older);
                former = Path.Combine(older, TimeAfterAll(older).ToString(TimeFormat, CultureInfo.InvariantCulture) + Path.GetExtension(path));
                File.Copy(path, former);
                // A read-only file has a read-only copy, which could not be deleted again.
                File.SetAttributes(former, FileAttributes.Normal);
            }
            File.Move(beside, path, overwrite: !isNew);
        }
        catch (Exception wrong) when (wrong is IOException or UnauthorizedAccessException)
        {
            File.Delete(beside);
            if (former is not null) File.Delete(former);
            throw new IOException($"{path} is not saved, and the file is as it was: {wrong.Message}", wrong);
        }
        return former is null ? null : older;
    }

    /// <summary>Whether another program changed or deleted the file since it was read or saved here.</summary>
    public static OnDisk Check(SceneFile file, string path) => HashOf(path) is not { } hash ? OnDisk.Gone : hash.AsSpan().SequenceEqual(file.DiskHash) ? OnDisk.Same : OnDisk.Changed;

    /// <summary>Of the file as it is on the disk; null where there is none.</summary>
    private static byte[]? HashOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return SHA256.HashData(stream);
        }
        catch (Exception gone) when (gone is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>The time now, or right after the newest version when the clock was set back since: the newest must not
    /// count as the oldest.</summary>
    private static DateTime TimeAfterAll(string folder)
    {
        var time = DateTime.UtcNow;
        foreach (var version in Directory.GetFiles(folder))
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(version), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var other) && other >= time)
                time = other.AddTicks(1);
        return time;
    }

    private static void DropOldest(string folder, int keep)
    {
        // The names are times, so their order is that of the versions.
        foreach (var version in Directory.GetFiles(folder).OrderDescending(StringComparer.Ordinal).Skip(keep))
        {
            try
            {
                File.Delete(version);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                // The scene is saved; a version somebody looks at goes the next time.
            }
        }
    }
}
