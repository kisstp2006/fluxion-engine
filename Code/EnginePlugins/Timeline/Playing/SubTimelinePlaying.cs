// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Plays other timelines at their times of this one, for the same player. After its time each is as it ends: held where it is, or, with
/// <see cref="TimelineEnd.PutBack"/>, gone.</summary>
internal sealed class SubTimelinePlaying : TrackPlaying
{
    private sealed class Block(SubTimelineBlock given)
    {
        public readonly SubTimelineBlock Given = given;
        public TimelineBinding? Inner;
    }

    private readonly TimelineBinding _outer;
    private readonly Block[] _blocks;

    private SubTimelinePlaying(TimelineBinding outer, SubTimelineTrack track) =>
        (_outer, _blocks) = (outer, [.. track.Blocks.Select(static given => new Block(given))]);

    public static TrackPlaying? Of(SubTimelineTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("the track has no timelines");
        foreach (var block in track.Blocks)
        {
            if (binder.Why is not null) break;
            if (binder.Assets.Get<Timeline>(block.Timeline) is not { } timeline) binder.Refuse(binder.Assets.WhyNot<Timeline>(block.Timeline));
            else if (binder.Timeline.IsInside(timeline)) binder.Refuse($"{block.Timeline} contains itself");
        }
        return new SubTimelinePlaying(binder.Timeline, track);
    }

    public override void Lay(in TimelineMoment moment)
    {
        foreach (var block in _blocks)
        {
            if (InnerOf(block) is not { } inner) continue;
            var given = block.Given;
            var end = given.At + given.LengthOf(inner.Timeline.Length);
            var isOver = moment.Time > end || given.Inside(moment.Time) > inner.Timeline.Length;
            if (moment.Time < given.At || (isOver && inner.Timeline.AtEnd == TimelineEnd.PutBack))
            {
                inner.PutBack();
                continue;
            }
            inner.Fit();
            inner.Lay(new TimelineMoment(TimeIn(block, inner, moment.Time, end), isOver ? 0 : moment.Speed * given.Speed, moment.Leapt));
        }
    }

    public override void Pass(in TimelineLeg leg)
    {
        foreach (var block in _blocks)
        {
            if (InnerOf(block) is not { } inner) continue;
            var given = block.Given;
            var end = MathF.Min(given.At + given.LengthOf(inner.Timeline.Length), given.At + (inner.Timeline.Length - given.From) / given.Speed);
            // One that is to begin past its own end has nothing to pass.
            if (end < given.At || leg.Within(given.At, end) is not { } inside) continue;
            inner.Fit();
            inner.Pass(new TimelineLeg(TimeIn(block, inner, inside.From, end), TimeIn(block, inner, inside.To, end), inside.WithStart, inside.IsSkipped));
        }
    }

    public override void Lift()
    {
        for (var at = _blocks.Length - 1; at >= 0; at--) _blocks[at].Inner?.Lift();
    }

    public override void PutBack()
    {
        for (var at = _blocks.Length - 1; at >= 0; at--) _blocks[at].Inner?.PutBack();
    }

    public override void Leave()
    {
        foreach (var block in _blocks) block.Inner?.Leave();
    }

    public override bool CanMove(MovedThings things) => Array.Exists(_blocks, block =>
    {
        if (InnerOf(block) is not { } inner) return false;
        // One whose time has not come yet is not bound.
        inner.Fit();
        return inner.CanMove(things);
    });

    public override void AddGuides(MovedThings things)
    {
        foreach (var block in _blocks) InnerOf(block)?.AddGuides(things);
    }

    public override string? ValueOf(EntityId entity, string part, string field)
    {
        string? value = null;
        foreach (var block in _blocks) value = block.Inner?.ValueOf(entity, part, field) ?? value;
        return value;
    }

    public override IEnumerable<KeyValuePair<string, string>>? ProblemsIn(object played) => _blocks.Select(block => block.Inner?.ProblemsIn(played)).FirstOrDefault(static found => found is not null);

    internal override LimbShown? LimbIn(object played, string track) => _blocks.Select(block => block.Inner?.LimbIn(played, track)).FirstOrDefault(static found => found is not null);

    /// <summary>Where in the inner one a time of the outer is.</summary>
    private static float TimeIn(Block block, TimelineBinding inner, float time, float end) =>
        Math.Clamp(block.Given.Inside(MathF.Min(time, end)), 0, inner.Timeline.Length);

    /// <summary>The block's timeline bound, once its file is there; made of the new one when the file was read again.</summary>
    private TimelineBinding? InnerOf(Block block)
    {
        if (_outer.Stage.Assets.Get<Timeline>(block.Given.Timeline) is not { } timeline || _outer.IsInside(timeline)) return null;
        block.Inner ??= new TimelineBinding(_outer.Stage, timeline, _outer, block.Given.Roles);
        block.Inner.Take(timeline);
        return block.Inner;
    }
}
