// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>One line of a timeline: what a role does along it. A kind of track is a class that derives from this and is handed to
/// <see cref="TimelineTrackKinds"/>; the timeline's own are made the same way.</summary>
public abstract class TimelineTrack
{
    /// <summary>Its key in the file: any short word that no other track there has.</summary>
    public string Id { get; set; } = "";
    /// <summary>Who it is of, by the role's name; empty for the player's own entity.</summary>
    public string Role { get; set; } = "";
    /// <summary>The <see cref="TimelineGroup"/> that a tool shows it in, by its id; empty for none.</summary>
    public string Group { get; set; } = "";
    /// <summary>Whether it is left out, as if it was not there.</summary>
    public bool IsOff { get; set; }

    /// <summary>What a file calls its kind.</summary>
    public abstract string Kind { get; }

    /// <summary>Where the last of it that a file says is, in seconds.</summary>
    public virtual float End => 0;

    /// <summary>Reads its own fields; those that every track has are read already.</summary>
    protected internal abstract void Read(TimelineObject json);

    /// <summary>Writes its own fields.</summary>
    protected internal abstract void Write(TimelineWriter json);

    /// <summary>Whether it needs somebody who has its role: only then is it bound without one.</summary>
    protected internal virtual bool NeedsRole => true;

    /// <summary>The tracks of a timeline that it plays along with its own, as one thing: it is bound anew as one of them is another.</summary>
    internal virtual IEnumerable<TimelineTrack> PartsIn(Timeline timeline) => [];

    /// <summary>Asks for the files that it names, to have them read before it plays.</summary>
    protected internal virtual void ReadAhead(TimelineAssets assets) { }

    /// <summary>Finds what it moves, for one player or one tool. Asked again when that is gone, or when the scene changed after it could not be found.</summary>
    /// <returns>What moves it; null where there is nothing to do, and with <see cref="TrackBinder.Refuse"/> where it cannot.</returns>
    protected internal abstract TrackPlaying? Bind(TrackBinder binder);

    /// <summary>In the order of their times, those of one time as they stood.</summary>
    protected static void Sort<T>(List<T> items, Func<T, float> time)
    {
        for (var at = 1; at < items.Count; at++)
            if (time(items[at]) < time(items[at - 1]))
            {
                T[] sorted = [.. items.OrderBy(time)];
                items.Clear();
                items.AddRange(sorted);
                return;
            }
    }
}

/// <summary>A track of a kind that nobody here knows: kept as the file has it, and passed over.</summary>
public sealed class UnknownTrack(string kind) : TimelineTrack
{
    public override string Kind { get; } = kind;

    /// <summary>The whole track as the file has it.</summary>
    public string Json { get; internal set; } = "{}";

    protected internal override void Read(TimelineObject json) => Json = json.AllJson;

    protected internal override void Write(TimelineWriter json) { }

    protected internal override bool NeedsRole => false;

    protected internal override TrackPlaying? Bind(TrackBinder binder) => binder.Refuse($"track type '{Kind}' does not exist");
}

/// <summary>The kinds of tracks there are, by the names that files give them. A plugin or a game adds one of its own as it starts:
/// <code>TimelineTrackKinds.Add("shake", static () => new ShakeTrack());</code>
/// Code that is reloaded while the game runs adds its kinds again, in <c>OnReloaded</c> of what added them; a timeline that is loaded by then has the tracks of the older
/// code until its file is read again. Any thread may ask.</summary>
public static class TimelineTrackKinds
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, Func<TimelineTrack>> Makers = new(StringComparer.Ordinal)
    {
        [PropertyTrack.KindName] = static () => new PropertyTrack(),
        [ScriptTrack.KindName] = static () => new ScriptTrack(),
        [SwitchTrack.KindName] = static () => new SwitchTrack(),
        [CurveTrack.KindName] = static () => new CurveTrack(),
        [ClipTrack.KindName] = static () => new ClipTrack(),
        [SpriteTrack.KindName] = static () => new SpriteTrack(),
        [SoundTrack.KindName] = static () => new SoundTrack(),
        [EventTrack.KindName] = static () => new EventTrack(),
        [SubTimelineTrack.KindName] = static () => new SubTimelineTrack(),
        [CameraTrack.KindName] = static () => new CameraTrack(),
        [FocusTrack.KindName] = static () => new FocusTrack(),
        [LimbTrack.KindName] = static () => new LimbTrack(),
    };

    /// <summary>Has tracks that a file calls <paramref name="kind"/> made by <paramref name="make"/>; the last to ask for a name has it.</summary>
    public static void Add(string kind, Func<TimelineTrack> make)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentNullException.ThrowIfNull(make);
        lock (Guard) Makers[kind] = make;
        LoadedCode.WhenUnloaded(make.Method.Module.Assembly, Forget);
    }

    /// <summary>The names of all of them.</summary>
    public static IReadOnlyList<string> All
    {
        get { lock (Guard) return [.. Makers.Keys.Order(StringComparer.Ordinal)]; }
    }

    /// <summary>A new, empty track of a kind; null for one that nobody added.</summary>
    public static TimelineTrack? Make(string kind)
    {
        Func<TimelineTrack>? make;
        lock (Guard) Makers.TryGetValue(kind, out make);
        return make?.Invoke();
    }

    /// <summary>Lets go of what is left of code that is gone: of a kind that the newer code did not add again, a person is told.</summary>
    private static void Forget(Assembly assembly)
    {
        List<string> gone;
        lock (Guard)
        {
            gone = [.. Makers.Where(maker => maker.Value.Method.Module.Assembly == assembly).Select(maker => maker.Key)];
            foreach (var kind in gone) Makers.Remove(kind);
        }
        if (gone.Count > 0 && LoadedCode.IsReplaced(assembly))
            Log.Warning($"The reloaded code of {assembly.GetName().Name} did not register its timeline track types ({string.Join(", ", gone)}). Timelines loaded from now on ignore these tracks. Register the types in OnReloaded as well, or restart the game.");
    }
}
