// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Nodes;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Id;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

/// <summary>The layers of a world's scenes (<see cref="SceneLayer"/>), made when a viewpoint comes near and let go when all are
/// far. The current cameras are viewpoints by themselves, in 2D and 3D; a game adds its players, or whatever else must have
/// the world around it. Files are read beside the frames, the nearest layer first, and each frame makes entities for no longer
/// than <see cref="MakingTime"/>.
/// <code>
/// var layers = World.Module&lt;SceneLayers&gt;();
/// using var readying = layers.ReadyAt(farAway);          // each frame, until readying.IsReady: bar.Value = readying.Progress
/// player.Transform.Position = farAway;
/// </code></summary>
public sealed class SceneLayers : WorldModule
{
    private readonly List<(LoadedLayer Layer, SceneLoadOptions Options)> _layers = [];
    private readonly Dictionary<EntityId, LoadedLayer> _byEntity = [];
    private readonly Dictionary<(EntityId Owner, string? Component, Script? Script, string Key), SceneLink> _links = [];
    private readonly List<LateChange> _changes = [];
    private readonly List<(LoadedLayer Layer, SceneLoadOptions Options)> _wanted = [];
    private readonly List<GameEntity> _viewpoints = [];
    private readonly List<LayerReadying> _readying = [];
    private readonly List<Vector3> _at3D = [];
    private readonly List<Vector2> _at2D = [];
    private Transforms3D _transforms = null!;
    private Viewpoint3D _seen3D = null!;
    private Viewpoint2D _seen2D = null!;
    private Transforms2D _transforms2D = null!;

    /// <summary>For how long each frame may take in what was read and make entities. At least one step is made, however short
    /// it is. As the project says, until it is set.</summary>
    public TimeSpan MakingTime { get; set; }

    /// <summary>How many layers are read at a time: as the project says, until it is set.</summary>
    public int ReadAtOnce { get; set; }

    /// <summary>Whether the cameras the world is seen through count as viewpoints.</summary>
    public bool FollowsCameras { get; set; } = true;

    /// <summary>All of them, there or not.</summary>
    public IEnumerable<LoadedLayer> Layers => _layers.Select(static held => held.Layer);

    /// <summary>The layer that hangs from <paramref name="entity"/>; null for an entity that is none.</summary>
    public LoadedLayer? Of(GameEntity entity) => _byEntity.GetValueOrDefault(entity.Id);

    /// <summary>Has the layers around <paramref name="entity"/> be there, wherever it goes: a player no camera follows.</summary>
    public void AddViewpoint(GameEntity entity)
    {
        if (!_viewpoints.Contains(entity)) _viewpoints.Add(entity);
    }

    public void RemoveViewpoint(GameEntity entity) => _viewpoints.Remove(entity);

    /// <summary>Has the layers around a place be there before anyone is, as if one stood there, until what this gives is disposed
    /// of: before a jump. In 2D the first two numbers count.</summary>
    public LayerReadying ReadyAt(Vector3 place)
    {
        var readying = new LayerReadying(this, place);
        _readying.Add(readying);
        return readying;
    }

    internal void Forget(LayerReadying readying) => _readying.Remove(readying);

    protected override void Initialize()
    {
        var settings = World.State?.Application.Settings<LoadingSettings>() ?? new LoadingSettings();
        (MakingTime, ReadAtOnce) = (settings.LayerTime, settings.LayersReadAtOnce);
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _seen3D = World.ModuleOrAdd<Viewpoint3D>();
        _seen2D = World.ModuleOrAdd<Viewpoint2D>();
        _transforms2D = World.ModuleOrAdd<Transforms2D>();
        World.AddSystem(new ComingAndGoing(this));
    }

