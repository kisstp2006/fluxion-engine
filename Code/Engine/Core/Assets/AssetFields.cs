// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Assets;

/// <summary>On a class that files of a kind are read into, as JSON (<see cref="AssetFile"/>). A file has a key for each public property and
/// field of it that can be set: its name in snake case, or what its <see cref="Ecs.SavedAsAttribute"/> says, which an internal one needs to be in
/// files at all. One that no file is to have says <see cref="NotInFilesAttribute"/>. Beside what the fields of
/// <see cref="ImportSettingsAttribute"/> hold they may be a <c>Handle&lt;T&gt;</c>, which a file names by its <c>uid://</c>, and an object of
/// an <see cref="AssetGroupAttribute"/> class, which is a group of keys. All are shown to an editor with their hints. Written at compile time,
/// so nothing is looked up when the game runs.
/// <code>
/// [AssetFields("weather", ".weather")]
/// public sealed class Weather
/// {
///     /// &lt;summary&gt;How much it rains.&lt;/summary&gt;
///     [Range(0, 1)] public float Rain { get; set; }
///     public Clouds Clouds { get; } = new();
/// }
/// var storm = AssetFile.Read&lt;Weather&gt;(files, "res://weather/storm.weather");   // { "base": "uid://…", "rain": 1, "clouds": { "height": 900 } }
/// </code></summary>
/// <param name="kind">What such a file is, as <c>weather</c>.</param>
/// <param name="endings">Of the files, as <c>.weather</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AssetFieldsAttribute(string kind, params string[] endings) : Attribute
{
    public string Kind { get; } = kind;
    public IReadOnlyList<string> Endings { get; } = endings;
}

/// <summary>On a class whose object is a group of keys in a file of an <see cref="AssetFieldsAttribute"/> class.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AssetGroupAttribute : Attribute;

/// <summary>On a property or a field that no file has.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NotInFilesAttribute : Attribute;

/// <summary>On a <c>Handle&lt;T&gt;</c>: a file may say one more thing of it, which another member holds. The file has the asset's name alone, or both
/// in an object, <c>{ "picture": "uid://…", "channel": "green" }</c>.
/// <code>
/// [SavedWith("channel", nameof(OcclusionChannel))] public Handle&lt;Picture&gt; OcclusionPicture { get; set; }
/// [NotInFiles] public PictureChannel OcclusionChannel { get; set; }
/// </code></summary>
public sealed class SavedWithAttribute(string key, string member) : FieldHintAttribute
{
    public string Key { get; } = key;
    public string Member { get; } = member;
}

/// <summary>On the handle of a picture: what is read from it is multiplied with a number or a colour of the same class, <c>nameof(Roughness)</c>,
/// so that the two are one thing to whoever sets them, and an editor shows them in one row.</summary>
public sealed class MultipliesAttribute(string member) : FieldHintAttribute
{
    public string Member { get; } = member;
}

/// <summary>On a vector: it is a colour, its red, green and blue linear, and a fourth number its alpha.</summary>
public sealed class LinearColorAttribute : FieldHintAttribute;

/// <summary>One key of a kind of files, for an editor to draw.</summary>
/// <param name="Key">What a file calls it.</param>
/// <param name="Name">Its name in code.</param>
/// <param name="Hints">What the code says of it, its former names among them.</param>
public sealed record AssetField(string Key, string Name, Type Type, FieldHints Hints)
{
    /// <summary>The keys of a group; those said with an asset (<see cref="SavedWithAttribute"/>); none of any other.</summary>
    public IReadOnlyList<AssetField> Fields { get; init; } = [];
}

/// <summary>A described class that reads some of its keys itself, as they are none of its members: one for each value that a shader has.</summary>
public interface IReadsOwnKeys
{
    /// <summary>Those that are known beforehand, for an editor.</summary>
    static abstract IReadOnlyList<AssetField> OwnFields { get; }

