// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.World;

/// <summary>The one tree every entity of a world is in, and what entities are called: each one's parent, its place
/// among its siblings, its name, its groups and its UUID. All of it is kept beside the entities rather than in their
/// components, so naming, grouping or hanging an entity elsewhere never moves it to another table, and a change
/// updates the tree where it happens: nothing is built again after a spawn.
/// <para>Siblings are the children of one parent, and the roots, the entities with none, are one family of their own.
/// A family is an array in its order, walked as one: a member that leaves it leaves a hole, which a walk steps over and
/// the family closes up when the frame ends. Nothing moves within an array before then: a family that grows, or is
/// put in another order, is given a new one, and a walk under way goes on through the old. A family's order is the
/// order its members were placed in (by a new parent, a sibling index or a scene's list); roots nobody placed come
/// after the placed ones, in the order their handles were given out. A name is unique among siblings, so a path of
/// names leads to one entity; two entities in different places may share one. Only an entity with something of its
/// own here costs anything: one spawned and left alone has nothing in the tree but its place among the roots.</para>
/// <para>An entity switched off carries Fluxion.Ecs's <see cref="Inactive"/>, which every query passes over, and so
/// does everything that hangs from it, without being switched off itself: it comes back on with its ancestor.</para>
/// The world calls <see cref="Sweep"/> at the end of each frame: entities despawned straight in
/// <see cref="GameWorld.Entities"/> are let go of then, and what hung from them goes with them.</summary>
public sealed partial class EntityTree
{
    private const int InitialNodes = 64;
    /// <summary>Tried after a taken name before giving up and keeping it: "Rock 2" to "Rock 99999".</summary>
    private const int MaxNameNumber = 100_000;
    private const int FirstNameNumber = 2;
    /// <summary>What stands between a name and its number, and the room the two may take.</summary>
    private const char NumberSeparator = ' ';
    private const int NumberRoom = 12;
    /// <summary>The longest name whose numbers are tried on the stack.</summary>
    private const int MostNameOnStack = 256;
    /// <summary>The room a family is given with its first member; it doubles from there.</summary>
    private const int FirstFamilyRoom = 4;
    /// <summary>One shelf of spare member arrays for each power of two an array's length can be.</summary>
    private const int ShelfCount = 32;
    /// <summary>The scope every name is in, for finding an entity anywhere by its name.</summary>
    private const ulong WholeWorld = 0;

    private struct Family
    {
        /// <summary>The members in their order, none where one left; null until the first came.</summary>
        public EntityId[]? Members;
        /// <summary>How many of <see cref="Members"/> are in use, holes too.</summary>
        public int Used;
        public int Holes;

        public readonly int Count => Used - Holes;

        /// <summary>The slots in use, holes and all.</summary>
        public readonly ReadOnlySpan<EntityId> Slots => new(Members, 0, Used);
    }

    /// <summary>What the tree holds of one entity, at its slot's index.</summary>
    private struct Node
    {
        /// <summary>The entity the slot holds now; another one, or none, and the slot is not this entity's.</summary>
        public EntityId Id;
        public EntityId Parent;
        /// <summary>Where it is in its family's members, while <see cref="Placed"/>.</summary>
        public int Slot;
        /// <summary>In its family's members: every child is, and a root once something placed it.</summary>
        public bool Placed;
        /// <summary>Has message connections to drop when it dies.</summary>
        public bool Connected;
        /// <summary>Has scripts to stop when it dies.</summary>
        public bool Scripted;
        /// <summary>Left out of a saved scene, with all that hangs from it.</summary>
        public bool Unsaved;
        public Family Children;
        /// <summary>Its name's roster: what it is called, and who else is.</summary>
        public Roster? Named;
        public Uuid Uuid;
        public string[]? Groups;
        public int GroupCount;
    }

    /// <summary>The entities called one name, or a group's members, in the order they came. One that dies stays until
    /// the frame ends, passed over by whoever reads the roster.</summary>
    private sealed class Roster(string key)
    {
        public readonly string Key = key;
        public readonly List<EntityId> Members = [];
        public bool HasDead;
    }

