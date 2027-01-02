// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.SceneText;

namespace Fluxion.PluginPackages;

/// <summary>A plugin that lies in a project, or among those for all projects.</summary>
/// <param name="Folder">Whole.</param>
/// <param name="About">Null where it has no description, as one that is being written.</param>
/// <param name="Note">Null where it was made here and not installed.</param>
public sealed record PluginOnDisk(string Folder, PackageDescription? About, InstalledNote? Note)
{
    public string Id => Note?.Id ?? About?.Id ?? "";
    public string Name => About?.Name is { Length: > 0 } name ? name : Note?.Name ?? Path.GetFileName(Folder);

    internal static PluginOnDisk Read(string folder)
    {
        PackageDescription? about = null;
        InstalledNote? note = null;
        try
        {
            if (Path.Combine(folder, InstalledNote.FileName) is var noted && File.Exists(noted)) note = InstalledNote.Of(noted);
            if (Path.Combine(folder, PackageDescription.FileName) is var file && File.Exists(file)) about = PackageDescription.Of(File.ReadAllBytes(file));
        }
        // One whose files cannot be read is no reason not to list the others.
        catch (Exception fault) when (fault is PackageException or IOException or UnauthorizedAccessException) { }
        return new(Path.GetFullPath(folder), about, note);
    }
}

/// <summary>The plugins that lie in a project's folder <c>Plugins</c>, and how one is taken out of it.</summary>
public static class InstalledPlugins
{
    private const string PluginsSection = "plugins", Enabled = PluginsSection + "/enabled";
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Those that say what they are.</summary>
    public static IReadOnlyList<PluginOnDisk> In(string project) => [.. Folders(project).Where(static plugin => plugin.Id.Length > 0)];

