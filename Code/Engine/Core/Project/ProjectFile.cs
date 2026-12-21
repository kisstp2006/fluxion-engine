// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Project;

/// <summary><c>project.fluxion</c> at the project's root, as the Zig engine reads and writes it: what the project is
/// called, its sections of settings, and the plugins it turns on. A folder with none is a project with nothing set.
/// <code>
/// {
///   "fluxion_project": 2,
///   "application": { "name": "Meadow", "main_scene": "uid://…" },
///   "plugins": { "enabled": ["GameJolt"] },
///   "game_jolt": { "game_id": "1234" }
/// }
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

    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly JsonDocument? _document;
    private readonly JsonDocument? _secrets;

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
        if (document is not null && document.RootElement.TryGetProperty(Header, out var version) && version.GetInt32() != Version)
        {
            var given = version.GetInt32();
            document.Dispose();
            throw new FormatException($"{FilePath} is version {given}, and this engine reads version {Version}");
        }
        var secrets = files.TryReadBytes(SecretsPath, out var secretBytes) ? Parse(secretBytes, SecretsPath) : null;
        return new ProjectFile(document, secrets);
    }

    /// <summary>A project file's text: for a new project, and for tests.</summary>
    public static ProjectFile FromText(string text, string? secrets = null) =>
        new(Parse(Encoding.UTF8.GetBytes(text), FilePath), secrets is null ? null : Parse(Encoding.UTF8.GetBytes(secrets), SecretsPath));

    private static JsonDocument Parse(byte[] bytes, string path)
    {
        try
        {
            return JsonDocument.Parse(bytes, Lenient);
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

    /// <summary>The plugins turned on, by their folders, in the file's order.</summary>
    public IReadOnlyList<string> EnabledPlugins
    {
        get
        {
            if (!TryGetSection(PluginsSection, out var plugins) || !plugins.TryGetProperty(EnabledKey, out var enabled) || enabled.ValueKind != JsonValueKind.Array)
                return [];
            var names = new List<string>(enabled.GetArrayLength());
            foreach (var plugin in enabled.EnumerateArray())
                if (plugin.ValueKind == JsonValueKind.String && plugin.GetString() is { Length: > 0 } name) names.Add(name);
            return names;
        }
    }

    public bool TryGetSection(string section, out JsonElement element)
    {
        element = default;
        return _document is not null && _document.RootElement.TryGetProperty(section, out element) && element.ValueKind == JsonValueKind.Object;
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