    private readonly GameWorld _world;
    private Node[] _nodes = new Node[InitialNodes];
    private Family _roots;
    /// <summary>Each named entity by its name in the scope of its parent: what a path's step and a new name look up.</summary>
    private readonly NameTable<EntityId> _bySiblingName = new();
    /// <summary>For a name asked for again among a parent's children, the number to try first: every one below it is taken.</summary>
    private readonly NameTable<int> _nextNumber = new();
    /// <summary>Everyone called a name, in the order they were given it, in the one scope of the whole world.</summary>
    private readonly NameTable<Roster> _named = new();
    private readonly Dictionary<Uuid, EntityId> _byUuid = [];
    private readonly Dictionary<string, Roster> _groups = new(StringComparer.Ordinal);
    /// <summary>The roots no one placed, in handle order: built when asked after the world changed shape.</summary>
    private EntityId[] _unplacedRoots = [];
    private int _unplacedCount;
    private ulong _unplacedBuiltAt = ulong.MaxValue;
    private bool _unplacedStale = true;
    private ulong _sweptAt;
    /// <summary>The parents whose families have holes, none for the roots: closed up when the frame ends.</summary>
    private readonly List<EntityId> _holey = [];
    private readonly List<Roster> _namesWithDead = [];
    private readonly List<Roster> _groupsWithDead = [];
    /// <summary>Member arrays let go of, by the power of two of their length, for the next families.</summary>
    private readonly Stack<EntityId[]>?[] _shelves = new Stack<EntityId[]>?[ShelfCount];
    /// <summary>Member arrays let go of this frame: a walk may still be going through one, so they wait for the
    /// frame's end before another family is given them.</summary>
    private readonly List<EntityId[]> _letGo = [];
    // Reused, so walking a branch allocates nothing once they have grown.
    private readonly List<EntityId> _branch = [];
    private readonly List<EntityId> _placing = [];
    private readonly Stack<EntityId> _settling = new();
    private readonly List<EntityId> _lookingIn = [];
    private readonly List<EntityId> _dead = [];

    internal EntityTree(GameWorld world)
    {
        _world = world;
    }

    internal GameWorld World => _world;
    private Ecs.World Entities => _world.Entities;

    // ---- Nodes and families -----------------------------------------------------------------------

    /// <summary>The entity's node, or a null reference when the tree holds nothing of it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref Node NodeOf(EntityId entity)
    {
        var index = entity.Index;
        var nodes = _nodes;
        if (index < (uint)nodes.Length)
        {
            ref var node = ref nodes[index];
            if (node.Id == entity && !entity.IsNone) return ref node;
        }
        return ref Unsafe.NullRef<Node>();
    }

    /// <summary>The entity's node, made when it has none. Every reference into the nodes taken before this may be
    /// stale after it.</summary>
    private ref Node Track(EntityId entity)
    {
        var index = (int)entity.Index;
        if (index >= _nodes.Length) Array.Resize(ref _nodes, Math.Max(index + 1, _nodes.Length * 2));
        if (_nodes[index].Id == entity) return ref _nodes[index];
        // The slot was a dead entity's that nobody has swept yet: let it go first.
        if (!_nodes[index].Id.IsNone) Forget(_nodes[index].Id);
        ref var node = ref _nodes[index];
        node = new Node { Id = entity };
        return ref node;
    }

    /// <summary>A tracked parent's family; the roots for none.</summary>
    private ref Family FamilyOf(EntityId parent) => ref parent.IsNone ? ref _roots : ref NodeOf(parent).Children;

    /// <summary>A parent's family, or a null reference for one the tree holds nothing of.</summary>
    private ref Family FamilyOrNull(EntityId parent)
    {
        if (parent.IsNone) return ref _roots;
        ref var node = ref NodeOf(parent);
        return ref Unsafe.IsNullRef(ref node) ? ref Unsafe.NullRef<Family>() : ref node.Children;
    }

    /// <summary>Takes an entity out of its family, leaving a hole, unless it was last.</summary>
    private void Unlink(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        if (Unsafe.IsNullRef(ref node) || !node.Placed) return;
        node.Placed = false;
        if (node.Parent.IsNone) _unplacedStale = true;
        ref var family = ref FamilyOf(node.Parent);
        var members = family.Members!;
        members[node.Slot] = default;
        if (node.Slot == family.Used - 1)
        {
            // The last one: the family just gets shorter, by the holes before it too.
            family.Used--;
            while (family.Used > 0 && members[family.Used - 1].IsNone)
            {
                family.Used--;
                family.Holes--;
            }
            return;
        }
        if (family.Holes++ == 0) _holey.Add(node.Parent);
    }

