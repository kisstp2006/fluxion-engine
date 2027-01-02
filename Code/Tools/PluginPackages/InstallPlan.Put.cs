// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Id;

namespace Fluxion.PluginPackages;

public sealed partial class InstallPlan
{
    /// <summary>The ids of the other plugins that it is built on and the project does not have.</summary>
    public IReadOnlyList<string> MissingPlugins => [.. _package.About.Needs.Except(_package.About.Modules).Where(need => InstalledPlugins.FolderOf(_project, need) is null)];

    /// <summary>Puts files into the project, and switches the plugin on where its engine half is among them. What tells of the plugin always comes along, as its license.</summary>
    /// <param name="choose">What is done with a file where another one is there; without it, that one is kept.</param>
    /// <param name="switchesOn">False for one that is only to lie in the project.</param>
    /// <returns>What is noted of it.</returns>
    /// <exception cref="PackageException">Something could not be written; the project is as it was.</exception>
    public InstalledNote Put(IEnumerable<PlannedFile> chosen, Func<PlannedFile, IfOther>? choose = null, bool switchesOn = true)
    {
        var puts = Files.Where(file => file.File.Part == PackagePart.About).Union(chosen)
            .Select(file => (File: file, How: file.State == FileState.Other ? choose?.Invoke(file) ?? IfOther.KeepMine : IfOther.Replace)).ToArray();
        var ids = new Dictionary<AssetId, AssetId>(_ids);
        foreach (var (file, how) in puts)
            if (how == IfOther.KeepBoth && file.File.Id is { } id) ids[id] = new(Uuid.Random());

        var change = new WholeChange(_project);
        var noted = (Before?.Files ?? []).ToDictionary(file => file.Path, file => file.Hash, StringComparer.OrdinalIgnoreCase);
        foreach (var (file, how) in puts)
        {
            if (how == IfOther.KeepMine) continue;
            var path = how == IfOther.KeepBoth ? FreeName(file.File.Path) : file.File.Path;
            foreach (var ending in (string[])["", .. file.File.Beside])
            {
                var (target, bytes) = (InFolder(path + ending), NamedIds.With(_package.Read(file.File.Path + ending), ids));
                // The id of a file that is there is what the project's scenes call it.
                if (ending == AssetDatabase.UidExtension && File.Exists(target)) bytes = File.ReadAllBytes(target);
                change.Write(target, bytes);
                noted[path + ending] = InstalledNote.HashOf(bytes);
            }
        }
        DropFormer(change, noted);

        var isInGame = puts.Any(put => put.File.File.Part == PackagePart.Engine);
        var about = _package.About;
        IReadOnlyList<string> on = [.. (Before?.SwitchedOn ?? []).Union(isInGame && switchesOn ? InstalledPlugins.SwitchOn(change, _project, about) : [])];
        if (isInGame && !switchesOn) InstalledPlugins.NameEnabled(change, _project);
        var settings = (Before?.Settings ?? new Dictionary<string, JsonElement>()).ToDictionary();
        foreach (var (section, values) in InstalledPlugins.AddSettings(change, _project, about)) settings[section] = values;
        var note = new InstalledNote
        {
            Id = about.Id, Name = about.Name, Version = about.Version, Author = about.Author, From = Path.GetFileName(_package.Source), SwitchedOn = on, Settings = settings,
            Files = [.. noted.OrderBy(file => file.Key, StringComparer.Ordinal).Select(file => new InstalledFile(file.Key, file.Value))],
        };
        change.Write(Path.Combine(Folder, InstalledNote.FileName), note.ToJson());
        change.Do();
        return note;
    }

    private string InFolder(string path) => Path.Combine(Folder, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>What an earlier version had and this one has no more goes, unless the user changed it.</summary>
    private void DropFormer(WholeChange change, Dictionary<string, string> noted)
    {
        var still = Files.SelectMany(file => (string[])[file.File.Path, .. file.File.Beside.Select(ending => file.File.Path + ending)]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var former in (Before?.Files ?? []).Where(file => !still.Contains(file.Path)))
        {
            if (InFolder(former.Path) is var target && File.Exists(target) && InstalledNote.HashOf(File.ReadAllBytes(target)) != former.Hash) continue;
            change.Delete(target);
            noted.Remove(former.Path);
        }
    }

    /// <summary><c>door 2.glb</c> beside <c>door.glb</c>, or the next number that is free.</summary>
    private string FreeName(string path)
    {
        var (ending, number) = (Path.GetExtension(path), 2);
        string Numbered() => $"{path[..^ending.Length]} {number}{ending}";
        while (File.Exists(InFolder(Numbered()))) number++;
        return Numbered();
    }
}
