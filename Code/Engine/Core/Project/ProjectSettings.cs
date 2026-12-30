// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Project;

/// <summary>A section of the project file, <c>"game_jolt": { … }</c>, read into this class's public fields as the game
/// starts: each field's name in snake case is its key (<c>GameId</c> is <c>game_id</c>), and a key the file has not
/// keeps the field's own value. Strings, numbers, booleans, enums, asset ids, vectors, colours and <see cref="ISettingValue{T}"/>s
/// are read, and arrays of all of them but numbers and booleans; what is a value type or an array may be nullable: null is a setting the
/// file does not say. A value that is none of its field's is passed over with a warning in the log. A field's doc and hints
/// (<see cref="FieldHintAttribute"/>) are what an editor shows of it. A plugin's section is read only while the plugin is on.
/// Written at compile time, so nothing is looked up when the game runs.
/// <code>
/// [ProjectSettings("game_jolt", Label = "Game Jolt")]
/// public sealed class GameJoltSettings
/// {
///     public string GameId = "";
///     [Secret] public string PrivateKey = "";
///     /// &lt;summary&gt;How long an answer is waited for.&lt;/summary&gt;
///     [Range(1, 60), Unit("s")] public float Patience = 10;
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

/// <summary>A value of several parts that a settings section holds, alone or in an array: an input action, a bus.</summary>
public interface ISettingValue<T> where T : ISettingValue<T>
{
    /// <summary>The value the file has; false where it has something else.</summary>
    static abstract bool TryReadSetting(JsonElement value, [NotNullWhen(true)] out T? read);

    static abstract void WriteSetting(Utf8JsonWriter writer, T value);
}

/// <summary>One field of a settings section, for an editor to draw.</summary>
/// <param name="Key">What the project file calls it.</param>
/// <param name="Name">Its name in code.</param>
/// <param name="Hints">What the code says of it: its doc, its unit, from where to where it goes.</param>
public readonly record struct SettingField(string Key, string Name, Type Type, bool Secret, FieldHints Hints);

