// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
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
public sealed class SceneException(string message) : FormatException(message)
{
    /// <summary>Where in its file, and what is wrong there, apart: what a <see cref="SceneProblem"/> says.</summary>
    internal string? Place { get; init; }
    internal string Reason { get; init; } = message;
    internal SceneProblemKind Kind { get; init; }
}

/// <summary>Reads one scene into a world: what the generated code of each component reads its fields with. Reading
/// mints new entities, gives each the UUID the file has for it (or a new one when the world has that one already, as
/// when a scene is read twice), and points each reference at the right one: in the scene first, then in the world.
/// What is wrong is a <see cref="SceneException"/> that says where, and leaves the world as it was.</summary>
/// <remarks>The text is read token by token, twice: once whole, which checks it and finds where each entity starts,
/// its UUID, its parent and the scene it is an instance of; then, once every entity is made, each entity from where it
/// starts, so that a reference to one further on finds it. A value is read from the token it starts at, and leaves the
/// reader at the token it ends at.</remarks>
public sealed partial class SceneReader
{
    private const string EntitiesKey = "entities";
    private const string AssetsKey = "assets";
    private const int MostNesting = 32;
    /// <summary>The longest key of an entity's object looked up from the stack; a longer one is made a text.</summary>
    private const int MostKeyLength = 128;

    private static readonly JsonReaderOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private readonly SceneLoadOptions _options;
    private readonly string _source;
    private readonly List<EntityId> _spawned;
    private readonly HashSet<string> _within;
    private readonly SceneScope _scope;
    /// <summary>The script types this scene named, last first, each with its name as the scene has it: a scene names
    /// few, many times each.</summary>
    private readonly List<(ScriptType Type, byte[] Name)> _scriptTypes = [];
    /// <summary>The <see cref="ScriptTypes.Changes"/> they were found at.</summary>
    private int _scriptTypesAt;
    /// <summary>The types of the scripts read so far of the list being read: which of its type an instance's is.</summary>
    private readonly List<ScriptType> _listed = [];
    /// <summary>The names of scripts this scene gave that no code here has, each said once.</summary>
    private readonly HashSet<string> _unknownScripts = [];
    private Scripts? _scripts;
    /// <summary>The scene's text, held in place while it is read.</summary>
    private unsafe byte* _whole;
    private int _length;
    /// <summary>Where the entity being read starts in the text: what its reader's places count from.</summary>
    private int _entityStart;
    private int _entityIndex = -1;
    private int _item = -1;
    private string _component = "";
    /// <summary>The fields a struct's value being read is in, <c>/hinge</c>; kept only while problems are listed.</summary>
    private string _nested = "";
    /// <summary>What takes the scene's faults, and the entity they are on; null when the first is thrown.</summary>
    private ICollection<SceneProblem>? _problems;
    private Uuid _entity;
    /// <summary>Whether the scene being read is inside the one opened: its faults are then said with its path.</summary>
    private readonly bool _isInside;
    /// <summary>What the first reading found, and the instance the scene is read as, if it is.</summary>
    private readonly List<Found> _found = [];
    private readonly Uuid? _instance;
    /// <summary>An entity that is there already, for the scene's root to be made of; none for a new one.</summary>
    private readonly EntityId _into;
    /// <summary>The parts that scripts of this scene and of those in it point at and that were not there; null where nobody asks.</summary>
    private List<MissingPart>? _missingParts;
    /// <summary>What keeps the scene from the rest of the world until all of it is there; null where nothing of the world runs
    /// before that.</summary>
    private HiddenParts? _hiding;
    /// <summary>The place of the change being read among an instance's changes; -1 for none.</summary>
    private int _change = -1;

    private SceneReader(GameWorld world, SceneLoadOptions options, string source, List<EntityId> spawned, HashSet<string> within,
        Uuid? instance = null, EntityId into = default, SceneScope? scope = null)
    {
        World = world;
        _options = options;
        _source = source;
        _spawned = spawned;
        _within = within;
        _problems = options.Problems;
        _isInside = within.Count > 1;
        (_instance, _into, _scope) = (instance, into, scope ?? new SceneScope(instance, _isInside ? null : options.AssetsByPath) { Source = source });
    }

    public GameWorld World { get; }

    /// <summary>Whether what is wrong is listed and passed over, rather than thrown.</summary>
    internal bool ListsProblems => _problems is not null;

    /// <summary>The scenes it is made of that are read already, by the paths they are named by.</summary>
    internal IReadOnlyDictionary<string, byte[]>? Scenes { get; set; }

    /// <summary>The entities that hang from nothing in the scene, and all the scene made, an instance's parts with their
    /// steps from its root.</summary>
    internal List<EntityId> Roots { get; } = [];
    private List<InstancePart> Parts { get; } = [];

    private unsafe ReadOnlySpan<byte> Whole => new(_whole, _length);

    /// <summary>A scene to be read into <paramref name="world"/> step by step, from a text that is held in place until it is.</summary>
    internal static unsafe SceneOpening Open(GameWorld world, byte* whole, int length, SceneLoadOptions options, string source, FilesOnTheirWay? files)
    {
        var reader = ReaderOf(world, options, source);
        reader.PointAt(whole, length);
        return new(world, reader, reader.MakeOpened(null, options.Parent), files);
    }

    /// <summary>The same from a text of its own, over many frames: what it makes is hidden from what runs in the world meanwhile.</summary>
    internal static SceneOpening Open(GameWorld world, byte[] json, SceneLoadOptions options, string source, FilesOnTheirWay? files)
    {
        var reader = ReaderOf(world, options, source);
        if (!options.WithoutCode) reader._hiding = new HiddenParts(world);
        return new(world, reader, reader.MakeOpened(json, options.Parent), files);
    }

    private static SceneReader ReaderOf(GameWorld world, SceneLoadOptions options, string source)
    {
        if (options.WithoutCode) world.ModuleOrAdd<SceneKept>().WithoutCode = true;
        return new(world, options, source, [], [source], options.Instance) { _links = options is { LayersByDistance: true, Problems: null } ? [] : null, _missingParts = [] };
    }

    /// <summary>Reads the scene opened, and not one inside it.</summary>
    /// <param name="json">Its text; null where the reader points at it already.</param>
    private IEnumerable<float> MakeOpened(byte[]? json, EntityId parent)
    {
        if (json is null)
            foreach (var step in FindAll()) yield return step;
        foreach (var step in json is null ? MakeAll(parent) : ReadText(json, parent)) yield return step;
        SayMissingParts();
        if (_links is { Count: > 0 } links && World.TryGetModule<SceneLayers>(out var layers)) layers.Take(links);
    }

    /// <summary>Has the world see what was made.</summary>
    internal void Show() => _hiding?.Show();

    /// <summary>Destroys all that was made, where the scene is not finished.</summary>
    internal void LetGoOfAll()
    {
        LetGoOf(World, _spawned, 0);
        _hiding?.Forget();
    }


    /// <summary>Makes an instance of the file at <paramref name="path"/> as it is before anything is changed in it, for a writer
    /// to compare with: under an entity of its own, where no name is taken, and destroying that lets it go. Throws when the
    /// file cannot be read, and passes over what else is wrong.</summary>
    internal static EntityId MakeTemplate(GameWorld world, string path, SceneLoadOptions options)
    {
        var (holder, root, uuid) = (world.Spawn(), world.Spawn(), EntityTree.NewUuid());
        root.SetParent(holder);
        world.Tree.TrySetUuid(root.Id, uuid);
        try
        {
            foreach (var _ in new SceneReader(world, options, path, [], []).ReadInstance(path, uuid, new InstanceMade { Root = root.Id })) { }
            return root.Id;
        }
        catch
        {
            holder.Despawn();
            throw;
        }
    }

