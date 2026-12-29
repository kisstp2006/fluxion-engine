// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Skeletons;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Timeline;

/// <summary>Plays the world's timelines: after sprites, players, animators and tweens, over which a timeline has the last word, and before the scripts,
/// which have it over a timeline. The figures' bones are worked out after it.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunAfter(typeof(AnimatingSystem))]
[RunBefore(typeof(PoseSkeletons), typeof(ScriptFrameSystem))]
public sealed class PlayTimelines : GameSystem
{
    protected override void Update()
    {
        if (World.TryGetModule<Timelines>(out var timelines)) timelines.Update(Time.Delta, Time.UnscaledDelta);
    }
}
