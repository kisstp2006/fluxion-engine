// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Text;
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
    private const string AssetsKey = "assets";
    private const int MostNesting = 32;
    /// <summary>The longest key of an entity's object looked up from the stack; a longer one is made a text.</summary>
    private const int MostKeyLength = 128;

    private readonly SceneLoadOptions _options;
    private readonly string _source;
    private readonly List<EntityId> _spawned;
    private readonly HashSet<string> _within;
    private readonly SceneScope _scope;
    /// <summary>The types of the scripts read so far of the list being read: which of its type an instance's is.</summary>
    private readonly List<ScriptType> _listed = [];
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
    private readonly List<Found> _found;
    private readonly Uuid? _instance;
    /// <summary>What the file calls the root of a scene read as an instance.</summary>
    private Uuid _rootInFile;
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
        Uuid? instance = null, EntityId into = default, SceneScope? scope = null, SceneFile? file = null)
    {
        World = world;
        _options = options;
        _source = source;
        _spawned = spawned;
        _within = within;
        _problems = options.Problems;
        _isInside = within.Count > 1;
        _file = file ?? new(source);
        _found = _file.Entities;
        (_instance, _into) = (instance, into);
        _scope = scope ?? new SceneScope(instance, (_isInside ? null : options.AssetsByPath) ?? _file.AssetsByPath) { Source = source };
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
        return new(world, reader, reader.MakeOpened(null, options.Parent), files, options.Resources);
    }

    /// <summary>The same from a text of its own, over many frames: what it makes is hidden from what runs in the world meanwhile.</summary>
    internal static SceneOpening Open(GameWorld world, byte[] json, SceneLoadOptions options, string source, FilesOnTheirWay? files)
    {
        var reader = ReaderOf(world, options, source);
        if (!options.WithoutCode) reader._hiding = new HiddenParts(world);
        return new(world, reader, reader.MakeOpened(json, options.Parent), files, options.Resources);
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
            foreach (var step in FindOnce()) yield return step;
        foreach (var step in json is null ? MakeAll(parent) : ReadText(json, parent)) yield return step;
        if (_instance is not null) World.Tree.Rename(Roots[0], World.Tree.TakeLaterName(Roots[0]));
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
        using var noting = entity.World.SceneResources.Note(options.Resources);
        fixed (byte* whole = json)
        {
            var reader = new SceneReader(entity.World, options, Source, [], []) { _whole = whole, _length = json.Length };
            try
            {
                // Read through before anything of it is taken.
                var ahead = new Utf8JsonReader(json, HandWrittenJson.Reader);
                while (ahead.Read()) { }
                var from = new Utf8JsonReader(json, HandWrittenJson.Reader);
                from.Read();
                if (reader.ListsProblems) reader._entity = entity.World.Tree.UuidOrNew(entity.Id);
                reader.ReadComponent(component, entity.Id, ref from, isInstance: true);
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
        var from = new Utf8JsonReader(json, HandWrittenJson.Reader);
        from.Read();
        while (NextField(ref from)) beside.Read(reader, entity.Id, ref from);
    }

    /// <summary>Reads the fields of a script on no entity.</summary>
    internal static unsafe void ReadFields(GameWorld world, Script script, ReadOnlySpan<byte> json, SceneLoadOptions? options)
    {
        const string Source = "a script";
        using var noting = world.SceneResources.Note(options?.Resources);
        fixed (byte* whole = json)
        {
            var reader = new SceneReader(world, options ?? new SceneLoadOptions(), Source, [], []) { _whole = whole, _length = json.Length };
            try
            {
                var from = new Utf8JsonReader(json, HandWrittenJson.Reader);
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
            foreach (var step in FindOnce()) yield return step;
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
    /// <param name="HasName">Whether it says what it is called.</param>
    /// <param name="NameInFile">What the file of an instance calls it, for one that does not say it: it is given when its turn comes, as it may be
    /// that of one before it.</param>
    private record struct Found(int Index, int Start, int End, Uuid Uuid, Uuid Parent, string? Instance, bool HasName, string? NameInFile);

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
        var place = new FindingPlace { State = new JsonReaderState(HandWrittenJson.Reader) };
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
                if (place.IsInEntities || json.ValueTextEquals(Scene.EntitiesKey))
                {
                    if (!place.IsInEntities)
                    {
                        json.Read();
                        if (json.TokenType != JsonTokenType.StartArray) throw Wrong("", "a list of entities");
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
        if (!json.Read() || json.TokenType != JsonTokenType.StartObject) throw Wrong("", "a scene object");
        var header = json;
        if (!Find(ref header, "fluxion_scene"u8) || header.TokenType != JsonTokenType.Number)
            throw Wrong("", $"a scene with \"{Scene.Header}\": {Scene.Version}");
        if (!header.TryGetInt32(out var given) || given != Scene.Version)
            throw new SceneException($"{_source}: Scene version {Encoding.UTF8.GetString(header.ValueSpan)} is not supported. Expected version {Scene.Version}");
    }

    /// <summary>The second reading: every entity is made, with the UUID the file gives it, and then each is read. An instance's
    /// root has the instance's own UUID, and the rest one made of it and the file's, the same each time for this instance and
    /// others for another.</summary>
    private IEnumerable<float> MakeAll(EntityId parent)
    {
        var count = _found.Count;
        var steps = 2f * count;
        var root = _instance is null || _isLayerComing ? -1 : RootOfFile();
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
        if (root >= 0) (_scope.Root, _rootInFile) = (places[root], _found[root].Uuid);
        var rootsHangFrom = root < 0 ? parent : places[root];
        var order = OrderOfReading(places);
        for (var step = 0; step < count; step++)
        {
            var index = order?[step] ?? step;
            if (places[index].IsNone) continue;
            var hangsFrom = index == root ? default : rootsHangFrom;
            var hangs = IsLeftOut(index) ? ReadOutline(index, places[index], hangsFrom) : ReadEntityAt(index, places[index], hangsFrom);
            if (!hangs) Roots.Add(places[index]);
            yield return (count + step) / steps;
        }
        _entityIndex = -1;
        if (_layers.Count > 0) HandOverLayers(places, layerScenes);
        if (_instance is null && parent.IsNone) StandInOrder();
    }

    /// <summary>Which entity is read when. It is as in the list, but that what hangs in an instance of the file is read after that instance: a part that is
    /// taken out there, or has another name, is in the way of nobody's name then.</summary>
    /// <returns>Null where the list has it so.</returns>
    private int[]? OrderOfReading(EntityId[] places)
    {
        Dictionary<EntityId, int>? instances = null;
        for (var index = 0; index < places.Length; index++)
            if (_found[index].Instance is not null && !places[index].IsNone) (instances ??= [])[places[index]] = index;
        if (instances is null) return null;

        const int None = -1;
        var kept = World.ModuleOrAdd<SceneKept>();
        var (hangsIn, isOther) = (new int[places.Length], false);
        for (var index = 0; index < places.Length; index++)
        {
            hangsIn[index] = None;
            if (_found[index].Parent.IsNil || EntityOf(_found[index].Parent) is not { IsNone: false } parent) continue;
            if (!instances.TryGetValue(parent, out var instance) && !instances.TryGetValue(kept.InstanceAround(parent), out instance)) continue;
            hangsIn[index] = instance;
            isOther |= instance > index;
        }
        return isOther ? [.. Enumerable.Range(0, places.Length).OrderBy(Depth)] : null;

        // How many instances of the file are around it. A broken file may have two hang in each other.
        int Depth(int index)
        {
            var depth = 0;
            for (var at = hangsIn[index]; at != None && depth < places.Length; at = hangsIn[at]) depth++;
            return depth;
        }
    }

    /// <summary>Has what hangs from nothing stand as the list has it. It does so by itself, but where an instance without some of its parts left room
    /// for what came after it.</summary>
    private void StandInOrder()
    {
        var isInOrder = true;
        for (var index = 1; isInOrder && index < Roots.Count; index++) isInOrder = Roots[index - 1].Index < Roots[index].Index;
        if (isInOrder) return;
        var mine = Roots.ToHashSet();
        var all = new List<EntityId>();
        foreach (var root in World.Tree.ChildrenOf(default))
            if (!mine.Contains(root.Id)) all.Add(root.Id);
        World.Tree.PlaceInOrder([.. all, .. Roots]);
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
        if (isRoot && into.IsNone) World.Tree.NameLater(places[index]);
        if (_instance is not null) Parts.Add(new(places[index], isRoot ? null : _file.StepsTo(fileUuid, null)));
        if (!fileUuid.IsNil) _scope.Entities[fileUuid] = places[index];
        return null;
    }

    private IEnumerable<float> MakeInstanceAt(int index, string path, Uuid wanted, EntityId into, bool isRoot, EntityId[] places)
    {
        var found = _found[index];
        var made = new InstanceMade { Root = into };
        foreach (var step in ListsProblems ? ReadInstanceOrNone(path, wanted, made) : ReadInstance(path, wanted, made)) yield return step;
        places[index] = made.Root;
        if (into.IsNone)
        {
            var name = World.Tree.TakeLaterName(made.Root);
            if (!found.HasName) _found[index] = found with { NameInFile = name };
            // The first of a file that is an instance itself: whoever has that file's instance gives the name.
            if (isRoot) World.Tree.NameLater(made.Root);
        }
        var fileUuid = found.Uuid;
        AddParts(made.Parts, fileUuid, isRoot);
        if (!fileUuid.IsNil) _scope.Entities[fileUuid] = made.Root;
    }

    private Uuid WorldUuidOf(Uuid fileUuid, bool isRoot) =>
        _instance is not { } instance ? fileUuid : isRoot ? instance : _file.StepsTo(fileUuid, null).From(instance);

    /// <summary>Takes the parts of an instance in this scene: what this scene calls them is worked out when it is asked for.</summary>
    private void AddParts(List<InstancePart> parts, Uuid fileUuid, bool isRoot)
    {
        if (!fileUuid.IsNil) _scope.Instances.Add((fileUuid, parts));
        if (_instance is null) return;
        foreach (var (entity, inner) in parts) Parts.Add(new(entity, isRoot ? inner : _file.StepsTo(fileUuid, inner)));
    }

    /// <summary>The UUIDs the file gives its entities; one given twice is a problem.</summary>
    private HashSet<Uuid> UuidsInFile()
    {
        var inFile = new HashSet<Uuid>(_found.Count);
        foreach (var entity in _found)
            if (!entity.Uuid.IsNil && !inFile.Add(entity.Uuid) && ListsProblems)
            {
                (_entityIndex, _entity) = (entity.Index, entity.Uuid);
                AddProblem(PlaceOf(Scene.UuidKey), "Another entity in the scene has the same UUID. This entity receives a new one", SceneProblemKind.WrongValue);
            }
        return inFile;
    }

    private int RootOf(HashSet<Uuid> inFile)
    {
        var roots = Enumerable.Range(0, _found.Count).Where(index => _found[index].Parent.IsNil).ToList();
        // One that hangs from what is no longer there, where no other is the root.
        if (roots.Count == 0) roots = [.. Enumerable.Range(0, _found.Count).Where(index => !inFile.Contains(_found[index].Parent))];
        return roots.Count == 1 ? roots[0]
            : throw new SceneException($"{_source}: A scene used as an instance must have exactly one root entity, but this scene has {roots.Count}");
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
                var wrong = Wrong("", "an entity object");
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
        else if (json.ValueTextEquals("name"u8))
        {
            json.Read();
            entity.HasName = json.TokenType == JsonTokenType.String;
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
            made.Root = into.IsNone ? SpawnEmpty(uuid) : into;
            made.Parts = [new(made.Root, null)];
            World.ModuleOrAdd<SceneKept>().UnmarkInstance(made.Root);
            Mark(made, path);
        });
    }

    /// <param name="rootInFile">What the file calls its root; nil for one that has no UUIDs.</param>
    private void Mark(InstanceMade made, string source, Uuid rootInFile = default)
    {
        var (kept, name) = (World.ModuleOrAdd<SceneKept>(), World.Tree.NameOf(made.Root));
        if (_options.Files is not { } files) kept.MarkInstance(made.Root, new(source, source, rootInFile, inner: null, name), made.Parts);
        else
        {
            var file = FileOf(files, source);
            var inner = kept.FileOf(made.Root);
            if (file.AsInstance is not { } same || same.Inner != inner || same.Root != rootInFile || same.Name != name) file.AsInstance = same = new(source, file.Path, rootInFile, inner, name);
            kept.MarkInstance(made.Root, same, made.Parts);
        }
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
        if (!made.Root.IsNone && World.TryGetModule<SceneKept>(out var kept)) kept.UnmarkInstance(made.Root);
        var file = FileOf(files, path);
        if (file.Maker is { } maker)
        {
            foreach (var step in MakeInstance(maker, path, uuid, made)) yield return step;
            yield break;
        }
        if (_within.Count >= MostNesting || !_within.Add(path))
            throw new SceneException($"{_source}: '{path}' contains an instance of itself");
        try
        {
            var inner = Inner(path, file, uuid, made.Root);
            foreach (var step in inner.ReadText(file.Text ??= BytesOf(files, path), default)) yield return step;
            (made.Root, made.Parts) = (inner.Roots[0], inner.Parts);
            Mark(made, path, inner._rootInFile);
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
            throw new SceneException($"{_source}: The instanced scene '{path}' could not be read: {missing.Message}");
        }
    }

    /// <summary>An instance of a file another plugin makes entities of, each given its UUID by its path from the root.</summary>
    private IEnumerable<float> MakeInstance(SceneInstancers.Make make, string path, Uuid uuid, InstanceMade made)
    {
        var resources = _options.Resources ?? throw Wrong(Scene.InstanceKey, "an instance of a file that a scene read without a resource manager cannot load");
        if (made.Root.IsNone)
        {
            made.Root = SpawnEmpty(uuid);
            World.Tree.NameLater(made.Root);
        }
        using (var steps = Begun(make, World, resources, path, World.EntityOf(made.Root)).GetEnumerator())
            while (GoesOn(steps, path)) yield return steps.Current;
        made.Parts.Add(new(made.Root, null));
        Take(made.Root, "");
        Mark(made, path);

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
            throw new SceneException($"{_source}: The instance of '{path}' could not be created: {wrong.Message}");
        }
    }

    private bool ReadEntityAt(int index, EntityId entity, EntityId parent)
    {
        _entityIndex = _found[index].Index;
        _entityStart = _found[index].Start;
        var item = new Utf8JsonReader(Whole[_entityStart..], HandWrittenJson.Reader);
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
                AddProblem(PlaceOf(Scene.ParentKey), $"No entity has the UUID {found.Parent}", SceneProblemKind.MissingEntity);
        }
        else if (_instance is not null && above.IsNone && !found.Parent.IsNil)
            Log.Warning($"{Where(Scene.ParentKey)}: No entity has the UUID {found.Parent}. The root is used as the parent.");
        above = WithoutCircle(entity, above);
        if (_instance is null && !found.Parent.IsNil && EntityOf(found.Parent).IsNone) World.ModuleOrAdd<SceneKept>().KeepParent(entity, found.Parent);
        if (!above.IsNone) tree.SetParent(entity, above);
        else if (!parent.IsNone) tree.SetParent(entity, parent);
        if (found.NameInFile is { } name) tree.Rename(entity, name);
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
        if (SceneComponents.Find(name) is { } component && MayUse(component.Type)) ReadComponent(component, entity, ref json, instance);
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
                AddProblem(PlaceOf(key), $"Component '{key}' does not exist. It is kept unchanged but has no effect", SceneProblemKind.UnknownComponent);
            World.ModuleOrAdd<SceneKept>().Keep(entity, key, RawText(ref json), over: _options.WithoutCode && instance);
        }
    }

    private bool MayUse(Type type) => !_options.WithoutCode || !type.Assembly.IsCollectible;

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
        AddProblem(PlaceOf(name), $"{owner} has no field '{name}'. The value is ignored", SceneProblemKind.UnknownField);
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

    private EntityId EntityOf(Uuid uuid) => _options.Near.IsNone ? _scope.Find(uuid, World) : World.ModuleOrAdd<SceneKept>().FindAsFileCalls(_options.Near, uuid);

    /// <summary>A UUID, written as one usually is (<c>xxxxxxxx-xxxx-…</c>) read in place, else as text.</summary>
    private Uuid UuidOf(ref Utf8JsonReader json, string key)
    {
        if (json.TokenType != JsonTokenType.String) throw Wrong(key, "a UUID");
        var text = json.ValueSpan;
        if (!json.ValueIsEscaped && Utf8Parser.TryParse(text, out Guid guid, out var length) && length == text.Length) return Uuid.FromGuid(guid);
        return Uuid.TryParse(json.GetString(), out var uuid) ? uuid : throw Wrong(key, "a UUID");
    }
}
