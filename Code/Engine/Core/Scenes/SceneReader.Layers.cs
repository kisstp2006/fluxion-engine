// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

// The parts of a scene that come and go: left out when the scene is read, and made later from the same text.
public sealed partial class SceneReader
{
    /// <summary>The components that say where an entity is, in 2D and 3D: a layer that is away has a place all the same.</summary>
    internal static readonly string[] PlaceComponents = ["Transform2D", "Transform3D"];

    /// <summary>The layers of the file being read, by their places in its list; empty for most.</summary>
    private readonly Dictionary<int, LayerText> _layers = [];
    /// <summary>The entities that hang in layers, by the first of each branch and what hangs from it.</summary>
    private readonly Dictionary<int, List<int>> _hung = [];
    private readonly HashSet<int> _isHung = [];
    private readonly Dictionary<int, HeldResources> _held = [];
    /// <summary>The links read so far, for the layers to fill and empty; null while no layer can come and go.</summary>
    private List<SceneLink>? _links;
    private readonly List<Uuid> _seen = [];
    /// <summary>Whether what is read is the text of a layer that comes: what is in it is to be made now.</summary>
    private bool _isLayerComing;

    private bool MakesLater => _options.LayersByDistance && !ListsProblems;

    /// <summary>Finds the layers in the file, and what hangs in them.</summary>
    private void FindLayers(int root)
    {
        if (!(_file.MayHaveLayers ??= LayerText.IsIn(Whole))) return;
        for (var index = _into.IsNone || !_isLayerComing ? 0 : 1; index < _found.Count; index++)
        {
            var item = new Utf8JsonReader(Whole[_found[index].Start..], HandWrittenJson.Reader);
            item.Read();
            // Whether an instance's root is a layer is said by the scene that has the instance.
            if (index != root && LayerText.Of(item) is { IsLayer: true } layer) _layers[index] = layer;
        }
        if (_layers.Count == 0 || !MakesLater) return;

        var byUuid = new Dictionary<Uuid, int>(_found.Count);
        for (var index = 0; index < _found.Count; index++) byUuid.TryAdd(_found[index].Uuid, index);
        for (var index = 0; index < _found.Count; index++)
        {
            var (at, steps) = (index, 0);
            while (!_found[at].Parent.IsNil && steps++ <= _found.Count)
            {
                var isInFile = byUuid.TryGetValue(_found[at].Parent, out var above);
                if (isInFile && !(_layers.TryGetValue(above, out var layer) && layer is { ComesAndGoes: true, IsInstance: true }))
                {
                    at = above;
                    continue;
                }
                // In a layer that comes, what the first of a branch hangs from is there.
                if (!isInFile && _isLayerComing) break;
                CollectionsMarshal.GetValueRefOrAddDefault(_hung, at, out _) ??= [];
                _hung[at].Add(index);
                _isHung.Add(index);
                break;
            }
        }
        foreach (var (top, branch) in _hung)
            if (!_scope.Hung.Exists(hung => hung.Top == _found[top].Uuid))
                _scope.Hung.Add(new(_found[top].Parent, [.. branch.Prepend(top).Distinct().Select(index => _found[index].Uuid)], string.Join(',', branch.Prepend(top).Distinct().Select(TextOf))));
    }

    private string TextOf(int index) => Encoding.UTF8.GetString(Whole[_found[index].Start.._found[index].End]);

    /// <summary>What hangs in a part of an instance that is there by now, or in a layer that is there from the start, is made with
    /// the scene; the rest waits for its layer.</summary>
    private IEnumerable<float> MakeHungThatCan(int root, EntityId[] places)
    {
        var waiting = _hung.Keys.ToList();
        for (var made = true; made;)
        {
            made = false;
            foreach (var top in waiting.ToList())
            {
                var parent = EntityOf(_found[top].Parent);
                if (parent.IsNone || IsLeftOut(parent, places)) continue;
                foreach (var index in _hung[top])
                    if (MakeOne(index, index == root, places) is not { } steps) yield return 0;
                    else
                        foreach (var step in steps) yield return step;
                waiting.Remove(top);
                made = true;
            }
        }
    }

    private bool IsLeftOut(EntityId entity, EntityId[] places)
    {
        foreach (var (index, layer) in _layers)
            if (places[index] == entity) return layer.IsLeftOut;
        return World.TryGetModule<SceneLayers>(out var layers) && layers.IsAway(entity);
    }

    private bool IsLeftOut(int index) => MakesLater && _layers.TryGetValue(index, out var layer) && layer is { IsLeftOut: true, IsInstance: true };