    private static void LetGoOf(GameWorld world, List<EntityId> spawned, int from)
    {
        for (var at = spawned.Count - 1; at >= from; at--)
            if (world.Entities.IsAlive(spawned[at])) world.Tree.Destroy(spawned[at]);
        spawned.RemoveRange(from, spawned.Count - from);
    }

    /// <summary>Reads <paramref name="component"/>'s object over the entity's, or over its defaults where it has none.</summary>
    internal static unsafe void ReadPart(GameEntity entity, SceneComponent component, ReadOnlySpan<byte> json, SceneLoadOptions options)
    {
        const string Source = "a component";
        fixed (byte* whole = json)
        {
            var reader = new SceneReader(entity.World, options, Source, [], []) { _whole = whole, _length = json.Length, _component = component.Name };
            try
            {
                // Read through before anything of it is taken.
                var ahead = new Utf8JsonReader(json, Options);
                while (ahead.Read()) { }
                var from = new Utf8JsonReader(json, Options);
                from.Read();
                if (reader.ListsProblems) reader._entity = entity.World.Tree.UuidOrNew(entity.Id);
                component.Read(reader, entity.Id, ref from, overriding: true);
            }
            catch (JsonException wrong)
            {
                throw new SceneException($"{Source}: {wrong.Message}");
            }
        }
    }

    /// <summary>Reads the fields kept beside a component, written by itself, and nothing of the component.</summary>
    internal static void ReadBeside(GameEntity entity, SceneFieldsBeside beside, ReadOnlySpan<byte> json)
    {
        var reader = new SceneReader(entity.World, new SceneLoadOptions(), "", [], []);
        var from = new Utf8JsonReader(json, Options);
        from.Read();
        while (NextField(ref from)) beside.Read(reader, entity.Id, ref from);
    }

    /// <summary>Reads the fields of a script on no entity.</summary>
    internal static unsafe void ReadFields(GameWorld world, Script script, ReadOnlySpan<byte> json)
    {
        const string Source = "a script";
        fixed (byte* whole = json)
        {
            var reader = new SceneReader(world, new SceneLoadOptions(), Source, [], []) { _whole = whole, _length = json.Length };
            try
            {
                var from = new Utf8JsonReader(json, Options);
                from.Read();
                while (NextField(ref from)) reader.ReadField(ref from, script.ScriptType, script);
            }
            catch (JsonException wrong)
            {
                throw new SceneException($"{Source}: {wrong.Message}");
            }
        }
    }

    private unsafe void PointAt(byte* whole, int length)
    {
        _whole = whole;
        _length = length;
    }

    /// <summary>Reads a file's text step by step, each step an entity or a few, held in place until the last.</summary>
    private IEnumerable<float> ReadText(byte[] json, EntityId parent)
    {
        var held = GCHandle.Alloc(json, GCHandleType.Pinned);
        try
        {
            HoldText(held, json.Length);
            foreach (var step in FindAll()) yield return step;
            foreach (var step in MakeAll(parent)) yield return step;
        }
        finally
        {
            LetGoOfText();
            held.Free();
        }
    }

    private unsafe void HoldText(GCHandle held, int length) => PointAt((byte*)held.AddrOfPinnedObject(), length);

    private unsafe void LetGoOfText() => PointAt(null, 0);

    /// <summary>What the first reading finds of an entity: where its object starts and ends, its UUID, its parent's (nil for
    /// none) and the scene it is an instance of; and its place in the list.</summary>
    private record struct Found(int Index, int Start, int End, Uuid Uuid, Uuid Parent, string? Instance);

    /// <summary>The root and the parts of an instance, as they are made.</summary>
    private sealed class InstanceMade
    {
        public EntityId Root;
        public List<InstancePart> Parts = [];
    }

    /// <summary>So many entities are found a step: a large scene's text takes a frame or more to read through.</summary>
    private const int MostFoundAStep = 1000;

    /// <summary>How far the first reading is: what a reader of the rest of the text begins with.</summary>
    private struct FindingPlace
    {
        public int Start;
        public JsonReaderState State;
        public bool IsBegun, IsInEntities;
        public int Entity;
    }

    /// <summary>The first reading: the whole text checked, and where each entity is.</summary>
    private IEnumerable<float> FindAll()
    {
        var place = new FindingPlace { State = new JsonReaderState(Options) };
        while (FindMore(ref place)) yield return 0;
    }

    /// <summary>Goes on with the first reading; false at the end of the text.</summary>
    private bool FindMore(ref FindingPlace place)
    {
        _entityStart = place.Start;
        var json = new Utf8JsonReader(Whole[place.Start..], isFinalBlock: true, place.State);
        try
        {
            if (!place.IsBegun) CheckHeader(ref json);
            place.IsBegun = true;
            while (place.IsInEntities || NextField(ref json))
            {
                if (place.IsInEntities || json.ValueTextEquals(EntitiesKey))
                {
                    if (!place.IsInEntities)
                    {
                        json.Read();
                        if (json.TokenType != JsonTokenType.StartArray) throw Wrong("", "the entities, which are a list");
                    }
                    place.IsInEntities = FindEntities(ref json, ref place);
                    if (!place.IsInEntities) continue;
                    place.Start += (int)json.BytesConsumed;
                    place.State = json.CurrentState;
                    return true;
                }
                if (json.ValueTextEquals(AssetsKey))
                {
                    json.Read();
                    ReadAssets(ref json);
                }
                else if (json.ValueTextEquals(Scene.ConnectionsKey))
                {
                    json.Read();
                    KeepOldConnections(ref json);
                }
                else json.Skip();
            }
            // What follows the scene's object, which is nothing: the reader throws at anything else.
            json.Read();
            return false;
        }
        catch (JsonException wrong)
        {
            throw new SceneException($"{_source}: {wrong.Message}");
        }
    }

    private void CheckHeader(ref Utf8JsonReader json)
    {
        if (!json.Read() || json.TokenType != JsonTokenType.StartObject) throw Wrong("", "a scene, which is an object");
        var header = json;
        if (!Find(ref header, "fluxion_scene"u8) || header.TokenType != JsonTokenType.Number)
            throw Wrong("", $"a scene, which says \"{Scene.Header}\": {Scene.Version}");
        if (!header.TryGetInt32(out var given) || given != Scene.Version)
            throw new SceneException($"{_source} is a scene of version {Encoding.UTF8.GetString(header.ValueSpan)}, and this reads version {Scene.Version}");
    }

