// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Assets;

/// <summary>How files of one kind are brought in: this class's public fields, read from the <c>.import</c> file beside each
/// by <see cref="ImportFile.Read{T}"/>. A field's key is its name in snake case (<c>MaxSize</c> is <c>max_size</c>), a key it
/// had before is a <see cref="FormerNameAttribute"/>, and a key the file has not keeps the field's own value. The fields
/// hold what those of a <see cref="ProjectSettingsAttribute"/> class do, and are shown to an editor with their hints. Written
/// at compile time, so nothing is looked up when the game runs.
/// <code>
/// [ImportSettings("level", ".level")]
/// public sealed class LevelImport
/// {
///     /// &lt;summary&gt;How large a tile is.&lt;/summary&gt;
///     [Range(1, 256)] public int TileSize = 16;
/// }
/// var level = ImportFile.Read&lt;LevelImport&gt;(files, "res://levels/one.level");
/// </code></summary>
/// <param name="kind">What the files are, as a preset says it: <c>"for": "level"</c>.</param>
/// <param name="endings">The files it is for: <c>.png</c>. None where formats of their own are read (<see cref="FileFormat.Import"/>).</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ImportSettingsAttribute(string kind, params string[] endings) : Attribute
{
    public string Kind { get; } = kind;
    public IReadOnlyList<string> Endings { get; } = endings;
}

/// <summary>One field of a kind's import settings, for an editor to draw.</summary>
/// <param name="Key">What a file calls it.</param>
/// <param name="Name">Its name in code.</param>
/// <param name="Hints">What the code says of it, its former names among them.</param>
public sealed record ImportField(string Key, string Name, Type Type, FieldHints Hints);

/// <summary>An <see cref="ImportSettingsAttribute"/> class as the generator wrote it down.</summary>
public sealed class ImportSettingsDescriptor(Type type, string kind, string[] endings, string? plugin, FieldHints hints, ImportField[] fields,
    Func<object> create, Action<object, JsonElement, string> read, Action<object, Utf8JsonWriter> write)
{
    public Type Type { get; } = type;
    public string Kind { get; } = kind;
    /// <summary>The files it is for: those its attribute names, and those of the formats that say it (<see cref="FileFormat.Import"/>).</summary>
    public IReadOnlyList<string> Endings => [.. endings.Union(FileFormats.EndingsBroughtInBy(Type), StringComparer.OrdinalIgnoreCase)];
    /// <summary>The plugin it is part of, by its folder; null for the engine's and the game's own.</summary>
    public string? Plugin { get; } = plugin;
    public FieldHints Hints { get; } = hints;
    public IReadOnlyList<ImportField> Fields { get; } = fields;

    public object Create() => create();

    /// <summary>The keys <paramref name="json"/> has, into <paramref name="settings"/>; the others stay as they are.
    /// <paramref name="file"/> is named where a value is wrong; it is empty where values are only tried, and nothing is said then.</summary>
    public void Read(object settings, JsonElement json, string file) => read(settings, json, file);

    /// <summary>Every field as a JSON object: of a new one (<see cref="Create"/>), what each is where no file says.</summary>
    public string TextOf(object settings)
    {
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text))
        {
            writer.WriteStartObject();
            write(settings, writer);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(text.WrittenSpan);
    }
}

/// <summary>The import settings of every assembly of the game, handed in by the generated code as each loads.</summary>
public static class ImportSettingsCatalog
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<Type, ImportSettingsDescriptor> ByType = [];

    public static void Add(ImportSettingsDescriptor descriptor)
    {
        lock (Guard) ByType[descriptor.Type] = descriptor;
        LoadedCode.WhenUnloaded(descriptor.Type.Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
            foreach (var type in ByType.Keys.Where(type => type.Assembly == assembly).ToList()) ByType.Remove(type);
    }

    /// <summary>By their kinds, then their types' names.</summary>
    public static IReadOnlyList<ImportSettingsDescriptor> All
    {
        get
        {
            lock (Guard)
                return [.. ByType.Values.OrderBy(settings => settings.Kind, StringComparer.Ordinal).ThenBy(settings => settings.Type.FullName, StringComparer.Ordinal)];
        }
    }

    public static ImportSettingsDescriptor? Find(Type type)
    {
        lock (Guard) return ByType.GetValueOrDefault(type);
    }

    /// <summary>What the file at <paramref name="path"/> is brought in with: more than one where a plugin has settings of its own
    /// for it, none for a file taken as it is.</summary>
    public static IReadOnlyList<ImportSettingsDescriptor> For(string path) =>
        [.. All.Where(settings => settings.Endings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))];

    /// <summary>Says that <paramref name="file"/> has a value there that the setting cannot be: for the generated code.</summary>
    public static void PassedOver(string file, string key, JsonElement value)
    {
        if (file.Length > 0) Log.Warning($"{file}: Invalid value for '{key}': {SettingsValues.Shortened(value.GetRawText())}. The value is ignored.");
    }
}
