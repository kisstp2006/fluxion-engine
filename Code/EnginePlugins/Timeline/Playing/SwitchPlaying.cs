// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Switches an entity on and off along a track's keys. It stays switched from frame to frame, as each switching has the world put all that is under
/// it somewhere else.</summary>
internal sealed class SwitchPlaying : TrackPlaying
{
    /// <summary>What a scene calls it.</summary>
    private const string EnabledField = "enabled";

    private readonly GameWorld _world;
    private readonly EntityId _entity;
    private readonly (float Time, bool On)[] _keys;
    private bool _under, _isLaid;

    private SwitchPlaying(GameWorld world, EntityId entity, SwitchTrack track)
    {
        (_world, _entity) = (world, entity);
        _keys = [.. track.Keys.Select(static key => (key.Time, key.Value == SwitchTrack.On))];
    }

    public static TrackPlaying? Of(SwitchTrack track, TrackBinder binder)
    {
        var tree = binder.World.Tree;
        if (track.Keys.Count == 0) return binder.Refuse("it has no key");
        if (binder.Entity == binder.Player) return binder.Refuse("it would switch off the entity that plays the timeline, and the timeline with it");
        if (!binder.Player.IsNone && tree.IsDescendantOf(binder.Player, binder.Entity))
            return binder.Refuse("it would switch off what the entity that plays the timeline hangs from, and the timeline with it");
        return new SwitchPlaying(binder.World, binder.Entity, track);
    }

    public override void Lay(in TimelineMoment moment)
    {
        if (moment.Time < _keys[0].Time)
        {
            PutBack();
            return;
        }
        var last = 0;
        while (last + 1 < _keys.Length && _keys[last + 1].Time <= moment.Time) last++;
        if (!_isLaid) (_isLaid, _under) = (true, _world.Tree.IsEnabled(_entity));
        Switch(_keys[last].On);
    }

    public override void Lift() { }

    public override void PutBack()
    {
        if (!_isLaid) return;
        _isLaid = false;
        if (_world.Entities.IsAlive(_entity)) Switch(_under);
    }

    public override void Leave() => _isLaid = false;

    public override string? ValueOf(EntityId entity, string part, string field) =>
        _isLaid && entity == _entity && part.Length == 0 && field == EnabledField ? _world.Tree.IsEnabled(entity) ? SwitchTrack.On : SwitchTrack.Off : null;

    private void Switch(bool on)
    {
        if (_world.Tree.IsEnabled(_entity) != on) _world.Tree.SetEnabled(_entity, on);
    }
}