    /// <summary>The second reading: every entity is made, with the UUID the file gives it, and then each is read. An instance's
    /// root has the instance's own UUID, and the rest one made of it and the file's, the same each time for this instance and
    /// others for another.</summary>
    private IEnumerable<float> MakeAll(EntityId parent)
    {
        var count = _found.Count;
        var steps = 2f * count;
        var root = _instance is null || _isLayerComing ? -1 : RootOf(UuidsInFile());
        if (_instance is null && ListsProblems) UuidsInFile();
        FindLayers(root);
        var places = new EntityId[count];
        for (var index = 0; index < count; index++)
        {
            if (_isHung.Contains(index)) continue;
            if (MakeOne(index, index == root, places) is not { } making) yield return index / steps;
            else
                foreach (var _ in making) yield return index / steps;
        }
        if (_hung.Count > 0)
            foreach (var _ in MakeHungThatCan(root, places)) yield return count / steps;
        var layerScenes = new List<(int Index, List<EntityId> Made)>();
        if (_layers.Count > 0)
            foreach (var _ in MakeLayerScenes(places, layerScenes)) yield return count / steps;
        if (root >= 0) _scope.Root = places[root];
        var rootsHangFrom = root < 0 ? parent : places[root];
        for (var index = 0; index < count; index++)
        {
            if (places[index].IsNone) continue;
            var hangsFrom = index == root ? default : rootsHangFrom;
            var hangs = IsLeftOut(index) ? ReadOutline(index, places[index], hangsFrom) : ReadEntityAt(index, places[index], hangsFrom);
            if (!hangs) Roots.Add(places[index]);
            yield return (count + index) / steps;
        }
        _entityIndex = -1;
        if (_layers.Count > 0) HandOverLayers(places, layerScenes);
    }

    /// <summary>Makes the entity at <paramref name="index"/> with its UUID and nothing else, at once; an instance step by step, by
    /// what this gives.</summary>
    private IEnumerable<float>? MakeOne(int index, bool isRoot, EntityId[] places)
    {
        _entityIndex = _found[index].Index;
        var fileUuid = _found[index].Uuid;
        var into = isRoot || _isLayerComing && index == 0 ? _into : default;
        var wanted = WorldUuidOf(fileUuid, isRoot);
        if (_found[index].Instance is { } path && !IsLeftOut(index)) return Noted(index, MakeInstanceAt(index, path, wanted.IsNil ? EntityTree.NewUuid() : wanted, into, isRoot, places));
        places[index] = into.IsNone ? SpawnEmpty(wanted) : into;
        if (_instance is not null) Parts.Add(new(places[index], isRoot ? null : InstanceSteps.Of(fileUuid, null)));
        if (!fileUuid.IsNil) _scope.Entities[fileUuid] = places[index];
        return null;
    }

    private IEnumerable<float> MakeInstanceAt(int index, string path, Uuid wanted, EntityId into, bool isRoot, EntityId[] places)
    {
        var made = new InstanceMade { Root = into };
        foreach (var step in ListsProblems ? ReadInstanceOrNone(path, wanted, made) : ReadInstance(path, wanted, made)) yield return step;
        places[index] = made.Root;
        var fileUuid = _found[index].Uuid;
        AddParts(made.Parts, fileUuid, isRoot);
        if (!fileUuid.IsNil) _scope.Entities[fileUuid] = made.Root;
    }

    private Uuid WorldUuidOf(Uuid fileUuid, bool isRoot) =>
        _instance is not { } instance ? fileUuid : isRoot ? instance : InstanceSteps.Of(fileUuid, null).From(instance);

    /// <summary>Takes the parts of an instance in this scene: what this scene calls them is worked out when it is asked for.</summary>
    private void AddParts(List<InstancePart> parts, Uuid fileUuid, bool isRoot)
    {
        if (!fileUuid.IsNil) _scope.Instances.Add((fileUuid, parts));
        if (_instance is null) return;
        foreach (var (entity, inner) in parts) Parts.Add(new(entity, isRoot ? inner : InstanceSteps.Of(fileUuid, inner)));
    }

    /// <summary>The UUIDs the file gives its entities; one given twice is a problem.</summary>
    private HashSet<Uuid> UuidsInFile()
    {
        var inFile = new HashSet<Uuid>(_found.Count);
        foreach (var entity in _found)
            if (!entity.Uuid.IsNil && !inFile.Add(entity.Uuid) && ListsProblems)
            {
                (_entityIndex, _entity) = (entity.Index, entity.Uuid);
                AddProblem(PlaceOf(Scene.UuidKey), "another entity of the scene has this UUID, and it is given a new one", SceneProblemKind.WrongValue);
            }
        return inFile;
    }

    /// <summary>The place of an instance's root: its one entity that hangs from nothing.</summary>
    private int RootOf(HashSet<Uuid> inFile)
    {
        var roots = Enumerable.Range(0, _found.Count).Where(index => _found[index].Parent.IsNil).ToList();
        // One that hangs from what is no longer there, where no other is the root.
        if (roots.Count == 0) roots = [.. Enumerable.Range(0, _found.Count).Where(index => !inFile.Contains(_found[index].Parent))];
        return roots.Count == 1 ? roots[0]
            : throw new SceneException($"{_source}: a scene made as an instance has one root, which the rest of it hangs from, and this has {roots.Count}");
    }

    /// <summary>The first reading of some of the entities: each one's start, UUID, parent and source, the rest passed over; false at the
    /// end of the list.</summary>
    private bool FindEntities(ref Utf8JsonReader json, ref FindingPlace place)
    {
        for (var most = place.Entity + MostFoundAStep; place.Entity < most; place.Entity++)
        {
            if (!NextItem(ref json))
            {
                _entityIndex = -1;
                return false;
            }
            var index = place.Entity;
            _entityIndex = index;
            _entity = default;
            if (json.TokenType != JsonTokenType.StartObject)
            {
                var wrong = Wrong("", "an entity, which is an object");
                if (!ListsProblems) throw wrong;
                AddProblem("", wrong);
                json.Skip();
                continue;
            }
            var entity = new Found { Index = index, Start = place.Start + (int)json.TokenStartIndex };
            while (NextField(ref json))
            {
                if (!ListsProblems)
                {
                    FindOf(ref json, ref entity);
                    continue;
                }
                var field = json;
                try
                {
                    FindOf(ref json, ref entity);
                }
                catch (SceneException wrong)
                {
                    PassOver(ref json, field, wrong);
                }
                _entity = entity.Uuid;
            }
            entity.End = place.Start + (int)json.BytesConsumed;
            _found.Add(entity);
        }
        return true;
    }

    /// <summary>Takes what the first reading finds of an entity from the key the reader is at.</summary>
    private void FindOf(ref Utf8JsonReader json, ref Found entity)
    {
        if (json.ValueTextEquals("uuid"u8))
        {
            json.Read();
            entity.Uuid = UuidOf(ref json, Scene.UuidKey);
        }
        else if (json.ValueTextEquals("parent"u8))
        {
            json.Read();
            entity.Parent = json.TokenType == JsonTokenType.Null ? default : UuidOf(ref json, Scene.ParentKey);
        }
        else if (json.ValueTextEquals("instance"u8))
        {
            json.Read();
            entity.Instance = json.TokenType == JsonTokenType.String ? json.GetString()
                : throw Wrong(Scene.InstanceKey, "the scene it is an instance of, which is a path");
        }
        else json.Skip();
    }

    private EntityId SpawnEmpty(Uuid uuid)
    {
        var entity = World.Entities.Spawn();
        _spawned.Add(entity);
        _hiding?.Add(entity);
        if (uuid.IsNil || !World.Tree.TrySetUuid(entity, uuid)) World.Tree.UuidOrNew(entity);
        return entity;
    }

