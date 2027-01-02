// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Id;

namespace Fluxion.PluginPackages;

/// <summary>How a file of a package stands to what is in the project.</summary>
public enum FileState
{
    New,
    /// <summary>The same file is there.</summary>
    Same,
    /// <summary>It is there as an earlier version of the plugin put it, and nobody changed it since.</summary>
    Earlier,
    /// <summary>Something else is there, or what the user made of it.</summary>
    Other,
}

/// <summary>What is done with a file where another one is there.</summary>
public enum IfOther
{
    KeepMine,
    Replace,
    /// <summary>The package's goes beside it, with a number behind its name.</summary>
    KeepBoth,
}

/// <param name="Target">Where it goes, whole.</param>
/// <param name="Needs">The files of the package that it names, as a scene the models in it.</param>
/// <param name="GetsNewId">Its id is taken by another file of the project, so it gets one of its own, and what names it in the package follows.</param>
public sealed record PlannedFile(PackageFile File, string Target, FileState State, IReadOnlyList<string> Needs, bool GetsNewId);

/// <summary>What installing a package into a project would do, before anything is written; then it is done, all of it or nothing.
/// <code>
/// var plan = InstallPlan.For(package, "C:/Games/Mine");
/// plan.Put(plan.Files.Where(file => file.File.Part != PackagePart.Example));
/// </code></summary>
public sealed partial class InstallPlan
{
    internal const string PluginsFolder = "Plugins";

    private readonly PluginPackage _package;
    private readonly string _project;
    /// <summary>What the package's assets are called in the project, where that is something else than in the package.</summary>
    private readonly Dictionary<AssetId, AssetId> _ids = [];

    /// <summary>The plugin's folder in the project, whole.</summary>
    public string Folder { get; }
    public IReadOnlyList<PlannedFile> Files { get; }
    /// <summary>What was noted as it was installed before; null where it was not.</summary>
    public InstalledNote? Before { get; }

    /// <exception cref="PackageException">The package is not whole, or the folder is no project.</exception>
    public static InstallPlan For(PluginPackage package, string project) => new(package, InstalledPlugins.CheckedProject(project));

    private InstallPlan(PluginPackage package, string project)
    {
        if (package.About.Faults().FirstOrDefault() is { } fault) throw new PackageException(fault);
        (_package, _project) = (package, project);
        var plugins = Path.Combine(project, PluginsFolder);
        Folder = InstalledPlugins.FolderOf(project, package.About.Id) ?? FreeFolder(plugins, FolderName(package.About.Name));
        Before = Path.Combine(Folder, InstalledNote.FileName) is var note && File.Exists(note) ? InstalledNote.Of(note) : null;

        var assets = new AssetDatabase(project);
        assets.Rescan();
        var isNewlyNamed = new HashSet<AssetId>();
        foreach (var file in package.Files)
        {
            if (file.Id is not { } id) continue;
            var target = TargetOf(file);
            // What the project's scenes call a file that is there is not changed.
            if (File.Exists(target) && assets.TryFindId(Path.GetRelativePath(project, target).Replace('\\', '/'), out var there)) { if (there != id) _ids[id] = there; }
            else if (assets.RelativePathOf(id) is not null && isNewlyNamed.Add(id)) _ids[id] = new(Uuid.Random());
        }
        var hashes = Before?.Files.ToDictionary(file => file.Path, file => file.Hash, StringComparer.OrdinalIgnoreCase) ?? [];
        var byId = package.Files.Where(file => file.Id is not null).ToLookup(file => file.Id!.Value, file => file.Path);
        Files = [.. package.Files.Select(file =>
        {
            var (target, bytes) = (TargetOf(file), package.Read(file.Path));
            string[] needs = [.. NamedIds.In(bytes).Concat(ImportOf(file)).Distinct().SelectMany(id => byId[id]).Where(path => path != file.Path)];
            return new PlannedFile(file, target, StateOf(target, NamedIds.With(bytes, _ids), hashes.GetValueOrDefault(file.Path)), needs, file.Id is { } id && isNewlyNamed.Contains(id));
        })];
    }

    private string TargetOf(PackageFile file) => Path.Combine(Folder, file.Path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>How an asset is brought in may name others too, as the materials of a model.</summary>
    private IEnumerable<AssetId> ImportOf(PackageFile file) => file.Beside.Contains(ImportFile.Extension) ? NamedIds.In(_package.Read(file.Path + ImportFile.Extension)) : [];

    private static FileState StateOf(string target, byte[] bytes, string? putBefore)
    {
        if (!File.Exists(target)) return FileState.New;
        var there = File.ReadAllBytes(target);
        return there.AsSpan().SequenceEqual(bytes) ? FileState.Same : InstalledNote.HashOf(there) == putBefore ? FileState.Earlier : FileState.Other;
    }

    /// <summary>The name without what no folder and no namespace may have: <c>Dialogue Tools</c> is <c>DialogueTools</c>.</summary>
    internal static string FolderName(string name)
    {
        var words = name.Split([.. name.Where(sign => !char.IsLetterOrDigit(sign)).Distinct()], StringSplitOptions.RemoveEmptyEntries);
        var joined = string.Concat(words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        return joined.Length == 0 ? "Plugin" : char.IsDigit(joined[0]) ? "Plugin" + joined : joined;
    }

    private static string FreeFolder(string plugins, string name)
    {
        var folder = Path.Combine(plugins, name);
        for (var number = 2; Directory.Exists(folder); number++) folder = Path.Combine(plugins, name + number);
        return folder;
    }

    /// <summary>The ticked files that name one which is neither ticked nor in the project: they would miss it.</summary>
    public IEnumerable<(PlannedFile Of, string Missing)> Missing(IReadOnlyCollection<PlannedFile> chosen)
    {
        var there = Files.Where(file => file.State != FileState.New).Concat(chosen).Select(file => file.File.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return chosen.SelectMany(file => file.Needs.Where(path => !there.Contains(path)).Select(path => (file, path)));
    }
}