    /// <summary>Puts a tracked entity last among its parent's placed children, its parent tracked too.</summary>
    private void LinkLast(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        ref var family = ref FamilyOf(node.Parent);
        if (family.Members is null || family.Used == family.Members.Length) MakeRoom(ref family);
        node.Slot = family.Used;
        family.Members![family.Used++] = entity;
        node.Placed = true;
        if (node.Parent.IsNone) _unplacedStale = true;
    }

    /// <summary>Puts a tracked entity, out of its family, at <paramref name="index"/> in it, the ones from there on
    /// moving along one; past the end is the end. The family is given a new array for it.</summary>
    private void InsertAt(EntityId entity, int index)
    {
        ref var node = ref NodeOf(entity);
        Rebuild(ref FamilyOf(node.Parent), entity, index);
        node.Placed = true;
        if (node.Parent.IsNone) _unplacedStale = true;
    }

    /// <summary>Room for one more at the end of a full family.</summary>
    private void MakeRoom(ref Family family)
    {
        if (family.Members is null) family.Members = TakeMembers(FirstFamilyRoom);
        else Rebuild(ref family, default, 0);
    }

    /// <summary>Gives a family a new array with room for one more: its members in their order, the holes left out,
    /// and <paramref name="inserted"/>, unless it is none, put in at <paramref name="index"/>. The old array is let go
    /// of as it was.</summary>
    private void Rebuild(ref Family family, EntityId inserted, int index)
    {
        var old = family.Members;
        var count = family.Count + (inserted.IsNone ? 0 : 1);
        var members = TakeMembers((int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(count + 1, FirstFamilyRoom)));
        var kept = 0;
        foreach (var member in family.Slots)
        {
            if (kept == index && !inserted.IsNone) Put(members, ref kept, inserted);
            if (!member.IsNone) Put(members, ref kept, member);
        }
        if (kept < count) Put(members, ref kept, inserted);
        if (old is not null) _letGo.Add(old);
        family.Members = members;
        family.Used = kept;
        family.Holes = 0;
    }

    private void Put(EntityId[] members, ref int at, EntityId member)
    {
        members[at] = member;
        NodeOf(member).Slot = at;
        at++;
    }

    /// <summary>Moves a family's members over its holes, in its own array, keeping their order: only when the frame
    /// ends, when no walk is under way.</summary>
    private void CloseUp(ref Family family)
    {
        var members = family.Members!;
        var kept = 0;
        for (var at = 0; at < family.Used; at++)
        {
            var member = members[at];
            if (member.IsNone) continue;
            if (at != kept)
            {
                members[kept] = member;
                ref var moved = ref NodeOf(member);
                if (!Unsafe.IsNullRef(ref moved)) moved.Slot = kept;
            }
            kept++;
        }
        members.AsSpan(kept, family.Used - kept).Clear();
        family.Used = kept;
        family.Holes = 0;
    }

    private EntityId[] TakeMembers(int length)
    {
        var shelf = _shelves[BitOperations.Log2((uint)length)];
        return shelf is { Count: > 0 } ? shelf.Pop() : new EntityId[length];
    }

    private void RequireAlive(EntityId entity)
    {
        if (!Entities.IsAlive(entity)) throw new InvalidOperationException($"entity {entity.Index}.{entity.Generation} is not alive");
    }

    // ---- Parents and children ---------------------------------------------------------------------

