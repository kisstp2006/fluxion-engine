// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.PluginPackages;

/// <summary>Several files of a project that are written, replaced and deleted together: all of them, or none when one cannot be.</summary>
internal sealed class WholeChange(string project)
{
    /// <summary>Where files are made ready and kept until all is done: in the project, so that they only have to be renamed.</summary>
    private const string WorkFolder = ".fluxion/installing-";

    /// <summary>What each file is to hold; null for one that is to go.</summary>
    private readonly Dictionary<string, byte[]?> _wanted = new(StringComparer.OrdinalIgnoreCase);

    public void Write(string path, byte[] bytes) => _wanted[Path.GetFullPath(path)] = bytes;
    public void Delete(string path) => _wanted[Path.GetFullPath(path)] = null;
    /// <summary>What a file is to hold so far; null where nothing is to be written to it.</summary>
    public byte[]? Holds(string path) => _wanted.GetValueOrDefault(Path.GetFullPath(path));

    public void Write(IEnumerable<FileChange> changes)
    {
        foreach (var change in changes) Write(change.Path, change.After);
    }

    /// <exception cref="PackageException">A file could not be written; all is as it was.</exception>
    public void Do()
    {
        var work = Path.Combine(project, WorkFolder + Guid.NewGuid().ToString("N"));
        var done = new List<(string Path, string? Before, bool IsThere)>();
        var madeFolders = new List<string>();
        try
        {
            Directory.CreateDirectory(work);
            var ready = _wanted.Select((wanted, number) => (Path: wanted.Key, Bytes: wanted.Value, New: Path.Combine(work, $"{number}.new"), Before: Path.Combine(work, $"{number}.before"))).ToArray();
            foreach (var file in ready)
                if (file.Bytes is { } bytes) File.WriteAllBytes(file.New, bytes);
            foreach (var file in ready)
            {
                var wasThere = File.Exists(file.Path);
                if (wasThere) File.Move(file.Path, file.Before);
                done.Add((file.Path, wasThere ? file.Before : null, file.Bytes is not null));
                if (file.Bytes is null) continue;
                MakeFolder(Path.GetDirectoryName(file.Path)!, madeFolders);
                File.Move(file.New, file.Path);
            }
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException)
        {
            foreach (var (path, before, isThere) in Enumerable.Reverse(done))
            {
                if (isThere) File.Delete(path);
                if (before is not null) File.Move(before, path);
            }
            foreach (var folder in Enumerable.Reverse(madeFolders)) Directory.Delete(folder);
            throw new PackageException($"Nothing was changed: {fault.Message}", fault);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            DropEmpty(Path.GetDirectoryName(work)!);
        }
        foreach (var folder in _wanted.Where(wanted => wanted.Value is null).Select(wanted => Path.GetDirectoryName(wanted.Key)!).Distinct(StringComparer.OrdinalIgnoreCase)) DropEmpty(folder);
    }

    private static void MakeFolder(string folder, List<string> made)
    {
        if (Directory.Exists(folder)) return;
        MakeFolder(Path.GetDirectoryName(folder)!, made);
        Directory.CreateDirectory(folder);
        made.Add(folder);
    }

    /// <summary>Takes away a folder that nothing is left in, and those around it, up to the project's.</summary>
    private void DropEmpty(string folder)
    {
        for (var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project)); folder.Length > root.Length && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any(); folder = Path.GetDirectoryName(folder)!)
            Directory.Delete(folder);
    }
}
