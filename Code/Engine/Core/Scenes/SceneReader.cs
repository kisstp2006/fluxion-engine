// SPDX-License-Identifier: BSD-3-Clause
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>A scene that is wrong: what is wrong, and where, such as <c>/entities/3/Sprite/width</c>.</summary>
public sealed class SceneException(string message) : FormatException(message);

/// <summary>Reads one scene into a world: what the generated code of each component reads its fields with. Reading
/// mints new entities, gives each the UUID the file has for it (or a new one when the world has that one already, as
/// when a scene is read twice), and points each reference at the right one: in the scene first, then in the world.
/// What is wrong is a <see cref="SceneException"/> that says where, and leaves the world as it was.</summary>
public sealed class SceneReader
{
    private const string EntitiesKey = "entities";
    private const string AssetsKey = "assets";
    private const string UidKey = "uid";
    private const string FileKey = "file";
    private const int MostNesting = 32;

    private readonly SceneLoadOptions _options;
    private readonly string _source;
    private readonly List<EntityId> _spawned;
    private readonly HashSet<string> _within;
    private readonly Dictionary<string, AssetId> _assetsByPath = new(StringComparer.Ordinal);
    private readonly Dictionary<Uuid, EntityId> _byFileUuid = [];
    private int _entityIndex = -1;
    private string _component = "";

    private SceneReader(GameWorld world, SceneLoadOptions options, string source, List<EntityId> spawned, HashSet<string> within)
    {
        World = world;
        _options = options;
        _source = source;
        _spawned = spawned;
        _within = within;
    }

    public GameWorld World { get; }

    internal static List<EntityId> Read(GameWorld world, ReadOnlySpan<byte> json, SceneLoadOptions options, string source)
    {
        var spawned = new List<EntityId>();
        try
        {
            return new SceneReader(world, options, source, spawned, [source]).ReadWhole(json, options.Parent, options.Instance);
        }
        catch
        {
            for (var at = spawned.Count - 1; at >= 0; at--)
                if (world.Entities.IsAlive(spawned[at])) world.Tree.Destroy(spawned[at]);
            throw;
        }
    }

