// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline;

/// <summary>Finds who has the roles of a timeline in a world, for one player: whom the player gives a role to, else the entity that the file names, as it is in the instance where
/// the player stands, else what is at the path under another role. The game goes by it, and a tool that is to say the same asks it too.
/// <code>
/// var roles = new TimelineRoles(world, door, timeline);
/// var lamp = roles.Of("lamp");        // none where nobody has the role
/// </code></summary>
public sealed class TimelineRoles
{
    private readonly GameWorld _world;
    private readonly EntityId _player;
    private readonly Func<string, EntityId> _given;
    /// <summary>Those of the timeline that this one is played in.</summary>
    private readonly TimelineRoles? _outer;
    /// <summary>The outer timeline's role for each of this one's that has another there.</summary>
    private readonly IReadOnlyDictionary<string, string>? _names;
    private readonly Dictionary<string, EntityId> _found = new(StringComparer.Ordinal);
    /// <summary>The roles that are being looked for, so that two which each stand under the other are found out.</summary>
    private readonly List<string> _looking = [];

    /// <param name="player">Whose timeline it is. None for one that nothing in the world plays: its roles are found by their ids alone.</param>
    public TimelineRoles(GameWorld world, EntityId player, Timeline timeline) : this(world, player, timeline, role => GivenBy(world, player, role)) { }

    /// <param name="given">Who is given a role in place of the one that the file names; none for nobody.</param>
    internal TimelineRoles(GameWorld world, EntityId player, Timeline timeline, Func<string, EntityId> given) => (_world, _player, Timeline, _given) = (world, player, timeline, given);

    private TimelineRoles(TimelineRoles outer, Timeline timeline, IReadOnlyDictionary<string, string>? names) : this(outer._world, outer._player, timeline, static _ => default) => (_outer, _names) = (outer, names);

    public Timeline Timeline { get; private set; }

    /// <summary>The roles of a timeline that is played in this one.</summary>
    /// <param name="names">This one's role for each of the inner one's that has another name here.</param>
    public TimelineRoles Inside(Timeline inner, IReadOnlyDictionary<string, string>? names) => new(this, inner, names);

    /// <summary>Who has a role, as last found; looked for again once that one is gone. None for a role that nobody has, and the player for one without a name.</summary>
    public EntityId Of(string role)
    {
        if (role.Length == 0) return _player;
        if (_found.TryGetValue(role, out var found) && _world.Entities.IsAlive(found)) return found;
        if (_looking.Contains(role)) return default;
        _looking.Add(role);
        found = Find(role);
        _looking.RemoveAt(_looking.Count - 1);
        if (found.IsNone) _found.Remove(role);
        else _found[role] = found;
        return found;
    }

    /// <summary>Looks for all of them anew.</summary>
    internal void Forget() => _found.Clear();

    /// <summary>The same for another timeline in its place.</summary>
    internal void Take(Timeline timeline)
    {
        Timeline = timeline;
        Forget();
    }

    private EntityId Find(string name)
    {
        var given = _outer is null ? _given(name) : _outer.Has(NameOutside(name)) ? _outer.Of(NameOutside(name)) : default;
        if (!given.IsNone && _world.Entities.IsAlive(given)) return given;
        if (Timeline.RoleOf(name) is not { } role) return default;
        if (role.Path is { } path)
        {
            var under = Of(role.Under);
            return under.IsNone ? default : _world.Tree.FindPath(under, path);
        }
        if (role.Entity.IsNil) return default;
        return !_player.IsNone && _world.TryGetModule<SceneKept>(out var kept) ? kept.FindAsFileCalls(_player, role.Entity) : _world.FindUuid(role.Entity).Id;
    }

    private string NameOutside(string name) => _names?.GetValueOrDefault(name) ?? name;

    private bool Has(string name) => name.Length == 0 || Timeline.RoleOf(name) is not null || (_outer is null ? !_given(name).IsNone : _outer.Has(NameOutside(name)));

    /// <summary>Whom a player's own component gives a role to.</summary>
    private static EntityId GivenBy(GameWorld world, EntityId player, string role)
    {
        ref var says = ref world.Entities.FindEvenDisabled<TimelinePlayer>(player);
        var found = default(EntityId);
        if (Unsafe.IsNullRef(ref says)) return found;
        // Of two for one role the later counts.
        foreach (ref readonly var given in (ReadOnlySpan<RoleGiven>)says.Roles)
            if (given.Role.Number != 0 && !given.Entity.IsNone && given.Role.ToString() == role) found = given.Entity;
        return found;
    }
}
