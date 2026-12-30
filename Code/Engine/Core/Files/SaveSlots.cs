// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Core.Files;

/// <summary>Why a slot gave nothing.</summary>
public enum SaveProblem : byte
{
    None,
    /// <summary>There is no save in it.</summary>
    Empty,
    /// <summary>Its file is not what was written to it: a copy is kept beside it.</summary>
    Damaged,
    /// <summary>A newer version of the game wrote it: a copy is kept beside it.</summary>
    Newer,
}

/// <summary>A slot as a menu of saves shows it.</summary>
/// <param name="SavedAt">When it was written, in the player's own time; the start of all time for a damaged one.</param>
/// <param name="Version">The version of the save's form it was written with.</param>
public readonly record struct SaveSlot(string Name, DateTimeOffset SavedAt, int Version, SaveProblem Problem);

/// <summary>A player's saves: one object of the game's own class in each slot, a file of its own in <c>user://</c>.
/// <code>
/// public sealed class Progress { public int Level = 1; public List&lt;string&gt; Found = []; }
///
/// var saves = new SaveSlots&lt;Progress&gt;(Application.Files);
/// saves.Write("one", progress);
/// if (saves.TryRead("one", out var progress)) Load(progress.Level);
/// foreach (var slot in saves.List()) menu.Add($"{slot.Name}, {slot.SavedAt:g}");
/// </code>
/// The class's public fields and properties are what is kept. One added later has, for an older save, what a new object
/// has, and one taken out is passed over: a new version is needed only where what a field means has changed. It then has a
/// new number, and <c>upgrade</c> turns an older save into it, field by field:
/// <code>
/// new SaveSlots&lt;Progress&gt;(Application.Files, version: 2, upgrade: (version, save) =>
/// {
///     if (version &lt; 2) save["Level"] = (int)save["Level"]! + 1;   // levels counted from nought before
/// });
/// </code></summary>
/// <typeparam name="TSave">A class with a constructor of no parameters.</typeparam>
public sealed class SaveSlots<TSave> where TSave : class
{
    public const string DefaultFolder = "user://saves";
    private const string Extension = ".json";
    private const string DamagedExtension = ".damaged", NewerExtension = ".newer";
    private const string VersionField = "version", SavedAtField = "saved_at", ContentField = "save";

    private readonly GameFiles _files;
    private readonly string _folder;
    private readonly int _version;
    private readonly Action<int, JsonObject>? _upgrade;
    private readonly JsonTypeInfo<TSave> _type;

    /// <summary>Saves of any class, found out about as the game runs. A game compiled ahead of time gives its class's
    /// <see cref="JsonTypeInfo{T}"/> instead.</summary>
    [RequiresUnreferencedCode("A game compiled ahead of time gives the JsonTypeInfo of its save.")]
    [RequiresDynamicCode("A game compiled ahead of time gives the JsonTypeInfo of its save.")]
    public SaveSlots(GameFiles files, string folder = DefaultFolder, int version = 1, Action<int, JsonObject>? upgrade = null)
        : this(files, (JsonTypeInfo<TSave>)new JsonSerializerOptions { IncludeFields = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() }.GetTypeInfo(typeof(TSave)),
               folder, version, upgrade) { }

    /// <summary>The same for a game compiled ahead of time:
    /// <code>
    /// [JsonSourceGenerationOptions(IncludeFields = true)]
    /// [JsonSerializable(typeof(Progress))]
    /// internal sealed partial class SaveJson : JsonSerializerContext;
    ///
    /// var saves = new SaveSlots&lt;Progress&gt;(Application.Files, SaveJson.Default.Progress);
    /// </code></summary>
    public SaveSlots(GameFiles files, JsonTypeInfo<TSave> type, string folder = DefaultFolder, int version = 1, Action<int, JsonObject>? upgrade = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        (_files, _type, _folder, _version, _upgrade) = (files, type, folder.TrimEnd('/'), version, upgrade);
    }

