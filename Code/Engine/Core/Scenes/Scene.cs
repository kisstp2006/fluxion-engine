// SPDX-License-Identifier: MIT OR Apache-2.0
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
    /// <summary>Takes each fault of the scene, which then opens with the rest of it right: a wrong value leaves its field
    /// as it was, and an instance whose scene cannot be read is an empty entity in its place. Only what is no scene at all
    /// is thrown. Null, as a game has it: a script's field with a wrong value has what it has without it, a script whose constructor throws is not
    /// there, and the log says so once; any other fault is thrown, and the world is left as it was.</summary>
    public ICollection<SceneProblem>? Problems { get; init; }
    /// <summary>Runs none of the game's code: no script is made, and no component of code that can be unloaded is put on.
    /// Their text is kept, in order, and written back; whether the game has them is not asked.</summary>
    public bool WithoutCode { get; init; }
    /// <summary>Leaves out each <see cref="SceneLayer"/> that is made when a viewpoint is near, for the world's <see cref="SceneLayers"/>
    /// to make: how a <see cref="Application.GameState"/> opens a scene. Without it, as a tool reads one, all layers are there.</summary>
    public bool LayersByDistance { get; init; }
    /// <summary>What takes in the files of a scene opened over many frames, or of a layer of it, before its entities are made: the
    /// application's <see cref="Application.GameApplication.SceneReadiers"/>, for one that is drawn.</summary>
    public IReadOnlyList<ISceneReadier> Readiers { get; init; } = [];
    /// <summary>Takes the ids an old scene gives the paths in it, and gives them to what is read later: an editor keeps one with
    /// an open scene for <see cref="Scene.Follow"/> and for the entities it adds.</summary>
    public Dictionary<string, Assets.AssetId>? AssetsByPath { get; init; }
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

/// <summary>A world written down and read back as a scene file, version 3:
/// <code>
/// {
///   "fluxion_scene": 3,
///   "entities": [
///     { "uuid": "0b8e3c1a-…", "name": "player", "Transform2D": { "x": 320, "y": 180 }, "Sprite": { "texture": "uid://2f8a1c40-…" } },
///     { "uuid": "5c2d7e9f-…", "parent": "0b8e3c1a-…", "name": "turret", "groups": ["guns"], "Transform2D": { "y": -6 },
///       "scripts": [ { "type": "Game.Turret", "Range": 120, "Target": "0b8e3c1a-…" } ] }
///   ]
/// }
/// </code>
/// An entity is an object of its components, each under its name, beside its UUID, its parent's and its name; a field
/// that holds its default is left out. An asset is written by its id alone; an old scene's <c>res://</c> paths are
/// read by the ids its <c>assets</c> gives them, or the <c>.uid</c> files beside them. An entity that is an instance
/// of another scene says which, and the components its root has. A component no assembly here knows is kept with its
/// entity as the file has it and written back, so a scene from a newer build stays whole.
/// <para>An entity's scripts are its <c>scripts</c>, in the order they were added: each its type's name and the fields
/// that do not hold what a new one holds, its <c>enabled</c> when it is switched off and its <c>pause</c> when it does
/// not pause with the world. A number, a boolean or a text is itself, an entity its UUID, an asset its id, an enum its
/// member's name, a vector or a rotation a list of its numbers, a struct an object of its fields, and an array or a
/// <c>List</c> a list of any of those. The scripts are made as the scene is read, with their fields given, and start
/// with the next frame. A script made with arguments is put on by code and not written; one of a type no assembly
/// here has is kept as the file has it, as a component is. The scripts on an instance's root are given what the scene
/// says over the ones its own scene gave it, one of a type for one of that type, in order.</para>
/// <para>An instance has what its own file gives it, and the scene says what is otherwise: at its root the changed fields of each
/// component, <c>removed</c> for components and scripts and <c>removed_groups</c> for groups it has not, and
/// <c>changes</c> for the parts inside it, each by the UUID it has in this file with its path beside it for people:
/// <code>
/// { "uuid": "…", "instance": "uid://…",
///   "changes": [
///     { "uuid": "…", "path": "Arm/Lamp", "removed": ["AudioPlayer3D"], "SpotLight3D": { "intensity": 900 } },
///     { "uuid": "…", "path": "Arm/Mug", "deleted": true } ] }
/// </code>
/// What is hung in an instance is an entity like any other, whose parent is the part. A change to a part that is gone is
/// kept.</para>
/// <para><c>"locked": true</c> beside an entity's name is for the tools: a click in their view passes it over; and <c>"icon"</c> names the
/// sign it has in their lists. A game takes no notice, and both are written back as they were.</para></summary>
public static class Scene
{
    public const int Version = 3;
    public const string Header = "fluxion_scene";
    internal const string UuidKey = "uuid";
    internal const string ParentKey = "parent";
    internal const string NameKey = "name";
    internal const string EnabledKey = "enabled";
    /// <summary>What a tool has written for itself: that a click does not take the entity in its view, and the sign it stands for in its
    /// lists. A game has no use for them.</summary>
    internal const string LockedKey = "locked", IconKey = "icon";
    internal const string GroupsKey = "groups";
    internal const string InstanceKey = "instance";
    internal const string RemovedKey = "removed";
    internal const string RemovedGroupsKey = "removed_groups";
    internal const string ChangesKey = "changes";
    internal const string PathKey = "path";
    internal const string DeletedKey = "deleted";
    internal const string ConnectionsKey = "connections";
    internal const string LayerKey = "SceneLayer";
    internal const string LayerSceneKey = "scene";
    internal const string ScriptsKey = "scripts";
    /// <summary>A legacy scene's component naming a <c>.flux</c> script asset, read through <see cref="SceneScriptSources"/>.</summary>
    internal const string LegacyScriptKey = "Script";
    internal const string ScriptTypeKey = "type";
    internal const string PauseKey = "pause";

