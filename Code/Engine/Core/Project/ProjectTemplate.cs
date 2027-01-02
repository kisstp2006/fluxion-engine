// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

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
    private const string CorePackage = "Fluxion.Core";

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
        "GameAssets Entity Script Console System Fluxion"
        ).Split(' '), StringComparer.Ordinal);
    private static readonly HashSet<string> DeviceNames = new(
        "CON PRN AUX NUL COM1 COM2 COM3 COM4 COM5 COM6 COM7 COM8 COM9 LPT1 LPT2 LPT3 LPT4 LPT5 LPT6 LPT7 LPT8 LPT9".Split(' '),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The title as it is kept, without spaces about it.</summary>
    /// <exception cref="ArgumentException">It cannot be one.</exception>
    internal static string CheckedTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        title = title.Trim();
        return title.Any(char.IsLetterOrDigit) && !title.Any(char.IsControl) && title.IndexOfAny(['/', '\\']) < 0 ? title
            : throw new ArgumentException("Enter a title with letters or numbers, without path separators.");
    }

    /// <summary>What a plugin of this name is known by until its author says otherwise: an id has only the letters a to z and numbers.</summary>
    internal static string PluginIdFor(string name)
    {
        var plain = string.Concat(name.ToLowerInvariant().Select(letter => WithMarks.FirstOrDefault(letters => letters.Contains(letter))?[0] ?? letter).Where(char.IsAsciiLetterOrDigit));
        return plain.Length > 0 ? plain : "plugin";
    }

    /// <summary>Each plain letter and those with a mark that it stands in for: a program without the data of languages cannot take a letter apart.</summary>
    private static readonly string[] WithMarks =
        ["aáàâäãåąăā", "cçćč", "dďđ", "eéèêëęěē", "iíìîïī", "lłľ", "nńňñ", "oóòôöõőøō", "rŕř", "sśšşș", "tťţț", "uúùûüűůū", "yýÿ", "zžźż"];

    /// <summary>What the marks in a template's files stand for that go by the title and the engine alone.</summary>
    internal static Dictionary<string, string> WordsFor(string title, string name, ProjectCatalog catalog) => new(TemplateFiles.SceneWords)
    {
        ["Title"] = title,
        // JSON and C# write a text alike.
        ["TitleLiteral"] = JsonValue.Create(title)!.ToJsonString(Json),
        ["PluginId"] = PluginIdFor(name),
        ["Year"] = DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
        ["EngineVersion"] = SecurityElement.Escape(catalog.Version)!,
    };

    /// <summary>Where the class of a plugin lies that a template makes.</summary>
    internal static string PluginCodeOf(string name) => $"{PluginsFolder}/{name}/Engine/{name}Plugin.cs";

    /// <param name="option">One of the template's <see cref="ProjectStarter.Options"/>; the first where it is null.</param>
    public static ProjectPlan Plan(ProjectCatalog catalog, string folder, string title, string? template = null,
        IEnumerable<string>? modules = null, string? projectName = null, string? option = null)
    {
        title = CheckedTitle(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var name = projectName ?? SuggestName(title);
        if (!IsName(name)) throw new ArgumentException($"'{name}' is not a valid game namespace. Try '{SuggestName(name)}'.");
        folder = Path.GetFullPath(folder);
        ProjectPlan.CheckDestination(folder);

        var starter = template is null ? catalog.Starters[0] : catalog.Starter(template);
        var enabled = catalog.Resolve(starter, modules ?? []);
        var references = new XElement("ItemGroup", ProjectModules.ReferenceTo(CorePackage), enabled.Select(module => ProjectModules.ReferenceTo(module.Package)));
        var plugins = new JsonArray([.. enabled.Select(module => JsonValue.Create(module.Id))]);
        var guide = Path.Combine(starter.Folder, ProjectCatalog.GuideFile);
        var words = new Dictionary<string, string>(WordsFor(title, name, catalog))
        {
            ["Guide"] = File.Exists(guide) ? "\n\n" + File.ReadAllText(guide).Trim() : "",
            ["OutputType"] = starter.Application ? "WinExe" : "Exe",
            ["ModuleReferences"] = references.ToString().ReplaceLineEndings("\n  "),
            ["Controls"] = starter.Controls,
            ["ControlsLiteral"] = JsonValue.Create(starter.Controls)!.ToJsonString(Json),
        };
        var made = new TemplateFiles(name, words);
        var files = made.Writers;
        foreach (var root in (string[])[Path.Combine(catalog.Templates, "common"), .. starter.FoldersWith(option)])
            made.Add(root, path => path is ProjectCatalog.DescriptionFile or ProjectCatalog.PreviewFile or ProjectCatalog.SettingsFile or ProjectCatalog.GuideFile
                || starter.Application && path == MainScenePath + ".tpl");
        string[] gameFiles = starter.Application ? [] : [MainScenePath];
        var solution = name + ".slnx";
        foreach (var required in (string[])[solution, EngineFolders.BuildProps, EngineFolders.BuildTargets, GameProject, GameFolder + "/Program.cs",
                                           PluginsProject, .. gameFiles])
            if (!files.ContainsKey(required)) throw new InvalidDataException($"Template '{starter.Id}' is missing {required}.");
        if (files.ContainsKey(PluginCodeOf(name))) plugins.Add(name);
        if (IdeFiles.WithOwn(new(Path.Combine(folder, solution), made.Read(solution)), files.Keys.Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))) is { } listing)
            files[solution] = output => output.Write(listing.After);
        if (catalog.IsSource)
        {
            // Whoever has the engine's source builds with that, on this computer alone.
            var withEngine = IdeFiles.WithProjects(folder, new(Path.Combine(folder, solution), made.Read(solution)), catalog, enabled)!.Value.After;
            files[SourceUse.PathFor(solution)] = output => output.Write(withEngine);
            files[EngineFolders.LocalProps] = output => output.Write(SourceUse.Note(folder, catalog.EngineFolder));
        }

        var application = new JsonObject { ["name"] = title };
        if (!starter.Application) application["main_scene"] = made.AddId(MainScenePath);
        var project = new JsonObject
        {
            ["fluxion_project"] = ProjectFile.Version,
            ["application"] = application,
            ["plugins"] = new JsonObject { ["enabled"] = plugins },
        };
        foreach (var settings in (string[])[.. enabled.Select(module => module.Settings), .. starter.FoldersWith(option).Select(root => Path.Combine(root, ProjectCatalog.SettingsFile))])
            if (File.Exists(settings))
                foreach (var (section, values) in JsonNode.Parse(File.ReadAllText(settings))!.AsObject()) project[section] = values?.DeepClone();
        if (made.AddIds() is { } missing)
            throw new InvalidDataException($"Template '{starter.Id}' names an asset it does not have: {missing}.");
        made.WriteText(ProjectFile.FileName, project.ToJsonString(Json));
        return new ProjectPlan(folder, name, starter, enabled, files);
    }
}
