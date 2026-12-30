// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Moves a field, a bone, a morph or an expression along a track's keys.</summary>
internal sealed class PropertyPlaying : TrackPlaying
{
    private readonly TimelineStage _stage;
    private readonly AnimationRig _rig;
    private readonly AnimationTrack _keys;
    private readonly BoundTrack _bound;
    private readonly LaidSlot _laid;
    private int _cursor;

    private PropertyPlaying(TimelineStage stage, AnimationTrack keys, in BoundTrack bound)
    {
        (_stage, _rig, _keys, _bound) = (stage, stage.Rig, keys, bound);
        _laid = new LaidSlot(stage.World, _rig, keys, bound);
    }

    public static TrackPlaying? Of(PropertyTrack track, TrackBinder binder)
    {
        if (track.Keys.Count == 0) return binder.Refuse("the track has no keys");
        var kind = ValueKind.Number;
        if (track.MovesField)
        {
            if (KeptPlaying.IsKept(track, binder)) return KeptPlaying.Of(track, binder);
            var field = PropertyField.Resolve(track.Field, out var why);
            if (field?.Kind == ValueKind.Name || why == TrackProblem.CannotMove) return StepsPlaying.Of(track, binder);
            if (field is null) return binder.Refuse($"{track.Field}: {why.Reason()}");
            kind = field.Kind;
        }
        else if (track.Bone.Length > 0 || track.Humanoid.Length > 0) kind = track.Field == TrackProperties.Rotation ? ValueKind.Rotation : ValueKind.Vector3;
        if (KeyValues.Of(track, kind, out var wrong) is not { } keys) return binder.Refuse(wrong);
        var bound = binder.Rig.Bind(keys, binder.Entity, out var problem);
        if (problem != TrackProblem.None) binder.Refuse($"{NameOf(track)}: {problem.Reason()}");
        return bound is { } found ? new PropertyPlaying(binder.Timeline.Stage, keys, found) : null;
    }

    private static string NameOf(PropertyTrack track) => string.Concat(track.Bone, track.Morph, track.Humanoid, track.Expression) is { Length: > 0 } name ? name : track.Field;

    public override bool StillFits => _stage.Rig == _rig;

    public override void Lay(in TimelineMoment moment) => _laid.Lay(AnimationRig.SampleTrack(_keys, _bound, moment.Time, ref _cursor));

    public override void Lift() => _laid.Lift();

    public override void Leave() => _laid.Leave();

    public override string? ValueOf(EntityId entity, string part, string field) => _laid.Moves(entity, part, field) ? "" : null;
}
