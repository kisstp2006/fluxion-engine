// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.Plugins.Kernel;

namespace Fluxion.PluginPackages;

/// <summary>The plugins that a person has in every project: of each only the half for the editor, in a folder by its id and version, as <c>acme.dialogue/1.2.0</c>, where
/// the editor looks for them.</summary>
/// <param name="folder">The one with all of them.</param>
public sealed class PluginsForAll(string folder)
{
    private const string EditorFolder = PluginParts.Editor + "/", Card = EditorFolder + PluginCard.FileName;
    private static readonly string[] SourceEndings = [".cs", ".csproj"];

    /// <summary>Those that were installed, the newest version of each.</summary>
    public IReadOnlyList<PluginOnDisk> All => !Directory.Exists(folder) ? [] : [.. Directory.EnumerateDirectories(folder).SelectMany(Directory.EnumerateDirectories).Select(PluginOnDisk.Read)
        .Where(plugin => plugin.Note is not null).OrderByDescending(plugin => Directory.GetLastWriteTimeUtc(plugin.Folder)).DistinctBy(plugin => plugin.Id).OrderBy(plugin => plugin.Name, StringComparer.CurrentCulture)];

    /// <summary>Whether a package has something for all projects: a half for the editor that is compiled. What is for the game is for one project.</summary>
    public static bool Takes(PluginPackage package) => package.Files.Any(file => file.Path.Equals(Card, StringComparison.OrdinalIgnoreCase));

    /// <summary>Puts a package's half for the editor there, in place of any other version.</summary>
    /// <returns>Its folder.</returns>
    /// <exception cref="PackageException">It has none, or something could not be written; all is as it was.</exception>
    public string Put(PluginPackage package)
    {
        var about = package.About;
        if (about.Faults().FirstOrDefault() is { } fault) throw new PackageException(fault);
        if (!Takes(package)) throw new PackageException($"{about.Name} has no compiled half for the editor, so it can be installed into a project only.");
        var before = Directory.Exists(Path.Combine(folder, about.Id)) ? Directory.GetDirectories(Path.Combine(folder, about.Id)) : [];
        var place = Path.Combine(Path.GetFullPath(folder), about.Id, about.Version);
        Directory.CreateDirectory(folder);
        var change = new WholeChange(folder);
        foreach (var former in before.SelectMany(version => Directory.EnumerateFiles(version, "*", SearchOption.AllDirectories))) change.Delete(former);
        var noted = new List<InstalledFile>();
        foreach (var file in package.Files.Where(file => file.Part is PackagePart.About or PackagePart.Editor && !SourceEndings.Contains(Path.GetExtension(file.Path), StringComparer.OrdinalIgnoreCase)))
            foreach (var ending in (string[])["", .. file.Beside])
            {
                var (path, bytes) = (file.Path + ending, package.Read(file.Path + ending));
                // The card is to lie right in the plugin's folder.
                if (file.Part == PackagePart.Editor) path = path[EditorFolder.Length..];
                change.Write(Path.Combine(place, path), bytes);
                noted.Add(new(path, InstalledNote.HashOf(bytes)));
            }
        var note = new InstalledNote { Id = about.Id, Name = about.Name, Version = about.Version, Author = about.Author, From = Path.GetFileName(package.Source), Files = noted };
        change.Write(Path.Combine(place, InstalledNote.FileName), note.ToJson());
        change.Do();
        return place;
    }

    /// <summary>Takes a plugin away, with whatever lies in its folder.</summary>
    /// <exception cref="PackageException">It is not there, or a file cannot be deleted; all is as it was.</exception>
    public void Remove(string id)
    {
        if (All.FirstOrDefault(plugin => plugin.Id == id) is not { } plugin) throw new PackageException($"There is no plugin {id} for all projects.");
        var change = new WholeChange(folder);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(plugin.Folder)!, "*", SearchOption.AllDirectories)) change.Delete(file);
        change.Do();
    }
}