    /// <summary>What hangs from a layer that is a scene file of its own, unless it is to come later.</summary>
    private IEnumerable<float> MakeLayerScenes(EntityId[] places, List<(int Index, List<EntityId> Made)> made)
    {
        foreach (var (index, layer) in _layers)
        {
            if (layer.Scene is not { } path || layer.IsInstance || places[index].IsNone || MakesLater && layer.IsLeftOut) continue;
            _entityIndex = _found[index].Index;
            var (before, entities) = (_spawned.Count, new List<EntityId>());
            var steps = Noted(index, ReadLayerScene(path, places[index], entities));
            var isMade = true;
            foreach (var step in !ListsProblems ? steps : Unless(steps, wrong =>
            {
                isMade = false;
                LetGoOf(World, _spawned, before);
                _entity = World.Tree.UuidOrNew(places[index]);
                AddProblem(PlaceOf(Scene.LayerKey), wrong.Message, SceneProblemKind.MissingFile);
            })) yield return step;
            if (isMade) made.Add((index, entities));
        }
    }

    /// <summary>Reads the scene file at <paramref name="path"/> to hang from the layer's entity; its entities keep their UUIDs, and
    /// belong to that file when the scene is written.</summary>
    private IEnumerable<float> ReadLayerScene(string path, EntityId layer, List<EntityId> made)
    {
        var files = _options.Files ?? throw Wrong(Scene.LayerKey, "a file system to read the layer's scene from");
        if (_within.Count >= MostNesting || !_within.Add(path)) throw new SceneException($"{_source}: Layer '{path}' contains itself");
        var first = _spawned.Count;
        try
        {
            var file = FileOf(files, path);
            var inner = Inner(path, file);
            foreach (var step in inner.ReadText(file.Text ??= BytesOf(files, path), layer)) yield return step;
            made.AddRange(inner.Roots);
        }
        finally
        {
            _within.Remove(path);
        }
        World.ModuleOrAdd<SceneKept>().MarkLayer(layer, _spawned[first..]);
    }

    /// <summary>The steps, with what they have the resources hold noted for the layer that is there from the start: it lets go of it
    /// when it goes.</summary>
    private IEnumerable<float> Noted(int index, IEnumerable<float> steps)
    {
        if (!MakesLater || !_layers.TryGetValue(index, out var layer) || !layer.ComesAndGoes) return steps;
        return Noting(_held[index] = new HeldResources());

        IEnumerable<float> Noting(HeldResources held)
        {
            using var each = steps.GetEnumerator();
            while (held.While(_options.Resources, each.MoveNext)) yield return each.Current;
        }
    }

    /// <summary>Tells the world's layers of those that come and go, once all else is read.</summary>
    private void HandOverLayers(EntityId[] places, List<(int Index, List<EntityId> Made)> made)
    {
        if (!MakesLater || _layers.Count == 0) return;
        var layers = World.ModuleOrAdd<SceneLayers>();
        foreach (var (index, text) in _layers)
        {
            if (!text.ComesAndGoes || places[index].IsNone) continue;
            var layer = new LoadedLayer(World.EntityOf(places[index]), _scope, TextOf(index)) { FileUuid = _found[index].Uuid, SceneFile = text.IsInstance ? null : text.Scene };
            layers.Add(layer, _options, isHere: !text.IsLeftOut, made.Find(each => each.Index == index).Made ?? [], _held.GetValueOrDefault(index));
            _hiding?.Add(layer);
        }
    }

    /// <summary>Reads of a layer that is left out what is there without it: its names, its place and that it is a layer.</summary>
    private bool ReadOutline(int index, EntityId entity, EntityId parent)
    {
        (_entityIndex, _entityStart) = (_found[index].Index, _found[index].Start);
        Mark(new() { Root = entity }, _found[index].Instance!);
        var json = new Utf8JsonReader(Whole[_entityStart..], HandWrittenJson.Reader);
        json.Read();
        var above = WithoutCircle(entity, _found[index].Parent.IsNil ? default : EntityOf(_found[index].Parent));
        if (!above.IsNone) World.Tree.SetParent(entity, above);
        else if (!parent.IsNone) World.Tree.SetParent(entity, parent);
        ReadOutline(ref json, entity);
        return !above.IsNone;
    }

    private void ReadOutline(ref Utf8JsonReader json, EntityId entity)
    {
        bool? on = null;
        Span<char> buffer = stackalloc char[MostKeyLength];
        while (NextField(ref json))
            if (IsOfOutline(json.GetString()!)) ReadKey(ref json, buffer, entity, instance: false, ref on);
            else json.Skip();
        if (on is { } given) Switch(entity, given);
    }

    /// <summary>Whether a key of a layer's object is there while the layer is away.</summary>
    internal static bool IsOfOutline(string key) =>
        key is Scene.NameKey or Scene.EnabledKey or Scene.GroupsKey or Scene.LayerKey || Array.IndexOf(PlaceComponents, key) >= 0;

    // ---- A layer that comes ------------------------------------------------------------------------

