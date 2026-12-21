// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

public sealed record ProjectStarter(string Id, string Name, string Description, string[] Requires, string Controls,
    string Group = "Games", bool Application = false);
public sealed record ProjectModule(string Id, string Name, string Project, string[] Requires);

/// <summary>The selected engine supplies the starter files, plugin IDs and their build references to both tools.</summary>
public sealed class ProjectCatalog
{
    private const string EngineProps = "Fluxion.props";
    public string EngineFolder { get; }
    internal string Templates { get; }
    public string ArtworkFolder => Path.Combine(Templates, "Artwork");
    public IReadOnlyList<ProjectStarter> Starters { get; }
    public IReadOnlyList<ProjectModule> Modules { get; }

    public static bool IsEngine(string folder) => File.Exists(Path.Combine(folder, EngineProps));

    public static string FindEngine()
    {
        if (Environment.GetEnvironmentVariable("FLUXION_ENGINE") is { Length: > 0 } configured) return configured;
        // A copied tool can run from a checkout without knowing the build machine's paths.
        foreach (var start in (string[])[AppContext.BaseDirectory, Environment.CurrentDirectory])
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (IsEngine(dir.FullName)) return dir.FullName;
        return Environment.CurrentDirectory;
    }

    public ProjectCatalog(string engineFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(engineFolder);
        EngineFolder = Path.GetFullPath(engineFolder);
        if (!IsEngine(EngineFolder))
            throw new DirectoryNotFoundException($"Choose the engine folder containing {EngineProps} or set FLUXION_ENGINE. Checked {EngineFolder}");
        Templates = Path.Combine(EngineFolder, "Code", "Tools", "ProjectTool", "Templates");
        var path = Path.Combine(Templates, "catalog.xml");
        XElement root;
        try { root = XElement.Load(path); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"{path}: {error.Message}", error); }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Field(XElement entry, string field) => (string?)entry.Attribute(field) is { Length: > 0 } value
            ? value : throw new InvalidDataException($"{path}: missing {field} on {entry.Name}.");
        string Id(XElement entry)
        {
            var id = Field(entry, "Id");
            if (!id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') || !ids.Add(id))
                throw new InvalidDataException($"{path}: invalid or duplicate ID '{id}'.");
            return id;
        }
        static string[] Requires(XElement entry) => ((string?)entry.Attribute("Requires") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Starters = root.Elements("Starter").Select(e => new ProjectStarter(Id(e), Field(e, "Name"),
            Field(e, "Description"), Requires(e), (string?)e.Attribute("Controls") ?? "",
            (string?)e.Attribute("Group") ?? "Games", e.Attribute("Application")?.Value switch
            {
                null or "false" => false,
                "true" => true,
                _ => throw new InvalidDataException($"{path}: Application must be true or false."),
            })).ToArray();
        if (Starters.Count == 0) throw new InvalidDataException($"{path}: no starters defined.");
        ids.Clear();
        Modules = root.Elements("Module").Select(e => new ProjectModule(Id(e), Field(e, "Name"), Field(e, "Project"), Requires(e))).ToArray();
    }

    public ProjectStarter Starter(string id) =>
        Starters.FirstOrDefault(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Unknown template '{id}'. Choose {string.Join(", ", Starters.Select(s => s.Id))}.");

    // Visual Studio's NuGet restore needs every referenced project to be in the solution.
    // Cache the direct references per engine so typing a title does not re-read the graph.
    private readonly Dictionary<string, string[]> _references = new(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<string> SolutionProjects(IReadOnlyList<ProjectModule> modules)
    {
        var projects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string path)
        {
            if (!projects.Add(path)) return;
            foreach (var child in References(path)) Include(child);
        }
        foreach (var path in References(Path.Combine(EngineFolder, EngineProps))) Include(path);
        foreach (var module in modules) Include(Path.GetFullPath(module.Project, EngineFolder));
        return projects.Order(StringComparer.Ordinal);
    }

    // Read the engine's relative references and path properties without running project targets.
    private string[] References(string path)
    {
        if (_references.TryGetValue(path, out var cached)) return cached;
        if (!File.Exists(path)) throw new FileNotFoundException($"Missing engine project: {path}");
        XElement project;
        try { project = XElement.Load(path); }
        catch (System.Xml.XmlException error) { throw new InvalidDataException($"{path}: {error.Message}", error); }
        var directory = Path.GetDirectoryName(path)!;
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["MSBuildThisFileDirectory"] = directory + Path.DirectorySeparatorChar,
            ["FluxionEngine"] = Path.TrimEndingDirectorySeparator(EngineFolder) + Path.DirectorySeparatorChar,
        };
        foreach (var property in project.Elements("PropertyGroup").Elements())
            properties.TryAdd(property.Name.LocalName, Environment.GetEnvironmentVariable(property.Name.LocalName) ?? property.Value);

        string Expand(string text, int depth = 0)
        {
            if (depth > properties.Count) throw new InvalidDataException($"Circular path property in {path}.");
            return Regex.Replace(text, @"\$\((\w+)\)", match =>
                properties.TryGetValue(match.Groups[1].Value, out var value) ? Expand(value, depth + 1)
                    : throw new InvalidDataException($"Cannot resolve {match.Value} in {path}."));
        }
        return _references[path] = project.Descendants("ProjectReference").Attributes("Include")
            .Select(item => Path.GetFullPath(Expand(item.Value).Replace('\\', '/'), directory)).ToArray();
    }

    /// <summary>Required modules come first, even if a user selects them more than once or indirectly.</summary>
    public IReadOnlyList<ProjectModule> Resolve(ProjectStarter starter, IEnumerable<string> selected)
    {
        var order = new List<ProjectModule>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string id)
        {
            var module = Modules.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Unknown module '{id}'. See the module list for this engine.");
            if (order.Contains(module)) return;
            if (!visiting.Add(id)) throw new InvalidDataException($"Circular module dependency at '{id}'.");
            foreach (var need in module.Requires) Add(need);
            visiting.Remove(id);
            order.Add(module);
        }
        foreach (var id in starter.Requires) Add(id);
        foreach (var id in selected) Add(id);
        return order;
    }
}