    /// <summary>The instance, or an empty entity in its place where its scene is not there or cannot be read, which is
    /// said, and is written back as the instance it is.</summary>
    private IEnumerable<float> ReadInstanceOrNone(string path, Uuid uuid, InstanceMade made)
    {
        var (before, into) = (_spawned.Count, made.Root);
        return Unless(ReadInstance(path, uuid, made), wrong =>
        {
            LetGoOf(World, _spawned, before);
            _entity = uuid;
            var here = _source + ": ";
            AddProblem(PlaceOf(Scene.InstanceKey), wrong.Message.StartsWith(here, StringComparison.Ordinal) ? wrong.Message[here.Length..] : wrong.Message, SceneProblemKind.MissingFile);
            (made.Root, made.Parts) = (into.IsNone ? SpawnEmpty(uuid) : into, []);
            World.ModuleOrAdd<SceneKept>().MarkInstance(made.Root, path, made.Parts);
        });
    }

    /// <summary>The steps up to one that throws, which <paramref name="otherwise"/> is done in place of.</summary>
    private static IEnumerable<float> Unless(IEnumerable<float> steps, Action<Exception> otherwise)
    {
        using var each = steps.GetEnumerator();
        while (true)
        {
            try
            {
                if (!each.MoveNext()) yield break;
            }
            catch (Exception wrong)
            {
                otherwise(wrong);
                yield break;
            }
            yield return each.Current;
        }
    }


    /// <summary>The assets the scene names by path, each under its path with its <c>uid</c>.</summary>
    private void ReadAssets(ref Utf8JsonReader json)
    {
        if (json.TokenType != JsonTokenType.StartObject)
        {
            json.Skip();
            return;
        }
        while (NextField(ref json))
        {
            var path = json.GetString()!;
            json.Read();
            var asset = json;
            json.Skip();
            if (asset.TokenType == JsonTokenType.StartObject && Find(ref asset, "uid"u8) && asset.TokenType == JsonTokenType.String
                && AssetId.TryParse(asset.GetString(), out var id))
                _scope.AssetsByPath[path] = id;
        }
    }

    /// <summary>Makes the instance step by step into <paramref name="made"/>, whose root may be there already.</summary>
    private IEnumerable<float> ReadInstance(string path, Uuid uuid, InstanceMade made)
    {
        var files = _options.Files ?? throw Wrong(Scene.InstanceKey, "an instance, which a scene read without its files cannot make");
        if (World.TryGetModule<SceneInstancers>(out var instancers) && instancers.For(files.Assets.PathOf(path) ?? path) is { } make)
        {
            foreach (var step in MakeInstance(make, path, uuid, made)) yield return step;
            yield break;
        }
        if (_within.Count >= MostNesting || !_within.Add(path))
            throw new SceneException($"{_source}: \"{path}\" is an instance of itself, and would never end");
        try
        {
            var inner = new SceneReader(World, _options, path, _spawned, _within, uuid, made.Root) { _links = _links, _missingParts = _missingParts, _hiding = _hiding, Scenes = Scenes };
            foreach (var step in inner.ReadText(BytesOf(files, path), default)) yield return step;
            (made.Root, made.Parts) = (inner.Roots[0], inner.Parts);
            World.ModuleOrAdd<SceneKept>().MarkInstance(made.Root, path, made.Parts);
        }
        finally
        {
            _within.Remove(path);
        }
    }

    private byte[] BytesOf(GameFiles files, string path)
    {
        try
        {
            return Scenes?.GetValueOrDefault(path) ?? files.ReadBytes(path);
        }
        catch (Exception missing) when (missing is IOException or Fluxion.Vfs.VfsException or KeyNotFoundException)
        {
            throw new SceneException($"{_source}: cannot read the scene \"{path}\" an entity is an instance of: {missing.Message}");
        }
    }

    /// <summary>An instance of a file another plugin makes entities of, each given its UUID by its path from the root.</summary>
    private IEnumerable<float> MakeInstance(SceneInstancers.Make make, string path, Uuid uuid, InstanceMade made)
    {
        var resources = _options.Resources ?? throw Wrong(Scene.InstanceKey, "an instance of a file that a scene read without a resource manager cannot load");
        if (made.Root.IsNone) made.Root = SpawnEmpty(uuid);
        using (var steps = Begun(make, World, resources, path, World.EntityOf(made.Root)).GetEnumerator())
            while (GoesOn(steps, path)) yield return steps.Current;
        made.Parts.Add(new(made.Root, null));
        Take(made.Root, "");
        World.ModuleOrAdd<SceneKept>().MarkInstance(made.Root, path, made.Parts);

        void Take(EntityId parent, string above)
        {
            HashSet<string>? names = null;
            foreach (var child in World.Tree.ChildrenOf(parent))
            {
                var at = SceneInstancers.Join(above, SceneInstancers.StepOf(child.Name, names ??= []));
                var steps = new InstanceSteps(Encoding.UTF8.GetBytes(at), null);
                _spawned.Add(child.Id);
                made.Parts.Add(new(child.Id, steps));
                if (!World.Tree.TrySetUuid(child.Id, steps.From(uuid))) World.Tree.UuidOrNew(child.Id);
                Take(child.Id, at);
            }
        }
    }

    /// <summary>The maker is called with the first step, so that what it throws then is said as well.</summary>
    private static IEnumerable<float> Begun(SceneInstancers.Make make, GameWorld world, ResourceManager resources, string path, GameEntity root)
    {
        foreach (var step in make(world, resources, path, root)) yield return step;
    }

    private bool GoesOn(IEnumerator<float> steps, string path)
    {
        try
        {
            return steps.MoveNext();
        }
        catch (Exception wrong) when (wrong is IOException or FormatException or InvalidOperationException)
        {
            throw new SceneException($"{_source}: cannot make the instance of \"{path}\": {wrong.Message}");
        }
    }

    private bool ReadEntityAt(int index, EntityId entity, EntityId parent)
    {
        _entityIndex = _found[index].Index;
        _entityStart = _found[index].Start;
        var item = new Utf8JsonReader(Whole[_entityStart..], Options);
        item.Read();
        return ReadEntity(ref item, entity, _found[index], parent);
    }

    /// <summary>Hangs the entity from its parent and reads its keys: false when nothing in the scene or the world is its
    /// parent, and it hangs from <paramref name="parent"/>.</summary>
    private bool ReadEntity(ref Utf8JsonReader json, EntityId entity, in Found found, EntityId parent)
    {
        var tree = World.Tree;
        var above = found.Parent.IsNil ? default : EntityOf(found.Parent);
        if (ListsProblems)
        {
            _entity = tree.UuidOrNew(entity);
            if (above.IsNone && !found.Parent.IsNil)
                AddProblem(PlaceOf(Scene.ParentKey), $"no entity here has the UUID {found.Parent}", SceneProblemKind.MissingEntity);
            else if (!above.IsNone && (above == entity || tree.IsDescendantOf(above, entity)))
            {
                AddProblem(PlaceOf(Scene.ParentKey), "an entity cannot hang from itself or from what hangs from it", SceneProblemKind.WrongValue);
                above = default;
            }
        }
        else if (_instance is not null && above.IsNone && !found.Parent.IsNil)
            Log.Warning($"{Where(Scene.ParentKey)}: no entity here has the UUID {found.Parent}, and what hung from it hangs from the root");
        if (_instance is null && !found.Parent.IsNil && EntityOf(found.Parent).IsNone) World.ModuleOrAdd<SceneKept>().KeepParent(entity, found.Parent);
        if (!above.IsNone) tree.SetParent(entity, above);
        else if (!parent.IsNone) tree.SetParent(entity, parent);
        ReadKeys(ref json, entity, found.Instance is not null);
        return !above.IsNone || _instance is not null && !parent.IsNone;
    }

