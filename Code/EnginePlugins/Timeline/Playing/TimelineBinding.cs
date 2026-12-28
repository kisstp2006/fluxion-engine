// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>One timeline bound to a scene for one player or one tool: who has its roles, and what its tracks move.</summary>
internal sealed class TimelineBinding
{
    /// <summary>A track, and what plays it once it is bound.</summary>
    private sealed class Place(TimelineTrack track)
    {
        public readonly TimelineTrack Track = track;
        public TrackPlaying? Playing;
        /// <summary>Who had the role as it was bound.</summary>
        public EntityId Entity;
        /// <summary>Why it moves nothing; null for one that does.</summary>
        public string? Why;
    }

    private readonly TimelineBinding? _outer;
    /// <summary>The outer timeline's role for each of this one's that has another there.</summary>
    private readonly IReadOnlyDictionary<string, string>? _names;
    private readonly TrackBinder _binder;
    private readonly Dictionary<string, EntityId> _roles = new(StringComparer.Ordinal);
    /// <summary>The roles that are being looked for, so that two which each stand under the other are found out.</summary>
    private readonly List<string> _looking = [];
    /// <summary>In the order they are laid: first what switches things on and off, for the others then write to what is there.</summary>
    private Place[] _places = [];
    private int _changesSeen = -1, _givingsSeen;

    public TimelineBinding(TimelineStage stage, Timeline timeline, TimelineBinding? outer = null, IReadOnlyDictionary<string, string>? names = null)
    {
        (Stage, Timeline, _outer, _names) = (stage, timeline, outer, names);
        _binder = new TrackBinder(this);
        _places = PlacesOf(timeline);
        _givingsSeen = stage.Givings;
    }

    public TimelineStage Stage { get; }
    public Timeline Timeline { get; private set; }

    /// <summary>Whether something of it is laid now, or switched.</summary>
    public bool IsLaid { get; private set; }

    /// <summary>Whether it plays <paramref name="timeline"/> itself, or is played by it.</summary>
    public bool IsInside(Timeline timeline) => Timeline == timeline || _outer?.IsInside(timeline) == true;

    // ---- Playing ---------------------------------------------------------------------------------

    /// <summary>Binds what is not bound, and anew what does not fit the scene any more. Called while nothing is laid.</summary>
    public void Fit()
    {
        var isSceneNew = _changesSeen != Stage.Changes;
        var areRolesNew = _givingsSeen != Stage.Givings;
        (_changesSeen, _givingsSeen) = (Stage.Changes, Stage.Givings);
        if (areRolesNew) _roles.Clear();
        foreach (var place in _places)
        {
            if (place.Playing is { } playing)
            {
                var isThere = place.Entity.IsNone || Stage.World.Entities.IsAlive(place.Entity);
                if (isThere && playing.StillFits && (!areRolesNew || RoleOf(place.Track.Role) == place.Entity)) continue;
                Drop(place);
            }
            else if (!isSceneNew) continue;
            Bind(place);
        }
    }

    public void Lay(in TimelineMoment moment)
    {
        IsLaid = true;
        foreach (var place in _places) place.Playing?.Lay(moment);
    }

    public void Pass(in TimelineLeg leg)
    {
        foreach (var place in _places) place.Playing?.Pass(leg);
    }

    public void Lift()
    {
        for (var at = _places.Length - 1; at >= 0; at--) _places[at].Playing?.Lift();
    }

    public void PutBack()
    {
        if (!IsLaid) return;
        IsLaid = false;
        for (var at = _places.Length - 1; at >= 0; at--) _places[at].Playing?.PutBack();
    }

    public void Leave()
    {
        IsLaid = false;
        foreach (var place in _places) place.Playing?.Leave();
    }

    /// <summary>Plays another in its place, as after a change to it: of a track that both have, all that was found stays. Called while nothing is laid.</summary>
    public void Take(Timeline timeline)
    {
        if (timeline != Timeline) Exchange(timeline);
    }

    private void Exchange(Timeline timeline)
    {
        var before = _places;
        var kept = PlacesOf(timeline);
        for (var at = 0; at < kept.Length; at++)
            if (Array.Find(before, place => place.Track == kept[at].Track) is { } same) kept[at] = same;
        for (var at = before.Length - 1; at >= 0; at--)
            if (Array.IndexOf(kept, before[at]) < 0) Drop(before[at]);
        (Timeline, _places, _changesSeen) = (timeline, kept, -1);
        // Who had a role is asked again: the other may give it to another.
        _roles.Clear();
        foreach (var place in _places)
            if (place.Playing is not null && RoleOf(place.Track.Role) != place.Entity) Drop(place);
    }

