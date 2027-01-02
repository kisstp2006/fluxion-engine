// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Project;

/// <summary>An engine as it is installed: a folder with its packages, ready for a build that has no network, its templates, and its <c>engine.json</c>, which says what it
/// offers a project. The source of the engine says the same in many files; whoever makes an engine to be installed gathers it.</summary>
/// <param name="Version">The number of the engine and its plugins, <c>1.0.0-alpha.1</c>; each library has its own, and is known by the package that needs it.</param>
internal sealed record InstalledEngine(string Version, IReadOnlyList<ProjectModule> Modules)
{
    public const string FileName = "engine.json", PackagesFolder = "Packages", TemplatesFolder = "Templates";
    /// <summary>The folder of its editor, where the engine's tool lies too.</summary>
    public const string EditorFolder = "Editor";
    private const int FileVersion = 1;
    private const string VersionField = "fluxion_engine", SettingsFolder = "ModuleSettings", SettingsExtension = ".json";

    /// <exception cref="InvalidDataException">The file is none of an engine's.</exception>
    public static InstalledEngine Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = read.RootElement;
            if (root.GetProperty(VersionField).GetInt32() is var version and not FileVersion) throw new InvalidDataException($"{path}: version {version} is not known to this program, which reads {FileVersion}.");
            return new(Text(root, "version"), [.. root.GetProperty("modules").EnumerateArray().Select(module => ModuleOf(module, folder))]);
        }
        catch (Exception wrong) when (wrong is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"{path}: {wrong.Message}", wrong);
        }
    }

    private static ProjectModule ModuleOf(JsonElement module, string folder)
    {
        string[] Names(string field) => [.. module.GetProperty(field).EnumerateArray().Select(name => name.GetString()!)];
        var id = Text(module, "id");
        return new(id, Text(module, "name"), Text(module, "summary"), Text(module, "group"), Project: "", Names("requires"), Path.Combine(folder, SettingsFolder, id + SettingsExtension))
        {
            Package = Text(module, "package"), Brings = Names("brings"),
        };
    }

    private static string Text(JsonElement of, string field) => of.GetProperty(field).GetString() ?? throw new InvalidDataException($"'{field}' is no text.");

    /// <summary>Writes its file, and what a new project says of each module, into a folder that is there.</summary>
    public void Write(string folder)
    {
        using (var file = File.Create(Path.Combine(folder, FileName)))
        using (var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, FileVersion);
            writer.WriteString("version", Version);
            writer.WriteStartArray("modules");
            foreach (var module in Modules)
            {
                writer.WriteStartObject();
                foreach (var (field, text) in ((string, string)[])[("id", module.Id), ("name", module.Name), ("summary", module.Summary), ("group", module.Group), ("package", module.Package)]) writer.WriteString(field, text);
                foreach (var (field, names) in ((string, IReadOnlyList<string>)[])[("requires", module.Requires), ("brings", module.Brings)])
                {
                    writer.WriteStartArray(field);
                    foreach (var name in names) writer.WriteStringValue(name);
                    writer.WriteEndArray();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        foreach (var module in Modules.Where(module => File.Exists(module.Settings)))
        {
            var settings = Path.Combine(folder, SettingsFolder);
            Directory.CreateDirectory(settings);
            File.Copy(module.Settings, Path.Combine(settings, module.Id + SettingsExtension), overwrite: true);
        }
    }
}