    /// <summary>Reads the keys of an entity's object, or those of a change to a part of an instance.</summary>
    private void ReadKeys(ref Utf8JsonReader json, EntityId entity, bool isInstance)
    {
        // First what goes, so that what is given is counted among what stays.
        if (isInstance) TakeOff(json, entity);
        bool? on = null;
        Span<char> buffer = stackalloc char[MostKeyLength];
        while (NextField(ref json))
        {
            if (!ListsProblems)
            {
                ReadKey(ref json, buffer, entity, isInstance, ref on);
                continue;
            }
            var key = json;
            try
            {
                ReadKey(ref json, buffer, entity, isInstance, ref on);
            }
            catch (Exception wrong)
            {
                PassOver(ref json, key, wrong);
            }
            (_component, _item, _nested) = ("", -1, "");
        }
        if (on is not { } given) return;
        // A layer on its way is hidden until all of it is there.
        if (World.TryGetModule<SceneLayers>(out var layers) && layers.IsHiding(entity)) layers.WhenShown(entity, given);
        else Switch(entity, given);
    }

    /// <summary>Has the entity on or off, or keeps that for when the scene is shown.</summary>
    private void Switch(EntityId entity, bool on)
    {
        if (_hiding?.Switch(entity, on) != true) World.Tree.SetEnabled(entity, on);
    }

    /// <summary>Reads the value of the entity's key <paramref name="json"/> is at, which is put in
    /// <paramref name="buffer"/> when it fits.</summary>
    private void ReadKey(ref Utf8JsonReader json, scoped Span<char> buffer, EntityId entity, bool instance, ref bool? on)
    {
        _seen.Clear();
        ReadOnlySpan<char> name = json.ValueSpan.Length <= buffer.Length ? buffer[..json.CopyString(buffer)] : json.GetString();
        json.Read();
        switch (name)
        {
            case Scene.UuidKey or Scene.ParentKey or Scene.InstanceKey:
            case Scene.PathKey or Scene.DeletedKey when _change >= 0:
                return;
            case Scene.RemovedKey or Scene.RemovedGroupsKey when instance:
                KeepAsRead(json, entity, name.ToString());
                json.Skip();
                return;
            case Scene.NameKey:
                World.Tree.Rename(entity, Text(ref json, Scene.NameKey));
                return;
            case Scene.EnabledKey:
                on = Boolean(ref json, Scene.EnabledKey);
                return;
            case Scene.LockedKey or Scene.IconKey:
                World.ModuleOrAdd<SceneKept>().Keep(entity, name.ToString(), RawText(ref json), over: true);
                return;
            case Scene.GroupsKey:
                if (json.TokenType != JsonTokenType.StartArray) throw Wrong(Scene.GroupsKey, "the groups an entity is in, which is a list of names");
                while (NextItem(ref json)) World.Tree.AddToGroup(entity, Text(ref json, Scene.GroupsKey));
                return;
            case Scene.ScriptsKey:
                ReadScripts(entity, ref json, instance);
                return;
            case Scene.LegacyScriptKey:
                if (!_options.WithoutCode && ReadMigratedScript(entity, ref json, instance)) return;
                break;
            case Scene.ChangesKey when instance && _change < 0:
                KeepAsRead(json, entity, Scene.ChangesKey);
                ReadChanges(ref json, entity);
                return;
        }
        if (SceneComponents.Find(name) is { } component && MayUse(component.Type))
        {
            _component = component.Name;
            component.Read(this, entity, ref json, instance);
            _component = "";
        }
        else if (SceneBeside.Find(name) is { } beside && MayUse(beside.GetType()))
        {
            _component = beside.Key;
            beside.Read(this, entity, ref json);
            _component = "";
        }
        else
        {
            var key = name.ToString();
            if (ListsProblems && !_options.WithoutCode)
                AddProblem(PlaceOf(key), $"no code here has a component \"{key}\", and it is kept as it is written", SceneProblemKind.UnknownComponent);
            World.ModuleOrAdd<SceneKept>().Keep(entity, key, RawText(ref json), over: _options.WithoutCode && instance);
        }
    }

    private bool MayUse(Type type) => !_options.WithoutCode || !type.Assembly.IsCollectible;

