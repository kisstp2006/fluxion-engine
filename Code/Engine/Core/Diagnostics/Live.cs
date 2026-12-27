// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Diagnostics;

/// <summary>What a plugin tells its own panel in the editor while the game is played from there, and what it is told back. An exported game,
/// and one nobody looks into, says and hears nothing: ask <see cref="IsWatched"/> before working something out only to tell it.
/// <code>
/// Live.On("my-studio.waves", message => _strength = message.GetProperty("strength").GetSingle());
/// …
/// if (Live.IsWatched) Live.Send("my-studio.waves", json => json.WriteNumber("height", _height));
/// </code>
/// A name has a dot in it, by which it is told from the editor's own. What is heard comes on the game's thread, between two frames.</summary>
public static class Live
{
    private static readonly Dictionary<string, Action<JsonElement>> Handlers = new(StringComparer.Ordinal);
    private static readonly Lock Naming = new();
    private static volatile Action<string, Action<Utf8JsonWriter>?>? _send;

    /// <summary>An editor hears what is said.</summary>
    public static bool IsWatched => _send is not null;

    /// <summary>Has messages of a name be given to <paramref name="hear"/>, in place of what took them before.</summary>
    public static void On(string name, Action<JsonElement> hear)
    {
        ArgumentNullException.ThrowIfNull(hear);
        lock (Naming) Handlers[Named(name)] = hear;
    }

    /// <summary>Messages of the name are passed over again.</summary>
    public static void Off(string name)
    {
        lock (Naming) Handlers.Remove(name);
    }

    /// <summary>Says something to the editor, from any thread, without waiting for it; nothing where none hears.</summary>
    /// <param name="members">Writes the members of the message, which is an object already.</param>
    public static void Send(string name, Action<Utf8JsonWriter>? members = null) => _send?.Invoke(Named(name), members);

    /// <summary>Gives a message to who takes it. For the link that brings them.</summary>
    /// <returns>False where nobody does.</returns>
    public static bool Tell(string name, JsonElement message)
    {
        Action<JsonElement>? hear;
        lock (Naming) Handlers.TryGetValue(name, out hear);
        if (hear is null) return false;
        try
        {
            hear(message);
        }
        catch (Exception fault)
        {
            // One plugin's own: the game and the others go on.
            Log.Error($"What takes \"{name}\" from the editor failed: {fault}");
        }
        return true;
    }

    /// <summary>Has what is said go somewhere, or with null nowhere again. For the link that takes it there.</summary>
    public static void SendBy(Action<string, Action<Utf8JsonWriter>?>? send) => _send = send;

    private static string Named(string name) =>
        name.Contains('.') ? name : throw new ArgumentException($"\"{name}\" has no dot: a name begins with that of the plugin, as in \"my-studio.waves\"", nameof(name));
}
