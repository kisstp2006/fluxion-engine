// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Project;

/// <summary>The same validated preview is used for dry runs, the wizard, and creation.</summary>
public sealed class ProjectPlan
{
    private readonly Dictionary<string, Action<Stream>> _contents;

    internal ProjectPlan(string folder, string name, ProjectStarter starter, IReadOnlyList<ProjectModule> modules,
        Dictionary<string, Action<Stream>> contents)
    {
        Folder = folder;
        Name = name;
        Starter = starter;
        Modules = modules;
        _contents = contents;
        foreach (var file in contents.Keys)
            if (Path.IsPathRooted(file) || file.Split('/').Any(part => part is "." or ".." or ""))
                throw new InvalidDataException($"Invalid output path in template: {file}");
        Files = contents.Keys.Order(StringComparer.Ordinal).ToList().AsReadOnly();
    }

    public string Folder { get; }
    public string Name { get; }
    public ProjectStarter Starter { get; }
    public IReadOnlyList<ProjectModule> Modules { get; }
    public IReadOnlyList<string> Files { get; }
    /// <summary>The one to open: where the engine is a source, the solution with its projects.</summary>
    public string Solution => Path.Combine(Folder, Name + ".slnx") is var own && Files.Contains(Path.GetFileName(SourceUse.PathFor(own))) ? SourceUse.PathFor(own) : own;

    internal static void CheckDestination(string folder)
    {
        if (File.Exists(folder) || Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException($"Choose a new or empty project folder. Already in use: {folder}");
    }

    public void Create()
    {
        CheckDestination(Folder);
        var created = new List<string>();
        var directories = new Stack<string>();
        void EnsureDirectory(string folder)
        {
            if (Directory.Exists(folder)) return;
            if (Path.GetDirectoryName(folder) is { } parent) EnsureDirectory(parent);
            Directory.CreateDirectory(folder);
            directories.Push(folder);
        }
        try
        {
            foreach (var file in Files)
            {
                var path = Path.Combine(Folder, file);
                EnsureDirectory(Path.GetDirectoryName(path)!);
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                created.Add(path);
                _contents[file](output);
            }
        }
        catch
        {
            // Preserve any pre-existing directory and anything another writer has added.
            foreach (var path in created) TryRemove(() => File.Delete(path));
            foreach (var path in directories) TryRemove(() => Directory.Delete(path));
            throw;
        }
    }

    private static void TryRemove(Action remove)
    {
        try { remove(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