    private bool ReadMigratedScript(EntityId entity, ref Utf8JsonReader json, bool instance)
    {
        if (!World.TryGetModule<SceneScriptSources>(out var sources)) return false;
        if (instance && World.TryGetModule<Scripts>(out var scripts) && scripts.ListOn(entity) is { } inherited)
            foreach (var script in inherited)
                if (script.FromLegacyScene) scripts.Remove(script);

        if (json.TokenType != JsonTokenType.StartObject) return false;
        var source = json;
        if (!Find(ref source, "source"u8) || source.TokenType != JsonTokenType.String ||
            sources.Find(source.GetString()!) is not { } create) return false;

        using var settings = JsonDocument.ParseValue(ref json);
        var saved = settings.RootElement;
        var migrated = create(saved);
        migrated.FromLegacyScene = true;
        if (saved.TryGetProperty(Scene.EnabledKey, out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
            migrated.Enabled = enabled.GetBoolean();
        new GameEntity(World, entity).AddScript(migrated);
        // Keep the source path and settings usable by a subsequent load, and by the legacy runtime.
        World.ModuleOrAdd<SceneKept>().Keep(entity, Scene.LegacyScriptKey, saved.GetRawText());
        return true;
    }

    /// <summary>The entity's scripts, each made, given its fields and put on it; on an instance's root, given over
    /// the ones of their type its own scene put there, in order.</summary>
    private void ReadScripts(EntityId entity, ref Utf8JsonReader json, bool instance)
    {
        _component = Scene.ScriptsKey;
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong("", "the scripts on an entity, which are a list");
        var scripts = _scripts ??= World.ModuleOrAdd<Scripts>();
        var on = new GameEntity(World, entity);
        _listed.Clear();
        // On an instance's root, the kept scripts of its own scene this list has gone over.
        var given = instance ? new HashSet<int>() : null;
        for (_item = 0; NextItem(ref json); _item++)
        {
            if (!ListsProblems)
            {
                ReadScript(on, scripts, ref json, given);
                continue;
            }
            var item = json;
            try
            {
                ReadScript(on, scripts, ref json, given);
            }
            catch (Exception wrong)
            {
                AddProblem("", wrong);
                json = item;
                World.ModuleOrAdd<SceneKept>().KeepScript(entity, RawText(ref json), given);
            }
        }
        _item = -1;
        _component = "";
    }

    /// <summary>One script of the list; <paramref name="given"/> on an instance's root.</summary>
    private void ReadScript(GameEntity on, Scripts scripts, ref Utf8JsonReader json, HashSet<int>? given)
    {
        var type = ScriptTypeOf(json);
        if (type is not null) _listed.Add(type);
        if (type is not { CanCreate: true } || _options.WithoutCode)
        {
            if (!_options.WithoutCode) SayUnknown(json);
            World.ModuleOrAdd<SceneKept>().KeepScript(on.Id, RawText(ref json), given);
            return;
        }
        var script = given is not null ? Given(scripts.ListOn(on.Id), type) : null;
        var made = script is null;
        var whole = json;
        try
        {
            script ??= CreateOrSay(type);
        }
        catch (SceneException wrong) when (!ListsProblems)
        {
            SayOnce(on, wrong.Message, "and its text is kept");
            World.ModuleOrAdd<SceneKept>().KeepScript(on.Id, RawText(ref json), given);
            return;
        }
        while (NextField(ref json))
        {
            if (!ListsProblems)
            {
                var start = json.TokenStartIndex;
                try
                {
                    ReadField(ref json, type, script);
                }
                catch (Exception)
                {
                    json = whole;
                    while (NextField(ref json) && json.TokenStartIndex != start) json.Skip();
                    ReadWhatFits(ref json, type, script, on);
                    continue;
                }
                if (HasSeenLinks) KeepLink(on.Id, null, script, start, in json);
                continue;
            }
            var field = json;
            try
            {
                ReadField(ref json, type, script);
            }
            catch (Exception wrong)
            {
                PassOver(ref json, field, wrong);
            }
        }
        if (made) on.AddScript(script);
    }

    /// <summary>Reads a field of a script again, in a game, whose value does not fit: as a tool reads it, so that the fields of a struct
    /// that fit are read, and the rest holds what a new script has. What is wrong is said.</summary>
    private void ReadWhatFits(ref Utf8JsonReader json, ScriptType type, Script script, GameEntity on)
    {
        var problems = new List<SceneProblem>();
        var field = json;
        _seen.Clear();
        _problems = problems;
        try
        {
            ReadField(ref json, type, script);
        }
        catch (Exception wrong)
        {
            PassOver(ref json, field, wrong);
        }
        finally
        {
            (_problems, _nested) = (null, "");
        }
        foreach (var problem in problems) SayOnce(on, $"{(_isInside ? "" : _source + ": ")}{problem.Place}: {problem.Message}", $"and {type.Name} has there what it has without it");
    }

    /// <summary>Says a fault the scene is opened with all the same, once in a world however often the scene is made in it.</summary>
    private void SayOnce(GameEntity on, string wrong, string outcome)
    {
        if (World.ModuleOrAdd<SceneKept>().IsNews(wrong)) Log.Error($"{wrong}, on {on}, {outcome}");
    }

    private void ReadField(ref Utf8JsonReader json, ScriptType type, Script script)
    {
        if (json.ValueTextEquals("type"u8)) json.Skip();
        else if (json.ValueTextEquals("enabled"u8))
        {
            json.Read();
            script.Enabled = Boolean(ref json, Scene.EnabledKey);
        }
        else if (json.ValueTextEquals("pause"u8))
        {
            json.Read();
            script.Pause = (PauseBehavior)Member(ref json, Scene.PauseKey, SceneWriter.PauseNames);
        }
        else if (!type.Read(this, ref json, script)) ReadOther(ref json, type, script);
    }

    /// <summary>A new script, whose constructor is the game's: what it throws is a fault like any other.</summary>
    private Script CreateOrSay(ScriptType type)
    {
        try
        {
            return type.Create();
        }
        catch (Exception thrown)
        {
            var cause = thrown.GetBaseException();
            var reason = $"the constructor of {type.Name} threw {cause.GetType().Name}: {cause.Message}";
            throw new SceneException($"{Where("")}: {reason}") { Place = PlaceOf(""), Reason = reason, Kind = SceneProblemKind.FailedScript };
        }
    }

    /// <summary>Says, once in a scene for each name, that a script of it is kept as it is written but runs nothing: a
    /// misspelt or renamed class is found by it.</summary>
    private void SayUnknown(Utf8JsonReader item)
    {
        Find(ref item, "type"u8);
        var name = item.GetString()!;
        if (ListsProblems) AddProblem(PlaceOf(""), $"no code here has a script \"{name}\", and it is kept as it is written", SceneProblemKind.UnknownScript);
        else if (_unknownScripts.Add(name)) Log.Warning($"{Where("")}: no code here has a script \"{name}\" to put on an entity, and it does nothing");
    }

    /// <summary>The type a script's object says, looked for ahead of its fields: null when no script type has that name.</summary>
    private ScriptType? ScriptTypeOf(Utf8JsonReader item)
    {
        if (item.TokenType != JsonTokenType.StartObject || !Find(ref item, "type"u8) || item.TokenType != JsonTokenType.String)
            throw Wrong("", $"a script, which is an object that says its \"{Scene.ScriptTypeKey}\"");
        if (_scriptTypesAt != ScriptTypes.Changes)
        {
            // The game's code was loaded again while the scene is on its way.
            _scriptTypes.Clear();
            _scriptTypesAt = ScriptTypes.Changes;
        }
        foreach (var (known, name) in _scriptTypes)
            if (item.ValueTextEquals(name)) return known;
        var type = ScriptTypes.Find(item.GetString()!);
        if (type is not null) _scriptTypes.Insert(0, (type, Encoding.UTF8.GetBytes(item.GetString()!)));
        return type;
    }

    /// <summary>The script of <paramref name="type"/> an instance's own scene put on its root that the script being
    /// read is: the n-th of that type for its n-th.</summary>
    private Script? Given(List<Script>? onEntity, ScriptType type)
    {
        if (onEntity is null) return null;
        // The list holds the one being read too.
        var before = -1;
        foreach (var listed in _listed)
            if (listed == type) before++;
        foreach (var script in onEntity)
            if (!script.Stopped && script.ScriptType == type && before-- == 0) return script;
        return null;
    }

    /// <summary>A key a scene gives a script that no field of its type reads: a variable of a script that keeps its
    /// own, else passed over, and said unless its type has a field by that name.</summary>
    private void ReadOther(ref Utf8JsonReader json, ScriptType type, Script script)
    {
        var name = json.GetString()!;
        json.Read();
        if (type.Field(name) is null)
        {
            var own = script as IScriptVariables;
            if (own?.ReadVariable(this, name, ref json) == true) return;
            var wrong = $"{type.Name} has no field {(own is null ? "" : "or variable ")}\"{name}\", and the value given it is passed over";
            if (ListsProblems) AddProblem(PlaceOf(name), wrong, SceneProblemKind.UnknownField);
            else Log.Warning($"{Where(name)}: {wrong}");
        }
        json.Skip();
    }

    // ---- What is wrong, listed ---------------------------------------------------------------------

    private void AddProblem(string place, string message, SceneProblemKind kind) =>
        _problems!.Add(new SceneProblem(_entity, _isInside ? $"{_source}: {place}" : place, message, kind));

    private void AddProblem(string key, Exception wrong)
    {
        if (wrong is SceneException { Place: { } place } said) AddProblem(place, said.Reason, said.Kind);
        else AddProblem(PlaceOf(key), wrong.Message, SceneProblemKind.WrongValue);
    }

    /// <summary>Lists what is wrong with the value of <paramref name="field"/>, the key that was being read, and leaves
    /// the reader after it.</summary>
    internal void PassOver(ref Utf8JsonReader json, Utf8JsonReader field, Exception wrong)
    {
        AddProblem(Encoding.UTF8.GetString(field.ValueSpan), wrong);
        json = field;
        json.Skip();
    }

    /// <summary>Lists that <paramref name="owner"/> has no field of the key the reader is at, and passes over it.</summary>
    internal void PassOverUnknown(ref Utf8JsonReader json, string owner)
    {
        var name = Encoding.UTF8.GetString(json.ValueSpan);
        AddProblem(PlaceOf(name), $"{owner} has no field \"{name}\", and the value given it is passed over", SceneProblemKind.UnknownField);
        json.Skip();
    }

    /// <summary>Moves <paramref name="json"/>, at the start of an object, to the value of <paramref name="key"/> in
    /// it; false, at the object's end, when it has none.</summary>
    private static bool Find(ref Utf8JsonReader json, ReadOnlySpan<byte> key)
    {
        while (NextField(ref json))
        {
            if (json.ValueTextEquals(key))
            {
                json.Read();
                return true;
            }
            json.Skip();
        }
        return false;
    }

    private EntityId EntityOf(Uuid uuid) => _scope.Find(uuid, World);

    /// <summary>A UUID, written as one usually is (<c>xxxxxxxx-xxxx-…</c>) read in place, else as text.</summary>
    private Uuid UuidOf(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType != JsonTokenType.String) throw Wrong(key, "a UUID");
        var text = json.ValueSpan;
        if (!json.ValueIsEscaped && Utf8Parser.TryParse(text, out Guid guid, out var length) && length == text.Length) return Uuid.FromGuid(guid);
        return Uuid.TryParse(json.GetString(), out var uuid) ? uuid : throw Wrong(key, "a UUID");
    }

    // ---- What the generated code reads with ------------------------------------------------------

    /// <summary>Moves to the next key of the object being read: false at its end.</summary>
    public static bool NextField(ref Utf8JsonReader json) => json.Read() && json.TokenType == JsonTokenType.PropertyName;

    /// <summary>Moves to the next item of the list being read: false at its end.</summary>
    public static bool NextItem(ref Utf8JsonReader json) => json.Read() && json.TokenType != JsonTokenType.EndArray;

    /// <summary>A mistake at <paramref name="key"/> of the component being read: what was expected there.</summary>
    [DoesNotReturn]
    public void Fail(string key, string expected) => throw Wrong(key, expected);

    private SceneException Wrong(string key, string expected)
    {
        var reason = "expected " + expected;
        return new SceneException($"{Where(key)}: {reason}") { Place = PlaceOf(key), Reason = reason };
    }

    /// <summary>The file, and the place in it being read: <c>level.json: /entities/3/scripts/0/Health</c>.</summary>
    private string Where(string key) => $"{_source}: {PlaceOf(key)}";

    private string PlaceOf(string key)
    {
        var where = _entityIndex < 0 ? "" : $"/{EntitiesKey}/{_entityIndex}";
        if (_change >= 0) where += $"/{Scene.ChangesKey}/{_change}";
        if (_component.Length > 0) where += "/" + _component;
        if (_item >= 0) where += "/" + _item;
        where += _nested;
        if (key.Length > 0 && key != _component) where += "/" + key;
        return where.Length == 0 ? "/" : where;
    }

    /// <summary>The value <paramref name="json"/> is at, as the scene has it, passed over.</summary>
    public string RawText(ref Utf8JsonReader json)
    {
        var start = (int)json.TokenStartIndex;
        json.Skip();
        return Encoding.UTF8.GetString(Whole.Slice(_entityStart + start, (int)json.BytesConsumed - start));
    }

    /// <summary>A nested struct's object of fields, read over <paramref name="value"/> key by key by
    /// <paramref name="read"/>, the keys it does not take passed over.</summary>
    public void Fields<T>(ref Utf8JsonReader json, string key, ref T value, SceneFieldsReader<T> read)
    {
        if (json.TokenType != JsonTokenType.StartObject) throw Wrong(key, "an object of fields");
        if (ListsProblems)
        {
            FieldsOrProblems(ref json, key, ref value, read);
            return;
        }
        while (NextField(ref json))
            if (!read(this, ref json, ref value)) json.Skip();
    }

    private void FieldsOrProblems<T>(ref Utf8JsonReader json, string key, ref T value, SceneFieldsReader<T> read)
    {
        var outer = _nested;
        _nested += "/" + key;
        while (NextField(ref json))
        {
            var field = json;
            var before = value;
            try
            {
                if (!read(this, ref json, ref value)) PassOverUnknown(ref json, key);
            }
            catch (Exception wrong)
            {
                value = before;
                PassOver(ref json, field, wrong);
            }
        }
        _nested = outer;
    }

    /// <summary>A nested struct read over <paramref name="value"/>, as a script's field holds one.</summary>
    public T Fields<T>(ref Utf8JsonReader json, string key, T value, SceneFieldsReader<T> read)
    {
        Fields(ref json, key, ref value, read);
        return value;
    }

    /// <summary>Checks that a list starts here, whose items the generated code reads one by one.</summary>
    public void ExpectList(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong(key, "a list");
    }

    /// <summary>How many items the list here has, counted ahead of reading them.</summary>
    public int ItemCount(Utf8JsonReader json, string key)
    {
        ExpectList(ref json, key);
        var count = 0;
        for (; NextItem(ref json); count++) json.Skip();
        return count;
    }

    public bool Boolean(ref Utf8JsonReader json, string key) => json.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        _ => throw Wrong(key, "true or false"),
    };

