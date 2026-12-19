// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Project;

/// <summary>A section of the project file, <c>"game_jolt": { … }</c>, read into this class's public fields as the game
/// starts: each field's name in snake case is its key (<c>GameId</c> is <c>game_id</c>), and a key the file has not
/// keeps the field's own value. Strings, numbers, booleans, enums, asset ids and string arrays are read. A plugin's
/// section is read only while the plugin is on. Written at compile time, so nothing is looked up when the game runs.
/// <code>
/// [ProjectSettings("game_jolt", Label = "Game Jolt")]
/// public sealed class GameJoltSettings
/// {
///     public string GameId = "";
///     [Secret] public string PrivateKey = "";
/// }
/// </code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ProjectSettingsAttribute(string section) : Attribute
{
    public string Section { get; } = section;
    /// <summary>What an editor calls the section; the section's name when none.</summary>
    public string? Label { get; set; }
}

/// <summary>A setting kept out of the project file, in <c>res://.fluxion/secrets.json</c>, which version control leaves
/// out and an export puts in the game's pack: a private key.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class SecretAttribute : Attribute;

/// <summary>One field of a settings section, for an editor to draw.</summary>
public readonly record struct SettingField(string Key, string Name, Type Type, bool Secret);

/// <summary>A <see cref="ProjectSettingsAttribute"/> class as the generator wrote it down: how to make one, read it and
/// write it, and which plugin, if any, it is part of.</summary>
public sealed class SettingsDescriptor(
    Type type, string section, string label, string? plugin, SettingField[] fields,
    Func<object> create, Action<object, JsonElement, bool> read, Action<object, Utf8JsonWriter, bool> write)
{
    public Type Type { get; } = type;
    public string Section { get; } = section;
    public string Label { get; } = label;
    /// <summary>The plugin it is part of, by its folder; null for the engine's and the game's own.</summary>
    public string? Plugin { get; } = plugin;
    public IReadOnlyList<SettingField> Fields { get; } = fields;

    public object Create() => create();

    /// <summary>The section's keys into <paramref name="settings"/>: the secret ones only when
    /// <paramref name="secrets"/>, the rest only when not.</summary>
    public void Read(object settings, JsonElement section, bool secrets) => read(settings, section, secrets);

    /// <summary>Writes the section's fields, secret or not, as an object's properties.</summary>
    public void Write(object settings, Utf8JsonWriter writer, bool secrets) => write(settings, writer, secrets);
}

/// <summary>Every settings section of every assembly of the game, handed in by the generated code as each loads.</summary>
public static class SettingsCatalog
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<Type, SettingsDescriptor> ByType = [];

    public static void Add(SettingsDescriptor descriptor)
    {
        lock (Guard) ByType[descriptor.Type] = descriptor;
    }

    public static IReadOnlyCollection<SettingsDescriptor> All
    {
        get
        {
            lock (Guard) return [.. ByType.Values];
        }
    }

    public static SettingsDescriptor? Find(Type type)
    {
        lock (Guard) return ByType.GetValueOrDefault(type);
    }
}

/// <summary>What the generated settings code reads and writes with, for the kinds that take more than a line.</summary>
public static class SettingsValues
{
    /// <summary>The strings of an array; null when the value is not one, so the field keeps its own.</summary>
    public static string[]? Strings(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array) return null;
        var strings = new List<string>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
            if (item.ValueKind == JsonValueKind.String) strings.Add(item.GetString()!);
        return [.. strings];
    }

    public static void WriteStrings(Utf8JsonWriter writer, string key, IReadOnlyList<string>? strings)
    {
        writer.WriteStartArray(key);
        if (strings is not null)
            foreach (var text in strings) writer.WriteStringValue(text);
        writer.WriteEndArray();
    }
}
