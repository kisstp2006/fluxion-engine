// SPDX-License-Identifier: BSD-3-Clause
using System.Text.Json;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>What an entity's object in a scene holds beside its components, under a key of its own: a tile map's
/// tiles, which a world module keeps rather than a component. Handed in by the assembly that keeps it; a scene read
/// without that assembly keeps the key as it is and writes it back.</summary>
public abstract class SceneBeside(string key)
{
    private static readonly Lock Guard = new();
    private static SceneBeside[] _all = [];

    public string Key { get; } = key;

    /// <summary>Writes the key and its value, or nothing for an entity it holds nothing of.</summary>
    public abstract void Write(SceneWriter writer, EntityId entity);

    public abstract void Read(SceneReader reader, EntityId entity, JsonElement value);

    public static void Add(SceneBeside beside)
    {
        lock (Guard) _all = [.. _all.Where(held => held.Key != beside.Key), beside];
    }

    internal static ReadOnlySpan<SceneBeside> All => Volatile.Read(ref _all);

    internal static SceneBeside? Find(string key)
    {
        foreach (var beside in All)
            if (beside.Key == key) return beside;
        return null;
    }
}
