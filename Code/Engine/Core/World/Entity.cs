// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.World;

/// <summary>An entity of a world: what a game holds to reach its components, its place in the tree, its name and its
/// groups. Two are equal when they are the same entity of the same world, and the default is no entity. A component
/// that points at an entity keeps its <see cref="EntityId"/>, which <see cref="GameWorld.EntityOf"/> turns back
/// into one.
/// <code>
/// var player = world.Spawn(new Health { Points = 100 });
/// player.Name = "player";
/// var health = player.Get&lt;Health&gt;();
/// health.Value.Points -= 10;
/// var hand = player.FindPath("Arm/Hand");
/// </code></summary>
[DebuggerDisplay("{ToString(),nq}")]
[ScriptApi, GraphNode("", "Things", Icon = "cube")]
public readonly struct Entity : IEquatable<Entity>, IScriptHandle<Entity>
{
    private readonly GameWorld? _world;

    /// <summary>The entity <paramref name="id"/> of <paramref name="world"/>; no entity for a none id.</summary>
    public Entity(GameWorld world, EntityId id)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = id.IsNone ? null : world;
        Id = _world is null ? default : id;
    }

    private Entity(EntityId id, GameWorld world)
    {
        _world = world;
        Id = id;
    }

    /// <summary>The entity <paramref name="id"/> of <paramref name="world"/>, both known to be something: a walk's
    /// step, with nothing checked.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Entity Known(GameWorld world, EntityId id) => new(id, world);

    /// <summary>No entity.</summary>
    public static Entity None => default;

    /// <summary>The entity of the world being stepped that a script holds by its id's bits.</summary>
    static Entity IScriptHandle<Entity>.FromHandle(ulong handle) => handle == 0 ? default : Known(ApiCall.Current<GameWorld>(), new EntityId(handle));

    ulong IScriptHandle<Entity>.Handle => Id.Value;

    /// <summary>The id its components and the world's queries know it by.</summary>
    public EntityId Id { get; }

    /// <summary>The world it is in. No entity has none.</summary>
    public GameWorld World => _world ?? InNoWorld();

    // The throw in a method of its own, so that World, which most members go through, is inlined.
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static GameWorld InNoWorld() => throw new InvalidOperationException("no entity is in no world");

    internal GameWorld? WorldOrNull => _world;
    private EntityTree Tree => World.Tree;

    /// <summary>Whether this is no entity.</summary>
    public bool IsNone => _world is null;

    /// <summary>Whether it is alive: not despawned.</summary>
    [GraphNode("Is still there", Icon = "eye", Words = "alive exists gone despawned")]
    public bool IsAlive => _world is not null && _world.Entities.IsAlive(Id);

    /// <summary>Whether it does anything: alive, switched on itself, and everything it hangs from too.</summary>
    [GraphNode("Is switched on, with all above it", Icon = "toggle", Words = "active enabled")]
    public bool IsActive => _world is not null && _world.Entities.IsActive(Id);

    /// <summary>Whether it is switched on itself, whatever is above it. Off, it and what hangs from it are passed over
    /// by every query, while all of it stays as it was.</summary>
    [GraphNode("Is switched on", Icon = "toggle", Words = "enable disable active hide show turn off", IsCommon = true)]
    public bool Enabled
    {
        get => _world is not null && Tree.IsEnabled(Id);
        set => Tree.SetEnabled(Id, value);
    }

    /// <summary>Whether it is saved with its scene, itself, whatever is above it: true unless said otherwise. For what is made while the
    /// game runs and is made again after loading, as the beads along a throw or the rows of a menu: set to false, it and all
    /// that hangs from it are left out of a scene that is saved, and what points at one of them there points at none. A part
    /// that an instance's file gives it is there again as the file has it.
    /// <code>
    /// var spark = world.Spawn(new Transform2D());
    /// spark.IsSaved = false;
    /// </code></summary>
    [GraphNode("Is kept in saved scenes", Icon = "floppy", Words = "save stay")]
    public bool IsSaved
    {
        get => _world is not null && Tree.IsSaved(Id);
        set => Tree.SetSaved(Id, value);
    }

    // ---- Components -------------------------------------------------------------------------------

    /// <summary>A handle to its <typeparamref name="T"/>, which it must have.</summary>
    public Component<T> Get<T>() where T : unmanaged =>
        Has<T>() ? new(this) : throw new InvalidOperationException(Component<T>.Missing(this));

    /// <summary>A handle to its <typeparamref name="T"/>, when it has one switched on.</summary>
    public bool TryGet<T>(out Component<T> component) where T : unmanaged
    {
        component = new(this);
        return Has<T>();
    }

    /// <summary>Whether it has a <typeparamref name="T"/>, switched on.</summary>
    public bool Has<T>() where T : unmanaged => _world is not null && _world.Entities.Has<T>(Id);

    /// <summary>Puts <paramref name="value"/> on it, over the one it has.</summary>
    public Component<T> Add<T>(T value) where T : unmanaged
    {
        World.Entities.Add(Id, value);
        return new(this);
    }

    /// <summary>Takes its <typeparamref name="T"/> off, switched on or off; false when it had none.</summary>
    public bool Remove<T>() where T : unmanaged
    {
        var entities = World.Entities;
        if (!entities.Has<T>(Id) && !entities.IsDisabled<T>(Id)) return false;
        entities.Remove<T>(Id);
        return true;
    }

    // ---- The tree ---------------------------------------------------------------------------------

    /// <summary>What it hangs from; none for a root.</summary>
    [GraphNode("Thing it hangs from", Icon = "hierarchy", Words = "parent above owner")]
    public Entity Parent => _world is null ? default : new(_world, Tree.ParentOf(Id));

    /// <summary>Hangs it from <paramref name="parent"/>, of the same world, or from nothing for a root: last among its
    /// new siblings, renamed "Rock 2" when one of them is called what it is, and on or off with its new ancestors.</summary>
    [GraphNode("Hang under a thing", Icon = "hierarchy", Words = "set parent attach pick up hold carry", IsCommon = true)]
    public void SetParent(Entity parent)
    {
        if (!parent.IsNone && parent._world != _world) throw new ArgumentException("a parent of another world", nameof(parent));
        Tree.SetParent(Id, parent.Id);
    }

    /// <summary>Its children in their order.</summary>
    public EntityChildren Children => Tree.ChildrenOf(Id);

    /// <summary>Where it is among its parent's children, from nought; set, the ones from there on move along one.</summary>
    [GraphNode("Its number among its neighbours", Icon = "sort", Words = "sibling index order")]
    public int SiblingIndex
    {
        get => _world is null ? -1 : Tree.SiblingIndexOf(Id);
        set => Tree.SetSiblingIndex(Id, value);
    }

    /// <summary>Whether it hangs from <paramref name="ancestor"/>, however far down.</summary>
    [Pure, GraphNode("Is under a thing", Icon = "hierarchy", Words = "descendant child of below")]
    public bool IsDescendantOf(Entity ancestor) => _world is not null && ancestor._world == _world && Tree.IsDescendantOf(Id, ancestor.Id);

    /// <summary>Where a path of names leads from it: "Arm/Hand", "../Door", "/Level/Exit" from the roots. None where a
    /// step finds nothing.</summary>
    [Pure, GraphNode("Find under it by a path", Icon = "search", Words = "find child path")]
    public Entity FindPath(ReadOnlySpan<char> path) => new(World, Tree.FindPath(Id, path));

    /// <summary>The first entity called <paramref name="name"/> that hangs from it, however far down.</summary>
    [Pure, GraphNode("Find under it by name", Icon = "search", Words = "find child part", IsCommon = true)]
    public Entity FindByName(string name) => new(World, Tree.FindIn(Id, name));

    /// <summary>What it is called, unique among its siblings, or null. Set to a name a sibling has, it is given the
    /// first free one after it: "Rock 2".</summary>
    [GraphNode("Name of the thing", Icon = "tag", Words = "called")]
    public string? Name
    {
        get => _world?.Tree.NameOf(Id);
        set => Tree.Rename(Id, value);
    }

    /// <summary>Calls it <paramref name="name"/> unless a sibling is called that.</summary>
    [GraphNode("Give it a name if it is free", Icon = "tag", Words = "rename called")]
    public bool TryRename(string? name) => Tree.TryRename(Id, name);

    /// <summary>What it is known by from one save and load to the next; nil until a scene or the game gives it one.</summary>
    public Uuid Uuid
    {
        get => _world is null ? default : Tree.UuidOf(Id);
        set
        {
            if (!Tree.TrySetUuid(Id, value)) throw new InvalidOperationException($"another entity is {value}");
        }
    }

    /// <summary>The groups it is in: "enemies", "pickups".</summary>
    public EntityGroupList Groups => new(this);

    /// <summary>Despawns it and everything that hangs from it, now. No entity, or one gone already: nothing.</summary>
    [GraphNode("Take a thing away", Icon = "trash", Words = "despawn destroy remove delete kill die disappear", IsCommon = true)]
    public void Despawn() => _world?.Tree.Destroy(Id);

    // ---- Messages ---------------------------------------------------------------------------------

    /// <summary>Sends a message about it, heard after the running system by every handler of its type and by this
    /// entity's own connections: a hit taken, a timer run out.</summary>
    public void Send<TMessage>(in TMessage message) where TMessage : struct => World.Messages.Send(Id, message);

    /// <summary>Calls <paramref name="handler"/> with every <typeparamref name="TMessage"/> about it, until it dies or
    /// is disconnected.</summary>
    public void Connect<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct
    {
        World.Messages.Connect(Id, handler);
        Tree.Connected(Id);
    }

    public bool Disconnect<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct =>
        _world is not null && _world.Messages.Disconnect(Id, handler);

    // ---- Identity ---------------------------------------------------------------------------------

    public bool Equals(Entity other) => _world == other._world && Id == other.Id;
    public override bool Equals([NotNullWhen(true)] object? other) => other is Entity entity && Equals(entity);
    public override int GetHashCode() => _world is null ? 0 : HashCode.Combine(RuntimeHelpers.GetHashCode(_world), Id);
    public static bool operator ==(Entity left, Entity right) => left.Equals(right);
    public static bool operator !=(Entity left, Entity right) => !left.Equals(right);

    /// <summary>"player (3.1)": its name, if it has one, and its index and generation.</summary>
    public override string ToString()
    {
        if (_world is null) return "no entity";
        var name = _world.Tree.NameOf(Id);
        return name is null ? $"entity {Id.Index}.{Id.Generation}" : $"{name} ({Id.Index}.{Id.Generation})";
    }
}