    /// <summary>Each track that moves nothing, by its id, with why.</summary>
    public IEnumerable<KeyValuePair<string, string>> Problems()
    {
        foreach (var place in _places)
            if (place.Why is { } why) yield return new(place.Track.Id, why);
    }

    /// <summary>What a field is while a track lies over it: see <see cref="TrackPlaying.ValueOf"/>.</summary>
    public string? ValueOf(EntityId entity, string part, string field)
    {
        string? value = null;
        foreach (var place in _places) value = place.Playing?.ValueOf(entity, part, field) ?? value;
        return value;
    }

    private static Place[] PlacesOf(Timeline timeline) =>
        [.. timeline.Tracks.Where(track => !track.IsOff).OrderBy(track => track is SwitchTrack ? 0 : 1).Select(track => new Place(track))];

    private void Drop(Place place)
    {
        place.Playing?.PutBack();
        (place.Playing, place.Entity) = (null, default);
    }

    private void Bind(Place place)
    {
        // The last pass after a player is gone leaves what it had; nothing more is looked for.
        if (!Stage.Player.IsNone && !Stage.World.Entities.IsAlive(Stage.Player)) return;
        var track = place.Track;
        place.Entity = RoleOf(track.Role);
        (_binder.Entity, _binder.Why) = (place.Entity, null);
        if (place.Entity.IsNone && track.NeedsRole) _binder.Refuse(WhyNobodyHas(track.Role));
        else place.Playing = track.Bind(_binder);
        var why = _binder.Why;
        if (why is not null && why != place.Why && track is not UnknownTrack) Stage.Say($"track {track.Id} moves nothing: {why}", Timeline);
        place.Why = why;
    }

    // ---- Roles -----------------------------------------------------------------------------------

    /// <summary>Who has a role, as last found; looked for again once that one is gone. None for a role that nobody has.</summary>
    public EntityId RoleOf(string name)
    {
        if (name.Length == 0) return Stage.Player;
        if (_roles.TryGetValue(name, out var found) && Stage.World.Entities.IsAlive(found)) return found;
        if (_looking.Contains(name)) return default;
        _looking.Add(name);
        found = Find(name);
        _looking.RemoveAt(_looking.Count - 1);
        if (found.IsNone) _roles.Remove(name);
        else _roles[name] = found;
        return found;
    }

    private EntityId Find(string name)
    {
        var given = _outer is null ? Stage.GivenTo(name) : _outer.HasRole(NameOutside(name)) ? _outer.RoleOf(NameOutside(name)) : default;
        if (!given.IsNone && Stage.World.Entities.IsAlive(given)) return given;
        if (Timeline.RoleOf(name) is not { } role) return default;
        if (role.Path is { } path)
        {
            var under = RoleOf(role.Under);
            return under.IsNone ? default : Stage.World.Tree.FindPath(under, path);
        }
        if (role.Entity.IsNil) return default;
        return !Stage.Player.IsNone && Stage.World.TryGetModule<SceneKept>(out var kept) ? kept.FindAsFileCalls(Stage.Player, role.Entity) : Stage.World.FindUuid(role.Entity).Id;
    }

    private string NameOutside(string name) => _names?.GetValueOrDefault(name) ?? name;

    private bool HasRole(string name) =>
        name.Length == 0 || Timeline.RoleOf(name) is not null || (_outer is null ? !Stage.GivenTo(name).IsNone : _outer.HasRole(NameOutside(name)));

    private string WhyNobodyHas(string name)
    {
        if (name.Length == 0) return "it names no role, and no player here has this timeline";
        if (Timeline.RoleOf(name) is not { } role) return $"the timeline has no role called {name}";
        if (role.Path is { } path) return $"nothing is at {path} under {(role.Under.Length == 0 ? "the player" : role.Under)}";
        if (role.Entity.IsNil) return $"nobody is given the role {name}";
        return $"{(role.KnownAs.Length == 0 ? "the entity" : role.KnownAs)} ({role.Entity}), who has the role {name}, is not here";
    }
}
