// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Input;

/// <summary>What the player changed of the game's inputs, kept apart from the actions as the game gives them: this input
/// in the place of that one, one more, one less. The changes are put on the actions again whenever a state sets its own,
/// and the application keeps them in <see cref="BindingsFile"/>. An action or an input that a later version of the game
/// adds comes as that version has it.
/// <code>
/// var player = Input.Actions.Player;
/// player.Replace(jump, jump.Bindings[0], InputBinding.OfKey(Key.J));   // J in the place of the first
/// player.Reset(jump);                                                  // as the game has it
/// player.ResetAll();                                                   // every action
/// </code>
/// <see cref="InputManager.Listen"/> waits for the input a menu is to give here. An action that the game keeps as it is
/// (<see cref="InputAction.IsFixed"/>) is not changed.</summary>
public sealed class PlayerBindings
{
    /// <summary>The version <see cref="Write"/> puts at the top of a file, and <see cref="Read"/> takes.</summary>
    public const int FileVersion = 1;
    /// <summary>Where a game keeps its player's inputs: in the player's folder, beside the settings.</summary>
    public const string BindingsFile = "user://input.json";
    private const string VersionField = "fluxion_player_input";

    /// <summary>One change: <paramref name="From"/> of the game's gives way to <paramref name="To"/>. With no
    /// <paramref name="From"/> it is one more input, and with no <paramref name="To"/> one less.</summary>
    private readonly record struct Change(InputBinding? From, InputBinding? To);

    private readonly InputActions _actions;
    private readonly Dictionary<string, List<Change>> _changes = new(StringComparer.Ordinal);

    internal PlayerBindings(InputActions actions) => _actions = actions;

    /// <summary>Whether the player changed any action.</summary>
    public bool AnyChanged => _changes.Count > 0;

    public bool IsChanged(InputAction action) => _changes.ContainsKey(action.Name);

    /// <summary>Puts <paramref name="binding"/> where <paramref name="old"/> is among the action's inputs, at its place in
    /// their order. In the place of an input of one controller's slot, it is of that slot too: which player has which
    /// controller is the game's to say. False where the action has no <paramref name="old"/>, or is not the player's to change.</summary>
    public bool Replace(InputAction action, InputBinding old, InputBinding binding)
    {
        if (action.IsFixed || !action.BindingList.Contains(old)) return false;
        binding = InSlotOf(binding, old);
        if (binding == old) return true;
        // It has that input already, so the old one only goes.
        return action.BindingList.Contains(binding) ? Remove(action, old) : Alter(action, old, binding);
    }

    /// <summary>One more input for the action; false for one it has already.</summary>
    public bool Add(InputAction action, InputBinding binding)
    {
        if (action.IsFixed || action.BindingList.Contains(binding)) return false;
        var changes = ChangesOf(action);
        // One the player took away comes back as it was.
        if (changes.RemoveAll(change => change.From == binding && change.To is null) == 0) changes.Add(new Change(null, binding));
        Changed(action, changes);
        return true;
    }

    /// <summary>One input less for the action; false where it does not have it.</summary>
    public bool Remove(InputAction action, InputBinding binding) => !action.IsFixed && action.BindingList.Contains(binding) && Alter(action, binding, null);

    private bool Alter(InputAction action, InputBinding old, InputBinding? binding)
    {
        var changes = ChangesOf(action);
        var place = changes.FindIndex(change => change.To == old);
        if (place < 0) changes.Add(new Change(old, binding));
        else if (changes[place].From is null && binding is null || changes[place].From == binding) changes.RemoveAt(place);
        else changes[place] = changes[place] with { To = binding };
        Changed(action, changes);
        return true;
    }

    /// <summary>The action's inputs as the game has them.</summary>
    public void Reset(InputAction action)
    {
        if (_changes.Remove(action.Name)) action.ApplyPlayer();
    }

    /// <summary>Every action's inputs as the game has them.</summary>
    public void ResetAll()
    {
        _changes.Clear();
        ApplyToAll();
    }

    private void ApplyToAll()
    {
        foreach (var action in _actions) action.ApplyPlayer();
    }

    private List<Change> ChangesOf(InputAction action)
    {
        if (!action.Alive) throw new ArgumentException($"\"{action.Name}\" was taken out of the actions");
        return _changes.GetValueOrDefault(action.Name) ?? [];
    }

    private void Changed(InputAction action, List<Change> changes)
    {
        if (changes.Count == 0) _changes.Remove(action.Name);
        else _changes[action.Name] = changes;
        action.ApplyPlayer();
    }

