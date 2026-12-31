// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Where a timeline is as its tracks are laid over the scene.</summary>
/// <param name="Time">Seconds into it.</param>
/// <param name="Speed">How many of its seconds pass in one of the clock's: below nought backwards, and nought while it is held.</param>
/// <param name="Leapt">Whether it came here at once, by a start or a leap, and not on from where it was.</param>
public readonly record struct TimelineMoment(float Time, float Speed, bool Leapt);

/// <summary>A straight way that play has gone along a timeline since it was last laid.</summary>
/// <param name="From">Seconds.</param>
/// <param name="To">Seconds: before <paramref name="From"/> for one that goes backwards.</param>
/// <param name="WithStart">Whether what is at <paramref name="From"/> itself is passed too, as where play begins.</param>
/// <param name="IsSkipped">Whether nobody sees it, and it is gone only to be at its end.</param>
public readonly record struct TimelineLeg(float From, float To, bool WithStart, bool IsSkipped)
{
    /// <summary>Whether what is at <paramref name="time"/> is passed.</summary>
    public bool Passes(float time) =>
        (WithStart && time == From) || (To >= From ? time > From && time <= To : time < From && time >= To);

    /// <summary>The part of it that is between <paramref name="start"/> and <paramref name="end"/>, or null where it is all outside.</summary>
    public TimelineLeg? Within(float start, float end)
    {
        if (MathF.Max(From, To) < start || MathF.Min(From, To) > end) return null;
        var from = Math.Clamp(From, start, end);
        return new TimelineLeg(from, Math.Clamp(To, start, end), WithStart || from != From, IsSkipped);
    }
}

/// <summary>A track while a player or a tool plays it, bound to what it moves: made by the track's <see cref="Tracks.TimelineTrack.Bind"/>. Each
/// frame <see cref="Lift"/> takes off what every track laid, the last first, and then each lays what it says of the moment over what it finds. So
/// a track sees what the scene is without it, and tracks of one thing lie over each other in their order.</summary>
public abstract class TrackPlaying
{
    /// <summary>Moves what the track moves to how it is at a moment.</summary>
    public abstract void Lay(in TimelineMoment moment);

    /// <summary>Takes off what was laid, for as long as the next is not laid: what others wrote there since is left. A track that switches
    /// things, for which each change has a price, leaves it laid here and gives it back in <see cref="PutBack"/>.</summary>
    public virtual void Lift() { }

    /// <summary>Gives back all that it changed, as what it plays is over and to be put back, or is not there at the time.</summary>
    public virtual void PutBack() => Lift();

    /// <summary>Leaves all as it is now, no longer its own, as what it plays is over and to be kept. What it made for itself goes.</summary>
    public virtual void Leave() { }

    /// <summary>Told of each way that play goes, before the moment at its end is laid; nothing is told while someone only looks at a time.</summary>
    public virtual void Pass(in TimelineLeg leg) { }

    /// <summary>What a field is while the track lies over it, for a tool that shows it: null for one that it leaves alone, and empty for one of a component, which
    /// has it itself.</summary>
    /// <param name="part">The component's name in a scene, <c>scripts/</c> and a script's, or nothing for the entity's own.</param>
    /// <param name="field">The field's name there.</param>
    public virtual string? ValueOf(EntityId entity, string part, string field) => null;

    /// <summary>What is wrong with something that is played inside it, a timeline or a clip: why a track of it moves nothing, by the track's id, or of a clip by its place. Null where
    /// that is not played here.</summary>
    public virtual IEnumerable<KeyValuePair<string, string>>? ProblemsIn(object played) => null;

    /// <summary>The limb that a track holds of a timeline which this one plays: see <see cref="TimelinePose.LimbOf"/>.</summary>
    internal virtual LimbShown? LimbIn(object played, string track) => null;

    /// <summary>Whether it can move the place of one of some things, which are all that something hangs from: only those that can are laid to find the way that this goes. True where a track does not know.</summary>
    public virtual bool CanMove(MovedThings things) => true;

    /// <summary>Adds what the track goes by itself, as a hand does by the rail that it holds: whatever moves that has a part in the way too. Asked only of one that can move the things.</summary>
    public virtual void AddGuides(MovedThings things) { }

    /// <summary>Whether what it was bound to is still there and the same. Where it is not, it is put back and the track bound anew.</summary>
    public virtual bool StillFits => true;

    /// <summary>Whether something is here now that was missing as it was bound: then it is bound anew. Asked now and then while things come and go.</summary>
    public virtual bool FindsMore => false;
}
