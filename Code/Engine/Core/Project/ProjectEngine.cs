// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>The engine that a project's <c>Directory.Build.props</c> names by its folder. An editor builds a game with its own engine; an IDE that is opened by itself
/// takes the one that is named. Here is found whether they differ, and the project is made to name another.
/// <code>
/// if (ProjectEngine.Of(project) is { } named &amp;&amp; !named.Is(engine)) named.ChangeTo(engine);
/// </code></summary>
public sealed class ProjectEngine
{
    private const string CoreFolder = "Code/Engine/Core", Sources = "*.cs";
    private static readonly string CodeFolder = $"{Path.DirectorySeparatorChar}Code{Path.DirectorySeparatorChar}";
    private static readonly string[] BuiltFolders = ["bin", "obj"];

    private readonly string _project;

    private ProjectEngine(string project, string folder) => (_project, Folder) = (project, folder);

    /// <summary>The engine's folder, whole.</summary>
    public string Folder { get; }
    public bool IsThere => EngineFolders.IsEngine(Folder);

    /// <summary>What a project names; null where it names no folder, as one without C# code or one that leaves it to a variable.</summary>
    /// <exception cref="InvalidDataException">Its file cannot be read.</exception>
    public static ProjectEngine? Of(string project)
    {
        project = Path.GetFullPath(project);
        var props = Path.Combine(project, EngineFolders.BuildProps);
        return File.Exists(props) && EngineFolders.NamedIn(EngineFolders.Load(props), project).FirstOrDefault().Engine is { } folder ? new(project, folder) : null;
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

    /// <summary>Has the project name another engine, and its solutions list the projects of that one. All else in the files stays as it is.</summary>
    /// <returns>The files that were changed.</returns>
    /// <exception cref="InvalidDataException">A file of the project cannot be read; nothing is changed then.</exception>
    public IReadOnlyList<string> ChangeTo(string engine)
    {
        engine = Path.GetFullPath(engine);
        var props = new XmlFileText(Path.Combine(_project, EngineFolders.BuildProps));
        var changes = new List<(string File, byte[] Bytes)> { (props.Path, props.WithValues([(EngineFolders.NamedIn(props.Root, _project).First().Of, EngineFolders.NameFor(_project, engine))])) };
        foreach (var solution in Directory.GetFiles(_project, "*.slnx"))
            if (WithProjectsOf(engine, new(solution)) is { } changed) changes.Add((solution, changed));
        foreach (var (file, bytes) in changes) XmlFileText.Replace(file, bytes);
        return [.. changes.Select(change => change.File)];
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
