// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Moves a field, a bone, a morph or an expression by what a track says.</summary>
internal sealed class PropertyPlaying : TrackPlaying
{
    private readonly TimelineStage _stage;
    private readonly AnimationRig _rig;
    private readonly TrackSource _source;
    private readonly TrackOver _over;
    private readonly BoundTrack _bound;
    private readonly LaidSlot _laid;

    private PropertyPlaying(TimelineStage stage, TrackSource source, TrackOver over, AnimationTrack target, in BoundTrack bound)
    {
        (_stage, _rig, _source, _over, _bound) = (stage, stage.Rig, source, over, bound);
        _laid = new LaidSlot(stage.World, _rig, target, bound);
    }

    public static TrackPlaying? Of(PropertyTrack track, TrackBinder binder)
    {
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
        if (TrackSource.Of(track, kind, out var wrong) is not { } source) return binder.Refuse(wrong);
        var target = new AnimationTrack("", track.Field) { Bone = track.Bone, Morph = track.Morph, Humanoid = track.Humanoid, Expression = track.Expression };
        var bound = binder.Rig.Bind(target, binder.Entity, out var problem);
        if (problem != TrackProblem.None) binder.Refuse($"{NameOf(track)}: {problem.Reason()}");
        return bound is { } found ? new PropertyPlaying(binder.Timeline.Stage, source, track.Over, target, found) : null;
    }

    private static string NameOf(PropertyTrack track) => string.Concat(track.Bone, track.Morph, track.Humanoid, track.Expression) is { Length: > 0 } name ? name : track.Field;

    public override bool StillFits => _stage.Rig == _rig;

    public override void Lay(in TimelineMoment moment)
    {
        var value = _source.At(moment.Time);
        _laid.Lay(_over == TrackOver.Add ? AnimationRig.FitAdded(_bound, value) : AnimationRig.Fit(_bound, value), over: _over);
    }

    public override void Lift() => _laid.Lift();

    public override void Leave() => _laid.Leave();

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => _laid.IsPlaceOf(things, hasBones);

    public override string? ValueOf(EntityId entity, string part, string field) => _laid.Moves(entity, part, field) ? "" : null;
}