    internal void Renamed(string oldName, string newName)
    {
        if (_changes.Remove(oldName, out var changes)) _changes[newName] = changes;
    }

    /// <summary>Fills <paramref name="bindings"/> with an action's inputs: those the game <paramref name="given"/>, with
    /// the player's changes to them. A change of an input the game no longer gives still brings the player's own.</summary>
    internal void Apply(string action, List<InputBinding> given, List<InputBinding> bindings)
    {
        bindings.Clear();
        void Take(InputBinding? binding)
        {
            if (binding is { } input && !bindings.Contains(input)) bindings.Add(input);
        }
        var changes = _changes.GetValueOrDefault(action);
        foreach (var binding in given)
        {
            var place = changes?.FindIndex(change => change.From == binding) ?? -1;
            Take(place < 0 ? binding : changes![place].To);
        }
        if (changes is null) return;
        foreach (var change in changes)
            if (change.From is not { } from || !given.Contains(from)) Take(change.To);
    }

    private static InputBinding InSlotOf(InputBinding binding, InputBinding old) =>
        old.Pad >= 0 && binding.Device == InputDevice.Pad ? binding.WithPad(old.Pad) : binding;

    /// <summary>The changes as a file of their own.</summary>
    public string Write()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, FileVersion);
            writer.WriteStartObject("actions");
            foreach (var (name, changes) in _changes.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                writer.WriteStartArray(name);
                foreach (var change in changes)
                {
                    writer.WriteStartObject();
                    WriteSide(writer, "from", change.From);
                    // Which controller is the player's is worked out anew: its slot is the game's choice.
                    WriteSide(writer, "to", change is { From.Pad: >= 0, To: { } to } ? to.WithPad(InputBinding.AnyPad) : change.To);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteSide(Utf8JsonWriter writer, string side, InputBinding? binding)
    {
        if (binding is not { } input) return;
        writer.WritePropertyName(side);
        input.Write(writer);
    }

    /// <summary>Takes the changes a file <see cref="Write"/> wrote holds, in the place of those there are. What it says of
    /// an action this game has not now is kept. A change that cannot be read is passed over and named in what is
    /// returned.</summary>
    public IReadOnlyList<string> Read(string text)
    {
        using var document = JsonDocument.Parse(text, HandWrittenJson.Document);
        var root = document.RootElement;
        var version = root.TryGetProperty(VersionField, out var versionElement) ? versionElement.GetInt32() : FileVersion;
        if (version != FileVersion) throw new FormatException($"these inputs are version {version}, and this build reads version {FileVersion}");
        var problems = new List<string>();
        _changes.Clear();
        if (root.TryGetProperty("actions", out var actions))
            foreach (var action in actions.EnumerateObject())
            {
                var changes = new List<Change>();
                foreach (var element in action.Value.EnumerateArray())
                    if (TryReadChange(element, out var change, out var problem)) changes.Add(change);
                    else problems.Add($"{action.Name}: {problem}");
                if (changes.Count > 0) _changes[action.Name] = changes;
            }
        ApplyToAll();
        return problems;
    }

    private static bool TryReadChange(JsonElement element, out Change change, [NotNullWhen(false)] out string? problem)
    {
        InputBinding? Side(string side) => element.TryGetProperty(side, out var binding) ? InputBinding.Read(binding) : null;
        (change, problem) = (default, null);
        try
        {
            var (from, to) = (Side("from"), Side("to"));
            change = new Change(from, from is { } old && to is { } binding ? InSlotOf(binding, old) : to);
        }
        catch (Exception wrong) when (wrong is FormatException or KeyNotFoundException or InvalidOperationException)
        {
            problem = wrong.Message;
        }
        return problem is null;
    }

    /// <summary><see cref="Write"/> into <see cref="BindingsFile"/>, or another: what the application does as it ends, and a
    /// menu may do at once.</summary>
    public void SaveTo(GameFiles files, string path = BindingsFile) => files.WriteText(path, Write());

    /// <summary><see cref="Read"/> from <see cref="BindingsFile"/>, or another: nothing to do when there is none. A file that
    /// is no such file at all is a problem too, and the game has its own inputs.</summary>
    public IReadOnlyList<string> LoadFrom(GameFiles files, string path = BindingsFile)
    {
        if (!files.TryReadText(path, out var text)) return [];
        try
        {
            return Read(text);
        }
        catch (Exception wrong) when (wrong is JsonException or FormatException or InvalidOperationException)
        {
            ResetAll();
            return [$"{path} could not be read: {wrong.Message}"];
        }
    }
}