    /// <param name="path">The key with that of the group it is in, for what is told of it.</param>
    /// <returns>False for a key that it does not know either.</returns>
    bool TryRead(string key, JsonElement value, string path, AssetFieldsReader reader);

    /// <summary>Writes those that an editor asks the usual values of, their assets by what <paramref name="names"/> calls them.</summary>
    void WriteOwn(Utf8JsonWriter writer, AssetNames names) { }

    /// <summary>Takes over what another of the same class has of them.</summary>
    void CopyOwn(object from) { }
}

/// <summary>What stands beside the reading of a file of an <see cref="AssetFieldsAttribute"/> class: it is told what could not be taken, and finds the
/// assets that the file names. As it is, it says the first in the log and gives nothing for the second.</summary>
public class AssetFieldsReader
{
    /// <summary>The file that is read now, which may be one that the asked one goes on from.</summary>
    public string File { get; internal set; } = "";
    public AssetFieldsDescriptor? Fields { get; internal set; }

    /// <summary>A key has a value there that it cannot be. The rest of the file counts.</summary>
    public virtual void PassedOver(string path, JsonElement value) => Log.Warning($"{File}: Invalid value for '{path}': {SettingsValues.Shortened(value.GetRawText())}. The value is ignored.");

    public virtual void Unknown(string path, JsonElement value) => Log.Warning($"{File}: Unknown property '{path}' of {Fields?.Kind}. The property is ignored.");

    /// <summary>Finds the asset a file names, at once or later: a later call for the same path goes before this one.</summary>
    /// <param name="asset">Empty for none.</param>
    /// <param name="give">To be called on the game's thread.</param>
    protected virtual void Find<T>(string path, string asset, Action<Handle<T>> give) where T : class { }

    /// <summary>For the generated code: the asset a file names, or none for <c>null</c>.</summary>
    public void Take<T>(string path, JsonElement asset, Action<Handle<T>> give) where T : class
    {
        if (asset.ValueKind is JsonValueKind.String or JsonValueKind.Null) Find(path, asset.GetString() ?? "", give);
        else PassedOver(path, asset);
    }

    /// <summary>For the generated code: what is said of an asset by <see cref="SavedWithAttribute"/>, its name alone or an object of it and one
    /// thing more.</summary>
    /// <param name="named">What the object calls the asset.</param>
    /// <param name="said">What more is said; none where nothing is.</param>
    public static bool TrySplit(JsonElement value, string named, string with, out JsonElement asset, out JsonElement? said)
    {
        (asset, said) = (value, null);
        if (value.ValueKind != JsonValueKind.Object) return true;
        if (!value.TryGetProperty(named, out asset)) return false;
        if (value.TryGetProperty(with, out var more)) said = more;
        return true;
    }

    /// <summary>For the generated code: the keys a class reads itself.</summary>
    public static IReadOnlyList<AssetField> OwnOf<T>() where T : IReadsOwnKeys => T.OwnFields;
}

