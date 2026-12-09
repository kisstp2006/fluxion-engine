// SPDX-License-Identifier: BSD-3-Clause
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using GameEntity = Fluxion.Core.World.Entity;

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
    /// <summary>The script types this scene named, last first: a scene names few, many times each.</summary>
    private readonly List<ScriptType> _scriptTypes = [];
    private Scripts? _scripts;
    private int _entityIndex = -1;
    private int _item = -1;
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
                case Scene.ScriptsKey:
                    ReadScripts(entity, member.Value, instance);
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

    /// <summary>The entity's scripts, each made, given its fields and put on it; on an instance's root, given over
    /// the ones of their type its own scene put there, in order.</summary>
    private void ReadScripts(EntityId entity, JsonElement list, bool instance)
    {
        _component = Scene.ScriptsKey;
        if (list.ValueKind != JsonValueKind.Array) throw Wrong("", "the scripts on an entity, which are a list");
        var scripts = _scripts ??= World.ModuleOrAdd<Scripts>();
        var on = new GameEntity(World, entity);
        _item = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("type"u8, out var named) || named.ValueKind != JsonValueKind.String)
                throw Wrong("", $"a script, which is an object that says its \"{Scene.ScriptTypeKey}\"");
            var type = ScriptTypeNamed(named);
            if (type is not { CanCreate: true })
            {
                World.ModuleOrAdd<SceneKept>().KeepScript(entity, item.GetRawText());
                _item++;
                continue;
            }
            var script = instance ? Given(scripts.ListOn(entity), type, list, _item) : null;
            var made = script is null;
            script ??= type.Create();
            var found = 1;
            if (item.TryGetProperty("enabled"u8, out var enabled))
            {
                script.Enabled = Boolean(enabled, Scene.EnabledKey);
                found++;
            }
            if (item.TryGetProperty("pause"u8, out var pause))
            {
                script.Pause = (PauseBehavior)Member(pause, Scene.PauseKey, SceneWriter.PauseNames);
                found++;
            }
            found += type.Read(this, item, script);
            if (script is IScriptVariables own) ReadVariables(item, type, own);
            else if (found < item.GetPropertyCount()) SayUnknown(item, type);
            if (made) on.AddScript(script);
            _item++;
        }
        _item = -1;
        _component = "";
    }

    private ScriptType? ScriptTypeNamed(JsonElement named)
    {
        foreach (var known in _scriptTypes)
            if (named.ValueEquals(known.Name)) return known;
        var type = ScriptTypes.Find(named.GetString()!);
        if (type is not null) _scriptTypes.Insert(0, type);
        return type;
    }

    /// <summary>The script of <paramref name="type"/> an instance's own scene put on its root that the item at
    /// <paramref name="index"/> of <paramref name="list"/> is: the n-th of that type for its n-th.</summary>
    private Script? Given(List<Script>? onEntity, ScriptType type, JsonElement list, int index)
    {
        if (onEntity is null) return null;
        var before = 0;
        var at = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (at++ == index) break;
            if (item.TryGetProperty("type"u8, out var named) && named.ValueKind == JsonValueKind.String && named.ValueEquals(type.Name)) before++;
        }
        foreach (var script in onEntity)
            if (!script.Stopped && script.ScriptType == type && before-- == 0) return script;
        return null;
    }

    /// <summary>Says the fields a scene gives a script that its type no longer has, which are passed over.</summary>
    private void SayUnknown(JsonElement item, ScriptType type)
    {
        foreach (var property in item.EnumerateObject())
        {
            var name = property.Name;
            if (IsKnown(name, type)) continue;
            Log.Warning($"{Where(name)}: {type.Name} has no field \"{name}\", and the value given it is passed over");
        }
    }

    /// <summary>Gives a script that keeps variables of its own the keys no field of its type has.</summary>
    private void ReadVariables(JsonElement item, ScriptType type, IScriptVariables own)
    {
        foreach (var property in item.EnumerateObject())
        {
            var name = property.Name;
            if (IsKnown(name, type) || own.ReadVariable(this, name, property.Value)) continue;
            Log.Warning($"{Where(name)}: {type.Name} has no field or variable \"{name}\", and the value given it is passed over");
        }
    }

    private static bool IsKnown(string name, ScriptType type) =>
        name is Scene.ScriptTypeKey or Scene.EnabledKey or Scene.PauseKey || type.Field(name) is not null;

    private Uuid UuidOf(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.String && Uuid.TryParse(value.GetString(), out var uuid) ? uuid : throw Wrong(key, "a UUID");

    // ---- What the generated code reads with ------------------------------------------------------

    /// <summary>A mistake at <paramref name="key"/> of the component being read: what was expected there.</summary>
    [DoesNotReturn]
    public void Fail(string key, string expected) => throw Wrong(key, expected);

    private SceneException Wrong(string key, string expected) => new($"{Where(key)}: expected {expected}");

    /// <summary>The file, and the place in it being read: <c>level.json: /entities/3/scripts/0/Health</c>.</summary>
    private string Where(string key)
    {
        var where = _entityIndex < 0 ? "" : $"/{EntitiesKey}/{_entityIndex}";
        if (_component.Length > 0) where += "/" + _component;
        if (_item >= 0) where += "/" + _item;
        if (key.Length > 0 && key != _component) where += "/" + key;
        return $"{_source}: {(where.Length == 0 ? "/" : where)}";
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

    /// <summary>A text, or null for <c>null</c>.</summary>
    public string? TextOrNull(JsonElement value, string key) => value.ValueKind == JsonValueKind.Null ? null : Text(value, key);

    /// <summary>How many items a list has.</summary>
    public int ItemCount(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : throw Wrong(key, "a list");

    /// <summary>A vector, the list of its numbers: <c>[x, y]</c>.</summary>
    public Vector2 Vector2(JsonElement value, string key)
    {
        Span<float> numbers = stackalloc float[2];
        Numbers(value, key, numbers);
        return new(numbers[0], numbers[1]);
    }

    public Vector3 Vector3(JsonElement value, string key)
    {
        Span<float> numbers = stackalloc float[3];
        Numbers(value, key, numbers);
        return new(numbers[0], numbers[1], numbers[2]);
    }

    public Vector4 Vector4(JsonElement value, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(value, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>A rotation, the list of its four numbers: <c>[x, y, z, w]</c>.</summary>
    public Quaternion Quaternion(JsonElement value, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(value, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    private void Numbers(JsonElement value, string key, Span<float> numbers)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != numbers.Length) throw Wrong(key, $"a list of {numbers.Length} numbers");
        var index = 0;
        foreach (var number in value.EnumerateArray()) numbers[index++] = Single(number, key);
    }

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

    /// <summary>The entity a UUID names, of this world, as a script holds one; none for <c>null</c>.</summary>
    public GameEntity WorldEntity(JsonElement value, string key)
    {
        var entity = Entity(value, key);
        return entity.IsNone ? default : new GameEntity(World, entity);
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
