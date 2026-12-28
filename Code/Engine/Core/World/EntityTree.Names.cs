// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Ecs;

namespace Fluxion.Core.World;

// What entities are called, and finding them by it: alone, among siblings and along a path.
public sealed partial class EntityTree
{
    /// <summary>What those are to be called whose parent is not there yet: nobody else's name is in their way until it is.</summary>
    private readonly Dictionary<EntityId, string?> _namedLater = [];

    /// <summary>Has the name an entity is given from now on only noted, until <see cref="TakeLaterName"/> asks for it.</summary>
    internal void NameLater(EntityId entity) => _namedLater[entity] = null;

    /// <summary>The name that was noted. The next one is given again.</summary>
    internal string? TakeLaterName(EntityId entity) => _namedLater.Remove(entity, out var name) ? name : null;

    /// <summary>Whether a name was only noted.</summary>
    private bool IsNamedLater(EntityId entity, string? name)
    {
        if (_namedLater.Count == 0 || !_namedLater.ContainsKey(entity)) return false;
        _namedLater[entity] = string.IsNullOrEmpty(name) ? null : name;
        return true;
    }

    /// <summary>What an entity is called, or null.</summary>
    public string? NameOf(EntityId entity)
    {
        ref var node = ref NodeOf(entity);
        if (!Unsafe.IsNullRef(ref node) && node.Named is { } named) return named.Key;
        return _namedLater.Count == 0 ? null : _namedLater.GetValueOrDefault(entity);
    }

    /// <summary>Calls an entity <paramref name="name"/> unless a sibling is called that; null or empty takes its name
    /// away.</summary>
    public bool TryRename(EntityId entity, string? name)
    {
        RequireAlive(entity);
        if (IsNamedLater(entity, name)) return true;
        if (string.IsNullOrEmpty(name))
        {
            GiveName(entity, null);
            return true;
        }
        if (SiblingNamed(ParentOf(entity), name, entity) is { IsNone: false }) return false;
        GiveName(entity, name);
        return true;
    }

    /// <summary>Calls an entity <paramref name="name"/>, or, when a sibling is called that, the first free name after
    /// it: "Rock 2", "Rock 3".</summary>
    public void Rename(EntityId entity, string? name)
    {
        RequireAlive(entity);
        if (IsNamedLater(entity, name)) return;
        GiveName(entity, string.IsNullOrEmpty(name) ? null : FreeName(ParentOf(entity), name, entity));
    }

    /// <summary><paramref name="wanted"/>, or it with the first number after it that no child of
    /// <paramref name="parent"/> but <paramref name="except"/> is called.</summary>
    private string FreeName(EntityId parent, string wanted, EntityId except)
    {
        if (SiblingNamed(parent, wanted, except).IsNone) return wanted;
        Span<char> tried = wanted.Length <= MostNameOnStack ? stackalloc char[wanted.Length + NumberRoom] : new char[wanted.Length + NumberRoom];
        wanted.CopyTo(tried);
        tried[wanted.Length] = NumberSeparator;
        ref var next = ref _nextNumber.GetOrAdd(parent.Value, wanted);
        for (var number = Math.Max(next, FirstNameNumber); number < MaxNameNumber; number++)
        {
            number.TryFormat(tried[(wanted.Length + 1)..], out var digits, provider: CultureInfo.InvariantCulture);
            var name = tried[..(wanted.Length + 1 + digits)];
            if (!SiblingNamed(parent, name, except).IsNone) continue;
            next = number;
            return name.ToString();
        }
        return wanted;
    }

    /// <summary>The living child of <paramref name="parent"/> but <paramref name="except"/> called
    /// <paramref name="name"/>.</summary>
    private EntityId SiblingNamed(EntityId parent, ReadOnlySpan<char> name, EntityId except)
    {
        if (!_bySiblingName.TryGetValue(parent.Value, name, out var holder) || holder == except) return default;
        // Despawned straight in the entities, it keeps its name until the frame ends.
        return Entities.IsAlive(holder) ? holder : default;
    }

    private void GiveName(EntityId entity, string? name)
    {
        ref var known = ref NodeOf(entity);
        var old = Unsafe.IsNullRef(ref known) ? null : known.Named;
        if (old?.Key == name) return;
        if (old is not null)
        {
            DropSiblingName(entity, known.Parent, old.Key);
            known.Named = null;
            LeaveName(old, entity);
        }
        if (name is null) return;
        ref var node = ref Track(entity);
        ref var roster = ref _named.GetOrAdd(WholeWorld, name);
        roster ??= new Roster(name);
        roster.Members.Add(entity);
        node.Named = roster;
        _bySiblingName.Set(node.Parent.Value, name, entity);
    }

