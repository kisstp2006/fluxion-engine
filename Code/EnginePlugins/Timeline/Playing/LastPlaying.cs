// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Skeletons;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A track that goes by where the others have things, as one that looks at a hand: it is laid once all tracks of all timelines were, and taken off before any of them is.</summary>
internal abstract class LastPlaying(GameWorld world) : TrackPlaying
{
    private readonly LaidLast _last = world.ModuleOrAdd<LaidLast>();

    public sealed override void Lay(in TimelineMoment moment) => _last.Ask(this, moment);

    public sealed override void PutBack() => _last.LetGo(this);

    public sealed override void Leave() => _last.Keep(this);

    /// <summary>Whether it bends a limb: these come before the others, which may look at a hand.</summary>
    public virtual bool IsLimb => false;

    /// <summary>The same as <see cref="Lay"/>, with all others laid.</summary>
    public abstract void LayLast(in TimelineMoment moment);

    /// <summary>The same as <see cref="TrackPlaying.Lift"/>.</summary>
    public abstract void LiftFirst();

    /// <summary>The same as <see cref="Leave"/>, after it was laid.</summary>
    public abstract void LeaveLast();
}

/// <summary>The tracks of a world that are laid last, in the order they asked.</summary>
internal sealed class LaidLast : WorldModule
{
    private readonly record struct Asked(LastPlaying Track, TimelineMoment Moment, bool IsKept);

    private readonly List<Asked> _asked = [];

    protected override void Initialize() { }

    public void Ask(LastPlaying track, in TimelineMoment moment) => _asked.Add(new(track, moment, IsKept: false));

    /// <summary>Once it is laid it is no longer the track's.</summary>
    public void Keep(LastPlaying track)
    {
        if (PlaceOf(track) is >= 0 and var at) _asked[at] = _asked[at] with { IsKept = true };
    }

    public void LetGo(LastPlaying track)
    {
        track.LiftFirst();
        if (PlaceOf(track) is >= 0 and var at) _asked.RemoveAt(at);
    }

    private int PlaceOf(LastPlaying track) => _asked.FindLastIndex(asked => asked.Track == track);

    /// <summary>Called once all others are laid.</summary>
    public void Settle()
    {
        if (_asked.Count == 0) return;
        Settle(isLimb: true);
        Settle(isLimb: false);
        _asked.RemoveAll(static asked => asked.IsKept);
    }

    private void Settle(bool isLimb)
    {
        if (!_asked.Exists(asked => asked.Track.IsLimb == isLimb)) return;
        // What hangs from a bone is there only now.
        if (World.TryGetModule<SkeletonPoses>(out var poses)) poses.Update();
        foreach (var (track, moment, isKept) in _asked)
        {
            if (track.IsLimb != isLimb) continue;
            track.LayLast(moment);
            if (isKept) track.LeaveLast();
        }
    }

    /// <summary>Called before any of the others is taken off.</summary>
    public void Lift()
    {
        for (var at = _asked.Count - 1; at >= 0; at--) _asked[at].Track.LiftFirst();
        _asked.Clear();
    }
}
