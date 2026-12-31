// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Says a track's marks to the game as play passes them, in the order that they are passed.</summary>
internal sealed class EventPlaying(GameWorld world, EntityId hears, EventTrack track) : TrackPlaying
{
    private readonly record struct Said(float At, bool Always, TimelinePlayer.MarkReached Message);

    private readonly Said[] _marks =
    [
        .. track.Marks.Select(static mark =>
            new Said(mark.At, mark.Always, new TimelinePlayer.MarkReached(AnimationNames.Intern(mark.Name), mark.Number, AnimationNames.Intern(mark.Text)))),
    ];

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment) { }

    public override void Pass(in TimelineLeg leg)
    {
        var isBackwards = leg.To < leg.From;
        for (var step = 0; step < _marks.Length; step++)
        {
            ref readonly var mark = ref _marks[isBackwards ? _marks.Length - 1 - step : step];
            if (leg.Passes(mark.At) && (!leg.IsSkipped || mark.Always)) world.Messages.Send(hears, mark.Message);
        }
    }
}
