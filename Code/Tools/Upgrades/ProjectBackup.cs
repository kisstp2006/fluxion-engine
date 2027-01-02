// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Upgrades;

/// <summary>A copy of a whole project beside it, without what is built anew, and the way back to it.</summary>
internal static class ProjectBackup
{
    private const string Day = "yyyy-MM-dd";
    /// <summary>What an unfinished copy is called, so that nobody takes it for a whole one.</summary>
    private const string Unfinished = ".unfinished";

    /// <summary>Where a project is copied to: <c>Old Town backup 2027-03-02 (1.0.0-alpha.1)</c>, with a number behind it where that is there.</summary>
    public static string FolderFor(string project, string? version, DateTime day)
    {
        var name = $"{project} backup {day.ToString(Day, CultureInfo.InvariantCulture)}{(version is null ? "" : $" ({version})")}";
        return Enumerable.Range(1, int.MaxValue).Select(number => number == 1 ? name : $"{name} {number}").First(static folder => !Directory.Exists(folder));
    }

    /// <returns>The folder of the copy.</returns>
    public static string Make(string project, string folder, Action<string>? said, CancellationToken stop)
    {
        var made = folder + Unfinished;
        if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
        try
        {
            string[] files = [.. UpgradeJob.FilesOf(project)];
            var needed = files.Sum(file => new FileInfo(Path.Combine(project, file)).Length);
            if (new DriveInfo(Path.GetPathRoot(made)!).AvailableFreeSpace is var free && free < needed) throw new IOException($"The backup needs {needed >> 20} MB, and {free >> 20} MB are free");
            foreach (var file in files)
            {
                stop.ThrowIfCancellationRequested();
                said?.Invoke(file);
                var copy = Path.Combine(made, file);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(Path.Combine(project, file), copy);
            }
            Directory.Move(made, folder);
            return folder;
        }
        catch
        {
            if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
            throw;
        }
    }

    /// <summary>Whether two files hold the same. One that was not written since it was copied does.</summary>
    public static bool AreSame(string one, string other)
    {
        FileInfo first = new(one), second = new(other);
        if (!first.Exists || !second.Exists || first.Length != second.Length) return false;
        return first.LastWriteTimeUtc == second.LastWriteTimeUtc || File.ReadAllBytes(one).AsSpan().SequenceEqual(File.ReadAllBytes(other));
    }
}
