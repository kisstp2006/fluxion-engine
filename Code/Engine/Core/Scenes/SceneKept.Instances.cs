// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>A file an entity is an instance of. A scene whose root is an instance itself, a variant, makes the entity one of both: of its own
/// file, and of the <see cref="Inner"/> one that this is made around.</summary>
/// <param name="source">As the scene names it that has the instance: <c>uid://…</c>, or its path in an old one.</param>
/// <param name="path">Where it was found: <c>res://lamp.json</c>.</param>
/// <param name="root">What the file calls the entity; nil for a model, which has no UUIDs.</param>
/// <param name="inner">The file that the root of this one is an instance of; null for none.</param>
public sealed class InstanceFile(string source, string path, Uuid root, InstanceFile? inner, string? name)
{
    public string Source { get; } = source;
    public string Path { get; } = path;
    public Uuid Root { get; } = root;
    public InstanceFile? Inner { get; } = inner;
    /// <summary>What the file calls its root, and so what an instance is called that has no name of its own; null for nothing.</summary>
    public string? Name { get; } = name;
}

// Which entities are instances of which files, and which of their parts each of those files made.
public sealed partial class SceneKept
{
    private readonly Dictionary<EntityId, InstanceFile> _instanceRoots = [];
    private readonly Dictionary<EntityId, InstancePart> _insideInstances = [];
    /// <summary>The file that added a part to the instance of another that its own root is; what is not here is of the innermost one.</summary>
    private readonly Dictionary<(EntityId Instance, EntityId Part), InstanceFile> _addedBy = [];
    /// <summary>Where a part of an instance stands in it, for the instances in a layer's own scene file: all that such a file made counts as the layer's.</summary>
    private readonly Dictionary<EntityId, InstancePart> _insideLayerFiles = [];
    /// <summary>The steps to a part by what the file at a path calls it, where the name says more than the one step to it: for a part of an instance inside the
    /// file's, or of the file that it is a variant of. A name is made of the steps, so they are the same in every instance.</summary>
    private readonly Dictionary<(string Path, Uuid InFile), InstanceSteps> _stepsTo = [];
    /// <summary>The instances whose parts were noted in <see cref="_stepsTo"/>: once for each, until a layer brings more.</summary>
    private readonly HashSet<EntityId> _named = [];

    /// <summary>Says that <paramref name="root"/> is an instance of <paramref name="file"/>, which made <paramref name="parts"/>: they come
    /// from that file, and are not written again. The file its root is an instance of, the <see cref="InstanceFile.Inner"/> one, was marked before.</summary>
    internal void MarkInstance(EntityId root, InstanceFile file, List<InstancePart> parts)
    {
        _instanceRoots[root] = file;
        _named.Remove(root);
        // An instance inside another is marked first, so that its parts end as the outer one's.
        foreach (var (entity, steps) in parts)
        {
            if (entity == root) continue;
            if (file.Inner is not null && !(_insideInstances.TryGetValue(entity, out var before) && before.Entity == root)) _addedBy[(root, entity)] = file;
            _insideLayerFiles.Remove(entity);
            _insideInstances[entity] = new(root, steps);
        }
    }

    /// <summary>An entity that is there is to be made an instance: what it was one of before does not count.</summary>
    internal void UnmarkInstance(EntityId root) => _instanceRoots.Remove(root);

    /// <summary>Marks what a layer's own scene file made below <paramref name="layer"/>: it is of that file, and not written with the scene
    /// that has the layer.</summary>
    internal void MarkLayer(EntityId layer, List<EntityId> made)
    {
        foreach (var entity in made)
        {
            if (_insideInstances.TryGetValue(entity, out var place) && place.Steps is not null) _insideLayerFiles[entity] = place;
            _insideInstances[entity] = new(layer, null);
        }
    }

    /// <summary>Marks parts that a layer in the instance <paramref name="root"/> brought, their steps counted from that root: they are
    /// parts of the outermost instance around it.</summary>
    internal void MarkLate(EntityId root, List<InstancePart> parts)
    {
        var isInside = TryPlaceOf(root, out var place);
        var isInLayerFile = _insideLayerFiles.TryGetValue(root, out var there) || isInside && place.Steps is null;
        _named.Clear();
        foreach (var (entity, steps) in parts)
        {
            _insideInstances[entity] = isInside ? new(place.Entity, place.Steps?.Then(steps) ?? steps) : new(root, steps);
            if (isInLayerFile) _insideLayerFiles[entity] = there.Steps is null ? new(root, steps) : new(there.Entity, there.Steps.Then(steps));
        }
    }

