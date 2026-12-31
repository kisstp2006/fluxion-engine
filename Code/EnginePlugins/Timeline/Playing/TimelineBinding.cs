// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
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
        /// <summary>Who had the other roles that it names then.</summary>
        public KeyValuePair<string, EntityId>[] Named = [];
        /// <summary>Why it moves nothing; null for one that does.</summary>
        public string? Why;
        /// <summary>What holds the values that its keys were read as.</summary>
        public HeldResources[] Held = [];
        /// <summary>The entities that its keys name and that are not here.</summary>
        public Uuid[] Missing = [];
        /// <summary>The tracks whose keys it was bound with.</summary>
        public IReadOnlyList<KeyedTrack> Followed = [];
        /// <summary>The tracks that it plays too.</summary>
        public TimelineTrack[] Parts = [];
    }

    private readonly TimelineBinding? _outer;
    private readonly TimelineRoles _roles;
    private readonly TrackBinder _binder;
    /// <summary>In the order they are laid: first what switches things on and off, for the others then write to what is there.</summary>
    private Place[] _places = [];
    private int _changesSeen = -1, _givingsSeen;
    /// <summary>Whether whom a track moves is not there any more. Kept, as it is asked each frame.</summary>
    private readonly Predicate<Place> _isGone;

    public TimelineBinding(TimelineStage stage, Timeline timeline, TimelineBinding? outer = null, IReadOnlyDictionary<string, string>? names = null)
    {
        (Stage, _outer) = (stage, outer);
        _roles = outer?._roles.Inside(timeline, names) ?? new(stage.World, stage.Player, timeline, stage.GivenTo);
        _binder = new TrackBinder(this);
        _isGone = place => place.Playing is not null && !place.Entity.IsNone && !stage.World.Entities.IsAlive(place.Entity);
        _places = PlacesOf(timeline);
        _givingsSeen = stage.Givings;
    }

    public TimelineStage Stage { get; }
    public Timeline Timeline => _roles.Timeline;

    /// <summary>Whether something of it is laid now, or switched.</summary>
    public bool IsLaid { get; private set; }

    /// <summary>Whether it plays <paramref name="timeline"/> itself, or is played by it.</summary>
    public bool IsInside(Timeline timeline) => Timeline == timeline || _outer?.IsInside(timeline) == true;

    // ---- Playing ---------------------------------------------------------------------------------

    /// <summary>Binds what is not bound, and anew what does not fit the scene any more. Called while nothing is laid.</summary>
    public void Fit()
    {
        // Where one that had a role is gone, another may have it now, and what is under that one.
        var isSceneNew = _changesSeen != Stage.Changes || Array.Exists(_places, _isGone);
        var areRolesNew = _givingsSeen != Stage.Givings;
        (_changesSeen, _givingsSeen) = (Stage.Changes, Stage.Givings);
        if (areRolesNew) _roles.Forget();
        foreach (var place in _places)
        {
            if (place.Playing is { } playing)
            {
                if (!_isGone(place) && playing.StillFits && (!areRolesNew || HasItsRoles(place)) && !(isSceneNew && FindsMore(place, playing))) continue;
                Drop(place);
            }
            else if (!isSceneNew) continue;
            Bind(place);
        }
    }

    /// <summary>Whether those that had the roles of a track as it was bound have them still.</summary>
    private bool HasItsRoles(Place place) => RoleOf(place.Track.Role) == place.Entity && Array.TrueForAll(place.Named, named => RoleOf(named.Key) == named.Value);

    private bool FindsMore(Place place, TrackPlaying playing)
    {
        foreach (var missing in place.Missing)
            if (!Stage.World.ModuleOrAdd<SceneKept>().FindAsFileCalls(Stage.Player, missing).IsNone) return true;
        return playing.FindsMore;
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
            if (Array.Find(before, place => place.Track == kept[at].Track && IsSame(place, timeline)) is { } same) kept[at] = same;
        for (var at = before.Length - 1; at >= 0; at--)
            if (Array.IndexOf(kept, before[at]) < 0)
            {
                Drop(before[at]);
                Stage.Assets.LetGo(before[at].Held);
            }
        (_places, _changesSeen) = (kept, -1);
        // Who had a role is asked again: the other may give it to another.
        _roles.Take(timeline);
        foreach (var place in _places)
            if (place.Playing is not null && !HasItsRoles(place)) Drop(place);
    }

    /// <summary>Whether what a track was bound with beside itself is the same in another timeline.</summary>
    private static bool IsSame(Place place, Timeline timeline) =>
        place.Followed.All(track => timeline.TrackOf(track.Id) == track) && place.Parts.SequenceEqual(place.Track.PartsIn(timeline));

    /// <summary>Each track that moves nothing, by its id, with why.</summary>
    public IEnumerable<KeyValuePair<string, string>> Problems()
    {
        foreach (var place in _places)
            if (place.Why is { } why) yield return new(place.Track.Id, why);
    }

    /// <summary>The same of something that is played inside it, however deep: see <see cref="TrackPlaying.ProblemsIn"/>.</summary>
    public IEnumerable<KeyValuePair<string, string>>? ProblemsIn(object played) =>
        ReferenceEquals(Timeline, played) ? Problems() : _places.Select(place => place.Playing?.ProblemsIn(played)).FirstOrDefault(static found => found is not null);

    /// <summary>The limb that a track holds, here or in something that is played inside it: see <see cref="TimelinePose.LimbOf"/>.</summary>
    public LimbShown? LimbIn(object played, string track) => ReferenceEquals(Timeline, played)
        ? (Array.Find(_places, place => place.Track.Id == track)?.Playing as LimbPlaying)?.Limb
        : _places.Select(place => place.Playing?.LimbIn(played, track)).FirstOrDefault(static found => found is not null);

    /// <summary>What a field is while a track lies over it: see <see cref="TrackPlaying.ValueOf"/>.</summary>
    public string? ValueOf(EntityId entity, string part, string field)
    {
        string? value = null;
        foreach (var place in _places) value = place.Playing?.ValueOf(entity, part, field) ?? value;
        return value;
    }

    /// <summary>See <see cref="TrackPlaying.CanMove"/>.</summary>
    public bool CanMove(MovedThings things) => Array.Exists(_places, place => place.Playing?.CanMove(things) == true);

    /// <summary>See <see cref="TrackPlaying.AddGuides"/>.</summary>
    public void AddGuides(MovedThings things)
    {
        foreach (var place in _places)
            if (place.Playing is { } playing && playing.CanMove(things)) playing.AddGuides(things);
    }

    /// <summary>All that has a part in where some things are, in the order that it is laid.</summary>
    public TrackPlaying[] Moving(MovedThings things)
    {
        for (var size = 0; size != things.Size;)
        {
            size = things.Size;
            AddGuides(things);
        }
        return [.. _places.Select(static place => place.Playing).OfType<TrackPlaying>().Where(playing => playing.CanMove(things))];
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
        _binder.Begin(place.Entity);
        try
        {
            if (place.Entity.IsNone && track.NeedsRole) _binder.Refuse(WhyNobodyHas(track.Role));
            else place.Playing = track.Bind(_binder);
        }
        catch (Exception wrong)
        {
            // Its values are what a person wrote, and a script that is made to read them is the game's own code: whatever is wrong there, the other tracks play.
            _binder.Refuse(wrong.Message);
        }
        // What the keys held before goes only now: a file that they still name is not read again.
        var before = place.Held;
        (place.Held, place.Missing, place.Followed, place.Named) = ([.. _binder.Held], [.. _binder.Missing], [.. _binder.Followed], [.. _binder.Named]);
        place.Parts = [.. track.PartsIn(Timeline)];
        Stage.Assets.LetGo(before);
        var why = _binder.Why;
        if (why is not null && why != place.Why && track is not UnknownTrack) Stage.Say($"Track {track.Id} has no effect: {why}", Timeline);
        place.Why = why;
    }

    // ---- Roles -----------------------------------------------------------------------------------

    public EntityId RoleOf(string name) => _roles.Of(name);

    private string WhyNobodyHas(string name)
    {
        if (name.Length == 0) return "no role is set, and no entity plays this timeline";
        if (Timeline.RoleOf(name) is not { } role) return $"role '{name}' does not exist";
        if (role.Path is { } path) return $"{(role.Under.Length == 0 ? "the player" : role.Under)} has no child '{path}'";
        if (role.Entity.IsNil) return $"no entity is assigned to role '{name}'";
        return $"{(role.KnownAs.Length == 0 ? "the entity" : role.KnownAs)} ({role.Entity}), assigned to role '{name}', does not exist";
    }
}