    private void DropSiblingName(EntityId entity, EntityId parent, string name)
    {
        if (!_bySiblingName.TryGetValue(parent.Value, name, out var holder) || holder != entity) return;
        _bySiblingName.Remove(parent.Value, name);
        _nextNumber.Remove(parent.Value, name);
        // The number it had is free again.
        var separator = name.LastIndexOf(NumberSeparator);
        if (separator <= 0 || !int.TryParse(name.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return;
        var counted = name.AsSpan(0, separator);
        if (_nextNumber.TryGetValue(parent.Value, counted, out var next) && number < next) _nextNumber.GetOrAdd(parent.Value, counted.ToString()) = number;
    }

    private void LeaveName(Roster roster, EntityId entity)
    {
        roster.Members.Remove(entity);
        if (roster.Members.Count == 0) ForgetEmptyName(roster);
    }

    /// <summary>Takes a name nobody has any more out of the names, unless another roster has taken its place.</summary>
    private void ForgetEmptyName(Roster roster)
    {
        if (_named.TryGetValue(WholeWorld, roster.Key, out var known) && known == roster) _named.Remove(WholeWorld, roster.Key);
    }

    private static Roster RosterOf(Dictionary<string, Roster> rosters, string key)
    {
        ref var roster = ref CollectionsMarshal.GetValueRefOrAddDefault(rosters, key, out _);
        return roster ??= new Roster(key);
    }

    /// <summary>The first living entity called <paramref name="name"/>, in the order they were given it, though none inside another called
    /// so: a door before the part of its model that is called a door too. None when nothing is.</summary>
    public EntityId Find(string name)
    {
        if (!_named.TryGetValue(WholeWorld, name, out var roster)) return default;
        var entities = Entities;
        foreach (var holder in CollectionsMarshal.AsSpan(roster.Members))
            if (entities.IsAlive(holder) && !IsHidden(holder)) return OutermostNamed(holder, name);
        return default;
    }

    /// <summary>The highest of what <paramref name="entity"/> hangs from, itself among them, that is called <paramref name="name"/>.</summary>
    private EntityId OutermostNamed(EntityId entity, string name)
    {
        var outermost = entity;
        for (var above = ParentOf(entity); !above.IsNone; above = ParentOf(above))
            if (NameOf(above) == name && !IsHidden(above)) outermost = above;
        return outermost;
    }

    /// <summary>The child of <paramref name="parent"/> called <paramref name="name"/>; the roots for none.</summary>
    public EntityId ChildNamed(EntityId parent, ReadOnlySpan<char> name) => SiblingNamed(parent, name, default);

    /// <summary>Where a path of names leads from <paramref name="from"/>: "Arm/Hand" is its child called Arm and that
    /// one's child called Hand, ".." a step up, "." a step nowhere, and a path that starts with "/" starts from the
    /// roots. None where a step finds nothing.</summary>
    public EntityId FindPath(EntityId from, ReadOnlySpan<char> path)
    {
        var at = path.StartsWith('/') ? default : from;
        foreach (var range in path.Split('/'))
        {
            var part = path[range];
            if (part.IsEmpty || part is ".") continue;
            if (part is "..")
            {
                if (at.IsNone) return default;
                at = ParentOf(at);
                continue;
            }
            at = ChildNamed(at, part);
            if (at.IsNone) return default;
        }
        return IsHidden(at) && !IsHidden(from) ? default : at;
    }

    /// <summary>The first entity called <paramref name="name"/> that hangs from <paramref name="root"/>, however far
    /// down: a family's members before their children, in the tree's order. The whole world for none.</summary>
    public EntityId FindIn(EntityId root, string name)
    {
        _lookingIn.Clear();
        _lookingIn.Add(root);
        while (_lookingIn.Count > 0)
        {
            var parent = _lookingIn[^1];
            _lookingIn.RemoveAt(_lookingIn.Count - 1);
            var first = _lookingIn.Count;
            foreach (var child in ChildrenOf(parent))
            {
                if (NameOf(child.Id) == name) return child.Id;
                _lookingIn.Add(child.Id);
            }
            _lookingIn.Reverse(first, _lookingIn.Count - first);
        }
        return default;
    }
}
