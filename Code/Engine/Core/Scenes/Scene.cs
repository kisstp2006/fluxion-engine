// SPDX-License-Identifier: BSD-3-Clause
using System.Buffers;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>How a scene is read.</summary>
public sealed class SceneLoadOptions
{
    /// <summary>What the scene's roots hang from; none for the top of the tree.</summary>
    public EntityId Parent { get; init; }
    /// <summary>Read as an instance: its one root is given this UUID, and every other entity one made of it and the one
    /// the file gives it, the same each time for this instance.</summary>
    public Uuid? Instance { get; init; }
    /// <summary>Where the scenes it is made of are read from, and an old scene's paths found by their ids.</summary>
    public GameFiles? Files { get; init; }
    /// <summary>What loads the resources its components hold.</summary>
    public ResourceManager? Resources { get; init; }
}

/// <summary>How a scene is written.</summary>
public sealed class SceneSaveOptions
{
    /// <summary>Only this entity and what hangs from it, with no parent written for it: a branch saved as a scene of its
    /// own, to make instances of. None writes the whole world.</summary>
    public EntityId Root { get; init; }
    /// <summary>Spaces per level; 0 writes it on one line.</summary>
    public int Indent { get; init; } = 2;
    /// <summary>What tells the asset of each resource its components hold.</summary>
    public ResourceManager? Resources { get; init; }
}

/// <summary>A world written down and read back as the Zig engine's scene files, version 3:
/// <code>
/// {
///   "fluxion_scene": 3,
///   "entities": [
///     { "uuid": "0b8e3c1a-…", "name": "player", "Transform2D": { "x": 320, "y": 180 }, "Sprite": { "texture": "uid://2f8a1c40-…" } },
///     { "uuid": "5c2d7e9f-…", "parent": "0b8e3c1a-…", "name": "turret", "groups": ["guns"], "Transform2D": { "y": -6 } }
///   ]
/// }
/// </code>
/// An entity is an object of its components, each under its name, beside its UUID, its parent's and its name; a field
/// that holds its default is left out. An asset is written by its id alone; an old scene's <c>res://</c> paths are
/// read by the ids its <c>assets</c> gives them, or the <c>.uid</c> files beside them. An entity that is an instance
/// of another scene says which, and the components its root has. A component no assembly here knows is kept with its
/// entity as the file has it and written back, so a scene from a newer build stays whole.</summary>
public static class Scene
{
    public const int Version = 3;
    public const string Header = "fluxion_scene";
    internal const string UuidKey = "uuid";
    internal const string ParentKey = "parent";
    internal const string NameKey = "name";
    internal const string EnabledKey = "enabled";
    internal const string GroupsKey = "groups";
    internal const string InstanceKey = "instance";
    internal const string RemovedKey = "removed";

    /// <summary>Reads a scene's JSON into <paramref name="world"/>, and gives the entities that hang from nothing in it.</summary>
    public static IReadOnlyList<Entity> Load(GameWorld world, ReadOnlySpan<byte> json, SceneLoadOptions? options = null, string source = "scene")
    {
        var roots = SceneReader.Read(world, json, options ?? new SceneLoadOptions(), source);
        var entities = new Entity[roots.Count];
        for (var at = 0; at < entities.Length; at++) entities[at] = world.EntityOf(roots[at]);
        return entities;
    }

    /// <summary>Reads the scene at <paramref name="path"/>: <c>res://</c>, <c>uid://</c> or any other of
    /// <paramref name="files"/>.</summary>
    public static IReadOnlyList<Entity> Load(GameWorld world, GameFiles files, string path, ResourceManager? resources = null, EntityId parent = default)
    {
        var bytes = files.ReadBytes(path);
        return Load(world, bytes, new SceneLoadOptions { Files = files, Resources = resources, Parent = parent }, path);
    }

    /// <summary>The world, or a branch of it, as a scene's JSON.</summary>
    public static byte[] Save(GameWorld world, SceneSaveOptions? options = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        new SceneWriter(world, buffer, options ?? new SceneSaveOptions()).WriteWhole();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the world, or a branch, to <paramref name="path"/>.</summary>
    public static void Save(GameWorld world, GameFiles files, string path, SceneSaveOptions? options = null) =>
        files.WriteBytes(path, Save(world, options));
}

/// <summary>What a world keeps for its scenes beside the entities: the components and keys no assembly knew, and which
/// entities are instances of which scenes.</summary>
public sealed class SceneKept : WorldModule
{
    private readonly Dictionary<EntityId, List<KeyValuePair<string, string>>> _unknown = [];
    private readonly Dictionary<EntityId, string> _instanceRoots = [];
    private readonly HashSet<EntityId> _insideInstances = [];

    protected override void Initialize() { }

    internal void Keep(EntityId entity, string key, string json)
    {
        if (!_unknown.TryGetValue(entity, out var kept)) _unknown[entity] = kept = [];
        kept.RemoveAll(held => held.Key == key);
        kept.Add(new(key, json));
    }

    /// <summary>The keys of an entity's that no assembly here knew, with their JSON.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> UnknownOf(EntityId entity) =>
        _unknown.TryGetValue(entity, out var kept) && World.Entities.IsAlive(entity) ? kept : [];

    internal void MarkInstance(EntityId root, string path, List<EntityId> spawned)
    {
        _instanceRoots[root] = path;
        // Everything the instance's scene made but its root comes from that scene, and is not written again.
        for (var at = spawned.Count - 1; at >= 0 && spawned[at] != root; at--)
            if (World.Tree.IsDescendantOf(spawned[at], root)) _insideInstances.Add(spawned[at]);
    }

    /// <summary>The scene an entity is an instance of, or null.</summary>
    public string? InstanceOf(EntityId entity) =>
        _instanceRoots.TryGetValue(entity, out var path) && World.Entities.IsAlive(entity) ? path : null;

    internal bool IsInsideInstance(EntityId entity) => _insideInstances.Contains(entity);

    /// <summary>Forgets what it kept for entities no longer alive.</summary>
    internal void Prune()
    {
        var entities = World.Entities;
        foreach (var dead in _unknown.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _unknown.Remove(dead);
        foreach (var dead in _instanceRoots.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _instanceRoots.Remove(dead);
        _insideInstances.RemoveWhere(entity => !entities.IsAlive(entity));
    }
}