    /// <summary>What an entity hangs from; none for a root, or for one that is not alive.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityId ParentOf(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        return Unsafe.IsNullRef(ref node) ? default : node.Parent;
    }

    /// <summary>Whether <paramref name="entity"/> hangs from <paramref name="ancestor"/>, however far down.</summary>
    public bool IsDescendantOf(EntityId entity, EntityId ancestor)
    {
        if (ancestor.IsNone) return false;
        for (var above = ParentOf(entity); !above.IsNone; above = ParentOf(above))
            if (above == ancestor) return true;
        return false;
    }

    /// <summary>Hangs <paramref name="entity"/> from <paramref name="parent"/>, or from nothing for a root, last among
    /// its new siblings. A sibling with its name already gives it the first free one after it ("Rock 2"), and it is
    /// switched on or off with its new ancestors.</summary>
    public void SetParent(EntityId entity, EntityId parent)
    {
        RequireAlive(entity);
        if (!parent.IsNone)
        {
            RequireAlive(parent);
            if (parent == entity || IsDescendantOf(parent, entity))
                throw new InvalidOperationException("an entity cannot hang from itself or from what hangs from it");
        }
        if (ParentOf(entity) == parent) return;
        // A root placed among roots nobody placed places them all first, in the order they had.
        if (parent.IsNone) PlaceTheRest();
        else Track(parent);
        Track(entity);
        Unlink(entity);
        ref var node = ref NodeOf(entity);
        var named = node.Named;
        if (named is not null) DropSiblingName(entity, node.Parent, named.Key);
        node.Parent = parent;
        // It leaves the roots nobody placed, or joins the placed ones.
        _unplacedStale = true;
        LinkLast(entity);
        if (named is not null)
        {
            var free = FreeName(parent, named.Key, entity);
            if (free == named.Key) _bySiblingName.Set(parent.Value, free, entity);
            else
            {
                // Its old key went above: only its roster is left to change.
                NodeOf(entity).Named = null;
                LeaveName(named, entity);
                GiveName(entity, free);
            }
        }
        Settle(entity);
        Hung?.Invoke(entity);
    }

    /// <summary>Told each entity that was hung from another parent, or from none.</summary>
    internal event Action<EntityId>? Hung;

    /// <summary>A parent's children in their order; the roots for none. What a scene on its way has made is not among them, unless the
    /// parent is made by it too.</summary>
    public EntityChildren ChildrenOf(EntityId parent) => new(this, parent);

    /// <summary>Adds a parent's children to those a walk has still to go to, which it takes from the end: the first child is the last
    /// of them, so a branch is gone through in the tree's order however deep it is.
    /// <code>
    /// while (ahead.Count > 0)
    /// {
    ///     var entity = ahead[^1];
    ///     ahead.RemoveAt(ahead.Count - 1);
    ///     tree.AddChildrenAhead(entity, ahead);
    /// }
    /// </code></summary>
    public void AddChildrenAhead(EntityId parent, List<EntityId> ahead)
    {
        var first = ahead.Count;
        foreach (var child in ChildrenOf(parent)) ahead.Add(child.Id);
        ahead.Reverse(first, ahead.Count - first);
    }

    /// <summary>How many children a parent has; the roots for none.</summary>
    public int ChildCountOf(EntityId parent)
    {
        if (HiddenFrom(parent) is not null)
        {
            var seen = 0;
            foreach (var _ in ChildrenOf(parent)) seen++;
            return seen;
        }
        ref var family = ref FamilyOrNull(parent);
        var placed = Unsafe.IsNullRef(ref family) ? 0 : family.Count;
        return parent.IsNone ? placed + UnplacedRoots().Length : placed;
    }

    /// <summary>A family's array and how much of it is in use, holes and all: what a walk goes through.</summary>
    internal (EntityId[]? Members, int Used) SlotsOf(EntityId parent)
    {
        ref var family = ref FamilyOrNull(parent);
        return Unsafe.IsNullRef(ref family) ? (null, 0) : (family.Members, family.Used);
    }

    /// <summary>The <paramref name="index"/>th child of a parent, the roots for none; none past the end.</summary>
    internal EntityId ChildAt(EntityId parent, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (HiddenFrom(parent) is not null)
        {
            foreach (var child in ChildrenOf(parent))
                if (index-- == 0) return child.Id;
            return default;
        }
        ref var family = ref FamilyOrNull(parent);
        if (!Unsafe.IsNullRef(ref family))
            foreach (var member in family.Slots)
                if (!member.IsNone && index-- == 0) return member;
        if (!parent.IsNone) return default;
        var rest = UnplacedRoots();
        return index < rest.Length ? rest[index] : default;
    }

    /// <summary>Copies some of a parent's children, the roots for none, in their order: how many. Quick also in the middle of very many.</summary>
    /// <param name="from">The place of the first among them all.</param>
    /// <param name="into">Room for as many as are wanted.</param>
    public int CopyChildren(EntityId parent, int from, Span<EntityId> into)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        var count = 0;
        if (HiddenFrom(parent) is not null)
        {
            foreach (var child in ChildrenOf(parent))
                if (from-- <= 0 && count < into.Length) into[count++] = child.Id;
            return count;
        }
        ref var family = ref FamilyOrNull(parent);
        if (!Unsafe.IsNullRef(ref family))
        {
            if (family.Holes == 0) count = CopySome(family.Slots, ref from, into);
            else
                foreach (var member in family.Slots)
                    if (!member.IsNone && from-- <= 0 && count < into.Length) into[count++] = member;
        }
        if (parent.IsNone && count < into.Length) count += CopySome(UnplacedRoots(), ref from, into[count..]);
        return count;
    }

    /// <summary>Copies what is there from a place on, which then counts from the end of <paramref name="all"/>.</summary>
    private static int CopySome(ReadOnlySpan<EntityId> all, ref int from, Span<EntityId> into)
    {
        var first = Math.Clamp(from, 0, all.Length);
        from -= all.Length;
        var some = all[first..Math.Min(all.Length, first + into.Length)];
        some.CopyTo(into);
        return some.Length;
    }

    /// <summary>The roots nobody placed, after the placed ones: every living entity with no place in a family, in the
    /// order of its handle.</summary>
    internal ReadOnlySpan<EntityId> UnplacedRoots()
    {
        var (members, count) = UnplacedSlots();
        return members.AsSpan(0, count);
    }

    /// <summary><see cref="UnplacedRoots"/> as the array they are kept in, and how many there are.</summary>
    internal (EntityId[] Members, int Count) UnplacedSlots()
    {
        var entities = Entities;
        var structure = entities.Structure;
        if (_unplacedStale || _unplacedBuiltAt != structure)
        {
            if (_unplacedRoots.Length < entities.Count) _unplacedRoots = new EntityId[BitOperations.RoundUpToPowerOf2((uint)entities.Count)];
            _unplacedCount = 0;
            for (var table = 0; table < entities.ArchetypeCount; table++)
                foreach (var entity in entities.EntitiesIn(table))
                {
                    ref var node = ref NodeOf(entity);
                    if (Unsafe.IsNullRef(ref node) || (!node.Placed && node.Parent.IsNone)) _unplacedRoots[_unplacedCount++] = entity;
                }
            _unplacedRoots.AsSpan(0, _unplacedCount).Sort(static (first, second) => first.Index.CompareTo(second.Index));
            _unplacedBuiltAt = structure;
            _unplacedStale = false;
        }
        return (_unplacedRoots, _unplacedCount);
    }

    /// <summary>Gives every root nobody placed a place, in the order it has now, so that what is placed next comes after
    /// it rather than before.</summary>
    public void PlaceTheRest()
    {
        var rest = UnplacedRoots();
        if (rest.IsEmpty) return;
        // Tracking may sweep a dead slot, which may change the list: work from a copy.
        _placing.Clear();
        foreach (var root in rest) _placing.Add(root);
        foreach (var entity in _placing)
        {
            Track(entity);
            LinkLast(entity);
        }
        _placing.Clear();
    }

    /// <summary>Places entities in the order given, each last in its family: what a scene's list does to the entities
    /// it made.</summary>
    public void PlaceInOrder(ReadOnlySpan<EntityId> entities)
    {
        foreach (var entity in entities)
        {
            if (!Entities.IsAlive(entity)) continue;
            Track(entity);
            Unlink(entity);
            LinkLast(entity);
        }
    }

    /// <summary>Where an entity is among its parent's children, from nought; -1 for one that is not alive.</summary>
    public int SiblingIndexOf(EntityId entity)
    {
        if (!Entities.IsAlive(entity)) return -1;
        ref var node = ref NodeOf(entity);
        if (!Unsafe.IsNullRef(ref node) && node.Placed)
        {
            var before = 0;
            foreach (var member in FamilyOf(node.Parent).Slots[..node.Slot])
                if (!member.IsNone) before++;
            return before;
        }
        // A root nobody placed: after the placed ones, in handle order.
        var at = UnplacedRoots().IndexOf(entity);
        return at < 0 ? -1 : _roots.Count + at;
    }

    /// <summary>Puts an entity at <paramref name="index"/> among its parent's children, the ones from there on moving
    /// along one. An index past the end is the end.</summary>
    public void SetSiblingIndex(EntityId entity, int index)
    {
        RequireAlive(entity);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (ParentOf(entity).IsNone) PlaceTheRest();
        Track(entity);
        Unlink(entity);
        InsertAt(entity, index);
    }

    // ---- Switched on and off ----------------------------------------------------------------------

    /// <summary>Whether an entity is switched on itself, whatever is above it; false for one not alive.</summary>
    public bool IsEnabled(EntityId entity)
    {
        if (!Entities.IsAlive(entity)) return false;
        ref var held = ref Entities.Find<Inactive>(entity);
        return Unsafe.IsNullRef(ref held) || !held.Itself;
    }

    /// <summary>Switches an entity on or off itself. Off, it and everything that hangs from it are passed over by every
    /// query, while all of it stays as it was; on again, what hangs from it comes back with it, but for what was
    /// switched off itself.</summary>
    public void SetEnabled(EntityId entity, bool on)
    {
        RequireAlive(entity);
        var entities = Entities;
        ref var held = ref entities.Find<Inactive>(entity);
        if (on)
        {
            if (Unsafe.IsNullRef(ref held) || !held.Itself) return;
            // Still off for its ancestor's sake, where that is off.
            if (entities.Has<Inactive>(ParentOf(entity))) held.Itself = false;
            else
            {
                entities.Remove<Inactive>(entity);
                TellScripts(entity);
            }
        }
        else
        {
            if (!Unsafe.IsNullRef(ref held))
            {
                held.Itself = true;
                return;
            }
            entities.Add(entity, new Inactive { Itself = true });
            TellScripts(entity);
        }
        SettleBelow(entity);
    }

    /// <summary>An entity is switched on or off by now, which may be in the middle of its scripts' walk.</summary>
    private void TellScripts(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        if (!Unsafe.IsNullRef(ref node) && node.Scripted && _world.TryGetModule<Scripts>(out var scripts)) scripts.Switched(entity);
    }

    /// <summary>Puts an entity in step with its parent, on or off, and what hangs from it with it.</summary>
    private void Settle(EntityId entity)
    {
        if (SettleOne(entity, Entities.Has<Inactive>(ParentOf(entity)))) SettleBelow(entity);
    }

    /// <summary>Whether an entity not switched off itself changed to follow its parent.</summary>
    private bool SettleOne(EntityId entity, bool parentOff)
    {
        var entities = Entities;
        ref var held = ref entities.Find<Inactive>(entity);
        if (parentOff)
        {
            if (!Unsafe.IsNullRef(ref held)) return false;
            entities.Add(entity, new Inactive { Itself = false });
            TellScripts(entity);
            return true;
        }
        if (Unsafe.IsNullRef(ref held) || held.Itself) return false;
        entities.Remove<Inactive>(entity);
        TellScripts(entity);
        return true;
    }

    /// <summary>Everything below an entity that changed, in step with it, down to what did not need changing.</summary>
    private void SettleBelow(EntityId top)
    {
        _settling.Clear();
        _settling.Push(top);
        while (_settling.TryPop(out var parent))
        {
            var parentOff = Entities.Has<Inactive>(parent);
            ref var node = ref NodeOf(parent);
            if (Unsafe.IsNullRef(ref node)) continue;
            foreach (var child in node.Children.Slots)
                if (!child.IsNone && SettleOne(child, parentOff)) _settling.Push(child);
        }
    }

    // ---- Saved or not -----------------------------------------------------------------------------

    /// <summary>Whether an entity is saved with its scene, as far as it says itself: see <see cref="Entity.IsSaved"/>. False for one not alive.</summary>
    public bool IsSaved(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        return Entities.IsAlive(entity) && (Unsafe.IsNullRef(ref node) || !node.Unsaved);
    }

    public void SetSaved(EntityId entity, bool saved)
    {
        RequireAlive(entity);
        if (saved != IsSaved(entity)) Track(entity).Unsaved = !saved;
    }

    // ---- Hidden while a scene is on its way -----------------------------------------------------------

    /// <summary>The first of what a scene on its way has made: what hangs from one is hidden with it.</summary>
    private readonly HashSet<EntityId> _hidden = [];

    /// <summary>Switches a new entity off, and has nothing outside its scene find it, until <see cref="ForgetHidden"/>.</summary>
    internal void Hide(EntityId entity)
    {
        _hidden.Add(entity);
        SetEnabled(entity, false);
    }

    internal void ForgetHidden(List<EntityId> entities)
    {
        foreach (var entity in entities) _hidden.Remove(entity);
    }

    /// <summary>What a walk of the parent's children passes over; null where that is nothing.</summary>
    internal HashSet<EntityId>? HiddenFrom(EntityId parent) => _hidden.Count > 0 && !IsHidden(parent) ? _hidden : null;

    internal bool IsHiddenItself(EntityId entity) => _hidden.Contains(entity);

    /// <summary>Whether the entity is part of a scene that is not all there yet.</summary>
    internal bool IsHidden(EntityId entity)
    {
        if (_hidden.Count == 0) return false;
        for (var at = entity; !at.IsNone; at = ParentOf(at))
            if (_hidden.Contains(at)) return true;
        return false;
    }

    // ---- UUIDs ------------------------------------------------------------------------------------

    /// <summary>What an entity is known by from one save and load to the next; nil when it has none.</summary>
    public Uuid UuidOf(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        return Unsafe.IsNullRef(ref node) ? default : node.Uuid;
    }

    /// <summary>Gives an entity <paramref name="uuid"/>, unless another living entity has it.</summary>
    public bool TrySetUuid(EntityId entity, Uuid uuid)
    {
        RequireAlive(entity);
        if (uuid.IsNil) throw new ArgumentException("a nil UUID is what no UUID looks like", nameof(uuid));
        if (_byUuid.TryGetValue(uuid, out var holder) && holder != entity && Entities.IsAlive(holder)) return false;
        ref var node = ref Track(entity);
        if (!node.Uuid.IsNil) _byUuid.Remove(node.Uuid);
        node.Uuid = uuid;
        _byUuid[uuid] = entity;
        return true;
    }

    /// <summary>The entity's UUID, given a new one first when it has none.</summary>
    public Uuid UuidOrNew(EntityId entity)
    {
        var known = UuidOf(entity);
        if (!known.IsNil) return known;
        Uuid made;
        do made = NewUuid();
        while (!TrySetUuid(entity, made));
        return made;
    }

    /// <summary>The living entity with <paramref name="uuid"/>, or none.</summary>
    public EntityId FindUuid(Uuid uuid) =>
        _byUuid.TryGetValue(uuid, out var holder) && Entities.IsAlive(holder) && UuidOf(holder) == uuid ? holder : default;

    /// <summary>A random UUID (version 4).</summary>
    public static Uuid NewUuid()
    {
        const int VersionByte = 6, VariantByte = 8;
        const byte VersionFour = 0x40, LowNibble = 0x0F, VariantRfc = 0x80, LowSixBits = 0x3F;
        Span<byte> bytes = stackalloc byte[16];
        System.Random.Shared.NextBytes(bytes);
        bytes[VersionByte] = (byte)((bytes[VersionByte] & LowNibble) | VersionFour);
        bytes[VariantByte] = (byte)((bytes[VariantByte] & LowSixBits) | VariantRfc);
        return new Uuid(bytes);
    }

    // ---- Groups -----------------------------------------------------------------------------------

    /// <summary>Puts an entity in a group; once is enough.</summary>
    public void AddToGroup(EntityId entity, string group)
    {
        RequireAlive(entity);
        ArgumentException.ThrowIfNullOrEmpty(group);
        if (IsInGroup(entity, group)) return;
        ref var node = ref Track(entity);
        node.Groups ??= new string[1];
        if (node.GroupCount == node.Groups.Length) Array.Resize(ref node.Groups, node.GroupCount * 2);
        node.Groups[node.GroupCount++] = group;
        RosterOf(_groups, group).Members.Add(entity);
    }

    /// <summary>Takes an entity out of a group; false when it was not in it.</summary>
    public bool RemoveFromGroup(EntityId entity, string group)
    {
        ref var node = ref NodeOf(entity);
        if (Unsafe.IsNullRef(ref node)) return false;
        var at = Array.IndexOf(node.Groups ?? [], group, 0, node.GroupCount);
        if (at < 0) return false;
        Array.Copy(node.Groups!, at + 1, node.Groups!, at, node.GroupCount - at - 1);
        node.Groups![--node.GroupCount] = null!;
        if (_groups.TryGetValue(group, out var roster)) roster.Members.Remove(entity);
        return true;
    }

    public bool IsInGroup(EntityId entity, string group)
    {
        ref var node = ref NodeOf(entity);
        return !Unsafe.IsNullRef(ref node) && Array.IndexOf(node.Groups ?? [], group, 0, node.GroupCount) >= 0;
    }

    /// <summary>The groups an entity is in, in the order it joined them.</summary>
    public ReadOnlySpan<string> GroupsOf(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        return Unsafe.IsNullRef(ref node) || node.Groups is null ? default : node.Groups.AsSpan(0, node.GroupCount);
    }

    /// <summary>A group's members in the order they joined, the dead among them until the frame ends.</summary>
    internal List<EntityId>? MembersOf(string group) => _groups.GetValueOrDefault(group)?.Members;

    /// <summary>The same by a name that is no string, with the name as it was first given; null for a group never named.</summary>
    internal List<EntityId>? MembersOf(ReadOnlySpan<char> group, out string? name) =>
        _groups.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(group, out name, out var roster) ? roster.Members : null;

    /// <summary>Every group named so far, empty ones too.</summary>
    public IEnumerable<string> GroupNames => _groups.Keys;

    // ---- Death ------------------------------------------------------------------------------------

    /// <summary>Despawns an entity and everything that hangs from it, now.</summary>
    public void Destroy(EntityId entity)
    {
        if (!Entities.IsAlive(entity)) return;
        Forget(entity);
    }

    /// <summary>Marks an entity as one with message connections to drop when it dies.</summary>
    internal void Connected(EntityId entity) => Track(entity).Connected = true;

    /// <summary>Marks an entity as one with scripts to stop when it dies.</summary>
    internal void Scripted(EntityId entity) => Track(entity).Scripted = true;

    /// <summary>Lets go of everything the tree holds of an entity and of what hangs from it, unhanging it from its
    /// parent, and despawns them all: the ones still alive.</summary>
    private void Forget(EntityId top)
    {
        _branch.Clear();
        _branch.Add(top);
        for (var at = 0; at < _branch.Count; at++)
        {
            ref var node = ref NodeOf(_branch[at]);
            if (Unsafe.IsNullRef(ref node)) continue;
            foreach (var child in node.Children.Slots)
                if (!child.IsNone) _branch.Add(child);
        }
        Unlink(top);
        var entities = Entities;
        foreach (var entity in _branch)
        {
            ref var node = ref NodeOf(entity);
            if (!Unsafe.IsNullRef(ref node)) Release(entity, ref node);
            entities.Despawn(entity);
        }
        _branch.Clear();
    }

    /// <summary>Lets go of all a dying entity has here but its place among its siblings.</summary>
    private void Release(EntityId entity, ref Node node)
    {
        if (node.Named is { } named)
        {
            DropSiblingName(entity, node.Parent, named.Key);
            MarkDead(named, _namesWithDead);
        }
        if (_namedLater.Count > 0) _namedLater.Remove(entity);
        if (!node.Uuid.IsNil && _byUuid.TryGetValue(node.Uuid, out var holder) && holder == entity) _byUuid.Remove(node.Uuid);
        for (var group = 0; group < node.GroupCount; group++)
            if (_groups.TryGetValue(node.Groups![group], out var members)) MarkDead(members, _groupsWithDead);
        if (node.Connected)
        {
            _world.Messages.Forget(entity);
            if (_world.TryGetModule<Scenes.SceneConnections>(out var connections)) connections.Forget(entity);
        }
        if (node.Scripted && _world.TryGetModule<Scripts>(out var scripts)) scripts.Died(entity);
        if (node.Parent.IsNone && !node.Placed) _unplacedStale = true;
        if (node.Children.Members is { } children) _letGo.Add(children);
        node = default;
    }

    private static void MarkDead(Roster roster, List<Roster> withDead)
    {
        if (roster.HasDead) return;
        roster.HasDead = true;
        withDead.Add(roster);
    }

    private void DropTheDead(Roster roster)
    {
        var members = roster.Members;
        var kept = 0;
        for (var at = 0; at < members.Count; at++)
            if (Entities.IsAlive(members[at])) members[kept++] = members[at];
        members.RemoveRange(kept, members.Count - kept);
        roster.HasDead = false;
    }

    /// <summary>Once a frame, after it: lets go of what the tree holds of entities despawned straight in
    /// <see cref="GameWorld.Entities"/>, despawning what hung from them, closes up the families that have holes, and
    /// drops the dead from names and groups.</summary>
    public void Sweep()
    {
        var entities = Entities;
        if (entities.Structure != _sweptAt)
        {
            foreach (ref readonly var node in _nodes.AsSpan())
                if (!node.Id.IsNone && !entities.IsAlive(node.Id)) _dead.Add(node.Id);
            foreach (var dead in _dead)
                if (!Unsafe.IsNullRef(ref NodeOf(dead))) Forget(dead);
            _dead.Clear();
        }
        foreach (var parent in _holey)
        {
            ref var family = ref FamilyOrNull(parent);
            if (!Unsafe.IsNullRef(ref family) && family.Holes > 0) CloseUp(ref family);
        }
        _holey.Clear();
        foreach (var roster in _namesWithDead)
        {
            DropTheDead(roster);
            if (roster.Members.Count == 0) ForgetEmptyName(roster);
        }
        _namesWithDead.Clear();
        foreach (var roster in _groupsWithDead) DropTheDead(roster);
        _groupsWithDead.Clear();
        // No walk is under way now: what was let go of can be given out again.
        foreach (var members in _letGo) (_shelves[BitOperations.Log2((uint)members.Length)] ??= new()).Push(members);
        _letGo.Clear();
        _sweptAt = entities.Structure;
    }
}