    /// <summary>All that lie there, also one that is being written and says nothing of itself yet.</summary>
    public static IReadOnlyList<PluginOnDisk> Folders(string project)
    {
        var plugins = Path.Combine(project, InstallPlan.PluginsFolder);
        if (!Directory.Exists(plugins)) return [];
        return [.. Directory.EnumerateDirectories(plugins).Where(folder => !AssetDatabase.IsPassedOver(Path.GetFileName(folder))).Select(PluginOnDisk.Read).OrderBy(plugin => plugin.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The whole path of a project's folder.</summary>
    /// <exception cref="PackageException">It is none.</exception>
    internal static string CheckedProject(string folder) => File.Exists(Path.Combine(folder, ProjectFile.FileName)) ? Path.GetFullPath(folder)
        : throw new PackageException($"{Path.GetFullPath(folder)} is no Fluxion project: it has no {ProjectFile.FileName}.");

    /// <summary>The folder of a plugin in a project; null where it is not there.</summary>
    public static string? FolderOf(string project, string id) => In(project).FirstOrDefault(plugin => plugin.Id == id)?.Folder;

    /// <summary>Takes out what was installed. What the user changed since stays, as do the engine's modules that came on with it.</summary>
    /// <returns>The files that stay, from the project's folder.</returns>
    /// <exception cref="PackageException">It was not installed, or a file cannot be deleted; the project is as it was.</exception>
    public static IReadOnlyList<string> Remove(string project, string id)
    {
        project = CheckedProject(project);
        if (In(project).FirstOrDefault(plugin => plugin.Id == id) is not { } plugin) throw new PackageException($"The project has no plugin {id}.");
        if (plugin.Note is not { } note) throw new PackageException($"{plugin.Name} was made in this project and not installed: delete {plugin.Folder} yourself if it is to go.");
        var change = new WholeChange(project);
        var changed = note.Files.Where(file => Path.Combine(plugin.Folder, file.Path) is var path && File.Exists(path) && InstalledNote.HashOf(File.ReadAllBytes(path)) != file.Hash).Select(file => file.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Stays(string path) => changed.Contains(path)
            // A file that stays keeps its id, and one whose import was changed keeps both.
            || AssetFiles.Beside.Any(ending => changed.Contains(path + ending) || path.EndsWith(ending, StringComparison.OrdinalIgnoreCase) && Stays(path[..^ending.Length]));
        var staying = note.Files.Where(file => Stays(file.Path)).Select(file => Path.Combine(plugin.Folder, file.Path)).ToArray();
        foreach (var file in note.Files.Where(file => !Stays(file.Path))) change.Delete(Path.Combine(plugin.Folder, file.Path));
        change.Delete(Path.Combine(plugin.Folder, InstalledNote.FileName));
        var enabled = EnabledIn(project);
        if (enabled.Intersect(note.SwitchedOn).Any()) change.Write(WithEnabled(project, [.. enabled.Except(note.SwitchedOn)]));
        DropSettings(change, project, note);
        change.Do();
        return [.. staying.Where(File.Exists).Select(file => Path.GetRelativePath(project, file).Replace('\\', '/'))];
    }

    /// <summary>The plugins that a game has: all of the engine's where its file names none.</summary>
    internal static IReadOnlyList<string> EnabledIn(string project)
    {
        using var file = ProjectFile.FromText(File.ReadAllText(Path.Combine(project, ProjectFile.FileName)));
        return file.NamesPlugins ? file.EnabledPlugins : [.. new ProjectCatalog(EngineFolders.EngineOf(project)).Modules.Select(module => module.Id)];
    }

    /// <summary>Has the project's file name the plugins of an engine half, and its C# project the engine's modules they are built on.</summary>
    /// <returns>Those of the plugins that it did not name before.</returns>
    internal static IReadOnlyList<string> SwitchOn(WholeChange change, string project, PackageDescription about)
    {
        try
        {
            string[] needed = [.. about.Modules];
            var modules = needed.Length > 0 ? ProjectModules.For(project, needed) : new([], []);
            change.Write(modules.Files);
            var before = EnabledIn(project);
            string[] more = [.. modules.Plugins.Concat(about.Plugins).Except(before)];
            if (more.Length > 0) change.Write(WithEnabled(project, [.. before, .. more]));
            return [.. more.Intersect(about.Plugins)];
        }
        catch (Exception fault) when (fault is ArgumentException or InvalidDataException or DirectoryNotFoundException) { throw new PackageException($"Nothing was changed: {fault.Message}", fault); }
    }

    /// <summary>Has the project's file name the plugins it has, where it goes with all there are: one that is added is not on by that then.</summary>
    internal static void NameEnabled(WholeChange change, string project)
    {
        using var file = ProjectFile.FromText(File.ReadAllText(Path.Combine(project, ProjectFile.FileName)));
        if (!file.NamesPlugins) change.Write(WithEnabled(project, EnabledIn(project)));
    }

    /// <summary>Has the project's file say the settings that a plugin comes with, a section each: what it says itself stays.</summary>
    /// <returns>The sections that it did not have.</returns>
    internal static Dictionary<string, JsonElement> AddSettings(WholeChange change, string project, PackageDescription about)
    {
        var path = Path.Combine(project, ProjectFile.FileName);
        var before = change.Holds(path) ?? File.ReadAllBytes(path);
        using var said = JsonDocument.Parse(before, Lenient);
        // Which plugins there are is not a plugin's to say.
        var more = about.Settings.Where(section => section.Key != PluginsSection && !said.RootElement.TryGetProperty(section.Key, out _)).ToDictionary();
        if (more.Count > 0) change.Write(path, more.Aggregate(JsonText.Read(before, path), static (text, section) => text.With(section.Key, section.Value.GetRawText())).Bytes.ToArray());
        return more;
    }

    /// <summary>Takes out the sections that came with a plugin and that nobody changed.</summary>
    private static void DropSettings(WholeChange change, string project, InstalledNote note)
    {
        var path = Path.Combine(project, ProjectFile.FileName);
        var before = change.Holds(path) ?? File.ReadAllBytes(path);
        using var said = JsonDocument.Parse(before, Lenient);
        string[] same = [.. note.Settings.Where(section => said.RootElement.TryGetProperty(section.Key, out var now) && JsonElement.DeepEquals(now, section.Value)).Select(static section => section.Key)];
        if (same.Length > 0) change.Write(path, same.Aggregate(JsonText.Read(before, path), static (text, section) => text.With(section, null)).Bytes.ToArray());
    }

    /// <summary>The project's file with another list, all else as it is.</summary>
    internal static IEnumerable<FileChange> WithEnabled(string project, IReadOnlyList<string> enabled)
    {
        var path = Path.Combine(project, ProjectFile.FileName);
        var before = File.ReadAllBytes(path);
        var list = $"[{string.Join(", ", enabled.Select(id => $"\"{JsonEncodedText.Encode(id)}\""))}]";
        yield return new(path, before, JsonText.Read(before, path).With(Enabled, list).Bytes.ToArray());
    }
}
