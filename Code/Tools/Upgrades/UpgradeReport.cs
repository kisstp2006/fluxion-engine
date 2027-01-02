// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Json;

namespace Fluxion.Upgrades;

/// <summary>What an upgrade did, kept in the project so that it can be taken back.
/// <code>
/// if (UpgradeReport.Of(project) is { CanRestore: true } last) last.Restore(project);
/// </code></summary>
public sealed record UpgradeReport
{
    private const string Folder = ".fluxion/upgrades", Ending = ".json", Time = "yyyy-MM-dd HH.mm.ss";

    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public DateTime Day { get; set; }
    /// <summary>The folder of the copy.</summary>
    public string Backup { get; set; } = "";
    public IReadOnlyList<string> Steps { get; set; } = [];
    public IReadOnlyList<string> Changed { get; set; } = [];
    public IReadOnlyList<string> Made { get; set; } = [];
    public IReadOnlyList<string> Gone { get; set; } = [];
    /// <summary>What the project said once it was built and its scenes were opened; empty where all is well.</summary>
    public IReadOnlyList<string> Problems { get; set; } = [];
    public bool IsRestored { get; set; }

    public bool CanRestore => !IsRestored && Directory.Exists(Backup);

    /// <summary>The last one of a project; null for one that was never upgraded.</summary>
    public static UpgradeReport? Of(string project)
    {
        var folder = Path.Combine(project, Folder);
        if (!Directory.Exists(folder) || Directory.EnumerateFiles(folder, "*" + Ending).Max(StringComparer.Ordinal) is not { } last) return null;
        try { return JsonSerializer.Deserialize(File.ReadAllBytes(last), UpgradeJson.Default.UpgradeReport); }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    public void Write(string project)
    {
        var file = Path.Combine(project, Folder, Day.ToString(Time, CultureInfo.InvariantCulture) + Ending);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(this, UpgradeJson.Default.UpgradeReport));
    }
}
