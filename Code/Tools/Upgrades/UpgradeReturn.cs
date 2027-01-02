// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.PluginPackages;

namespace Fluxion.Upgrades;

/// <summary>The way back from an upgrade.</summary>
public static class UpgradeReturn
{
    /// <summary>The files that were changed by somebody since the upgrade and that the copy has otherwise: going back takes those changes too.</summary>
    public static IReadOnlyList<string> ChangedSince(this UpgradeReport report, string project)
    {
        var ofUpgrade = report.Changed.Concat(report.Gone).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. UpgradeJob.FilesOf(report.Backup).Where(file => !ofUpgrade.Contains(file) && !ProjectBackup.AreSame(Path.Combine(project, file), Path.Combine(report.Backup, file)))];
    }

    /// <summary>Gives the project every file as the copy has it, and takes away what the upgrade made. Files that somebody made since stay, as does the copy.</summary>
    /// <returns>The files that were put back or taken away.</returns>
    /// <exception cref="IOException">The copy is gone, or a file could not be written; the project is as it was.</exception>
    public static IReadOnlyList<string> Restore(this UpgradeReport report, string project)
    {
        if (!Directory.Exists(report.Backup)) throw new IOException($"The backup {report.Backup} is gone");
        string[] back = [.. UpgradeJob.FilesOf(report.Backup).Where(file => !ProjectBackup.AreSame(Path.Combine(project, file), Path.Combine(report.Backup, file)))];
        string[] away = [.. report.Made.Where(file => File.Exists(Path.Combine(project, file)) && !File.Exists(Path.Combine(report.Backup, file)))];
        var change = new WholeChange(project);
        foreach (var file in back) change.Write(Path.Combine(project, file), File.ReadAllBytes(Path.Combine(report.Backup, file)));
        foreach (var file in away) change.Delete(Path.Combine(project, file));
        try { change.Do(); }
        catch (PackageException refused) { throw new IOException(refused.Message, refused); }
        (report with { IsRestored = true }).Write(project);
        return [.. back, .. away];
    }
}
