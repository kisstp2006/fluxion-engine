// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Files;

namespace Fluxion.Core.Project;

/// <summary><c>project.fluxion</c> at the project's root, read and written as JSON: what the project is
/// called, its sections of settings, and the plugins it turns on. A folder with none is a project with nothing set.
/// A setting is changed on its section's object and put back, which leaves all else in the file as it is, a key this
/// engine does not know too; only comments are not kept.
/// <code>
/// {
///   "fluxion_project": 2,
///   "application": { "name": "Meadow", "main_scene": "uid://…" },
///   "plugins": { "enabled": ["GameJolt"] },
///   "game_jolt": { "game_id": "1234" }
/// }
/// </code>
/// <code>
/// using var project = ProjectFile.Read(files);
/// var display = project.Settings&lt;DisplaySettings&gt;();
/// display.Width = 1920;
/// project.Set(display);
/// project.Save(files);
/// </code></summary>
public sealed class ProjectFile : IDisposable
{
    public const string FileName = "project.fluxion";
    public const string FilePath = GameFiles.ProjectScheme + FileName;
    /// <summary>Where the secret settings are: see <see cref="SecretAttribute"/>.</summary>
    public const string SecretsPath = GameFiles.ProjectScheme + ".fluxion/secrets.json";
    public const int Version = 2;
    private const string Header = "fluxion_project";
    private const string PluginsSection = "plugins";
    private const string EnabledKey = "enabled";
    private const string ApplicationSection = "application";
    private const string NameKey = "name";
    private const string MainSceneKey = "main_scene";

    /// <summary>A file a person reads: indented, and its letters as they are written.</summary>
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private JsonDocument? _document;
    private JsonDocument? _secrets;
    private readonly Dictionary<Type, object> _settings = [];

    private ProjectFile(JsonDocument? document, JsonDocument? secrets)
    {
        _document = document;
        _secrets = secrets;
    }

    /// <summary>An empty project: no file.</summary>
    public static ProjectFile Empty => new(null, null);

    /// <summary>The project file and its secrets from <paramref name="files"/>; empty where there are none. A version
    /// other than this one is an error, said with the file's name.</summary>
    public static ProjectFile Read(GameFiles files)
    {
        var document = files.TryReadBytes(FilePath, out var bytes) ? Parse(bytes, FilePath) : null;
        CheckVersion(document);
        return new ProjectFile(document, files.TryReadBytes(SecretsPath, out var secrets) ? Parse(secrets, SecretsPath) : null);
    }

    /// <summary>The same from a project's folder, before its files are mounted: the file says where some of them are.</summary>
    internal static ProjectFile ReadFolder(string root)
    {
        static JsonDocument? At(string file, string path) => File.Exists(file) ? Parse(File.ReadAllBytes(file), path) : null;
        var document = At(Path.Combine(root, FileName), FilePath);
        CheckVersion(document);
        return new ProjectFile(document, At(Path.Combine(root, SecretsPath[GameFiles.ProjectScheme.Length..]), SecretsPath));
    }

    private static void CheckVersion(JsonDocument? document)
    {
        if (document is not null && document.RootElement.TryGetProperty(Header, out var version) && version.GetInt32() != Version)
        {
            var given = version.GetInt32();
            document.Dispose();
            throw new FormatException($"{FilePath} is version {given}, and this engine reads version {Version}");
        }
    }

    /// <summary>A project file's text: for a new project, and for tests.</summary>
    public static ProjectFile FromText(string text, string? secrets = null) =>
        new(Parse(Encoding.UTF8.GetBytes(text), FilePath), secrets is null ? null : Parse(Encoding.UTF8.GetBytes(secrets), SecretsPath));

    private static JsonDocument Parse(byte[] bytes, string path)
    {
        try
        {
            return JsonDocument.Parse(bytes, HandWrittenJson.Document);
        }
        catch (JsonException wrong)
        {
            throw new FormatException($"{path}: {wrong.Message}", wrong);
        }
    }

