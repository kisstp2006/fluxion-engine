// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Project;

/// <summary>Builds a game from the selected engine's shared files and a starter overlay.</summary>
public static class ProjectTemplate
{
    // DevelopmentRun loads these projects by convention.
    public const string GameFolder = "Game";
    public const string PluginsFolder = "Plugins";
    public const string GameProject = GameFolder + "/" + GameFolder + ".csproj";
    public const string PluginsProject = PluginsFolder + "/" + PluginsFolder + ".csproj";
    public const string MainScenePath = "scenes/main.json";

    // Both output files are standalone UTF-8 text. Preserve readable titles in the C# and JSON.
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Original API for callers that supply a C# identifier.</summary>
    public static IReadOnlyList<string> Create(string folder, string name, string engineFolder)
    {
        if (!IsName(name)) throw new ArgumentException($"'{name}' is not a valid game namespace.", nameof(name));
        var plan = Plan(new ProjectCatalog(engineFolder), folder, name, projectName: name);
        plan.Create();
        return plan.Files;
    }

    /// <summary>Turns a display title into one namespace, assembly and solution name, each word capitalised.</summary>
    public static string SuggestName(string title)
    {
        var name = new StringBuilder();
        var capitalize = true;
        foreach (var c in title)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                name.Append(capitalize ? char.ToUpperInvariant(c) : c);
                capitalize = false;
            }
            else capitalize = true;
        }
        var candidate = name.ToString();
        return IsName(candidate) ? candidate : "Game" + candidate;
    }

    public static bool IsName(string name) =>
        !string.IsNullOrEmpty(name) && char.IsLetter(name[0]) && name.All(c => char.IsLetterOrDigit(c) || c == '_')
        && !Reserved.Contains(name) && !DeviceNames.Contains(name);

    private static readonly HashSet<string> Reserved = new((
        "abstract as base bool break byte case catch char checked class const continue decimal default delegate do double " +
        "else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal " +
        "is lock long namespace new null object operator out override params private protected public readonly ref return " +
        "sbyte sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked " +
        "unsafe ushort using virtual void volatile while global var dynamic Program MainState GameApplication GameApplicationOptions GameState " +
        // A namespace of one of these names hides the type or namespace the game's own files mean.
        "GameAssets Entity Console System Fluxion"
        ).Split(' '), StringComparer.Ordinal);
    private static readonly HashSet<string> DeviceNames = new(
        "CON PRN AUX NUL COM1 COM2 COM3 COM4 COM5 COM6 COM7 COM8 COM9 LPT1 LPT2 LPT3 LPT4 LPT5 LPT6 LPT7 LPT8 LPT9".Split(' '),
        StringComparer.OrdinalIgnoreCase);

    public static ProjectPlan Plan(ProjectCatalog catalog, string folder, string title, string? template = null,
        IEnumerable<string>? modules = null, string? projectName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        title = title.Trim();
        if (!title.Any(char.IsLetterOrDigit) || title.Any(char.IsControl) || title.IndexOfAny(['/', '\\']) >= 0)
            throw new ArgumentException("Enter a game title with letters or numbers, without path separators.");
        var name = projectName ?? SuggestName(title);
        if (!IsName(name)) throw new ArgumentException($"'{name}' is not a valid game namespace. Try '{SuggestName(name)}'.");
        folder = Path.GetFullPath(folder);
        ProjectPlan.CheckDestination(folder);

        var starter = template is null ? catalog.Starters[0] : catalog.Starter(template);
        var enabled = catalog.Resolve(starter, modules ?? []);
        var references = new XElement("ItemGroup");
        var plugins = new JsonArray();
        foreach (var module in enabled)
        {
            references.Add(new XElement("ProjectReference", new XAttribute("Include", "$(FluxionEngine)" + module.Project)));
            plugins.Add((JsonNode?)JsonValue.Create(module.Id));
        }

        // Resolve paths from Directory.Build.props, independently of the build's working directory.
        var engine = Path.GetRelativePath(folder, catalog.EngineFolder).Replace('\\', '/');
        if (!Path.IsPathRooted(engine)) engine = "$(MSBuildThisFileDirectory)" + engine;
        var projects = catalog.SolutionProjects(enabled).Select(path =>
            new XElement("Project", new XAttribute("Path", Path.GetRelativePath(folder, path).Replace('\\', '/'))));
        var hasState = !File.Exists(Path.Combine(starter.Folder, GameFolder, "Program.cs.tpl"));
        var tokens = new Dictionary<string, string>
        {
            ["Namespace"] = name,
            ["OutputType"] = starter.Application ? "WinExe" : "Exe",
            ["Engine"] = SecurityElement.Escape(engine)!,
            ["ModuleReferences"] = references.ToString().ReplaceLineEndings("\n  "),
            ["EngineProjects"] = string.Join("\n    ", projects),
            ["SceneHeader"] = Scene.Header,
            ["SceneVersion"] = Scene.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["StartsWith"] = hasState ? "`Game/MainState.cs` is the first game state." : "It opens the main scene, and the scripts in `Game` are on the things of the scenes.",
            ["Controls"] = starter.Controls,
            ["ControlsLiteral"] = JsonValue.Create(starter.Controls)!.ToJsonString(Json),
        };
        var files = new Dictionary<string, Action<Stream>>(StringComparer.OrdinalIgnoreCase);
        // The project's new assets by path: a scene names them as {{Asset:path}} and finds them wherever they move.
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string IdOf(string path) => ids.TryGetValue(path, out var id) ? id : ids[path] = AssetId.Scheme + Guid.NewGuid().ToString("D");
        void WriteText(string path, string content)
        {
            files[path] = output => output.Write(Encoding.UTF8.GetBytes(content.TrimEnd().ReplaceLineEndings("\n") + "\n"));
        }

        foreach (var directory in (string[])["common", starter.Id])
        {
            var root = Path.Combine(catalog.Templates, directory);
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (var source in Directory.EnumerateFiles(root, "*", options))
            {
                var path = Path.GetRelativePath(root, source).Replace('\\', '/').Replace("{{Namespace}}", name);
                if (path is ProjectCatalog.DescriptionFile or ProjectCatalog.PreviewFile or ProjectCatalog.SettingsFile) continue;
                if (starter.Application && path == MainScenePath + ".tpl") continue;
                if (path.EndsWith(".tpl", StringComparison.Ordinal))
                {
                    // Expand once. A title containing a token is literal user text.
                    var text = Regex.Replace(File.ReadAllText(source), @"\{\{(?:Asset:([^{}]+)|(\w+))\}\}", match =>
                        match.Groups[1].Success ? IdOf(match.Groups[1].Value) : tokens.TryGetValue(match.Groups[2].Value, out var value) ? value :
                            throw new InvalidDataException($"Unknown placeholder {match.Value} in {path}."));
                    WriteText(path[..^4], text);
                }
                else
                {
                    // A preview never has to read large textures or meshes.
                    files[path] = output =>
                    {
                        using var input = File.OpenRead(source);
                        input.CopyTo(output);
                    };
                }
            }
        }
        // A template whose Program.cs only opens the main scene has no first state.
        string[] gameFiles = starter.Application ? [] : hasState ? [GameFolder + "/MainState.cs", MainScenePath] : [MainScenePath];
        foreach (var required in (string[])[name + ".slnx", "Directory.Build.props", GameProject, GameFolder + "/Program.cs",
                                           PluginsProject, .. gameFiles])
            if (!files.ContainsKey(required)) throw new InvalidDataException($"Template '{starter.Id}' is missing {required}.");

        string AddId(string path)
        {
            var id = IdOf(path);
            WriteText(path + AssetDatabase.UidExtension, id);
            return id;
        }
        foreach (var path in files.Keys.Where(p => p.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                 && !p.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase)).ToArray())
            if (!files.ContainsKey(path + AssetDatabase.UidExtension)) AddId(path);
        // A scene that another has instances of is named by its UUID too.
        foreach (var path in ids.Keys.Where(path => files.ContainsKey(path) && !files.ContainsKey(path + AssetDatabase.UidExtension)).ToArray()) AddId(path);
        var application = new JsonObject { ["name"] = title };
        if (!starter.Application) application["main_scene"] = AddId(MainScenePath);
        var project = new JsonObject
        {
            ["fluxion_project"] = ProjectFile.Version,
            ["application"] = application,
            ["plugins"] = new JsonObject { ["enabled"] = plugins },
        };
        var settings = Path.Combine(starter.Folder, ProjectCatalog.SettingsFile);
        if (File.Exists(settings))
            foreach (var (section, values) in JsonNode.Parse(File.ReadAllText(settings))!.AsObject()) project[section] = values?.DeepClone();
        if (ids.Keys.FirstOrDefault(path => !files.ContainsKey(path + AssetDatabase.UidExtension)) is { } missing)
            throw new InvalidDataException($"Template '{starter.Id}' names an asset it does not have: {missing}.");
        WriteText(ProjectFile.FileName, project.ToJsonString(Json));
        return new ProjectPlan(folder, name, starter, enabled, files);
    }
}
