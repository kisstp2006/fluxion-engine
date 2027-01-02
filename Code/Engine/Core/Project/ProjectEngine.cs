// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>The engine that a project names: in its <c>Directory.Build.props</c> by its number, and for this computer alone by the folder of its source beside that; an
/// older project by that folder only. An editor builds a game with its own engine; an IDE that is opened by itself takes the one that is named. Here is found whether
/// they differ, and the project is made to name another.
/// <code>
/// if (ProjectEngine.Of(project) is { } named &amp;&amp; !named.Is(engine)) named.ChangeTo(engine);
/// </code></summary>
public sealed class ProjectEngine
{
    private const string CoreFolder = "Code/Engine/Core", Sources = "*.cs";
    private static readonly string CodeFolder = $"{Path.DirectorySeparatorChar}Code{Path.DirectorySeparatorChar}";
    private static readonly string[] BuiltFolders = ["bin", "obj"];

    private readonly string _project;

    private ProjectEngine(string project, string folder, string? version = null) => (_project, Folder, Version) = (project, folder, version);

    /// <summary>The engine's folder, whole.</summary>
    public string Folder { get; }
    /// <summary>The number that the project names; null for an older project, which names the folder alone.</summary>
    public string? Version { get; }
    public bool IsThere => EngineFolders.IsEngine(Folder);

    /// <summary>Whether a project's build on this computer takes an engine's source, by what it names or by what the computer says; false where there is none to build it with.</summary>
    public static bool IsBuiltFromSource(string project)
    {
        if (!File.Exists(Path.Combine(project, EngineFolders.BuildProps))) return false;
        try { return EngineFolders.IsSource(EngineFolders.EngineOf(Path.GetFullPath(project))); }
        catch (Exception none) when (none is DirectoryNotFoundException or InvalidDataException) { return false; }
    }

    /// <summary>What a project names; null where it names no folder, as one without C# code or one that leaves it to a variable.</summary>
    /// <exception cref="InvalidDataException">Its file cannot be read.</exception>
    public static ProjectEngine? Of(string project)
    {
        project = Path.GetFullPath(project);
        var props = Path.Combine(project, EngineFolders.BuildProps);
        if (!File.Exists(props)) return null;
        if (EngineFolders.VersionNamedBy(project) is { } version) return new(project, EngineFolders.SourceNotedBy(project) ?? EngineFolders.InstalledFolder(version), version);
        return EngineFolders.NamedIn(EngineFolders.Load(props), project).FirstOrDefault().Engine is { } folder ? new(project, folder) : null;
    }

    public bool Is(string engine) => Whole(engine).Equals(Whole(Folder), StringComparison.OrdinalIgnoreCase);

    /// <summary>When an engine was changed last on this computer, by the files of its core; null for one that is not there.</summary>
    public static DateTime? LastChanged(string engine)
    {
        var core = new DirectoryInfo(Path.Combine(engine, CoreFolder));
        if (!core.Exists) return null;
        return core.EnumerateDirectories().Where(folder => !BuiltFolders.Contains(folder.Name, StringComparer.OrdinalIgnoreCase))
            .SelectMany(folder => folder.EnumerateFiles(Sources, SearchOption.AllDirectories)).Select(file => (DateTime?)file.LastWriteTime).Max();
    }

    /// <summary>What <see cref="ChangeTo"/> does, without doing it: the files as they are to be, and those that are to go.</summary>
    internal (IReadOnlyList<FileChange> Files, IReadOnlyList<string> Gone) ChangesTo(string engine)
    {
        engine = Path.GetFullPath(engine);
        var props = new XmlFileText(Path.Combine(_project, EngineFolders.BuildProps));
        if (props.Root.Descendants(EngineFolders.VersionProperty).FirstOrDefault() is { } number) return ChangesTo(engine, props, number);
        if (!EngineFolders.IsSource(engine)) throw new InvalidDataException($"{props.Path} names its engine by the folder of its source, and can only name another source");
        var changes = new List<FileChange> { new(props.Path, props.Bytes, props.WithValues([(EngineFolders.NamedIn(props.Root, _project).First().Of, EngineFolders.NameFor(_project, engine))])) };
        foreach (var solution in Directory.GetFiles(_project, "*.slnx").Select(static path => new XmlFileText(path)))
            if (WithProjectsOf(engine, solution) is { } changed) changes.Add(new(solution.Path, solution.Bytes, changed));
        return (changes, []);
    }

    /// <summary>Has the project name another engine, and its solutions list the projects of that one. All else in the files stays as it is.</summary>
    /// <returns>The files that were changed.</returns>
    /// <exception cref="InvalidDataException">A file of the project cannot be read, or names its engine by the folder and the other is installed; nothing is changed then.</exception>
    public IReadOnlyList<string> ChangeTo(string engine)
    {
        var (files, gone) = ChangesTo(engine);
        foreach (var change in files) XmlFileText.Replace(change.Path, change.After);
        foreach (var file in gone) File.Delete(file);
        return [.. files.Select(static change => change.Path), .. gone];
    }

    /// <summary>The same for a project that names its engine by the number.</summary>
    private (IReadOnlyList<FileChange> Files, IReadOnlyList<string> Gone) ChangesTo(string engine, XmlFileText props, XElement number)
    {
        var version = EngineFolders.NumberOf(engine);
        var changes = new List<FileChange>();
        if (number.Value.Trim() != version) changes.Add(new(props.Path, props.Bytes, props.WithValues([(number, version)])));
        var noted = Path.Combine(_project, EngineFolders.LocalProps);
        if (EngineFolders.IsSource(engine))
        {
            changes.Add(new(noted, [], SourceUse.Note(_project, engine)));
            var catalog = new ProjectCatalog(engine);
            changes.AddRange(SourceUse.Solutions(_project, catalog, ProjectModules.NamedIn(_project, catalog)));
        }
        return (changes, EngineFolders.IsSource(engine) ? [] : [.. SourceUse.FilesIn(_project)]);
    }

    /// <summary>A solution with the same projects of another engine; those that it does not have go. A solution can list a third engine, as one that is long gone: its
    /// projects are known by their places. Null where the solution lists none.</summary>
    private byte[]? WithProjectsOf(string engine, XmlFileText solution)
    {
        var (before, own) = (Whole(Folder) + Path.DirectorySeparatorChar, Whole(engine) + Path.DirectorySeparatorChar);
        string WithinEngine(XElement project)
        {
            var path = Path.GetFullPath(((string?)project.Attribute("Path") ?? "").Replace('\\', '/'), _project);
            if (path.StartsWith(own, StringComparison.OrdinalIgnoreCase)) return "";
            if (path.StartsWith(before, StringComparison.OrdinalIgnoreCase)) return path[before.Length..];
            var code = path.LastIndexOf(CodeFolder, StringComparison.OrdinalIgnoreCase);
            return code >= 0 && File.Exists(Path.Combine(engine, path[(code + 1)..])) ? path[(code + 1)..] : "";
        }
        bool IsThereToo(XElement project) => File.Exists(Path.Combine(engine, WithinEngine(project)));

        var listed = solution.Root.Descendants("Project").Where(project => WithinEngine(project).Length > 0).ToArray();
        if (listed.Length == 0) return null;
        var moved = listed.Where(IsThereToo).Select(project => ((XObject)project.Attribute("Path")!, Path.GetRelativePath(_project, Path.Combine(engine, WithinEngine(project))).Replace('\\', '/')));
        var changed = new XmlFileText(solution.Path, solution.WithValues(moved));
        return changed.Without(changed.Root.Descendants("Project").Where(project => WithinEngine(project).Length > 0));
    }

    private static string Whole(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