    /// <summary>Makes a layer from its text, an entity or a few a step, and what hangs in it: under its entity, which is there. Its
    /// <paramref name="scenes"/> are read already, and the links in it are put in <paramref name="links"/>.</summary>
    internal static IEnumerable<float> MakeLayer(LoadedLayer layer, SceneLoadOptions options, IReadOnlyDictionary<string, byte[]>? scenes, List<SceneLink> links)
    {
        var (world, scope, entity) = (layer.Entity.World, layer.Scope, layer.Entity.Id);
        if (layer.SceneFile is { } file)
        {
            var roots = new List<EntityId>();
            var reader = Reading();
            foreach (var step in reader.ReadLayerScene(file, entity, roots)) yield return step;
            reader.SayMissingParts();
            layer.Made.AddRange(roots);
        }
        else foreach (var step in ReadParts(layer.Text, entity)) yield return step;

        // What hangs in a part that has come may itself have parts that something hangs in.
        while (scope.Hung.Where(hung => !IsMade(hung) && IsIn(scope.Find(hung.Parent, world))).ToList() is { Count: > 0 } here)
            foreach (var hung in here)
            {
                foreach (var _ in ReadParts(hung.Text, default)) yield return 1;
                if (!IsMade(hung)) yield break;
            }

        SceneReader Reading(EntityId into = default) =>
            new(world, options, scope.Source, layer.Made, [scope.Source], scope.Instance, into, scope) { _isLayerComing = true, _links = links, _missingParts = [], Scenes = scenes };

        IEnumerable<float> ReadParts(string text, EntityId into)
        {
            var reader = Reading(into);
            foreach (var step in reader.ReadText(Encoding.UTF8.GetBytes($$"""{"{{Scene.Header}}":{{Scene.Version}},"{{Scene.EntitiesKey}}":[{{text}}]}"""), default)) yield return step;
            reader.SayMissingParts();
            if (scope.Instance is not null) world.ModuleOrAdd<SceneKept>().MarkLate(scope.Root, reader.Parts);
        }

        bool IsMade(HungEntities hung) => scope.Entities.TryGetValue(hung.Top, out var top) && world.Entities.IsAlive(top);
        bool IsIn(EntityId parent) => !parent.IsNone && (parent == entity || world.Tree.IsDescendantOf(parent, entity)) && !(world.TryGetModule<SceneLayers>(out var layers) && layers.IsAway(parent) && parent != entity);
    }

    /// <summary>The text of a layer as a scene, for what reads the files it names.</summary>
    internal static byte[] LayerDocument(LoadedLayer layer) => Encoding.UTF8.GetBytes(
        $$"""{"{{Scene.Header}}":{{Scene.Version}},"{{Scene.EntitiesKey}}":[{{string.Join(',', layer.Scope.Hung.Where(hung => hung.Parent == layer.FileUuid).Select(static hung => hung.Text).Prepend(layer.Text))}}]}""");

    // ---- Links into layers -------------------------------------------------------------------------

    /// <summary>Whether the field just read names entities, which a layer may bring or take.</summary>
    internal bool HasSeenLinks => _seen.Count > 0;

    /// <summary>Keeps the field from <paramref name="start"/>, its key, to where the reader is.</summary>
    internal void KeepLink(EntityId owner, string? component, Script? script, long start, in Utf8JsonReader json)
    {
        var field = Whole.Slice(_entityStart + (int)start, (int)(json.BytesConsumed - start));
        var name = Encoding.UTF8.GetString(field[1..(1 + field[1..].IndexOf((byte)'"'))]);
        _links!.Add(new(owner, component, script, name, Encoding.UTF8.GetString(field), [.. _seen], _scope));
        _seen.Clear();
    }

    /// <summary>Reads a link's field again as things stand now.</summary>
    internal static unsafe void ReadLink(GameWorld world, SceneLink link, SceneLoadOptions options)
    {
        using var noting = world.SceneResources.Note(options.Resources);
        var text = Encoding.UTF8.GetBytes($"{{{link.Field}}}");
        fixed (byte* whole = text)
        {
            var reader = new SceneReader(world, options, link.Scope.Source, [], [], scope: link.Scope);
            reader.PointAt(whole, text.Length);
            var json = new Utf8JsonReader(text, HandWrittenJson.Reader);
            json.Read();
            if (link.Component is { } component) SceneComponents.Find(component)?.Read(reader, link.Owner, ref json, overriding: true);
            else
                while (NextField(ref json)) reader.ReadField(ref json, link.Script!.ScriptType, link.Script);
        }
    }

    /// <summary>Makes a change to a part of the instance <paramref name="root"/> that a layer has brought by now.</summary>
    internal static unsafe void ReadLateChange(GameWorld world, EntityId root, string change, SceneScope scope, SceneLoadOptions options, List<SceneLink> links)
    {
        using var noting = world.SceneResources.Note(options.Resources);
        var text = Encoding.UTF8.GetBytes(change);
        fixed (byte* whole = text)
        {
            var reader = new SceneReader(world, options, scope.Source, [], [], scope: scope) { _links = links, _change = 0 };
            reader.PointAt(whole, text.Length);
            var json = new Utf8JsonReader(text, HandWrittenJson.Reader);
            json.Read();
            reader.ReadChange(ref json, root);
        }
    }
}