    public string Text(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.String ? json.GetString()! : throw Wrong(key, "a text");

    public float Single(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetSingle(out var number) ? number : throw Wrong(key, "a number");

    public double Double(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetDouble(out var number) ? number : throw Wrong(key, "a number");

    public byte Byte(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetByte(out var number) ? number : throw Wrong(key, "a whole number from 0 to 255");

    public sbyte SByte(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetSByte(out var number) ? number : throw Wrong(key, "a whole number from -128 to 127");

    public short Int16(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt16(out var number) ? number : throw Wrong(key, "a 16-bit whole number");

    public ushort UInt16(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt16(out var number) ? number : throw Wrong(key, "an unsigned 16-bit whole number");

    public int Int32(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt32(out var number) ? number : throw Wrong(key, "a 32-bit whole number");

    public uint UInt32(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt32(out var number) ? number : throw Wrong(key, "an unsigned 32-bit whole number");

    public long Int64(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetInt64(out var number) ? number : throw Wrong(key, "a 64-bit whole number");

    public ulong UInt64(ref Utf8JsonReader json, string key) =>
        json.TokenType == JsonTokenType.Number && json.TryGetUInt64(out var number) ? number : throw Wrong(key, "an unsigned 64-bit whole number");

    /// <summary>A text, or null for <c>null</c>.</summary>
    public string? TextOrNull(ref Utf8JsonReader json, string key) => json.TokenType == JsonTokenType.Null ? null : Text(ref json, key);

    /// <summary>A vector, the list of its numbers: <c>[x, y]</c>.</summary>
    public Vector2 Vector2(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[2];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1]);
    }

    public Vector3 Vector3(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[3];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2]);
    }

    public Vector4 Vector4(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>A rotation, the list of its four numbers: <c>[x, y, z, w]</c>.</summary>
    public Quaternion Quaternion(ref Utf8JsonReader json, string key)
    {
        Span<float> numbers = stackalloc float[4];
        Numbers(ref json, key, numbers);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>A list of exactly as many numbers as <paramref name="numbers"/> holds: a list of another length is
    /// said before an item that is no number.</summary>
    private void Numbers(ref Utf8JsonReader json, string key, scoped Span<float> numbers)
    {
        var count = 0;
        var allNumbers = true;
        if (json.TokenType == JsonTokenType.StartArray)
            for (; NextItem(ref json); count++)
            {
                if (count < numbers.Length && json.TokenType == JsonTokenType.Number && json.TryGetSingle(out var number)) numbers[count] = number;
                else allNumbers = false;
                json.Skip();
            }
        if (count != numbers.Length) throw Wrong(key, $"a list of {numbers.Length} numbers");
        if (!allNumbers) throw Wrong(key, "a number");
    }

    /// <summary>A name kept in bytes, as many as fit, the rest zero.</summary>
    public void Text(ref Utf8JsonReader json, string key, scoped Span<byte> bytes)
    {
        var text = Text(ref json, key);
        if (Encoding.UTF8.GetByteCount(text) > bytes.Length) throw Wrong(key, $"a name of at most {bytes.Length} bytes");
        bytes.Clear();
        Encoding.UTF8.GetBytes(text, bytes);
    }

    /// <summary>An enum member by its name in snake case, or by its number where it was written as one:
    /// <paramref name="names"/> are by the members' values, empty where there is none, and <paramref name="others"/> the
    /// names members had before, or have beyond those.</summary>
    public long Member(ref Utf8JsonReader json, string key, ReadOnlySpan<string> names, ReadOnlySpan<(string Name, long Value)> others = default)
    {
        if (json.TokenType == JsonTokenType.Number) return Int64(ref json, key);
        if (json.TokenType != JsonTokenType.String) throw Wrong(key, "a text");
        for (var at = 0; at < names.Length; at++)
            if (names[at].Length > 0 && json.ValueTextEquals(names[at])) return at;
        var text = json.GetString()!;
        for (var at = 0; at < names.Length; at++)
            if (names[at].Length > 0 && IsNamed(names[at], text)) return at;
        foreach (var (name, value) in others)
            if (IsNamed(name, text)) return value;
        throw Wrong(key, "one of " + string.Join(", ", names.ToArray().Where(static name => name.Length > 0)));

        static bool IsNamed(string name, string text) => name == text || string.Equals(name.Replace("_", ""), text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The entity a UUID names, of this world, as a script holds one; none for <c>null</c>.</summary>
    public GameEntity WorldEntity(ref Utf8JsonReader json, string key)
    {
        var entity = Entity(ref json, key);
        return entity.IsNone ? default : new GameEntity(World, entity);
    }

    /// <summary>A part of the entity a UUID names. The handle is kept where the entity has no such part, so that it is written back and
    /// is right once the entity has it, and that is said when everything is read: the entity may come later in the scene.</summary>
    public Component<T> Part<T>(ref Utf8JsonReader json, string key) where T : unmanaged
    {
        var entity = WorldEntity(ref json, key);
        if (entity.IsNone) return default;
        var part = new Component<T>(entity);
        if (_missingParts is not null && !IsThere<T>(World.Entities, entity.Id))
            _missingParts.Add(new(entity, typeof(T).Name, Where(key), PlaceOf(key), _isInside, _entity, IsThere<T>));
        return part;
    }

    private static bool IsThere<T>(Ecs.World entities, EntityId entity) where T : unmanaged => entities.Has<T>(entity) || entities.IsDisabled<T>(entity);

    /// <summary>Says which of the parts that scripts point at are still not there, everything being read.</summary>
    private void SayMissingParts()
    {
        foreach (var missing in _missingParts!)
        {
            if (!missing.Entity.IsAlive || missing.IsThere(World.Entities, missing.Entity.Id)) continue;
            var reason = $"{missing.Entity} has no {missing.Part}, which this points at";
            if (ListsProblems) _problems!.Add(new(missing.On, missing.IsInside ? missing.Where : missing.Place, reason, SceneProblemKind.MissingEntity));
            else Log.Warning($"{missing.Where}: {reason}");
        }
        _missingParts.Clear();
    }

    /// <summary>A field of a script that points at a part its entity had not when the field was read.</summary>
    private readonly record struct MissingPart(GameEntity Entity, string Part, string Where, string Place, bool IsInside, Uuid On, Func<Ecs.World, EntityId, bool> IsThere);

    /// <summary>The entity a UUID names: in this scene first, then in the world; none for <c>null</c>.</summary>
    public EntityId Entity(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType == JsonTokenType.Null) return default;
        var uuid = UuidOf(ref json, key);
        if (_links is not null && !uuid.IsNil) _seen.Add(uuid);
        var entity = EntityOf(uuid);
        if (entity.IsNone && !uuid.IsNil && ListsProblems) AddProblem(PlaceOf(key), $"no entity here has the UUID {uuid}", SceneProblemKind.MissingEntity);
        return entity;
    }

    /// <summary>An asset: <c>uid://…</c>, or an old scene's <c>res://…</c> path, found by the UUID the scene's
    /// <c>assets</c> gives it, else by the <c>.uid</c> file beside it; none for <c>null</c>.</summary>
    public AssetId Asset(ref Utf8JsonReader json, string key)
    {
        var id = AssetNamed(ref json, key);
        if (ListsProblems && !id.IsNone && _options.Files?.Assets is { } assets && (assets.PathOf(id) is null || assets.FileSystemPathOf(id) is { } file && !File.Exists(file)))
            AddProblem(PlaceOf(key), $"no file here has the id {assets.Spell(id)}", SceneProblemKind.MissingFile);
        return id;
    }

    private AssetId AssetNamed(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType == JsonTokenType.Null) return AssetId.None;
        string text;
        if (json.TokenType == JsonTokenType.StartObject)
        {
            var file = json;
            json.Skip();
            text = Find(ref file, "file"u8) ? Text(ref file, key) : throw Wrong(key, "a text");
        }
        else text = Text(ref json, key);
        var assets = _options.Files?.Assets;
        if (assets?.TryParse(text, out var id) ?? AssetId.TryParse(text, out id)) return id;
        // By the UUID first, so a file moved with its .uid file is found where it went; by the path when nothing here
        // holds that UUID.
        if (_scope.AssetsByPath.TryGetValue(text, out var given))
            return assets is not null && assets.PathOf(given) is null && assets.TryFindId(text, out id) ? id : given;
        if (assets?.TryFindId(text, out id) == true) return id;
        var wrong = Wrong(key, $"an asset by its id, and \"{text}\" has none: no .uid file is beside it");
        throw new SceneException(wrong.Message) { Place = wrong.Place, Reason = wrong.Reason, Kind = SceneProblemKind.MissingFile };
    }

    /// <summary>The resource an asset is: loaded now, shared with whatever else holds it.</summary>
    public Resources.Handle<T> Resource<T>(ref Utf8JsonReader json, string key) where T : class
    {
        var id = AssetNamed(ref json, key);
        if (id.IsNone) return Resources.Handle<T>.None;
        var resources = _options.Resources ?? throw Wrong(key, "a resource, which a scene read without a resource manager cannot load");
        var resource = resources.Load<T>(id);
        if (ListsProblems && resources.ErrorOf(resource) is { } error) AddProblem(PlaceOf(key), error, SceneProblemKind.MissingFile);
        return resource;
    }

    /// <summary>What a plugin gives out by a name: see <see cref="ISceneNamed{TSelf}"/>.</summary>
    public T Named<T>(ref Utf8JsonReader json, string key) where T : struct, ISceneNamed<T> => T.Read(this, ref json, key);
}
