// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Fluxion.Core.Application;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Files;

/// <summary>
/// The few numbers, texts and yes or no that a game keeps by their names from one run to the next, as its best score:
/// <see cref="GameApplication.Saved"/>. They are written to the player's folder a moment after they change, and as the game ends. A game
/// with more to keep, or with several saves, has <see cref="SaveSlots{TSave}"/>.
/// <code>
/// if (coins > Application.Saved.Number("best")) Application.Saved.SetNumber("best", coins);
/// </code></summary>
[GraphNode("", "Saving", Icon = "floppy")]
public sealed class SavedValues : IScriptCurrent<SavedValues>
{
    private const string Folder = "user://values", Slot = "saved";
    /// <summary>How long a change waits for others, so that a value set each frame is not a file written each frame.</summary>
    private const long MillisecondsUntilWritten = 1000;

    /// <summary>One of the three; a text is null where it is none.</summary>
    private readonly record struct Value(double Number, bool IsYes, string? Text, JsonValueKind Kind)
    {
        public JsonNode Json => Kind switch
        {
            JsonValueKind.Number => JsonValue.Create(Number),
            JsonValueKind.String => JsonValue.Create(Text!),
            _ => JsonValue.Create(IsYes),
        };
    }

    private readonly SaveSlots<JsonObject> _slots;
    private readonly Dictionary<string, Value> _values = new(StringComparer.Ordinal);
    private long? _changedAt;

    internal SavedValues(GameFiles files)
    {
        _slots = new SaveSlots<JsonObject>(files, SavedJson.Default.JsonObject, Folder);
        if (!_slots.TryRead(Slot, out var saved)) return;
        foreach (var (name, value) in saved)
            if (value is JsonValue one)
                _values[name] = one.GetValueKind() switch
                {
                    JsonValueKind.Number => new Value((double)one, false, null, JsonValueKind.Number),
                    JsonValueKind.String => new Value(0, false, (string)one!, JsonValueKind.String),
                    var kind => new Value(0, kind == JsonValueKind.True, null, JsonValueKind.True),
                };
    }

    static SavedValues IScriptCurrent<SavedValues>.Current => ApiCall.Current<GameState>().Application.Saved;

    [ScriptApi, GraphNode("Save a number", Words = "keep store remember score best", IsCommon = true)]
    public void SetNumber(ReadOnlySpan<char> name, float value) => Set(name, new Value(value, false, null, JsonValueKind.Number));

    /// <summary>The number saved by that name, or what is given for none.</summary>
    [ScriptApi, Pure, GraphNode("Saved number", Words = "load read remember score best")]
    public float Number(ReadOnlySpan<char> name, [GraphNode("If there is none")] float otherwise = 0) =>
        TryGet(name, JsonValueKind.Number, out var value) ? (float)value.Number : otherwise;

    [ScriptApi, GraphNode("Save a text", Words = "keep store remember name")]
    public void SetText(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (!TryGet(name, JsonValueKind.String, out var held) || !value.SequenceEqual(held.Text)) Set(name, new Value(0, false, value.ToString(), JsonValueKind.String));
    }

    /// <summary>The text saved by that name; an empty one for none.</summary>
    [ScriptApi, Pure, GraphNode("Saved text", Words = "load read remember name")]
    public string Text(ReadOnlySpan<char> name) => TryGet(name, JsonValueKind.String, out var value) ? value.Text! : "";

    [ScriptApi, GraphNode("Save a yes or no", Words = "keep store remember flag bool switch")]
    public void SetYes(ReadOnlySpan<char> name, bool value) => Set(name, new Value(0, value, null, JsonValueKind.True));

    /// <summary>Whether yes was saved by that name; no for nothing saved.</summary>
    [ScriptApi, Pure, GraphNode("Saved yes or no", Words = "load read remember flag bool switch")]
    public bool IsYes(ReadOnlySpan<char> name) => TryGet(name, JsonValueKind.True, out var value) && value.IsYes;

    /// <summary>Forgets what was saved by that name, whatever it was.</summary>
    [ScriptApi, GraphNode("Forget what was saved", Icon = "trash", Words = "delete remove clear reset")]
    public void Forget(ReadOnlySpan<char> name)
    {
        if (Lookup.Remove(name)) Changed();
    }

    private Dictionary<string, Value>.AlternateLookup<ReadOnlySpan<char>> Lookup => _values.GetAlternateLookup<ReadOnlySpan<char>>();

    private bool TryGet(ReadOnlySpan<char> name, JsonValueKind kind, out Value value) => Lookup.TryGetValue(name, out value) && value.Kind == kind;

    private void Set(ReadOnlySpan<char> name, in Value value)
    {
        if (Lookup.TryGetValue(name, out var held) && held == value) return;
        var lookup = Lookup;
        lookup[name] = value;
        Changed();
    }

    private void Changed() => _changedAt ??= Environment.TickCount64;

    /// <summary>Writes what changed, if it has waited long enough, or at once with <paramref name="now"/>.</summary>
    internal void Write(bool now)
    {
        if (_changedAt is not { } since || !now && Environment.TickCount64 - since < MillisecondsUntilWritten) return;
        _changedAt = null;
        _slots.Write(Slot, new JsonObject(_values.Select(static pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value.Json))));
    }
}

/// <summary>What writes them in a game compiled ahead of time too.</summary>
[JsonSerializable(typeof(JsonObject), GenerationMode = JsonSourceGenerationMode.Metadata)]
internal sealed partial class SavedJson : JsonSerializerContext;