    /// <summary>Runs once a frame, paused or not: a loading screen may pause the world.</summary>
    [RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
    internal sealed class ComingAndGoing(SceneLayers layers) : GameSystem
    {
        protected override void Update() => layers.GoOn();
    }

    // ---- What the reader and the writer of scenes ask --------------------------------------------------

    internal void Add(LoadedLayer layer, SceneLoadOptions options, bool isHere, List<EntityId> made, HeldResources? held)
    {
        layer.State = isHere ? LayerState.Here : LayerState.Away;
        layer.Made = made;
        layer.Held = held ?? layer.Held;
        // What an instance's own file gave it does not stay when that goes.
        var entity = layer.Entity;
        layer.Groups = isHere ? GroupsIn(layer.Text) : [.. World.Tree.GroupsOf(entity.Id)];
        layer.IsOn = layer.WasOn = entity.Enabled;
        layer.Places = PlacesOf(layer);
        layer.Said = SaidOf(layer);
        _layers.Add((layer, options));
        _byEntity[entity.Id] = layer;
    }

    /// <summary>Whether the entity is a layer of which nothing is there, or not all.</summary>
    internal bool IsAway(EntityId entity) => _byEntity.TryGetValue(entity, out var layer) && !layer.IsHere;

    /// <summary>The layer of the entity while it is not there; null else.</summary>
    internal LoadedLayer? AwayAt(EntityId entity) => _byEntity.TryGetValue(entity, out var layer) && !layer.IsHere ? layer : null;

    internal bool IsHiding(EntityId entity) => _byEntity.TryGetValue(entity, out var layer) && layer.State == LayerState.Making;

    internal void WhenShown(EntityId entity, bool on) => _byEntity[entity].IsOn = on;

    /// <summary>The entities that hang in layers which are away, as a scene has them.</summary>
    internal IEnumerable<HungEntities> HungAway
    {
        get
        {
            var away = _layers.Select(static held => held.Layer.Scope).Distinct().Where(static scope => scope.Instance is null)
                .SelectMany(scope => scope.Hung.Where(hung => IsHungAway(hung, scope))).ToList();
            return away.Where(hung => !away.Exists(other => other != hung && Array.IndexOf(other.Entities, hung.Top) >= 0));
        }
    }

    private bool IsHungAway(HungEntities hung, SceneScope scope)
    {
        if (scope.Entities.TryGetValue(hung.Top, out var top) && World.Entities.IsAlive(top)) return IsUnderAway(top);
        var parent = scope.Find(hung.Parent, World);
        return parent.IsNone || IsUnderAway(parent);
    }

    /// <summary>Whether an entity hangs in a layer that is not all there, or is one.</summary>
    internal bool IsUnderAway(EntityId entity)
    {
        for (var at = entity; !at.IsNone; at = World.Tree.ParentOf(at))
            if (IsAway(at)) return true;
        return false;
    }

    /// <summary>Whether a layer that is still being made has made the entity.</summary>
    internal bool IsHalfMade(EntityId entity) => _layers.Exists(held => held.Layer.State == LayerState.Making && held.Layer.Made.Contains(entity));

    /// <summary>Whether any link of the entity may be empty until a layer comes.</summary>
    internal bool HasEmptyLinks(EntityId owner)
    {
        foreach (var link in _links.Values)
            if (link.IsEmpty && link.Owner == owner) return true;
        return false;
    }

    /// <summary>The links of a component or a script that are empty until a layer comes, for the scene to be written with them.</summary>
    internal IEnumerable<SceneLink> EmptyLinksOf(EntityId owner, string? component, Script? script) =>
        _links.Count == 0 ? [] : _links.Values.Where(link => link.IsEmpty && link.Owner == owner && link.Component == component && link.Script == script
            && TextNow(link) == link.Left);

    // ---- Changes to parts that come later -------------------------------------------------------------

    /// <summary>A change of a scene's to a part of the instance <paramref name="Root"/> that a layer inside it brings.</summary>
    private sealed record LateChange(EntityId Root, Uuid Instance, Uuid Part, string Json, SceneScope Scope)
    {
        /// <summary>The part while the change is made; none while its layer is away.</summary>
        public EntityId Made;
    }

    /// <summary>Whether a scene changes a part of an instance that a layer inside it is still to bring.</summary>
    /// <param name="part">As the scene names it.</param>
    public bool IsAwaited(EntityId instance, Uuid part) => _changes.Exists(change => change.Made.IsNone && change.Root == instance && change.Part == part);

    /// <summary>Takes a change to a part that is not there; false when no layer that is away hangs from the instance.</summary>
    internal bool TakeChange(EntityId root, Uuid part, string json, SceneScope scope)
    {
        if (!_layers.Exists(held => IsAway(held.Layer.Entity.Id) && World.Tree.IsDescendantOf(held.Layer.Entity.Id, root))) return false;
        var instance = scope.Entities.FirstOrDefault(known => known.Value == root).Key;
        if (!instance.IsNil) _changes.Add(new(root, instance, part, json, scope));
        return true;
    }

    private void MakeLateChanges(LoadedLayer layer, SceneLoadOptions options, List<SceneLink> links)
    {
        _changes.RemoveAll(change => !World.Entities.IsAlive(change.Root));
        var waiting = _changes.Where(change => change.Made.IsNone && World.Tree.IsDescendantOf(layer.Entity.Id, change.Root)).ToList();
        if (waiting.Count == 0) return;
        var kept = World.ModuleOrAdd<SceneKept>();
        foreach (var root in waiting.GroupBy(static change => (change.Root, change.Instance)))
        {
            var parts = new Dictionary<Uuid, EntityId>();
            foreach (var (part, place) in kept.Parts)
                if (place.Entity == root.Key.Root && place.Steps is { } steps && World.Entities.IsAlive(part)) parts[steps.From(root.Key.Instance)] = part;
            foreach (var change in root)
            {
                if (!parts.TryGetValue(change.Part, out var part)) continue;
                kept.DropChange(change.Root, change.Json);
                change.Scope.Entities[change.Part] = change.Made = part;
                SceneReader.ReadLateChange(World, change.Root, change.Json, change.Scope, options, links);
            }
        }
    }

    /// <summary>The changes whose parts are gone wait again.</summary>
    private void KeepLateChanges()
    {
        foreach (var change in _changes)
        {
            if (change.Made.IsNone || World.Entities.IsAlive(change.Made) || !World.Entities.IsAlive(change.Root)) continue;
            change.Made = default;
            World.ModuleOrAdd<SceneKept>().KeepChange(change.Root, change.Json);
        }
    }

    // ---- Links ---------------------------------------------------------------------------------------

    /// <summary>Takes the links just read that point into a layer, or at nothing that is there.</summary>
    internal void Take(List<SceneLink> links)
    {
        foreach (var link in links)
        {
            var targets = link.Targets.Select(target => link.Scope.Find(target, World)).ToList();
            // A later reading of the field, by the scene that has the instance, is the one that counts.
            var key = (link.Owner, link.Component, link.Script, link.Key);
            _links.Remove(key);
            link.IsEmpty = targets.Exists(static target => target.IsNone);
            if (!link.IsEmpty && !targets.Exists(target => LayerAround(target) is not null)) continue;
            if (TextNow(link) is not { } now) continue;
            link.Left = now;
            _links[key] = link;
        }
    }

    private LoadedLayer? LayerAround(EntityId entity)
    {
        for (var at = World.Tree.ParentOf(entity); !at.IsNone; at = World.Tree.ParentOf(at))
            if (_byEntity.TryGetValue(at, out var layer)) return layer;
        return null;
    }

    /// <summary>What the link's field holds now; null when its owner or the component is gone.</summary>
    private string? TextNow(SceneLink link)
    {
        if (!World.Entities.IsAlive(link.Owner) || link.Script is { Stopped: true }) return null;
        var text = link.Script is { } script ? SceneParts.AllOf(script, World) : SceneParts.GetAll(World.EntityOf(link.Owner), link.Component!);
        return text is null ? null : JsonNode.Parse(text)?[link.Key]?.ToJsonString() ?? "";
    }

    /// <summary>Fills the empty links that can be filled now.</summary>
    private void FillLinks(SceneLoadOptions options)
    {
        foreach (var (key, link) in _links.ToList())
            if (!World.Entities.IsAlive(link.Owner) || link.Script is { Stopped: true }) _links.Remove(key);
            else if (link.IsEmpty && link.Targets.Any(target => !link.Scope.Find(target, World).IsNone)) Refresh(link, options);
    }

    private void Refresh(SceneLink link, SceneLoadOptions options)
    {
        // The game has given the field something else: it is its own from now on.
        if (TextNow(link) != link.Left)
        {
            _links.Remove((link.Owner, link.Component, link.Script, link.Key));
            return;
        }
        ReadAgain(link, options);
    }

    private SceneLayer SaidOf(LoadedLayer layer) => layer.Entity.TryGet<SceneLayer>(out var said) ? said.Value : default;

    private void ReadAgain(SceneLink link, SceneLoadOptions options)
    {
        SceneReader.ReadLink(World, link, options);
        link.IsEmpty = link.Targets.Any(target => link.Scope.Find(target, World).IsNone);
        link.Left = TextNow(link) ?? "";
    }

    // ---- Coming and going ------------------------------------------------------------------------------

    private void GoOn()
    {
        for (var at = _layers.Count - 1; at >= 0; at--)
            if (!_layers[at].Layer.Entity.IsAlive) Drop(at);
        if (_layers.Count == 0) return;
        FindViewpoints();
        foreach (var (layer, _) in _layers)
        {
            if (layer.IsHeldBack) continue;
            layer.Said = SaidOf(layer);
            layer.Distance = DistanceTo(layer);
            layer.WasNear |= layer.Distance <= layer.Said.Within;
        }

        // From the last, as those inside a layer come behind it and go before it.
        _wanted.Clear();
        for (var at = _layers.Count - 1; at >= 0; at--)
        {
            var (layer, options) = _layers[at];
            if (layer.IsHeldBack) continue;
            var isWanted = Wants(layer);
            if (layer.State == LayerState.Going) LetGo(layer, options);
            else if (layer.State != LayerState.Away && !isWanted) Leave(layer);
            else if (layer.State != LayerState.Here && isWanted) _wanted.Add((layer, options));
        }
        if (_wanted.Count > 0) MakeWanted();
        foreach (var readying in _readying) readying.See(Around(readying.Place));
    }

    private void MakeWanted()
    {
        // One whose entity went with the layer around it is not made any more.
        var wanted = _wanted.Where(static held => held.Layer.Entity.IsAlive).OrderBy(static held => held.Layer.Distance).ToList();
        var reading = wanted.Count(static held => held.Layer.State == LayerState.Reading);
        foreach (var (layer, options) in wanted)
            if (layer.State == LayerState.Away && layer.Error is null && reading < Math.Max(ReadAtOnce, 1))
            {
                layer.Files = options.Files is { } files ? new FilesOnTheirWay(SceneReader.LayerDocument(layer), files, options.Resources, options.Readiers, isLayer: true, leavesLayers: true) : null;
                layer.State = LayerState.Reading;
                reading++;
            }

        var until = Stopwatch.GetTimestamp() + (long)(MakingTime.TotalSeconds * Stopwatch.Frequency);
        // One that is being made is made to its end first.
        foreach (var (layer, options) in wanted.OrderBy(static held => held.Layer.State == LayerState.Making ? 0 : 1))
        {
            if (layer.State is not (LayerState.Reading or LayerState.Making)) continue;
            if (!GoOnWith(layer, options, until) && Stopwatch.GetTimestamp() >= until) break;
        }
    }

    /// <summary>The layers wanted at a place, by its distance alone.</summary>
    private IEnumerable<LoadedLayer> Around(Vector3 place) =>
        _layers.Select(static held => held.Layer).Where(layer => layer.Said.Load == LayerLoad.Near && DistanceFrom(layer, place, new(place.X, place.Y)) <= layer.Said.Within);

    private void Drop(int at)
    {
        var layer = _layers[at].Layer;
        Stop(layer);
        _linksOf.Remove(layer);
        // Gone as it was made: what hangs from it went with it.
        layer.Held.LetGo();
        layer.State = LayerState.Away;
        _byEntity.Remove(layer.Entity.Id);
        _layers.RemoveAt(at);
    }

    /// <summary>Whether the layer is to be there. One that could not be made is tried again once it was not wanted.</summary>
    private bool Wants(LoadedLayer layer)
    {
        var isWanted = IsWanted(layer);
        if (!isWanted) layer.Error = null;
        return isWanted;
    }

    private bool IsWanted(LoadedLayer layer)
    {
        if (layer.IsWanted) return true;
        var said = layer.Said;
        if (said.Load == LayerLoad.ByCode) return layer.State is LayerState.Here && said.FromStart && !layer.WasNear;
        if (said.Load == LayerLoad.Always) return true;
        if (layer.State is LayerState.Here && said.FromStart && !layer.WasNear) return true;
        // Nothing sees the world, as in a menu before the game: all stays as it is.
        if (_at2D.Count + _at3D.Count == 0) return layer.State != LayerState.Away;
        return layer.Distance <= (layer.State == LayerState.Away ? said.Within : said.LetGoDistance);
    }

    private void FindViewpoints()
    {
        _at2D.Clear();
        _at3D.Clear();
        if (FollowsCameras)
        {
            if (_seen3D.TryFind(out var placed)) _at3D.Add(placed.Position);
            if (_seen2D.TryFind(out var middle)) _at2D.Add(middle);
        }
        _viewpoints.RemoveAll(static entity => !entity.IsAlive);
        foreach (var entity in _viewpoints)
            if (_transforms.TryWorldTransform(entity.Id, out var placed)) _at3D.Add(placed.Position);
            else if (_transforms2D.TryWorldTransform(entity.Id, out var flat)) _at2D.Add(flat.Position);
        foreach (var readying in _readying)
        {
            _at3D.Add(readying.Place);
            _at2D.Add(new(readying.Place.X, readying.Place.Y));
        }
    }

    private float DistanceTo(LoadedLayer layer)
    {
        var nearest = float.PositiveInfinity;
        for (var at = 0; at < Math.Max(_at3D.Count, _at2D.Count); at++)
            nearest = MathF.Min(nearest, DistanceFrom(layer, at < _at3D.Count ? _at3D[at] : null, at < _at2D.Count ? _at2D[at] : null));
        return nearest;
    }

    /// <summary>How far a place is from the layer's box, in 3D for a layer that stands in 3D, else in 2D.</summary>
    private float DistanceFrom(LoadedLayer layer, Vector3? at3D, Vector2? at2D)
    {
        var (said, stands) = (layer.Said, layer.State == LayerState.Making ? layer.Stands : StandingOf(layer.Entity.Id));
        if (!stands.IsIn2D) return at3D is { } place ? said.DistanceTo(place, stands.Position, stands.Rotation, stands.Scale) : float.PositiveInfinity;
        return at2D is not { } flat ? float.PositiveInfinity
            : (said with { Middle = said.Middle with { Z = 0 } }).DistanceTo(new(flat, 0), stands.Position, stands.Rotation, stands.Scale);
    }

    private LayerStanding StandingOf(EntityId entity)
    {
        if (_transforms2D.TryWorldTransform(entity, out var flat))
            return new(true, new(flat.Position, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, flat.Rotation), new(flat.ScaleX, flat.ScaleY, 1));
        return _transforms.TryWorldTransform(entity, out var placed) ? new(false, placed.Position, placed.Rotation, placed.Scale)
            : new(false, Vector3.Zero, Quaternion.Identity, Vector3.One);
    }

    /// <summary>Goes on reading or making the layer until <paramref name="until"/>: whether it is done with.</summary>
    private bool GoOnWith(LoadedLayer layer, SceneLoadOptions options, long until)
    {
        try
        {
            if (layer.State == LayerState.Reading)
            {
                if (layer.Files is { } files && !files.Ready(Left(until))) return false;
                Begin(layer, options);
            }
            do
                if (!layer.Held.While(options.Resources, layer.Steps!.MoveNext))
                {
                    Finish(layer, options);
                    return true;
                }
                else layer.MadeShare = layer.Steps.Current;
            while (Stopwatch.GetTimestamp() < until);
            return false;
        }
        catch (Exception wrong)
        {
            layer.Error = wrong.Message;
            Log.Error($"{layer.Scope.Source}: Layer '{layer.Entity}' could not be created: {wrong.Message}");
            LetGo(layer, options);
            return true;
        }
    }

    private static TimeSpan Left(long until) => TimeSpan.FromSeconds(Math.Max(0, (double)(until - Stopwatch.GetTimestamp()) / Stopwatch.Frequency));

    private readonly Dictionary<LoadedLayer, List<SceneLink>> _linksOf = [];

    private void Begin(LoadedLayer layer, SceneLoadOptions options)
    {
        var tree = World.Tree;
        var entity = layer.Entity.Id;
        // What the game has done with the entity while the layer was away holds over what the file says.
        layer.MovedTo = MovedPlacesOf(layer);
        // The instance's file may have another place for its root, until the scene's is read over it.
        (layer.Stands, layer.PlacesBefore) = (StandingOf(entity), PlacesOf(layer));
        layer.IsSwitched = tree.IsEnabled(entity) != layer.WasOn;
        (layer.WasOn, layer.IsOn) = (tree.IsEnabled(entity), tree.IsEnabled(entity));
        layer.State = LayerState.Making;
        layer.MadeShare = 0;
        layer.Made = [];
        // Hidden until all of it is there, but for a scene of its own, whose entity is no part of it.
        if (layer.SceneFile is null) tree.SetEnabled(entity, false);
        layer.Steps = SceneReader.MakeLayer(layer, new SceneLoadOptions
        {
            Files = options.Files, Resources = options.Resources, WithoutCode = options.WithoutCode, LayersByDistance = true, Readiers = options.Readiers,
        }, layer.Files?.Scenes, _linksOf[layer] = []).GetEnumerator();
    }

    private void Finish(LoadedLayer layer, SceneLoadOptions options)
    {
        Stop(layer);
        layer.State = LayerState.Here;
        foreach (var (component, text) in layer.MovedTo) SceneParts.Set(layer.Entity, component, text);
        layer.Places = PlacesOf(layer);
        if (layer.SceneFile is null) World.Tree.SetEnabled(layer.Entity.Id, layer.IsSwitched ? layer.WasOn : layer.IsOn);
        if (!_linksOf.Remove(layer, out var links)) links = [];
        MakeLateChanges(layer, options, links);
        Take(links);
        FillLinks(options);
        World.Messages.Send(layer.Entity.Id, new LayerCame());
    }

    /// <summary>Ends the reading and the making, wherever they are.</summary>
    private static void Stop(LoadedLayer layer)
    {
        layer.Steps?.Dispose();
        layer.Files?.LetGo();
        (layer.Steps, layer.Files) = (null, null);
    }

    /// <summary>No viewpoint is near any more: what is there is told and goes with the next frame, and what is on its way at once.</summary>
    private void Leave(LoadedLayer layer)
    {
        if (layer.State == LayerState.Here)
        {
            layer.State = LayerState.Going;
            World.Messages.Send(layer.Entity.Id, new LayerGoing());
        }
        else LetGo(layer, _layers.Find(held => held.Layer == layer).Options);
    }

    private void LetGo(LoadedLayer layer, SceneLoadOptions options)
    {
        var (tree, entity) = (World.Tree, layer.Entity.Id);
        Stop(layer);
        _linksOf.Remove(layer);
        var wasMade = layer.State != LayerState.Reading;
        // A link the game has changed since it was filled is the game's own.
        var emptied = _links.Values.Where(link => link.Targets.Any(target => LayerAround(link.Scope.Find(target, World)) is { } around && (around == layer || tree.IsDescendantOf(around.Entity.Id, entity)))
            && TextNow(link) == link.Left).ToList();
        if (wasMade && layer.SceneFile is null)
        {
            var children = new List<EntityId>();
            foreach (var child in tree.ChildrenOf(entity)) children.Add(child.Id);
            foreach (var child in children) tree.Destroy(child);
            if (layer.State == LayerState.Making) PutBackPlaces(layer);
            Strip(layer);
            tree.SetEnabled(entity, layer.WasOn);
        }
        else foreach (var made in layer.Made) tree.Destroy(made);
        layer.Made = [];
        layer.State = LayerState.Away;
        KeepLateChanges();
        (layer.WasNear, layer.MadeShare) = (false, 0);
        foreach (var link in emptied)
            if (World.Entities.IsAlive(link.Owner)) ReadAgain(link, options);
        layer.Held.LetGo();
    }

    /// <summary>Stands the entity of a layer that was let go half made where it stood.</summary>
    private static void PutBackPlaces(LoadedLayer layer)
    {
        foreach (var component in PlacesOf(layer).Keys)
            if (layer.PlacesBefore.TryGetValue(component, out var before)) SceneParts.Set(layer.Entity, component, before);
            else SceneParts.Remove(layer.Entity, component);
    }

    /// <summary>Takes off the layer's entity all that came with the layer.</summary>
    private void Strip(LoadedLayer layer)
    {
        var entity = layer.Entity.Id;
        layer.WasOn = World.Tree.IsEnabled(entity) || layer.State == LayerState.Making && layer.WasOn;
        foreach (var component in SceneComponents.All)
            if (!SceneReader.IsOfOutline(component.Name)) component.Remove(World.Entities, entity);
        foreach (var beside in SceneBeside.All) beside.TakeOff(World, entity);
        foreach (var script in layer.Entity.Scripts.ToList()) script.Remove();
        foreach (var group in World.Tree.GroupsOf(entity).ToArray())
            if (Array.IndexOf(layer.Groups, group) < 0) World.Tree.RemoveFromGroup(entity, group);
        if (World.TryGetModule<SceneKept>(out var kept)) kept.Forget(entity);
        layer.Places = PlacesOf(layer);
    }

    /// <summary>Where the game has put a layer that is away, by the names of the components.</summary>
    internal static Dictionary<string, string> MovedPlacesOf(LoadedLayer layer) =>
        PlacesOf(layer).Where(place => layer.Places.GetValueOrDefault(place.Key) != place.Value).ToDictionary();

    private static Dictionary<string, string> PlacesOf(LoadedLayer layer) =>
        SceneReader.PlaceComponents.Where(static name => SceneComponents.Named(name) is not null).Select(name => (name, Text: SceneParts.GetAll(layer.Entity, name)))
            .Where(static place => place.Text is not null).ToDictionary(static place => place.name, static place => place.Text!);

    private static string[] GroupsIn(string text) =>
        JsonNode.Parse(text, documentOptions: HandWrittenJson.Document)?[Scene.GroupsKey] is JsonArray groups
            ? [.. groups.Select(static group => (string)group!)] : [];

    public override void Dispose()
    {
        foreach (var (layer, _) in _layers)
        {
            Stop(layer);
            World.SceneResources.Take(layer.Held);
        }
        base.Dispose();
    }
}

/// <summary>The layers around a place on their way, before anyone is there: <see cref="SceneLayers.ReadyAt"/>.</summary>
public sealed class LayerReadying : IDisposable
{
    private readonly SceneLayers _owner;

    internal LayerReadying(SceneLayers owner, Vector3 place) => (_owner, Place) = (owner, place);

    public Vector3 Place { get; }

    /// <summary>How much of them is there, nought to one.</summary>
    public float Progress { get; private set; }

    /// <summary>Whether all of them are there, or could not be made.</summary>
    public bool IsReady { get; private set; }

    internal void See(IEnumerable<LoadedLayer> around)
    {
        var (count, sum) = (0, 0f);
        IsReady = true;
        foreach (var layer in around)
        {
            count++;
            var isDone = layer.IsHere || layer.Error is not null;
            sum += isDone ? 1 : layer.Progress;
            IsReady &= isDone;
        }
        Progress = count == 0 ? 1 : sum / count;
    }

    /// <summary>The layers are let go again unless a viewpoint has come near them.</summary>
    public void Dispose() => _owner.Forget(this);
}
