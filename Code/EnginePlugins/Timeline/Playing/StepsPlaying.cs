// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Gives a field of a component one value after another where there is no way between two: an asset, a word, another thing.</summary>
internal sealed class StepsPlaying : TrackPlaying
{
    /// <summary>A key's value as the field's bytes, and what it holds.</summary>
    private readonly record struct Step(byte[] Bytes, HeldResources Held);

    private readonly TimelineStage _stage;
    private readonly PropertyTrack _track;
    private readonly EntityId _entity;
    private readonly PropertyField _field;
    private readonly Step[] _steps;
    private readonly LaidBytes _laid;
    private float _time;
    /// <summary>Whether what it holds went to the scene with the value that it left there.</summary>
    private bool _isLeft;

    private StepsPlaying(PropertyTrack track, TrackBinder binder, PropertyField field, Step[] steps)
    {
        (_stage, _track, _entity, _field, _steps) = (binder.Timeline.Stage, track, binder.Entity, field, steps);
        _laid = new LaidBytes(binder.World, binder.Entity, field);
    }

    public static TrackPlaying? Of(PropertyTrack track, TrackBinder binder)
    {
        if (TrackSource.WhyNoSteps(track) is { } wrong) return binder.Refuse(wrong);
        if (PropertyField.ResolveWhole(track.Field, out var problem) is not { } field) return binder.Refuse($"{track.Field}: {problem.Reason()}");
        if (!field.KeepBytes(binder.World.Entities, binder.Entity, new byte[field.Size])) return binder.Refuse($"{track.Field}: {TrackProblem.NoComponent.Reason()}");
        try
        {
            return new StepsPlaying(track, binder, field, binder.ValuesOf(track.Keys, (key, options, held) => new Step(field.BytesOf(binder.World, key.Value, options, held), held)));
        }
        catch (Exception fault) when (fault is SceneException or ArgumentException)
        {
            return binder.Refuse($"{track.Field}: {fault.Message}");
        }
    }

    /// <summary>Whether the component is still the one it was: newer code of the game may have it otherwise.</summary>
    public override bool StillFits => !_isLeft && SceneComponents.Find(_field.Component.Name) == _field.Component;

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        _time = moment.Time;
        _laid.Lay(_steps[_track.IndexAt(_time)].Bytes);
    }

    public override void Lift() => _laid.Lift();

    public override void Leave()
    {
        if (!_laid.IsLaid) return;
        _laid.Leave();
        _isLeft = true;
        _stage.Leave(_entity, _track.Field, _steps[_track.IndexAt(_time)].Held);
    }

    public override string? ValueOf(EntityId entity, string part, string field) => _laid.IsLaid && entity == _entity && LaidSlot.IsPartOf(_track.Field, part, field) ? "" : null;
}
