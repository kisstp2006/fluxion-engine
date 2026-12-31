// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Switches an entity on and off along a track's keys. It stays switched from frame to frame, as each switching has the world put all that is under
/// it somewhere else.</summary>
internal sealed class SwitchPlaying : TrackPlaying
{
    /// <summary>What a scene calls it.</summary>
    private const string EnabledField = "enabled";

    private readonly SwitchedEntities _switched;
    private readonly EntityId _entity;
    private readonly (float Time, bool On)[] _keys;
    private bool _on, _isLaid;

    private SwitchPlaying(SwitchedEntities switched, EntityId entity, SwitchTrack track)
    {
        (_switched, _entity) = (switched, entity);
        _keys = [.. track.Keys.Select(static key => (key.Time, key.Value == SwitchTrack.On))];
    }

    public static TrackPlaying? Of(SwitchTrack track, TrackBinder binder)
    {
        var tree = binder.World.Tree;
        if (track.Keys.Count == 0) return binder.Refuse("the track has no keys");
        if (binder.Entity == binder.Player) return binder.Refuse("it would disable the entity that plays the timeline");
        if (!binder.Player.IsNone && tree.IsDescendantOf(binder.Player, binder.Entity))
            return binder.Refuse("it would disable a parent of the entity that plays the timeline");
        return new SwitchPlaying(binder.World.ModuleOrAdd<SwitchedEntities>(), binder.Entity, track);
    }

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        if (moment.Time < _keys[0].Time)
        {
            PutBack();
            return;
        }
        var last = 0;
        while (last + 1 < _keys.Length && _keys[last + 1].Time <= moment.Time) last++;
        if (!_isLaid) _switched.Take(_entity);
        (_isLaid, _on) = (true, _keys[last].On);
        _switched.Ask(_entity, _on);
    }

    public override void Lift() { }

    public override void PutBack() => LetGo(kept: null);

    public override void Leave() => LetGo(_on);

    private void LetGo(bool? kept)
    {
        if (_isLaid) _switched.LetGo(_entity, kept);
        _isLaid = false;
    }

    public override string? ValueOf(EntityId entity, string part, string field) =>
        _isLaid && entity == _entity && part.Length == 0 && field == EnabledField ? _on ? SwitchTrack.On : SwitchTrack.Off : null;
}
