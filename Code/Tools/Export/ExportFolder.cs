// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;

namespace Fluxion.Export;

/// <summary>A file of the copy.</summary>
/// <param name="Path">Where in the copy, with <c>/</c> between the names.</param>
/// <param name="Source">The file it is a copy of; null for one that is made of <paramref name="Contents"/>.</param>
internal sealed record ExportFile(string Path, string? Source, byte[]? Contents = null);

/// <summary>The folder a copy is made in. A list in it says which files are the export's own: those it changes and takes
/// away, and no other.</summary>
internal sealed class ExportFolder
{
    /// <summary>The list, which says of a folder that it is a copy of a game.</summary>
    public const string ListFile = "fluxion-export.json";
    private const string GameKey = "game", FilesKey = "files";
    private const int CompareAtOnce = 1 << 20;

    private readonly string _game;
    private readonly HashSet<string> _before;

    private ExportFolder(string root, string game, HashSet<string> before) => (Root, _game, _before) = (root, game, before);

    public string Root { get; }

    /// <summary>The folder <paramref name="path"/>, which need not be there yet. One that holds anything but an earlier
    /// copy of <paramref name="game"/> is refused, and nothing in it is touched.</summary>
    public static ExportFolder Open(string path, string game, string projectRoot)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (File.Exists(root)) throw new ExportException($"{root} is a file: name a folder for the copy");
        if (IsIn(projectRoot, root)) throw new ExportException($"{root} holds the project itself: name another folder for the copy");
        // The engine would find every asset twice.
        if (IsIn(root, projectRoot) && !Path.GetRelativePath(projectRoot, root).Split(Path.DirectorySeparatorChar).Any(AssetDatabase.IsPassedOver))
            throw new ExportException($"{root} is in the project's own folder, whose assets would then be there twice: name a folder outside it");
        if (!Directory.Exists(root) || !Directory.EnumerateFileSystemEntries(root).Any()) return new(root, game, []);
        var list = Path.Combine(root, ListFile);
        if (!File.Exists(list)) throw new ExportException($"{root} holds something else: name a new or an empty folder for the copy");
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(list));
            var before = read.RootElement.GetProperty(GameKey).GetString();
            if (before != game) throw new ExportException($"{root} holds a copy of {before}, not of {game}: name another folder");
            var files = read.RootElement.GetProperty(FilesKey).EnumerateArray().Select(file => file.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // The list is in a folder anybody may write in: nothing outside the folder is ever taken away for it.
            if (files.Any(file => !IsIn(Path.GetFullPath(Path.Combine(root, file)), root))) throw new FormatException();
            return new(root, game, files);
        }
        catch (Exception wrong) when (wrong is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new ExportException($"{list} cannot be read, so nobody can say what in {root} is the export's: name another folder");
        }
    }

    private static bool IsIn(string path, string folder) =>
        (path + Path.DirectorySeparatorChar).StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Makes the folder hold <paramref name="files"/>: writes those that are new or changed, and takes away those
    /// an earlier export wrote that are not among them. Gives how many of each.</summary>
    public (int Copied, int Removed) Write(IReadOnlyList<ExportFile> files, Action<int, string> progressed, CancellationToken stop)
    {
        Directory.CreateDirectory(Root);
        var now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
            if (!now.Add(file.Path)) throw new ExportException($"two files would be {file.Path} in the copy: give the project's another name");
        // Written first with both, so that a copy stopped halfway is still known as one, with all that is the export's.
        WriteList(now.Union(_before));
        var copied = 0;
        for (var at = 0; at < files.Count; at++)
        {
            stop.ThrowIfCancellationRequested();
            progressed(at, files[at].Path);
            if (Put(files[at])) copied++;
        }
        var removed = 0;
        foreach (var old in _before)
        {
            if (now.Contains(old) || Path.Combine(Root, old) is var path && !File.Exists(path)) continue;
            File.Delete(path);
            removed++;
            for (var folder = Path.GetDirectoryName(path)!; folder.Length > Root.Length && !Directory.EnumerateFileSystemEntries(folder).Any(); folder = Path.GetDirectoryName(folder)!)
                Directory.Delete(folder);
        }
        WriteList(now);
        return (copied, removed);
    }

    private void WriteList(IEnumerable<string> files)
    {
        var list = new JsonObject { [GameKey] = _game, [FilesKey] = new JsonArray([.. files.Order(StringComparer.OrdinalIgnoreCase).Select(file => (JsonNode)file)]) };
        File.WriteAllText(Path.Combine(Root, ListFile), list.ToJsonString(new() { WriteIndented = true }));
    }

    /// <summary>Writes a file where the copy has not the same already; whether it did.</summary>
    private bool Put(ExportFile file)
    {
        var target = Path.Combine(Root, file.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (file.Source is null)
        {
            if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(file.Contents)) return false;
            File.WriteAllBytes(target, file.Contents!);
            return true;
        }
        var (source, copy) = (new FileInfo(file.Source), new FileInfo(target));
        if (copy.Exists && copy.Length == source.Length)
        {
            if (copy.LastWriteTimeUtc == source.LastWriteTimeUtc) return false;
            if (SameContents(source, copy))
            {
                // For the next export to see it at a glance.
                if (!copy.IsReadOnly) copy.LastWriteTimeUtc = source.LastWriteTimeUtc;
                return false;
            }
        }
        if (copy is { Exists: true, IsReadOnly: true }) copy.IsReadOnly = false;
        source.CopyTo(target, overwrite: true);
        return true;
    }

    private static bool SameContents(FileInfo one, FileInfo other)
    {
        using var first = one.OpenRead();
        using var second = other.OpenRead();
        var (left, right) = (new byte[CompareAtOnce], new byte[CompareAtOnce]);
        while (true)
        {
            var read = first.ReadAtLeast(left, CompareAtOnce, throwOnEndOfStream: false);
            if (second.ReadAtLeast(right, CompareAtOnce, throwOnEndOfStream: false) != read || !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read))) return false;
            if (read < CompareAtOnce) return true;
        }
    }
}