/// <summary>An <see cref="AssetFieldsAttribute"/> class as the generator wrote it down.</summary>
public sealed class AssetFieldsDescriptor(Type type, string kind, string[] endings, string? plugin, FieldHints hints, IReadOnlyList<AssetField> fields,
    Func<object> create, Action<object, JsonElement, AssetFieldsReader> read, Action<object, Utf8JsonWriter, AssetNames> write, Action<object, object> copy)
{
    public Type Type { get; } = type;
    public string Kind { get; } = kind;
    public IReadOnlyList<string> Endings { get; } = endings;
    /// <summary>The plugin it is part of, by its folder; null for the engine's and the game's own.</summary>
    public string? Plugin { get; } = plugin;
    public FieldHints Hints { get; } = hints;
    public IReadOnlyList<AssetField> Fields { get; } = fields;

    public object Create() => create();

    /// <summary>The field at a path such as <c>toon/shade_color</c>; null for none.</summary>
    public AssetField? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return (_byPath ??= Paths(Fields, "").ToDictionary(StringComparer.Ordinal)).GetValueOrDefault(path);

        static IEnumerable<KeyValuePair<string, AssetField>> Paths(IEnumerable<AssetField> fields, string within) =>
            fields.SelectMany(field => Paths(field.Fields, $"{within}{field.Key}/").Prepend(new(within + field.Key, field)));
    }
    private Dictionary<string, AssetField>? _byPath;

    /// <summary>The keys <paramref name="json"/> has, into <paramref name="target"/>; the others stay as they are.</summary>
    public void Read(object target, JsonElement json, AssetFieldsReader reader) => read(target, json, reader);

    /// <summary>What <paramref name="from"/> has for each key, its assets with it, into <paramref name="to"/>.</summary>
    public void Copy(object from, object to) => copy(from, to);

    /// <summary>Every key as a JSON object: of a new one (<see cref="Create"/>), what each is where no file says.</summary>
    /// <param name="names">What its assets are called; each is <c>null</c> without.</param>
    public string TextOf(object target, AssetNames? names = null) => Encoding.UTF8.GetString(Written(writer =>
    {
        writer.WriteStartObject();
        write(target, writer, names ?? new AssetNames());
        writer.WriteEndObject();
    }));

    /// <summary>The file that <paramref name="target"/> would be read from, its assets by what <paramref name="names"/> calls them: it says only
    /// what is otherwise than in a new one, and <paramref name="always"/>, the keys that are said in any case.</summary>
    public byte[] ChangesOf(object target, AssetNames names, params string[] always)
    {
        using var said = JsonDocument.Parse(TextOf(target, names));
        using var usual = JsonDocument.Parse(TextOf(create()));
        return Written(writer => WriteChanges(writer, said.RootElement, usual.RootElement, always));
    }

    private static void WriteChanges(Utf8JsonWriter writer, JsonElement said, JsonElement usual, string[] always)
    {
        writer.WriteStartObject();
        foreach (var key in said.EnumerateObject())
        {
            if (!usual.TryGetProperty(key.Name, out var before)) before = default;
            else if (JsonElement.DeepEquals(key.Value, before) && !always.Contains(key.Name)) continue;
            writer.WritePropertyName(key.Name);
            // A group says those of its keys that differ.
            if (key.Value.ValueKind == JsonValueKind.Object && before.ValueKind == JsonValueKind.Object) WriteChanges(writer, key.Value, before, []);
            else key.Value.WriteTo(writer);
        }
        writer.WriteEndObject();
    }

    private static byte[] Written(Action<Utf8JsonWriter> write)
    {
        var text = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(text)) write(writer);
        return text.WrittenSpan.ToArray();
    }
}

/// <summary>The kinds of files every assembly of the game describes, handed in by the generated code as each loads.</summary>
public static class AssetFieldsCatalog
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<Type, AssetFieldsDescriptor> ByType = [];

    public static void Add(AssetFieldsDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        lock (Guard) ByType[descriptor.Type] = descriptor;
        LoadedCode.WhenUnloaded(descriptor.Type.Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
            foreach (var type in ByType.Keys.Where(type => type.Assembly == assembly).ToList()) ByType.Remove(type);
    }

    /// <summary>By their kinds, then their types' names.</summary>
    public static IReadOnlyList<AssetFieldsDescriptor> All
    {
        get
        {
            lock (Guard)
                return [.. ByType.Values.OrderBy(fields => fields.Kind, StringComparer.Ordinal).ThenBy(fields => fields.Type.FullName, StringComparer.Ordinal)];
        }
    }

    public static AssetFieldsDescriptor? Find(Type type)
    {
        lock (Guard) return ByType.GetValueOrDefault(type);
    }

    /// <summary>What the file at <paramref name="path"/> is read into; null for a file of no described kind.</summary>
    public static AssetFieldsDescriptor? For(string path)
    {
        var ending = Path.GetExtension(path);
        lock (Guard)
            foreach (var fields in ByType.Values)
                if (fields.Endings.Contains(ending, StringComparer.OrdinalIgnoreCase)) return fields;
        return null;
    }
}
