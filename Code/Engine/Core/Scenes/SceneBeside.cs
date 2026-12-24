// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>What an entity's object in a scene holds beside its components, under a key of its own: a tile map's
/// tiles, which a world module keeps rather than a component. Handed in by the assembly that keeps it; a scene read
/// without that assembly keeps the key as it is and writes it back.</summary>
public abstract class SceneBeside(string key)
{
    private static readonly Lock Guard = new();
    private static SceneBeside[] _all = [new ConnectionsInScenes()];

    public string Key { get; } = key;

    /// <summary>Writes the key and its value, or nothing for an entity it holds nothing of.</summary>
    public abstract void Write(SceneWriter writer, EntityId entity);

    /// <summary>Reads the key's value, from the token <paramref name="json"/> is at to the one it ends at.</summary>
    public abstract void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json);

    /// <summary>Lets go of all it holds of the entity: an instance is without what its own scene gave it, or a layer goes.</summary>
    public abstract void TakeOff(GameWorld world, EntityId entity);

    /// <summary>Reads only some of the value's fields, as after a brush changed a few chunks of a large tile map; the others stay as
    /// they are.</summary>
    /// <param name="order">All the fields the value has now, in their order, where some came or went; null where none did.</param>
    /// <returns>Whether it is done; false for one that can only be read whole.</returns>
    public virtual bool ReadSome(SceneReader reader, EntityId entity, ref Utf8JsonReader json, IReadOnlyList<string>? order) => false;

    public static void Add(SceneBeside beside)
    {
        lock (Guard) _all = [.. _all.Where(held => held.Key != beside.Key), beside];
    }

    internal static ReadOnlySpan<SceneBeside> All => Volatile.Read(ref _all);

    internal static SceneBeside? Find(ReadOnlySpan<char> key)
    {
        foreach (var beside in All)
            if (key.SequenceEqual(beside.Key)) return beside;
        return null;
    }
}