/// <summary>The groups an entity is in.</summary>
public readonly struct EntityGroupList
{
    private readonly Entity _entity;

    internal EntityGroupList(Entity entity) => _entity = entity;

    /// <summary>Puts it in <paramref name="group"/>; once is enough.</summary>
    public void Add(string group) => _entity.World.Tree.AddToGroup(_entity.Id, group);

    /// <summary>Takes it out of <paramref name="group"/>; false when it was not in it.</summary>
    public bool Remove(string group) => !_entity.IsNone && _entity.World.Tree.RemoveFromGroup(_entity.Id, group);

    public bool Contains(string group) => !_entity.IsNone && _entity.World.Tree.IsInGroup(_entity.Id, group);

    public int Count => _entity.IsNone ? 0 : _entity.World.Tree.GroupsOf(_entity.Id).Length;

    public ReadOnlySpan<string>.Enumerator GetEnumerator() =>
        (_entity.IsNone ? default : _entity.World.Tree.GroupsOf(_entity.Id)).GetEnumerator();
}

/// <summary>Every group of a world: <c>world.Groups["enemies"]</c>.</summary>
public readonly struct EntityGroups
{
    private readonly GameWorld _world;

    internal EntityGroups(GameWorld world) => _world = world;

    /// <summary>The group called <paramref name="name"/>; one never named is empty.</summary>
    public EntityGroup this[string name] => new(_world, name);

    /// <summary>The same for a name that is no string, as a graph gives it: nothing is made for a group that something was ever in.</summary>
    public EntityGroup this[ReadOnlySpan<char> name] => _world.Tree.MembersOf(name, out var kept) is { } members ? new(_world, kept!, members) : new(_world, name.ToString());

    /// <summary>Every group named so far, empty ones too.</summary>
    public IEnumerable<string> Names => _world.Tree.GroupNames;
}