    /// <summary>The scene an entity is an instance of, as the scene it is in names it, or null.</summary>
    public string? InstanceOf(EntityId entity) => FileOf(entity)?.Source;

    /// <summary>The file an entity is an instance of, with those that one is made around; null for none.</summary>
    public InstanceFile? FileOf(EntityId entity) => _instanceRoots.TryGetValue(entity, out var file) && World.Entities.IsAlive(entity) ? file : null;

    /// <summary>The files that something in the world is an instance of, each as its <see cref="InstanceFile.Path"/>.</summary>
    public HashSet<string> InstancedFiles()
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (root, outermost) in _instanceRoots)
            for (var file = World.Entities.IsAlive(root) ? outermost : null; file is not null && files.Add(file.Path); file = file.Inner) ;
        return files;
    }

    /// <summary>All that are instances of a file, those inside others too, and of files that are made around that one: with what that file
    /// is to each.</summary>
    /// <param name="path">As <see cref="InstanceFile.Path"/>.</param>
    public IEnumerable<(EntityId Root, InstanceFile File)> InstancesOf(string path)
    {
        foreach (var (root, outermost) in _instanceRoots)
            for (var file = outermost; file is not null; file = file.Inner)
                if (file.Path == path && World.Entities.IsAlive(root))
                {
                    yield return (root, file);
                    break;
                }
    }

    internal bool IsInsideInstance(EntityId entity) => _insideInstances.ContainsKey(entity);

    /// <summary>The outermost instance an entity is a part of, and its steps from there.</summary>
    internal bool TryPlaceOf(EntityId entity, out InstancePart place) => _insideInstances.TryGetValue(entity, out place);

    /// <summary>The root of the outermost instance <paramref name="part"/> comes from; none for what no instance made.</summary>
    public EntityId InstanceAround(EntityId part) => TryPlaceOf(part, out var place) ? place.Entity : default;

    /// <summary>The UUID <paramref name="part"/> of an instance has in another instance of the same file, whose UUID is
    /// <paramref name="instance"/>: what a copy's changes name it by. Null for what no instance made.</summary>
    public Uuid? UuidInCopy(EntityId part, Uuid instance) => TryPlaceOf(part, out var place) ? place.Steps?.From(instance) : null;

    /// <summary>The UUID that an entity of a scene opened by itself has in an instance of that scene.</summary>
    /// <param name="root">What the rest of the scene hangs from, which is the instance itself there.</param>
    /// <param name="instance">The UUID of the instance.</param>
    public Uuid UuidInInstance(EntityId entity, EntityId root, Uuid instance) => NameInInstances(entity, root)(instance);

    /// <summary>As <see cref="UuidInInstance"/>, for many instances: what is given is asked with the UUID of each, also when the scene is there no
    /// more.</summary>
    public Func<Uuid, Uuid> NameInInstances(EntityId entity, EntityId root)
    {
        if (entity == root) return static instance => instance;
        if (TryPlaceOf(entity, out var place) && place.Steps is { } steps)
        {
            var outer = NameInInstances(place.Entity, root);
            return instance => steps.From(outer(instance));
        }
        return InstanceSteps.Of(World.Tree.UuidOrNew(entity), null).From;
    }

    /// <summary>The UUID <paramref name="part"/> has in a file that <paramref name="instance"/> is made from, as that file sees it when it is
    /// opened by itself: how a change is taken over from an instance into its file. The instance may be one inside another. Null for what
    /// is not in that file, and for the parts of a model, whose file has no UUIDs.</summary>
    /// <param name="file">One of those that <see cref="FileOf"/> gives; the outermost where none is said.</param>
    public Uuid? UuidInFileOf(EntityId instance, EntityId part, InstanceFile? file = null)
    {
        if (FileOf(instance) is not { } outermost) return null;
        file ??= outermost;
        if (part == instance) return file.Root.IsNil ? null : file.Root;
        if (StepsIn(instance, part) is not { } steps) return null;
        var maker = FileOf(instance, part);
        if (maker == file) return steps.InFile;
        for (var at = file; at is not null; at = at.Inner)
            if (at == maker) return file.Root.IsNil ? null : steps.From(file.Root);
        // One that a file around this one adds.
        return null;
    }

    /// <summary>Which of the files that <paramref name="instance"/> is made from brought <paramref name="part"/>: a variant adds things to what the
    /// file has that it is a variant of. Null for what is not in the instance.</summary>
    public InstanceFile? FileOf(EntityId instance, EntityId part)
    {
        var file = FileOf(instance);
        if (file is null || part != instance && StepsIn(instance, part) is null) return null;
        if (part != instance && _addedBy.TryGetValue((instance, part), out var added)) return added;
        while (file.Inner is not null) file = file.Inner;
        return file;
    }

    /// <summary>The outermost instance that made an entity and its steps from there, also of one in a layer's own scene file.</summary>
    private bool TryStandsIn(EntityId entity, out InstancePart place) => _insideLayerFiles.TryGetValue(entity, out place) || TryPlaceOf(entity, out place);

    /// <summary>The steps from an instance, which may be one inside another, to a part of it; null for what is not in it.</summary>
    private InstanceSteps? StepsIn(EntityId instance, EntityId part)
    {
        if (!TryStandsIn(part, out var place) || place.Steps is not { } steps) return null;
        if (place.Entity == instance) return steps;
        return TryStandsIn(instance, out var outer) && outer.Entity == place.Entity && outer.Steps is { } toInstance ? steps.Behind(toInstance) : null;
    }

    /// <summary>The entity that a scene's file calls <paramref name="inFile"/>, found from one that the file is of: how a file beside a prefab, as a movement
    /// made for it, names the prefab's things and means those of each instance. The instances that <paramref name="near"/> is, was made in or hangs in are asked, also those inside
    /// others and with the names of a file that theirs is a variant of; then the world. None for what is not there, or not yet, as a layer may bring it later: keep what is
    /// found, and ask again once it is gone.</summary>
    /// <param name="near">One of the same instance, as the root of it; none where there is only the world to ask.</param>
    /// <param name="inFile">The UUID as it is seen when the file is opened by itself.</param>
    public EntityId FindAsFileCalls(EntityId near, Uuid inFile)
    {
        if (inFile.IsNil) return default;
        var found = default(EntityId);
        foreach (var instance in InstancesAround(near))
            if (!(found = FindInInstance(instance, inFile)).IsNone) break;
        if (found.IsNone) found = World.Tree.FindUuid(inFile);
        return IsStillMade(found, near) ? default : found;
    }

    private EntityId FindInInstance(EntityId instance, Uuid inFile)
    {
        for (var file = FileOf(instance); file is not null; file = file.Inner)
            if (file.Root == inFile) return instance;
        var uuid = World.Tree.UuidOrNew(instance);
        var found = World.Tree.FindUuid(InstanceSteps.OneStep(uuid, inFile));
        if (found.IsNone) found = FindByNames();
        if (found.IsNone && _named.Add(instance))
        {
            LearnNames(instance);
            found = FindByNames();
        }
        return found;

        EntityId FindByNames()
        {
            for (var file = FileOf(instance); file is not null; file = file.Inner)
                if (_stepsTo.TryGetValue((file.Path, inFile), out var steps)) return World.Tree.FindUuid(steps.From(uuid));
            return default;
        }
    }

    /// <summary>Whether something is still being made, by a scene or a layer on its way: then it is there only for what is made with it.</summary>
    private bool IsStillMade(EntityId entity, EntityId near)
    {
        if (World.Tree.IsHidden(entity)) return !World.Tree.IsHidden(near);
        if (!World.TryGetModule<SceneLayers>(out var layers)) return false;
        for (var above = World.Tree.ParentOf(entity); !above.IsNone; above = World.Tree.ParentOf(above))
            if (layers.IsHiding(above)) return !World.Tree.IsDescendantOf(near, above);
        return false;
    }

    /// <summary>The instances that an entity is the root of, hangs in, or was made in wherever it hangs now.</summary>
    private List<EntityId> InstancesAround(EntityId entity)
    {
        var around = new List<EntityId>();
        for (var at = entity; !at.IsNone; at = World.Tree.ParentOf(at)) Add(at);
        if (!TryStandsIn(entity, out var place)) return around;
        Add(place.Entity);
        // Each step but the last leads to an instance inside the one before.
        var uuid = World.Tree.UuidOrNew(place.Entity);
        for (var steps = place.Steps; steps is not null; steps = steps.Rest) Add(World.Tree.FindUuid(uuid = steps.First.From(uuid)));
        return around;

        void Add(EntityId at)
        {
            if (!at.IsNone && _instanceRoots.ContainsKey(at) && !around.Contains(at)) around.Add(at);
        }
    }

    /// <summary>Notes the steps to each part of an instance by what the instance's files call it.</summary>
    private void LearnNames(EntityId instance)
    {
        var outermost = TryStandsIn(instance, out var place) && place.Steps is not null ? place.Entity : instance;
        foreach (var places in (ReadOnlySpan<Dictionary<EntityId, InstancePart>>)[_insideInstances, _insideLayerFiles])
            foreach (var (part, at) in places)
            {
                if (at.Entity != outermost || StepsIn(instance, part) is not { } steps) continue;
                for (var file = FileOf(instance); file is not null; file = file.Inner)
                    if (UuidInFileOf(instance, part, file) is { } name && !(steps.IsLast && steps.InFile == name)) _stepsTo[(file.Path, name)] = steps;
            }
    }

    /// <summary>The names from an instance to a part of it as they stand beside its UUID in a scene, for people: <c>Arm/Lamp#2</c>.</summary>
    public string PathIn(EntityId instance, EntityId part)
    {
        var path = "";
        for (var at = part; at != instance && !at.IsNone; at = World.Tree.ParentOf(at))
            path = path.Length == 0 ? StepOf(at) : SceneInstancers.Join(StepOf(at), path);
        return path;
    }

    private string StepOf(EntityId entity)
    {
        var taken = new HashSet<string>();
        foreach (var child in World.Tree.ChildrenOf(World.Tree.ParentOf(entity)))
            if (SceneInstancers.StepOf(child.Name, taken) is var step && child.Id == entity) return step;
        return "";
    }

    /// <summary>Has an instance be of the scene itself and follow its file no longer: all it had from there is its own now, and its parts are
    /// entities like any other, with the UUIDs they had. An instance inside it stays one, with what the file changed in it as its differences;
    /// and where the file's own root is an instance, a variant's, it is one of that.</summary>
    /// <exception cref="InvalidOperationException">It is no instance, or a part of another, which is to be made the scene's own before.</exception>
    public void MakeOwn(EntityId instance)
    {
        if (FileOf(instance) is not { } file) throw new InvalidOperationException("only an instance of a scene or a model can be made the scene's own");
        if (IsInsideInstance(instance)) throw new InvalidOperationException("an instance inside another is of that one's file, and is made the scene's own after it");
        var parts = _insideInstances.Where(part => part.Value.Entity == instance && World.Entities.IsAlive(part.Key)).Select(static part => part.Key).ToList();
        NameTextsAsHere(instance, file, parts);
        var instanceUuid = World.Tree.UuidOrNew(instance);
        // Those that the file has itself, by what they are called here: what else there is is inside of one of these.
        var own = new Dictionary<Uuid, EntityId>();
        var inner = new List<EntityId>();
        foreach (var part in parts)
        {
            if (file.Inner is not null && _addedBy.GetValueOrDefault((instance, part)) != file) continue;
            _addedBy.Remove((instance, part));
            if (_insideInstances[part].Steps is { IsLast: true } step) own[step.From(instanceUuid)] = part;
            else inner.Add(part);
        }
        foreach (var part in own.Values) _insideInstances.Remove(part);
        foreach (var part in inner)
            if (_insideInstances[part].Steps is { } steps && own.TryGetValue(steps.First.From(instanceUuid), out var holder)) _insideInstances[part] = new(holder, steps.Rest);
            else _insideInstances.Remove(part);
        _named.Clear();
        foreach (var changed in own.Values.Append(instance))
        {
            // They are of parts that are not there, by names that nothing has here.
            _lostChanges.Remove(changed);
            foreach (var key in InstanceKeys) _asRead.Remove((changed, key));
        }
        if (file.Inner is { } next) _instanceRoots[instance] = next;
        else _instanceRoots.Remove(instance);
    }

    /// <summary>Has a part of an instance be the world's own with all below it, so that it can be written by itself, until what is given is let go of.</summary>
    internal IDisposable OwnForNow(EntityId part)
    {
        var before = new Before(this);
        while (TryPlaceOf(part, out var place) && FileOf(place.Entity) is not null) MakeOwn(place.Entity);
        return before;
    }

    /// <summary>All that <see cref="MakeOwn"/> changes as it was, which it is again in the end.</summary>
    private sealed class Before(SceneKept kept) : IDisposable
    {
        private readonly Dictionary<EntityId, InstanceFile> _roots = new(kept._instanceRoots);
        private readonly Dictionary<EntityId, InstancePart> _inside = new(kept._insideInstances);
        private readonly Dictionary<(EntityId, EntityId), InstanceFile> _addedBy = new(kept._addedBy);
        private readonly Dictionary<EntityId, List<string>> _lostChanges = new(kept._lostChanges);
        private readonly Dictionary<(EntityId, string), string> _asRead = new(kept._asRead);
        // The texts are changed in their lists.
        private readonly Dictionary<EntityId, List<KeyValuePair<string, string>>> _unknown = kept._unknown.ToDictionary(static each => each.Key, static each => each.Value.ToList());
        private readonly Dictionary<EntityId, List<string>> _unknownScripts = kept._unknownScripts.ToDictionary(static each => each.Key, static each => each.Value.ToList());

        public void Dispose()
        {
            Give(_roots, kept._instanceRoots);
            Give(_inside, kept._insideInstances);
            Give(_addedBy, kept._addedBy);
            Give(_lostChanges, kept._lostChanges);
            Give(_asRead, kept._asRead);
            Give(_unknown, kept._unknown);
            Give(_unknownScripts, kept._unknownScripts);
        }

        private static void Give<TKey, TValue>(Dictionary<TKey, TValue> was, Dictionary<TKey, TValue> now) where TKey : notnull
        {
            now.Clear();
            foreach (var (key, value) in was) now[key] = value;
        }
    }

    /// <summary>What is kept as a file's text names others as that file does: it is given the names they have here.</summary>
    private void NameTextsAsHere(EntityId instance, InstanceFile file, List<EntityId> parts)
    {
        if (!parts.Append(instance).Any(part => _unknown.ContainsKey(part) || _unknownScripts.ContainsKey(part))) return;
        var names = new Dictionary<Uuid, Uuid>();
        foreach (var part in parts.Append(instance))
            if (UuidInFileOf(instance, part, file) is { } name) names[name] = World.Tree.UuidOrNew(part);
        foreach (var part in parts.Append(instance))
        {
            if (_unknownScripts.TryGetValue(part, out var scripts))
                for (var index = 0; index < scripts.Count; index++) scripts[index] = SceneText.Renamed(scripts[index], names);
            if (_unknown.TryGetValue(part, out var components))
                for (var index = 0; index < components.Count; index++) components[index] = new(components[index].Key, SceneText.Renamed(components[index].Value, names));
        }
    }

    /// <summary>The roots of the instances that are no part of another.</summary>

    internal IEnumerable<(EntityId Root, string Path)> Instances =>
        _instanceRoots.Where(held => World.Entities.IsAlive(held.Key) && !IsInsideInstance(held.Key)).Select(static held => (held.Key, held.Value.Source));

    private void PruneInstances(Fluxion.Ecs.World entities)
    {
        foreach (var dead in _instanceRoots.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _instanceRoots.Remove(dead);
        foreach (var dead in _insideInstances.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _insideInstances.Remove(dead);
        foreach (var dead in _insideLayerFiles.Keys.Where(entity => !entities.IsAlive(entity)).ToList()) _insideLayerFiles.Remove(dead);
        _named.RemoveWhere(entity => !entities.IsAlive(entity));
        foreach (var dead in _addedBy.Keys.Where(held => !entities.IsAlive(held.Part)).ToList()) _addedBy.Remove(dead);
    }
}
