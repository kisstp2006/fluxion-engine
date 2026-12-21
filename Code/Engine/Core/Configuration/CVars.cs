// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Configuration;

/// <summary>Every setting there is, by name, whatever case it is asked in; and the settings file that keeps those
/// marked <see cref="CVarFlags.Save"/>. A value the file has for a setting not made yet (one of a module loaded
/// later) is kept, given to it when it is made, and saved back.</summary>
public static class CVars
{
    /// <summary>The version <see cref="Save"/> writes and <see cref="Load"/> takes.</summary>
    public const int FileVersion = 1;
    /// <summary>Where a game keeps its player's settings: in the player's folder, as the Zig engine kept them.</summary>
    public const string SettingsFile = "user://settings.json";
    private const string VersionField = "fluxion_cvars";
    private const string ValuesField = "values";

    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, CVar> ByName = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SortedDictionary<string, string> Waiting = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every setting, in no order.</summary>
    public static IReadOnlyCollection<CVar> All
    {
        get
        {
            lock (Guard) return [.. ByName.Values];
        }
    }

    public static CVar? Find(string name)
    {
        lock (Guard) return ByName.GetValueOrDefault(name);
    }

    internal static void Register(CVar cvar)
    {
        string? waiting;
        lock (Guard)
        {
            if (!ByName.TryAdd(cvar.Name, cvar)) throw new InvalidOperationException($"a setting is called \"{cvar.Name}\" already");
            Waiting.Remove(cvar.Name, out waiting);
        }
        if (waiting != null) cvar.TrySetText(waiting, out _);
    }

    /// <summary>Takes out a setting of code a reload replaces: what it was set to stays for the newer code's setting of
    /// its name, whatever its flags.</summary>
    internal static void Replaced(CVar cvar)
    {
        lock (Guard)
        {
            if (!ByName.TryGetValue(cvar.Name, out var held) || held != cvar) return;
            ByName.Remove(cvar.Name);
            if (!cvar.IsDefault) Waiting[cvar.Name] = cvar.ValueText;
        }
    }

    /// <summary>Each setting's handlers, made the newer code's.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal static void SwapCode(Scripting.CodeReload reload)
    {
        foreach (var cvar in All) cvar.SwapCode(reload);
    }

    /// <summary>Takes a setting out, for a module that goes; true when it was there.</summary>
    public static bool Unregister(CVar cvar)
    {
        lock (Guard)
        {
            if (!ByName.TryGetValue(cvar.Name, out var held) || held != cvar) return false;
            ByName.Remove(cvar.Name);
            // What it was set to stays for the next one of its name, as the file's values do.
            if ((cvar.Flags & CVarFlags.Save) != 0 && !cvar.IsDefault) Waiting[cvar.Name] = cvar.ValueText;
            return true;
        }
    }

    /// <summary>The settings marked <see cref="CVarFlags.Save"/> that are not as they would be, and what a file had
    /// for settings not made, as <c>{ "fluxion_cvars": 1, "values": { "name": "value" } }</c>, sorted by name.</summary>
    public static string Save()
    {
        var values = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        lock (Guard)
        {
            foreach (var (name, value) in Waiting) values[name] = value;
            foreach (var cvar in ByName.Values)
                if ((cvar.Flags & CVarFlags.Save) != 0 && !cvar.IsDefault) values[cvar.Name] = cvar.ValueText;
        }
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, FileVersion);
            writer.WriteStartObject(ValuesField);
            foreach (var (name, value) in values) writer.WriteString(name, value);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Sets every setting a file <see cref="Save"/> wrote has a value for, and keeps the values of those not
    /// made yet. A value that is not one of its setting's is passed over and named in what is returned.</summary>
    public static IReadOnlyList<string> Load(string text)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using var document = JsonDocument.Parse(text, options);
        var root = document.RootElement;
        var version = root.TryGetProperty(VersionField, out var versionElement) ? versionElement.GetInt32() : FileVersion;
        if (version != FileVersion) throw new FormatException($"these settings are version {version}, and this build reads version {FileVersion}");
        var problems = new List<string>();
        if (!root.TryGetProperty(ValuesField, out var values)) return problems;
        foreach (var entry in values.EnumerateObject())
        {
            var value = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() ?? "" : entry.Value.GetRawText();
            CVar? cvar;
            lock (Guard)
            {
                // Asked and kept under one lock, so a setting made meanwhile cannot miss its value.
                if (!ByName.TryGetValue(entry.Name, out cvar)) Waiting[entry.Name] = value;
            }
            if (cvar != null && !cvar.TrySetText(value, out var problem)) problems.Add(problem);
        }
        return problems;
    }

    /// <summary><see cref="Save"/> into <paramref name="path"/>, the player's settings file unless another is given.</summary>
    public static void SaveTo(GameFiles files, string path = SettingsFile) => files.WriteText(path, Save());

    /// <summary><see cref="Load"/> from <paramref name="path"/>: nothing to do when there is no such file yet.</summary>
    public static IReadOnlyList<string> LoadFrom(GameFiles files, string path = SettingsFile) =>
        files.TryReadText(path, out var text) ? Load(text) : [];
}