    /// <summary>Writes the save into the slot, over the one in it: that is whole until this one is.</summary>
    public void Write(string slot, TSave save)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, _version);
            writer.WriteString(SavedAtField, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            writer.WritePropertyName(ContentField);
            JsonSerializer.Serialize(writer, save, _type);
            writer.WriteEndObject();
        }
        _files.WriteBytes(FileOf(slot), buffer.WrittenSpan);
    }

    public bool TryRead(string slot, [NotNullWhen(true)] out TSave? save) => TryRead(slot, out save, out _);

    /// <summary>The save in the slot; false where there is none to be had, and why. A damaged file, and one of a newer version
    /// of the game, is named in the log and copied beside itself, <c>one.damaged</c> or <c>one.newer</c>, so that it is not lost
    /// with the next save.</summary>
    public bool TryRead(string slot, [NotNullWhen(true)] out TSave? save, out SaveProblem problem)
    {
        (save, problem) = (null, SaveProblem.Empty);
        var file = FileOf(slot);
        if (!_files.TryReadBytes(file, out var bytes)) return false;
        try
        {
            var (version, _, content) = Open(bytes);
            if (version > _version)
            {
                problem = SaveProblem.Newer;
                KeepCopy(slot, NewerExtension, bytes, $"version {version} is newer than the supported version {_version}");
                return false;
            }
            if (version < _version) _upgrade?.Invoke(version, content);
            save = content.Deserialize(_type) ?? throw new FormatException("the save is empty");
            problem = SaveProblem.None;
            return true;
        }
        catch (Exception wrong) when (IsDamage(wrong))
        {
            problem = SaveProblem.Damaged;
            KeepCopy(slot, DamagedExtension, bytes, wrong.Message);
            return false;
        }
    }

    private void KeepCopy(string slot, string extension, byte[] bytes, string why)
    {
        var kept = $"{_folder}/{slot}{extension}";
        _files.WriteBytes(kept, bytes);
        Log.Warning($"{FileOf(slot)} could not be read ({why}). A copy was saved as {kept}.");
    }

    /// <summary>The slots with a save in them, the last written first: those that cannot be read too, with why.</summary>
    public IReadOnlyList<SaveSlot> List()
    {
        var slots = new List<SaveSlot>();
        foreach (var file in _files.ListFiles(_folder))
        {
            if (!file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || !_files.TryReadBytes($"{_folder}/{file}", out var bytes)) continue;
            var name = file[..^Extension.Length];
            try
            {
                var (version, savedAt, _) = Open(bytes);
                slots.Add(new SaveSlot(name, savedAt.ToLocalTime(), version, version > _version ? SaveProblem.Newer : SaveProblem.None));
            }
            catch (Exception wrong) when (IsDamage(wrong))
            {
                slots.Add(new SaveSlot(name, default, 0, SaveProblem.Damaged));
            }
        }
        slots.Sort((first, second) => second.SavedAt.CompareTo(first.SavedAt));
        return slots;
    }

    /// <summary>Whether the slot has a save in it, readable or not.</summary>
    public bool Exists(string slot) => _files.Exists(FileOf(slot));

    /// <summary>Empties the slot, for good; false where it was empty.</summary>
    public bool Delete(string slot) => _files.Delete(FileOf(slot));

    private static (int Version, DateTimeOffset SavedAt, JsonObject Content) Open(byte[] bytes)
    {
        var file = JsonNode.Parse(bytes) as JsonObject;
        if (file?[ContentField] is not JsonObject content || file[VersionField] is not { } version || file[SavedAtField] is not { } savedAt)
            throw new FormatException("it is no save");
        return ((int)version, DateTimeOffset.Parse((string)savedAt!, CultureInfo.InvariantCulture), content);
    }

    private static bool IsDamage(Exception wrong) => wrong is JsonException or FormatException or InvalidOperationException;

    private string FileOf(string slot)
    {
        if (string.IsNullOrWhiteSpace(slot) || slot.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || slot.EndsWith('.') || slot.Trim() != slot)
            throw new ArgumentException($"\"{slot}\" is no name for a slot: a file is called by it", nameof(slot));
        return $"{_folder}/{slot}{Extension}";
    }
}
