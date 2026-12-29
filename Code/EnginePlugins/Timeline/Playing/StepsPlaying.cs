// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Gives a field of a component one value after another where there is no way between two: an asset, a word, another thing.</summary>
internal sealed class StepsPlaying : TrackPlaying
{
    private readonly PropertyTrack _track;
    private readonly EntityId _entity;
    private readonly PropertyField _field;
    private readonly byte[][] _values;
    private readonly LaidBytes _laid;

    private StepsPlaying(PropertyTrack track, TrackBinder binder, PropertyField field, byte[][] values)
    {
        (_track, _entity, _field, _values) = (track, binder.Entity, field, values);
        _laid = new LaidBytes(binder.World, binder.Entity, field);
    }

    public static TrackPlaying? Of(PropertyTrack track, TrackBinder binder)
    {
        if (PropertyField.ResolveWhole(track.Field, out var problem) is not { } field) return binder.Refuse($"{track.Field}: {problem.Reason()}");
        if (!field.KeepBytes(binder.World.Entities, binder.Entity, new byte[field.Size])) return binder.Refuse($"{track.Field}: {TrackProblem.NoComponent.Reason()}");
        try
        {
            return new StepsPlaying(track, binder, field, binder.ValuesOf(track.Keys, (key, options, held) => field.BytesOf(binder.World, key.Value, options, held)));
        }
        catch (Exception wrong) when (wrong is SceneException or ArgumentException)
        {
            return binder.Refuse($"{track.Field}: {wrong.Message}");
        }
    }

    /// <summary>Whether the component is still the one it was: newer code of the game may have it otherwise.</summary>
    public override bool StillFits => SceneComponents.Find(_field.Component.Name) == _field.Component;

    public override void Lay(in TimelineMoment moment) => _laid.Lay(_values[_track.IndexAt(moment.Time)]);

    public override void Lift() => _laid.Lift();

    public override void Leave() => _laid.Leave();

    public override string? ValueOf(EntityId entity, string part, string field) => _laid.IsLaid && entity == _entity && LaidSlot.IsPartOf(_track.Field, part, field) ? "" : null;
}