/// <summary>The living members of a group, in the order they joined.</summary>
public readonly struct EntityGroup
{
    private readonly GameWorld _world;
    /// <summary>Its members where they were looked up with its name already.</summary>
    private readonly List<EntityId>? _members;

    internal EntityGroup(GameWorld world, string name, List<EntityId>? members = null)
    {
        (_world, _members) = (world, members);
        Name = name;
    }

    public string Name { get; }

    public int Count
    {
        get
        {
            var count = 0;
            foreach (var _ in this) count++;
            return count;
        }
    }

    /// <summary>Sends <paramref name="message"/> about each member.</summary>
    public void Send<TMessage>(in TMessage message) where TMessage : struct
    {
        foreach (var member in this) _world.Messages.Send(member.Id, message);
    }

    public Enumerator GetEnumerator() => new(_world, _members ?? _world.Tree.MembersOf(Name));

    public struct Enumerator
    {
        private readonly GameWorld _world;
        private readonly List<EntityId>? _members;
        private int _next;

        internal Enumerator(GameWorld world, List<EntityId>? members)
        {
            _world = world;
            _members = members;
            _next = 0;
            Current = default;
        }

        public Entity Current { get; private set; }

        public bool MoveNext()
        {
            if (_members is null) return false;
            while (_next < _members.Count)
            {
                var member = _members[_next++];
                if (!_world.Entities.IsAlive(member) || _world.Tree.IsHidden(member)) continue;
                Current = new Entity(_world, member);
                return true;
            }
            return false;
        }
    }
}
