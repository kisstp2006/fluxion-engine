// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Xml.Linq;

namespace Fluxion.RunTests;

/// <summary>The C# projects of the engine and what each is built from: the projects it references, however far, and the
/// files it takes from outside its own folder. Conditions are not read: what may be taken counts as taken.</summary>
sealed class Projects(string engine, string libraries)
{
    private const char Wildcard = '*';

    public static Projects Of(string engine, string libraries) => new(engine, libraries);

    private sealed record Contents(string[] References, string[] Files, string? Module);

    private readonly Dictionary<string, Contents> _read = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _builtFrom = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every project under the engine's <c>Code</c> and <c>UnitTests</c>.</summary>
    public string[] All { get; } = [.. Changes.Files(engine, "Code/*.csproj", "UnitTests/*.csproj")];

    /// <summary>The projects offered to new games, by their module's name.</summary>
    public ILookup<string, string> Modules => All.Where(project => Read(project).Module is not null).ToLookup(project => Read(project).Module!);

    /// <summary>The project and every one it is built from.</summary>
    public HashSet<string> BuiltFrom(string project)
    {
        if (_builtFrom.TryGetValue(project, out var all)) return all;
        _builtFrom[project] = all = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { project };
        foreach (var reference in Read(project).References) all.UnionWith(BuiltFrom(reference));
        return all;
    }

    /// <summary>The engine's projects <paramref name="file"/> is part of: the one whose folder it is in, and those that take
    /// it from elsewhere.</summary>
    public HashSet<string> With(string file)
    {
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Of a folder within another's, the inner one's.
        if (All.Where(project => file.StartsWith(FolderOf(project), StringComparison.OrdinalIgnoreCase)).MaxBy(project => FolderOf(project).Length) is { } nearest)
            owners.Add(nearest);
        foreach (var project in All)
            if (Array.Exists(Read(project).Files, taken => Matches(taken, file))) owners.Add(project);
        return owners;
    }

    public static string Slashed(string path) => Path.GetFullPath(path).Replace('\\', '/');

    private static string FolderOf(string project) => project[..(project.LastIndexOf('/') + 1)];

    /// <summary>Whether a path that may have a wildcard in its last part names the file.</summary>
    private static bool Matches(string taken, string file) =>
        taken.IndexOf(Wildcard) is var at and >= 0
            ? file.StartsWith(taken[..at], StringComparison.OrdinalIgnoreCase) && file.EndsWith(taken[(taken.LastIndexOf(Wildcard) + 1)..], StringComparison.OrdinalIgnoreCase)
            : taken.Equals(file, StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder of the libraries that the build of the engine's tool noted for this computer; null where it noted none.</summary>
    public static string? NotedLibraries(string engine) =>
        File.Exists(engine + "Fluxion.local.props") ? XDocument.Load(engine + "Fluxion.local.props").Descendants("FluxionDeps").FirstOrDefault()?.Value : null;

    private Contents Read(string project)
    {
        if (_read.TryGetValue(project, out var contents)) return contents;
        var (references, files, module) = (new List<string>(), new List<string>(), (string?)null);
        Read(project, FolderOf(project), references, files, ref module);
        return _read[project] = new Contents([.. references], [.. files], module);
    }

    /// <summary>Reads a project file, or one it imports: <paramref name="folder"/> is the project's own.</summary>
    private void Read(string path, string folder, List<string> references, List<string> files, ref string? module)
    {
        foreach (var element in XDocument.Load(path).Descendants())
        {
            if (element.Name.LocalName == "FluxionModule") module = element.Value;
            var named = (string?)element.Attribute("Include") ?? (element.Name.LocalName == "Import" ? (string?)element.Attribute("Project") : null);
            if (named is null) continue;
            named = named.Replace("$(FluxionDeps)", libraries).Replace("$(FluxionEngine)", engine).Replace("$(MSBuildThisFileDirectory)", FolderOf(path));
            // Another property's path cannot be told here; the engine's own projects use none in what they take.
            if (named.Contains("$(")) continue;
            foreach (var one in named.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                switch (element.Name.LocalName)
                {
                    case "ProjectReference":
                        var reference = Slashed(Path.Combine(folder, one));
                        if (!File.Exists(reference)) throw new FileNotFoundException($"{path} references {reference}, which is not there: set FluxionDeps to the folder of the libraries");
                        references.Add(reference);
                        break;
                    case "Import":
                        var imported = Slashed(Path.Combine(FolderOf(path), one));
                        files.Add(imported);
                        Read(imported, folder, references, files, ref module);
                        break;
                    case "EmbeddedResource" or "Compile" or "None" or "Content" or "AdditionalFiles" when one.Contains('/'):
                        files.Add(folder + one is var given && one.Contains("..") || Path.IsPathRooted(one) ? Slashed(Path.Combine(folder, one)) : given);
                        break;
                }
        }
    }
}
