// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.PluginPackages;

namespace Fluxion.Upgrades;

/// <summary>What an upgrade of a project would do: found without changing anything.
/// <code>
/// var plan = UpgradePlan.For(project, engine);
/// foreach (var item in plan.Items) Console.WriteLine($"{item.Part}: {item.Title}");
/// var report = plan.Do();
/// </code></summary>
public sealed class UpgradePlan
{
    private readonly string _project;
    private readonly IReadOnlyList<FileChange> _changes;
    private readonly IReadOnlyList<string> _gone;

    private UpgradePlan(string project, string? from, string to, IReadOnlyList<UpgradeItem> items, IReadOnlyList<FileChange> changes, IReadOnlyList<string> gone) =>
        (_project, From, To, Items, _changes, _gone) = (project, from, to, items, changes, gone);

    /// <summary>The engine's number that the project names; null for one that names a folder with no engine.</summary>
    public string? From { get; }
    public string To { get; }
    public IReadOnlyList<UpgradeItem> Items { get; }
    /// <summary>Where the project is copied to first.</summary>
    public string Backup => ProjectBackup.FolderFor(_project, From, DateTime.Now);

    /// <param name="engine">The folder of the engine that the project is to have.</param>
    /// <exception cref="InvalidDataException">The project names no engine, or a file of it cannot be read.</exception>
    public static UpgradePlan For(string project, string engine, IReadOnlyList<UpgradeStep>? steps = null)
    {
        project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project));
        var named = ProjectEngine.Of(project) ?? throw new InvalidDataException($"{project} names no engine, so there is none to upgrade from");
        var (from, to) = (named.Version ?? (named.IsThere ? EngineFolders.NumberOf(named.Folder) : null), EngineFolders.NumberOf(Path.GetFullPath(engine)));
        var items = new List<UpgradeItem>();
        var byHand = new List<UpgradeItem>();
        var job = new UpgradeJob(project, engine);
        foreach (var step in UpgradeSteps.Between(steps ?? UpgradeSteps.All, from, to))
        {
            var (changed, left) = job.Do(step);
            if (changed.Count > 0) items.Add(new(UpgradePart.Automatic, step.Id, step.Title, step.Why, IsReady: true, changed));
            foreach (var advice in left.GroupBy(static work => work.Advice))
                byHand.Add(new(UpgradePart.ByHand, step.Id, step.Title, advice.Key, IsReady: false,
                    [.. advice.GroupBy(static work => work.File).Select(static file => new ChangedFile(file.Key, [.. file.Select(static work => (ShownLine[])[new(work.Line, LineSort.Both, work.Text)])]))]));
        }
        var (files, gone) = named.ChangesTo(engine);
        items.Add(new(UpgradePart.Automatic, UpgradeList.EngineItem, $"Engine {to}", "", IsReady: true, [.. files.Select(change => Shown(project, change))]));
        var plugins = InstalledPlugins.In(project).Where(static plugin => plugin.Note is not null).Select(plugin => new UpgradeItem(UpgradePart.Plugin, UpgradeList.PluginItem, $"{plugin.Name} {plugin.Note!.Version}", "",
            IsReady: plugin.About?.OldestEngine is not { Length: > 0 } oldest || VersionNumber.Compare(oldest, to) <= 0, []));
        // A step may have changed a file that the engine's number stands in too.
        if (files.Select(change => Within(project, change.Path)).FirstOrDefault(job.Changed.ContainsKey) is { } twice) throw new InvalidDataException($"{twice} is changed by a step and for the engine's number");
        return new(project, from, to, [.. items, .. byHand, .. plugins], [.. job.Changed.Select(file => new FileChange(Path.Combine(project, file.Key), [], file.Value)), .. files], gone);
    }

    /// <summary>Copies the project, and then changes it.</summary>
    /// <param name="said">Told each file that is copied.</param>
    /// <exception cref="IOException">The copy could not be made, or a file could not be written; the project is as it was.</exception>
    public UpgradeReport Do(Action<string>? said = null, CancellationToken stop = default)
    {
        var backup = ProjectBackup.Make(_project, Backup, said, stop);
        var change = new WholeChange(_project);
        change.Write(_changes);
        foreach (var file in _gone) change.Delete(file);
        var report = new UpgradeReport
        {
            From = From ?? "", To = To, Backup = backup, Day = DateTime.Now, Steps = [.. Items.Where(static item => item.Part == UpgradePart.Automatic).Select(static item => item.Title)],
            Changed = [.. _changes.Where(static file => File.Exists(file.Path)).Select(file => Within(_project, file.Path))],
            Made = [.. _changes.Where(static file => !File.Exists(file.Path)).Select(file => Within(_project, file.Path))],
            Gone = [.. _gone.Select(file => Within(_project, file))],
        };
        try { change.Do(); }
        catch (PackageException refused) { throw new IOException(refused.Message, refused); }
        report.Write(_project);
        return report;
    }

    /// <summary>The list as JSON, for a program that shows it.</summary>
    public string ToJson() => JsonSerializer.Serialize(new UpgradeList { From = From ?? "", To = To, Backup = Backup, Items = Items }, UpgradeJson.Default.UpgradeList);

    private static ChangedFile Shown(string project, FileChange change)
    {
        var before = File.Exists(change.Path) ? File.ReadAllBytes(change.Path) : [];
        // All between the first byte that differs and the last one.
        var first = before.AsSpan().CommonPrefixLength(change.After);
        var most = Math.Min(before.Length, change.After.Length) - first;
        var last = 0;
        while (last < most && before[^(last + 1)] == change.After[^(last + 1)]) last++;
        return new(Within(project, change.Path), FileEdits.Show(before, [new(first, before.Length - last - first, change.After[first..^last])]));
    }

    private static string Within(string project, string path) => Path.GetRelativePath(project, path).Replace('\\', '/');
}