    private List<EntityId> ReadWhole(ReadOnlySpan<byte> json, EntityId parent, Uuid? instance)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException wrong)
        {
            throw new SceneException($"{_source}: {wrong.Message}");
        }
        using (document) return ReadDocument(document.RootElement, parent, instance);
    }

    private List<EntityId> ReadDocument(JsonElement root, EntityId parent, Uuid? instance)
    {
        if (root.ValueKind != JsonValueKind.Object) throw Wrong("", "a scene, which is an object");
        if (!root.TryGetProperty(Scene.Header, out var version) || version.ValueKind != JsonValueKind.Number)
            throw Wrong("", $"a scene, which says \"{Scene.Header}\": {Scene.Version}");
        if (!version.TryGetInt32(out var given) || given != Scene.Version)
            throw new SceneException($"{_source} is a scene of version {version.GetRawText()}, and this reads version {Scene.Version}");
        if (root.TryGetProperty(AssetsKey, out var assets) && assets.ValueKind == JsonValueKind.Object)
            foreach (var asset in assets.EnumerateObject())
                if (asset.Value.ValueKind == JsonValueKind.Object && asset.Value.TryGetProperty(UidKey, out var uid)
                    && uid.ValueKind == JsonValueKind.String && AssetId.TryParse(uid.GetString(), out var id))
                    _assetsByPath[asset.Name] = id;
        if (!root.TryGetProperty(EntitiesKey, out var entities)) return [];
        if (entities.ValueKind != JsonValueKind.Array) throw Wrong("", "the entities, which are a list");

        var count = entities.GetArrayLength();
        var items = new JsonElement[count];
        var fileUuids = new Uuid[count];
        var places = new EntityId[count];
        var instances = new bool[count];
        var index = 0;
        foreach (var item in entities.EnumerateArray())
        {
            _entityIndex = index;
            if (item.ValueKind != JsonValueKind.Object) throw Wrong("", "an entity, which is an object");
            items[index] = item;
            if (item.TryGetProperty(Scene.UuidKey, out var uuid)) fileUuids[index] = UuidOf(uuid, Scene.UuidKey);
            index++;
        }
        var inFile = new HashSet<Uuid>(fileUuids.Where(uuid => !uuid.IsNil));
        var roots = new List<int>();
        for (index = 0; index < count; index++)
            if (!items[index].TryGetProperty(Scene.ParentKey, out var parentUuid) || parentUuid.ValueKind != JsonValueKind.String
                || !Uuid.TryParse(parentUuid.GetString(), out var named) || !inFile.Contains(named))
                roots.Add(index);
        if (instance is not null && roots.Count != 1)
            throw new SceneException($"{_source}: a scene made as an instance has one root, which the rest of it hangs from, and this has {roots.Count}");

        // Each entity made, with the UUID the file gives it: an instance's root the instance's own, and the rest one
        // made of it and the file's, the same each time for this instance and others for another.
        Span<byte> uuidBytes = stackalloc byte[16];
        for (index = 0; index < count; index++)
        {
            _entityIndex = index;
            var fileUuid = fileUuids[index];
            var wanted = fileUuid;
            if (instance is { } made)
            {
                fileUuid.WriteBytes(uuidBytes);
                wanted = roots[0] == index ? made : Uuid.FromName(made, uuidBytes);
            }
            EntityId entity;
            if (items[index].TryGetProperty(Scene.InstanceKey, out var source))
            {
                if (source.ValueKind != JsonValueKind.String) throw Wrong(Scene.InstanceKey, "the scene it is an instance of, which is a path");
                entity = ReadInstance(source.GetString()!, wanted.IsNil ? EntityTree.NewUuid() : wanted);
                instances[index] = true;
            }
            else
            {
                entity = World.Entities.Spawn();
                _spawned.Add(entity);
                if (wanted.IsNil || !World.Tree.TrySetUuid(entity, wanted)) World.Tree.UuidOrNew(entity);
            }
            places[index] = entity;
            if (!fileUuid.IsNil) _byFileUuid[fileUuid] = entity;
        }

        for (index = 0; index < count; index++)
        {
            _entityIndex = index;
            ReadEntity(items[index], places[index], instances[index], parent);
        }
        var rootEntities = new List<EntityId>(roots.Count);
        foreach (var place in roots) rootEntities.Add(places[place]);
        return rootEntities;
    }

    private EntityId ReadInstance(string path, Uuid uuid)
    {
        var files = _options.Files ?? throw Wrong(Scene.InstanceKey, "an instance, which a scene read without its files cannot make");
        if (_within.Count >= MostNesting || !_within.Add(path))
            throw new SceneException($"{_source}: \"{path}\" is an instance of itself, and would never end");
        try
        {
            byte[] bytes;
            try
            {
                bytes = files.ReadBytes(path);
            }
            catch (Exception missing) when (missing is IOException or Fluxion.Vfs.VfsException or KeyNotFoundException)
            {
                throw new SceneException($"{_source}: cannot read the scene \"{path}\" an entity is an instance of: {missing.Message}");
            }
            var inner = new SceneReader(World, _options, path, _spawned, _within);
            var roots = inner.ReadWhole(bytes, default, uuid);
            World.ModuleOrAdd<SceneKept>().MarkInstance(roots[0], path, _spawned);
            return roots[0];
        }
        finally
        {
            _within.Remove(path);
        }
    }

    private void ReadEntity(JsonElement item, EntityId entity, bool instance, EntityId parent)
    {
        var tree = World.Tree;
        if (item.TryGetProperty(Scene.ParentKey, out var parentUuid))
        {
            var above = Entity(parentUuid, Scene.ParentKey);
            if (!above.IsNone) tree.SetParent(entity, above);
            else if (!parent.IsNone) tree.SetParent(entity, parent);
        }
        else if (!parent.IsNone) tree.SetParent(entity, parent);
        var on = true;
        foreach (var member in item.EnumerateObject())
        {
            switch (member.Name)
            {
                case Scene.UuidKey or Scene.ParentKey or Scene.InstanceKey:
                    continue;
                case Scene.NameKey:
                    tree.Rename(entity, Text(member.Value, Scene.NameKey));
                    continue;
                case Scene.EnabledKey:
                    on = Boolean(member.Value, Scene.EnabledKey);
                    continue;
                case Scene.GroupsKey:
                    if (member.Value.ValueKind != JsonValueKind.Array) throw Wrong(Scene.GroupsKey, "the groups an entity is in, which is a list of names");
                    foreach (var group in member.Value.EnumerateArray()) tree.AddToGroup(entity, Text(group, Scene.GroupsKey));
                    continue;
                case Scene.RemovedKey when instance:
                    if (member.Value.ValueKind != JsonValueKind.Array) throw Wrong(Scene.RemovedKey, "the components its scene gives it that it has not, which is a list of names");
                    foreach (var removed in member.Value.EnumerateArray())
                        SceneComponents.Find(Text(removed, Scene.RemovedKey))?.Remove(World.Entities, entity);
                    continue;
            }
            if (SceneComponents.Find(member.Name) is { } component)
            {
                _component = member.Name;
                component.Read(this, entity, member.Value, instance);
                _component = "";
            }
            else if (SceneBeside.Find(member.Name) is { } beside)
            {
                _component = member.Name;
                beside.Read(this, entity, member.Value);
                _component = "";
            }
            else World.ModuleOrAdd<SceneKept>().Keep(entity, member.Name, member.Value.GetRawText());
        }
        if (!on) tree.SetEnabled(entity, false);
    }

    private Uuid UuidOf(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.String && Uuid.TryParse(value.GetString(), out var uuid) ? uuid : throw Wrong(key, "a UUID");

    // ---- What the generated code reads with ------------------------------------------------------

    /// <summary>A mistake at <paramref name="key"/> of the component being read: what was expected there.</summary>
    [DoesNotReturn]
    public void Fail(string key, string expected) => throw Wrong(key, expected);

    private SceneException Wrong(string key, string expected)
    {
        var where = _entityIndex < 0 ? "" : $"/{EntitiesKey}/{_entityIndex}";
        if (_component.Length > 0) where += "/" + _component;
        if (key.Length > 0 && key != _component) where += "/" + key;
        return new SceneException($"{_source}: {(where.Length == 0 ? "/" : where)}: expected {expected}");
    }

    public bool Boolean(JsonElement value, string key) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Wrong(key, "true or false"),
    };

    public string Text(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Wrong(key, "a text");

    public float Single(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var number) ? number : throw Wrong(key, "a number");

    public double Double(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : throw Wrong(key, "a number");

    public byte Byte(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetByte(out var number) ? number : throw Wrong(key, "a whole number from 0 to 255");

    public sbyte SByte(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetSByte(out var number) ? number : throw Wrong(key, "a whole number from -128 to 127");

    public short Int16(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt16(out var number) ? number : throw Wrong(key, "a 16-bit whole number");

    public ushort UInt16(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetUInt16(out var number) ? number : throw Wrong(key, "an unsigned 16-bit whole number");

    public int Int32(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : throw Wrong(key, "a 32-bit whole number");

    public uint UInt32(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var number) ? number : throw Wrong(key, "an unsigned 32-bit whole number");

    public long Int64(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : throw Wrong(key, "a 64-bit whole number");

    public ulong UInt64(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number) ? number : throw Wrong(key, "an unsigned 64-bit whole number");

    /// <summary>A name kept in bytes, as many as fit, the rest zero.</summary>
    public void Text(JsonElement value, string key, Span<byte> bytes)
    {
        var text = Text(value, key);
        if (System.Text.Encoding.UTF8.GetByteCount(text) > bytes.Length) throw Wrong(key, $"a name of at most {bytes.Length} bytes");
        bytes.Clear();
        System.Text.Encoding.UTF8.GetBytes(text, bytes);
    }

    /// <summary>A list: the generated code reads its items into the start of an array, the rest keeping theirs.</summary>
    public JsonElement.ArrayEnumerator Items(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : throw Wrong(key, "a list");

    /// <summary>A nested struct's fields: an object, which the generated code reads key by key.</summary>
    public JsonElement Fields(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object ? value : throw Wrong(key, "an object of fields");

    /// <summary>An enum member by its name in snake case, or as the Zig engine wrote one without a name, a number.</summary>
    public long Member(JsonElement value, string key, ReadOnlySpan<string> names)
    {
        if (value.ValueKind == JsonValueKind.Number) return Int64(value, key);
        var text = Text(value, key);
        for (var at = 0; at < names.Length; at++)
            if (string.Equals(names[at], text, StringComparison.Ordinal) || string.Equals(names[at].Replace("_", ""), text, StringComparison.OrdinalIgnoreCase))
                return at;
        throw Wrong(key, "one of " + string.Join(", ", names.ToArray()));
    }

    /// <summary>The entity a UUID names: in this scene first, then in the world; none for <c>null</c>.</summary>
    public EntityId Entity(JsonElement value, string key)
    {
        if (value.ValueKind == JsonValueKind.Null) return default;
        var uuid = UuidOf(value, key);
        return _byFileUuid.TryGetValue(uuid, out var entity) ? entity : World.Tree.FindUuid(uuid);
    }

    /// <summary>An asset: <c>uid://…</c>, or an old scene's <c>res://…</c> path, found by the UUID the scene's
    /// <c>assets</c> gives it, else by the <c>.uid</c> file beside it; none for <c>null</c>.</summary>
    public AssetId Asset(JsonElement value, string key)
    {
        if (value.ValueKind == JsonValueKind.Null) return AssetId.None;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(FileKey, out var file)) value = file;
        var text = Text(value, key);
        if (AssetId.TryParse(text, out var id)) return id;
        // By the UUID first, so a file moved with its .uid file is found where it went; by the path when nothing here
        // holds that UUID.
        var assets = _options.Files?.Assets;
        if (_assetsByPath.TryGetValue(text, out var given))
            return assets is not null && assets.PathOf(given) is null && assets.TryFindId(text, out id) ? id : given;
        if (assets?.TryFindId(text, out id) == true) return id;
        throw Wrong(key, $"an asset by its id, and \"{text}\" has none: no .uid file is beside it");
    }

    /// <summary>The resource an asset is: loaded now, shared with whatever else holds it.</summary>
    public Resources.Handle<T> Resource<T>(JsonElement value, string key) where T : class
    {
        var id = Asset(value, key);
        if (id.IsNone) return Resources.Handle<T>.None;
        var resources = _options.Resources ?? throw Wrong(key, "a resource, which a scene read without a resource manager cannot load");
        return resources.Load<T>(id);
    }
}