/// <summary>A <see cref="ProjectSettingsAttribute"/> class as the generator wrote it down: how to make one, read it and
/// write it, and which plugin, if any, it is part of.</summary>
public sealed class SettingsDescriptor(
    Type type, string section, string label, string? plugin, FieldHints hints, SettingField[] fields,
    Func<object> create, Action<object, JsonElement, bool> read, Action<object, Utf8JsonWriter, bool> write)
{
    public Type Type { get; } = type;
    public string Section { get; } = section;
    public string Label { get; } = label;
    /// <summary>The plugin it is part of, by its folder; null for the engine's and the game's own.</summary>
    public string? Plugin { get; } = plugin;
    /// <summary>What the code says of the section.</summary>
    public FieldHints Hints { get; } = hints;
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
        Scripting.LoadedCode.WhenUnloaded(descriptor.Type.Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
            foreach (var type in ByType.Keys.Where(type => type.Assembly == assembly).ToList()) ByType.Remove(type);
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

    /// <summary>The members an array names; false where it is none, or a name in it is of none.</summary>
    public static bool TryReadNames<T>(JsonElement value, Func<string, T?> memberOf, out T[] read) where T : struct, Enum
    {
        read = [];
        if (value.ValueKind != JsonValueKind.Array) return false;
        var members = new List<T>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || memberOf(item.GetString()!) is not { } member) return false;
            members.Add(member);
        }
        read = [.. members];
        return true;
    }

    /// <summary>Says that the file has a value there that the setting cannot be.</summary>
    public static void PassedOver(string section, string key, JsonElement value) =>
        Log.Warning($"{ProjectFile.FileName}: Invalid value for '{section}.{key}': {Shortened(value.GetRawText())}. The value is ignored.");

    /// <summary>As much of a value as a line of the log has room for.</summary>
    internal static string Shortened(string text)
    {
        const int Longest = 80;
        return text.Length <= Longest ? text : text[..Longest] + "\u2026";
    }

    public static bool TryRead<T>(JsonElement value, [NotNullWhen(true)] out T? read) where T : ISettingValue<T> => T.TryReadSetting(value, out read);

    /// <summary>Every value of an array; false where it is none, or one in it is not one of the setting's.</summary>
    public static bool TryReadAll<T>(JsonElement value, out T[] read) where T : ISettingValue<T>
    {
        read = [];
        if (value.ValueKind != JsonValueKind.Array) return false;
        var values = new List<T>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            if (!T.TryReadSetting(item, out var one)) return false;
            values.Add(one);
        }
        read = [.. values];
        return true;
    }

    /// <summary><c>[x, y]</c>, or <c>{ "x": …, "y": … }</c>.</summary>
    public static bool TryRead(JsonElement value, out Vector2 read)
    {
        Span<float> parts = stackalloc float[2];
        var there = TryReadNumbers(value, parts, parts.Length);
        read = new Vector2(parts);
        return there;
    }

    /// <summary><c>[x, y, z]</c>, or an object of them or of <c>r</c>, <c>g</c> and <c>b</c>. A fourth number is let be: the alpha of a colour.</summary>
    public static bool TryRead(JsonElement value, out Vector3 read)
    {
        Span<float> parts = stackalloc float[4];
        var there = TryReadNumbers(value, parts, least: 3);
        read = new Vector3(parts);
        return there;
    }

    /// <summary><c>[r, g, b, a]</c>, or an object of them or of <c>x</c> to <c>w</c>. The last is one where it is left out.</summary>
    public static bool TryRead(JsonElement value, out Vector4 read)
    {
        Span<float> parts = [0, 0, 0, 1];
        var there = TryReadNumbers(value, parts, least: 3);
        read = new Vector4(parts);
        return there;
    }

    /// <summary>A number, in x, one or nought for yes or no, or as many as there are of a vector; a fourth that is left out of one is one, as a colour's alpha.</summary>
    public static bool TryReadAny(JsonElement value, out Vector4 read)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            read = new Vector4(value.GetBoolean() ? 1 : 0, 0, 0, 0);
            return true;
        }
        Span<float> parts = [0, 0, 0, 1];
        var isNumber = value.ValueKind == JsonValueKind.Number;
        if (isNumber) parts[^1] = 0;
        var there = isNumber ? TryReadNumber(value, parts, place: 0) : TryReadNumbers(value, parts, least: 1);
        read = new Vector4(parts);
        return there;
    }

    /// <summary><c>"#rrggbb"</c> or <c>"#rrggbbaa"</c>, or its numbers as <c>[r, g, b, a]</c>, of which each may be more than one.</summary>
    public static bool TryRead(JsonElement value, out Color read)
    {
        read = default;
        if (value.ValueKind == JsonValueKind.String) return Color.TryParse(value.GetString(), out read);
        var there = TryRead(value, out Vector4 parts);
        read = new Color(parts.X, parts.Y, parts.Z, parts.W);
        return there;
    }

    /// <summary><c>"uid://…"</c>, or an empty text for none.</summary>
    public static bool TryRead(JsonElement value, out AssetId read)
    {
        read = default;
        return value.ValueKind == JsonValueKind.String && (AssetId.TryParse(value.GetString(), out read) || value.GetString() is "");
    }

    public delegate bool Reader<T>(JsonElement value, out T read);

    /// <summary>Every value of an array; false where it is none, or one in it is not what <paramref name="reader"/> reads.</summary>
    public static bool TryReadEach<T>(JsonElement value, Reader<T> reader, out T[] read)
    {
        read = [];
        if (value.ValueKind != JsonValueKind.Array) return false;
        var values = new List<T>(value.GetArrayLength());
        foreach (var item in value.EnumerateArray())
        {
            if (!reader(item, out var one)) return false;
            values.Add(one);
        }
        read = [.. values];
        return true;
    }

    /// <summary>An array of <paramref name="least"/> numbers or more, as many as there are parts; or an object that names some of them.</summary>
    private static bool TryReadNumbers(JsonElement value, Span<float> parts, int least)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var member in value.EnumerateObject())
                if (!TryReadNumber(member.Value, parts, member.Name switch { "x" or "r" => 0, "y" or "g" => 1, "z" or "b" => 2, "w" or "a" => 3, _ => parts.Length })) return false;
            return value.GetPropertyCount() > 0;
        }
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < least) return false;
        var place = 0;
        foreach (var number in value.EnumerateArray())
            if (!TryReadNumber(number, parts, place++)) return false;
        return true;
    }

    private static bool TryReadNumber(JsonElement number, Span<float> parts, int place) =>
        place < parts.Length && number.ValueKind == JsonValueKind.Number && number.TryGetSingle(out parts[place]);

    public static void WriteOne<T>(Utf8JsonWriter writer, T value) where T : ISettingValue<T> => T.WriteSetting(writer, value);

    // Nothing is written of an array that is null: the file does not say.

    public static void WriteAll<T>(Utf8JsonWriter writer, string key, IReadOnlyList<T>? values) where T : ISettingValue<T>
    {
        if (values is null) return;
        writer.WriteStartArray(key);
        foreach (var value in values) T.WriteSetting(writer, value);
        writer.WriteEndArray();
    }

    public static void WriteNames<T>(Utf8JsonWriter writer, string key, IReadOnlyList<T>? members, Func<T, string> nameOf) where T : struct, Enum
    {
        if (members is null) return;
        writer.WriteStartArray(key);
        foreach (var member in members) writer.WriteStringValue(nameOf(member));
        writer.WriteEndArray();
    }

    public static void WriteOne(Utf8JsonWriter writer, Vector2 value) => WriteNumbers(writer, [value.X, value.Y]);

    public static void WriteOne(Utf8JsonWriter writer, Vector3 value) => WriteNumbers(writer, [value.X, value.Y, value.Z]);

    public static void WriteOne(Utf8JsonWriter writer, Vector4 value) => WriteNumbers(writer, [value.X, value.Y, value.Z, value.W]);

    /// <summary>As <c>"#rrggbb"</c> where that says all of it, else as its numbers.</summary>
    public static void WriteOne(Utf8JsonWriter writer, Color value)
    {
        var hex = value.ToHex();
        if (Color.TryParse(hex, out var said) && said == value) writer.WriteStringValue(hex);
        else WriteNumbers(writer, [value.R, value.G, value.B, value.A]);
    }

    public static void WriteOne(Utf8JsonWriter writer, AssetId value) => writer.WriteStringValue(value.IsNone ? "" : value.ToString());

    private static void WriteNumbers(Utf8JsonWriter writer, ReadOnlySpan<float> parts)
    {
        writer.WriteStartArray();
        foreach (var part in parts) writer.WriteNumberValue(part);
        writer.WriteEndArray();
    }

    public static void WriteEach<T>(Utf8JsonWriter writer, string key, IReadOnlyList<T>? values, Action<Utf8JsonWriter, T> write)
    {
        if (values is null) return;
        writer.WriteStartArray(key);
        foreach (var value in values) write(writer, value);
        writer.WriteEndArray();
    }

    public static void WriteStrings(Utf8JsonWriter writer, string key, IReadOnlyList<string>? strings)
    {
        if (strings is null) return;
        writer.WriteStartArray(key);
        foreach (var text in strings) writer.WriteStringValue(text);
        writer.WriteEndArray();
    }
}