    /// <summary>What the project calls itself: <c>application.name</c>; empty when it does not say.</summary>
    public string Name =>
        TryGetSection(ApplicationSection, out var application) && application.TryGetProperty(NameKey, out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString() ?? "" : "";

    /// <summary>The scene the game starts in: <c>application.main_scene</c>, a <c>uid://</c> or <c>res://</c> path; null
    /// when it names none.</summary>
    public string? MainScene =>
        TryGetSection(ApplicationSection, out var application) && application.TryGetProperty(MainSceneKey, out var scene)
        && scene.ValueKind == JsonValueKind.String && scene.GetString() is { Length: > 0 } path ? path : null;

    /// <summary>Whether the file says which plugins the game has. One that does not is from before they were named, when a game had all of them.</summary>
    public bool NamesPlugins => TryGetEnabled(out _);

    private bool TryGetEnabled(out JsonElement enabled)
    {
        enabled = default;
        return TryGetSection(PluginsSection, out var plugins) && plugins.TryGetProperty(EnabledKey, out enabled) && enabled.ValueKind == JsonValueKind.Array;
    }

    /// <summary>The plugins turned on, by their folders, in the file's order; one that the file names as it was called before is there as it is
    /// called now. A list given is what <see cref="Save"/> writes.</summary>
    public IReadOnlyList<string> EnabledPlugins
    {
        get
        {
            if (!TryGetEnabled(out var enabled)) return [];
            var names = new List<string>(enabled.GetArrayLength());
            foreach (var plugin in enabled.EnumerateArray())
                if (plugin.ValueKind == JsonValueKind.String && plugin.GetString() is { Length: > 0 } name && Plugins.PluginCatalog.IdNow(name) is var now && !names.Contains(now)) names.Add(now);
            return names;
        }
        set
        {
            var root = RootOf(_document);
            SectionOf(root, PluginsSection)[EnabledKey] = new JsonArray([.. value.Select(name => (JsonNode)name)]);
            Replace(ref _document, root);
        }
    }

    public bool TryGetSection(string section, out JsonElement element)
    {
        element = default;
        return _document is not null && _document.RootElement.TryGetProperty(section, out element) && element.ValueKind == JsonValueKind.Object;
    }

    /// <summary>A section's settings as the file has them: one object, the same each time it is asked for.</summary>
    public T Settings<T>() where T : class => (T)SettingsOf(DescriptorOf(typeof(T)));

    internal object SettingsOf(SettingsDescriptor descriptor) =>
        _settings.TryGetValue(descriptor.Type, out var read) ? read : _settings[descriptor.Type] = ReadSettings(descriptor);

    private static SettingsDescriptor DescriptorOf(Type type) =>
        SettingsCatalog.Find(type) ?? throw new ArgumentException($"{type.Name} is no settings section: it has no [ProjectSettings]");

    /// <summary>Puts a section's settings back: only what is not as the file has it is changed, and everything else in the
    /// file stays, a value the setting could not be too. <see cref="Save"/> writes it.</summary>
    public void Set<T>(T settings) where T : class
    {
        var descriptor = DescriptorOf(settings.GetType());
        var before = ReadSettings(descriptor);
        Put(ref _document, descriptor, before, settings, secrets: false);
        if (descriptor.Fields.Any(field => field.Secret)) Put(ref _secrets, descriptor, before, settings, secrets: true);
        _settings[descriptor.Type] = settings;
    }

    private static void Put(ref JsonDocument? document, SettingsDescriptor descriptor, object before, object settings, bool secrets)
    {
        var root = RootOf(document);
        var section = SectionOf(root, descriptor.Section);
        var written = JsonNode.Parse(SectionText(descriptor, settings, secrets))!.AsObject();
        var read = JsonNode.Parse(SectionText(descriptor, before, secrets))!.AsObject();
        foreach (var field in descriptor.Fields)
        {
            if (field.Secret != secrets || JsonNode.DeepEquals(written[field.Key], read[field.Key])) continue;
            if (written[field.Key] is { } value) section[field.Key] = value.DeepClone();
            else section.Remove(field.Key);
        }
        if (section.Count == 0) root.Remove(descriptor.Section);
        Replace(ref document, root);
    }

    private static JsonObject RootOf(JsonDocument? document) =>
        document is null ? [] : JsonNode.Parse(document.RootElement.GetRawText(), documentOptions: HandWrittenJson.Document)!.AsObject();

    private static JsonObject SectionOf(JsonObject root, string name)
    {
        if (root[name] is JsonObject there) return there;
        var made = new JsonObject();
        root[name] = made;
        return made;
    }

    private static void Replace(ref JsonDocument? document, JsonObject root)
    {
        document?.Dispose();
        document = JsonDocument.Parse(root.ToJsonString());
    }

    /// <summary>The project file's text, as <see cref="Save"/> writes it.</summary>
    public string Text
    {
        get
        {
            var root = RootOf(_document);
            if (!root.ContainsKey(Header)) root.Insert(0, Header, Version);
            return root.ToJsonString(Readable);
        }
    }

    /// <summary>Writes the project file, and its secrets where it has any, into files whose project may be written to.</summary>
    public void Save(GameFiles files)
    {
        files.WriteText(FilePath, Text);
        if (_secrets is not null) files.WriteText(SecretsPath, RootOf(_secrets).ToJsonString(Readable));
    }

    /// <summary>A new settings object of the section, read from the file and its secrets.</summary>
    public object ReadSettings(SettingsDescriptor descriptor)
    {
        var settings = descriptor.Create();
        if (TryGetSection(descriptor.Section, out var section)) descriptor.Read(settings, section, secrets: false);
        if (_secrets is not null && _secrets.RootElement.TryGetProperty(descriptor.Section, out var hidden) && hidden.ValueKind == JsonValueKind.Object)
            descriptor.Read(settings, hidden, secrets: true);
        return settings;
    }

    /// <summary>A section's text as the generated code writes it: what a project file is made of.</summary>
    public static string SectionText(SettingsDescriptor descriptor, object settings, bool secrets)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            descriptor.Write(settings, writer, secrets);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public void Dispose()
    {
        _document?.Dispose();
        _secrets?.Dispose();
    }
}