    /// <summary>Reads a scene's JSON into <paramref name="world"/>, and gives the entities that hang from nothing in it.</summary>
    /// <remarks>The files the scene names are read first, on every core. One too large to be read in one frame is begun with
    /// <see cref="Begin"/>.</remarks>
    public static unsafe IReadOnlyList<Entity> Load(GameWorld world, ReadOnlySpan<byte> json, SceneLoadOptions? options = null, string source = "scene")
    {
        options ??= new SceneLoadOptions();
        var files = options is { Files: { } project, Resources: { } resources }
            ? new FilesOnTheirWay(new SceneFiles(json, project, resources, options.LayersByDistance), []) : null;
        fixed (byte* whole = json)
        {
            using var opening = SceneReader.Open(world, whole, json.Length, options, source, files);
            opening.Continue(Timeout.InfiniteTimeSpan);
            return opening.Roots;
        }
    }

    /// <summary>Begins to read a scene's JSON into <paramref name="world"/> over many frames: nothing is there of it, and nothing waited
    /// for, before <see cref="SceneOpening.Continue"/> is called. The world and <paramref name="json"/> are not to be changed by another
    /// thread meanwhile.</summary>
    public static SceneOpening Begin(GameWorld world, byte[] json, SceneLoadOptions? options = null, string source = "scene")
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(json);
        options ??= new SceneLoadOptions();
        var files = options.Files is { } project
            ? new FilesOnTheirWay(json, project, options.Resources, options.Readiers, isLayer: false, options.LayersByDistance) : null;
        return SceneReader.Open(world, json, options, source, files);
    }


    /// <summary>Reads the scene at <paramref name="path"/>: <c>res://</c>, <c>uid://</c> or any other of
    /// <paramref name="files"/>.</summary>
    public static IReadOnlyList<Entity> Load(GameWorld world, GameFiles files, string path, ResourceManager? resources = null, EntityId parent = default)
    {
        var bytes = files.ReadBytes(path);
        return Load(world, bytes, new SceneLoadOptions { Files = files, Resources = resources, Parent = parent }, path);
    }

    /// <summary>Has an entity of a scene opened <see cref="SceneLoadOptions.WithoutCode"/> follow a change of its text without
    /// anything being made anew: only the keys whose values differ are read, and what is no longer said goes. It keeps its
    /// place among its siblings, unless it hangs from another parent, where it comes last.</summary>
    /// <param name="before">The entity's object as it was read last; empty to read all of it again, as when what it points at
    /// was made anew.</param>
    /// <param name="index">Its place in the scene's list, which problems are said with.</param>
    /// <returns>The keys that were read or taken away; null where nothing was done because the entity has to be made anew, as
    /// when an instance no longer says a value that its own scene then gives again.</returns>
    public static IReadOnlyList<string>? Follow(GameWorld world, EntityId entity, ReadOnlySpan<byte> before, ReadOnlySpan<byte> now, SceneLoadOptions options, int index = 0)
    {
        if (!options.WithoutCode) throw new ArgumentException("only a scene opened without its code can follow its text", nameof(options));
        return SceneReader.Follow(world, entity, before, now, options, index);
    }

    /// <summary>The same for some fields of what an entity holds beside its components, as the chunks of a tile map: only those are
    /// read, however many it has.</summary>
    /// <param name="key">As <c>cells</c>.</param>
    /// <param name="given">An object with the fields that are others now or new.</param>
    /// <param name="order">All the fields there are now, in their order, where some came or went; null where none did.</param>
    /// <returns>Whether it was done; where it was not, <see cref="Follow"/> does it with the whole text.</returns>
    public static bool FollowSome(GameWorld world, EntityId entity, string key, ReadOnlySpan<byte> given, IReadOnlyList<string>? order, SceneLoadOptions options)
    {
        if (!options.WithoutCode) throw new ArgumentException("only a scene opened without its code can follow its text", nameof(options));
        return SceneReader.FollowSome(world, entity, key, given, order, options);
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
    private readonly Dictionary<EntityId, List<string>> _unknownScripts = [];
    private readonly Dictionary<EntityId, string> _instanceRoots = [];
    private readonly Dictionary<EntityId, InstancePart> _insideInstances = [];
    private readonly Dictionary<EntityId, List<string>> _lostChanges = [];
    private readonly Dictionary<(EntityId Instance, string Key), string> _asRead = [];
    private readonly Dictionary<EntityId, Fluxion.Id.Uuid> _lostParents = [];
    private readonly HashSet<string> _said = [];
    private readonly List<string> _oldConnections = [];
    private readonly HashSet<string> _saidOld = [];

    /// <summary>The keys of an instance that say what differs from its file.</summary>
    internal static readonly string[] InstanceKeys = [Scene.RemovedKey, Scene.RemovedGroupsKey, Scene.ChangesKey];

    protected override void Initialize() { }

    /// <summary>Whether a fault of a scene was not said in this world yet.</summary>
    internal bool IsNews(string fault) => _said.Add(fault);

    /// <summary>Whether a scene was read into the world without the game's code, and so what is kept of it is text.</summary>
    internal bool WithoutCode { get; set; }

    /// <summary>Every part of an instance, with the outermost instance it is in and its steps from there.</summary>
    internal IEnumerable<KeyValuePair<EntityId, InstancePart>> Parts => _insideInstances;

    /// <summary>Keeps a component's text; <paramref name="over"/> what the entity has under that key, as an instance's
    /// is given over what its own scene has.</summary>
    internal void Keep(EntityId entity, string key, string json, bool over = false)
    {
        if (!_unknown.TryGetValue(entity, out var kept)) _unknown[entity] = kept = [];
        var at = kept.FindIndex(held => held.Key == key);
        if (at >= 0 && over) json = SceneText.Over(kept[at].Value, json);
        if (at >= 0) kept[at] = new(key, json);
        else kept.Add(new(key, json));
    }

    /// <summary>Forgets a component's text: an instance is without what its own scene gave it.</summary>
    internal void Drop(EntityId entity, string key)
    {
        if (_unknown.TryGetValue(entity, out var kept)) kept.RemoveAll(held => held.Key == key);
    }

    internal void DropScripts(EntityId entity) => _unknownScripts.Remove(entity);

    /// <summary>Keeps a script's text. An instance's is given over the first of its type its own scene has that is not
    /// among <paramref name="given"/>, the places of those already given.</summary>
    internal void KeepScript(EntityId entity, string json, HashSet<int>? given = null)
    {
        if (!_unknownScripts.TryGetValue(entity, out var kept)) _unknownScripts[entity] = kept = [];
        if (given is not null)
            for (var at = 0; at < kept.Count; at++)
                if (!given.Contains(at) && SceneText.TypeOf(kept[at]) is { } type && type == SceneText.TypeOf(json))
                {
                    kept[at] = SceneText.Over(kept[at], json);
                    given.Add(at);
                    return;
                }
        given?.Add(kept.Count);
        kept.Add(json);
    }

    /// <summary>An entity's scripts of types no assembly here has, each as its JSON.</summary>
    public IReadOnlyList<string> UnknownScriptsOf(EntityId entity) =>
        _unknownScripts.TryGetValue(entity, out var kept) && World.Entities.IsAlive(entity) ? kept : [];

    /// <summary>The keys of an entity's that no assembly here knew, with their JSON.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> UnknownOf(EntityId entity) =>
        _unknown.TryGetValue(entity, out var kept) && World.Entities.IsAlive(entity) ? kept : [];

    /// <summary>Says that <paramref name="root"/> is an instance of the file at <paramref name="path"/>, which made
    /// <paramref name="parts"/>: they come from that file, and are not written again.</summary>
    internal void MarkInstance(EntityId root, string path, List<InstancePart> parts)
    {
        _instanceRoots[root] = path;
        // An instance inside another is marked first, so that its parts end as the outer one's.
        foreach (var (entity, steps) in parts)
            if (entity != root) _insideInstances[entity] = new(root, steps);
    }

    /// <summary>Marks what a layer's own scene file made below <paramref name="layer"/>: it is of that file, and not written with the scene
    /// that has the layer.</summary>
    internal void MarkLayer(EntityId layer, List<EntityId> made)
    {
        foreach (var entity in made) _insideInstances[entity] = new(layer, null);
    }

    /// <summary>Marks parts that a layer in the instance <paramref name="root"/> brought, their steps counted from that root: they are
    /// parts of the outermost instance around it.</summary>
    internal void MarkLate(EntityId root, List<InstancePart> parts)
    {
        var isInside = TryPlaceOf(root, out var place);
        foreach (var (entity, steps) in parts)
            _insideInstances[entity] = isInside ? new(place.Entity, place.Steps?.Then(steps) ?? steps) : new(root, steps);
    }

    /// <summary>Forgets everything kept of an entity that stays.</summary>
    internal void Forget(EntityId entity)
    {
        _unknown.Remove(entity);
        _unknownScripts.Remove(entity);
        _lostChanges.Remove(entity);
        foreach (var key in InstanceKeys) _asRead.Remove((entity, key));
    }

    /// <summary>Forgets what was kept of a script.</summary>
    internal void DropScript(EntityId entity, string json)
    {
        if (_unknownScripts.TryGetValue(entity, out var kept)) kept.Remove(json);
    }

    /// <summary>Keeps a change to a part of the instance <paramref name="root"/> that the instance no longer has.</summary>
    internal void KeepChange(EntityId root, string json)
    {
        if (!_lostChanges.TryGetValue(root, out var kept)) _lostChanges[root] = kept = [];
        kept.Add(json);
    }

    /// <summary>Forgets such a change: its part has come.</summary>
    internal void DropChange(EntityId root, string json)
    {
        if (_lostChanges.TryGetValue(root, out var kept)) kept.Remove(json);
    }

    /// <summary>The changes a scene makes in an instance to parts the instance no longer has, each as its JSON.</summary>
    public IReadOnlyList<string> LostChangesOf(EntityId root) =>
        _lostChanges.TryGetValue(root, out var kept) && World.Entities.IsAlive(root) ? kept : [];

    /// <summary>Keeps what a scene says an instance is without or has otherwise, as it is written, for a time when the instance's
    /// file cannot be read and nothing can be compared with it.</summary>
    internal void KeepAsRead(EntityId instance, string key, string json) => _asRead[(instance, key)] = json;

    internal string? AsRead(EntityId instance, string key) => _asRead.GetValueOrDefault((instance, key));

    /// <summary>What an older scene listed beside its entities, each as its JSON.</summary>
    internal IReadOnlyList<string> OldConnections => _oldConnections;

    internal void KeepOldConnection(string json)
    {
        if (!_oldConnections.Contains(json)) _oldConnections.Add(json);
    }

    /// <summary>Whether nothing was said yet of what is old in the scene from <paramref name="source"/>.</summary>
    internal bool IsNewToSay(string source) => _saidOld.Add(source);

    /// <summary>Keeps what an entity hung from that is not there, such as a part of an instance whose file is missing.</summary>
    internal void KeepParent(EntityId entity, Fluxion.Id.Uuid parent) => _lostParents[entity] = parent;

    /// <summary>What an entity that hangs from nothing hung from in its scene; nil for nothing.</summary>
    internal Fluxion.Id.Uuid LostParentOf(EntityId entity) => _lostParents.GetValueOrDefault(entity);

    /// <summary>The scene an entity is an instance of, or null.</summary>
    public string? InstanceOf(EntityId entity) =>
        _instanceRoots.TryGetValue(entity, out var path) && World.Entities.IsAlive(entity) ? path : null;

    internal bool IsInsideInstance(EntityId entity) => _insideInstances.ContainsKey(entity);

    /// <summary>The outermost instance an entity is a part of, and its steps from there.</summary>
    internal bool TryPlaceOf(EntityId entity, out InstancePart place) => _insideInstances.TryGetValue(entity, out place);

    /// <summary>The root of the outermost instance <paramref name="part"/> comes from; none for what no instance made.</summary>
    public EntityId InstanceAround(EntityId part) => TryPlaceOf(part, out var place) ? place.Entity : default;

    /// <summary>The UUID <paramref name="part"/> of an instance has in another instance of the same file, whose UUID is
    /// <paramref name="instance"/>: what a copy's changes name it by. Null for what no instance made.</summary>
    public Fluxion.Id.Uuid? UuidInCopy(EntityId part, Fluxion.Id.Uuid instance) => TryPlaceOf(part, out var place) ? place.Steps?.From(instance) : null;

    /// <summary>The UUID <paramref name="part"/> has in the file that <paramref name="instance"/> is made from, as that file sees it when it is
    /// opened by itself: how a change is taken over from an instance into its file. The instance may be one inside another. Null for the
    /// instance itself, for what is not in it and for the parts of a model, whose file has no UUIDs.</summary>
    public Fluxion.Id.Uuid? UuidInFileOf(EntityId instance, EntityId part)
    {
        if (!TryPlaceOf(part, out var place) || place.Steps is not { } steps) return null;
        if (place.Entity == instance) return steps.InFileOf(null);
        return TryPlaceOf(instance, out var outer) && outer.Entity == place.Entity && outer.Steps is { } toInstance ? steps.InFileOf(toInstance) : null;
    }

    /// <summary>The roots of the instances that are no part of another.</summary>
    internal IEnumerable<(EntityId Root, string Path)> Instances =>
        _instanceRoots.Where(held => World.Entities.IsAlive(held.Key) && !IsInsideInstance(held.Key)).Select(static held => (held.Key, held.Value));

    /// <summary>Forgets what it kept for entities no longer alive.</summary>
    internal void Prune()
    {
        var entities = World.Entities;
        foreach (var dead in _unknown.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _unknown.Remove(dead);
        foreach (var dead in _unknownScripts.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _unknownScripts.Remove(dead);
        foreach (var dead in _instanceRoots.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _instanceRoots.Remove(dead);
        foreach (var dead in _insideInstances.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _insideInstances.Remove(dead);
        foreach (var dead in _lostChanges.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _lostChanges.Remove(dead);
        foreach (var dead in _asRead.Keys.Where(held => !entities.IsAlive(held.Instance)).ToList()) _asRead.Remove(dead);
        foreach (var dead in _lostParents.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _lostParents.Remove(dead);
    }
}
