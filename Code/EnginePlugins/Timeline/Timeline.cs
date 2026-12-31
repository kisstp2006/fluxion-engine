// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Id;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline;

/// <summary>What becomes of what a timeline moved, once it is over.</summary>
public enum TimelineEnd : byte
{
    /// <summary>All of it stays as the timeline left it, and anything else may move it again.</summary>
    Keep,
    /// <summary>All of it goes back to what it would be without the timeline.</summary>
    PutBack,
    /// <summary>The timeline goes on holding all of it at its end, until it is stopped.</summary>
    Hold,
}

/// <summary>
/// What happens to the things of a scene along a line of time, from a <c>.timeline</c> file or made in code: tracks, each of a kind
/// (<see cref="TimelineTrackKinds"/>), that move roles. Who has a role stands in the file, and a <see cref="TimelinePlayer"/> can give it to
/// another.
/// <code>
/// var opening = new Timeline { Length = 1.5f };
/// opening.Tracks.Add(new PropertyTrack("Transform3D.position") { Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1.5f, new Vector3(0, 3, 0)) } });
/// player.Timeline = resources.Add("opening", opening);
/// </code>
/// The tracks of one may be those of another, for a tool that changes one of many: what is bound for a track is kept while it is the same
/// object. A track is not to be changed while something plays it.
/// </summary>
public sealed class Timeline
{
    /// <summary>What the file's name ends in.</summary>
    public const string Extension = ".timeline";
    /// <summary>The frames of a second in a timeline that says nothing of them.</summary>
    public const float UsualRate = 30;

    /// <summary>Seconds.</summary>
    public float Length { get; set; } = 1;
    /// <summary>The frames of a second that a tool puts keys on. It plays as smoothly as the game is drawn whatever this is.</summary>
    public float Rate { get; set; } = UsualRate;
    public TimelineEnd AtEnd { get; set; }
    /// <summary>Who takes part, in the file's order.</summary>
    public List<TimelineRole> Roles { get; } = [];
    /// <summary>What a tool shows tracks together under, in the file's order.</summary>
    public List<TimelineGroup> Groups { get; } = [];
    /// <summary>Named times and stretches, in the file's order.</summary>
    public List<TimelineMarker> Markers { get; } = [];
    /// <summary>In the file's order: of two that move one thing, the later has the last word.</summary>
    public List<TimelineTrack> Tracks { get; } = [];

    /// <summary>What it is called in what is said of it: its file.</summary>
    internal string Source { get; set; } = "a timeline";

    /// <summary>The role of that name, or null.</summary>
    public TimelineRole? RoleOf(string name) => Roles.Find(role => role.Name == name);

    /// <summary>The track of that id, or null.</summary>
    public TimelineTrack? TrackOf(string id) => Tracks.Find(track => track.Id == id);

    /// <summary>The first marker of that name, or null: a script finds a time by it that a person may move.</summary>
    public TimelineMarker? MarkerOf(string name) => Markers.Find(marker => marker.Name == name);

    /// <summary>A track as it is played: with the keys at the end of what it follows, and as it is where it follows none.</summary>
    /// <param name="followed">The tracks that it follows, beginning with the nearest: the last of them has the keys.</param>
    /// <param name="wrong">Why there are no keys to be had; empty where there are.</param>
    internal TimelineTrack AsPlayed(TimelineTrack track, out IReadOnlyList<KeyedTrack> followed, out string wrong)
    {
        (followed, wrong) = ([], "");
        if (track is not KeyedTrack { Follows.Length: > 0 } keyed) return track;
        followed = FollowedBy(keyed, out wrong);
        return wrong.Length > 0 ? track : keyed.WithKeysOf(followed);
    }

    private List<KeyedTrack> FollowedBy(KeyedTrack track, out string wrong)
    {
        var followed = new List<KeyedTrack>();
        wrong = "";
        for (var at = track; at.Follows.Length > 0; at = followed[^1])
        {
            var next = TrackOf(at.Follows);
            if (next is null) wrong = $"track '{at.Follows}', which it follows, does not exist";
            else if (next is not KeyedTrack) wrong = $"track '{at.Follows}', which it follows, has no keys";
            else if (next == track || followed.Contains(next)) wrong = $"it follows track '{at.Follows}', which follows it in turn";
            if (wrong.Length > 0) return followed;
            followed.Add((KeyedTrack)next!);
        }
        return followed;
    }

    /// <summary>The timeline in a file's bytes.</summary>
    /// <param name="source">The file, for what is said of it.</param>
    /// <exception cref="InvalidDataException">It is no timeline, is of a newer engine, or something in it is wrong: said with its place.</exception>
    public static Timeline Read(ReadOnlyMemory<byte> bytes, string source) => TimelineFile.Read(bytes, source);

    /// <summary>The text of its file, each key on a line of its own.</summary>
    public string Write() => TimelineFile.Write(this);
}

/// <summary>Someone or something that takes part in a timeline, by a name of the timeline's own: an entity of the scene, or one by its path under
/// another role's. One with neither is given by the <see cref="TimelinePlayer"/>.</summary>
public sealed class TimelineRole(string name)
{
    public string Name { get; } = name;
    /// <summary>The entity, by its UUID in the file of the scene or the prefab where the player stands; none for one that is found by its path.</summary>
    public Uuid Entity { get; set; }
    /// <summary>What the entity was called when it was last looked up: for people, in what is said of a role that is not found.</summary>
    public string KnownAs { get; set; } = "";
    /// <summary>The role that <see cref="Path"/> begins at; empty for the player's own entity.</summary>
    public string Under { get; set; } = "";
    /// <summary>The names on the way down, <c>Hand/Lamp</c>; null for a role that has none.</summary>
    public string? Path { get; set; }
}

/// <summary>Tracks that a tool shows together and folds as one: those whose <see cref="TimelineTrack.Group"/> names it.</summary>
/// <param name="Id">Its key in the file: any short word that no other group there has.</param>
public sealed record TimelineGroup(string Id)
{
    /// <summary>What people call it: <c>Lamps</c>.</summary>
    public string Name { get; init; } = "";
    /// <summary>As <c>#ffcc66</c>; empty for none.</summary>
    public string Color { get; init; } = "";
}

/// <summary>A time that has a name, or a stretch: for people, for keys that are put just there, and for a script that looks for it. It says nothing to the game as it is passed; an
/// <see cref="EventTrack"/>'s mark does.</summary>
/// <param name="Id">Its key in the file: any short word that no other marker there has.</param>
/// <param name="At">Seconds.</param>
public sealed record TimelineMarker(string Id, float At)
{
    public string Name { get; init; } = "";
    /// <summary>Seconds; nought for a time alone.</summary>
    public float Length { get; init; }
    /// <summary>As <c>#ffcc66</c>; empty for the usual one.</summary>
    public string Color { get; init; } = "";
}

/// <summary>A value of a track at a time, and how it is got to and left.</summary>
/// <param name="Time">Seconds.</param>
/// <param name="Value">What the field holds, as the JSON of a scene: <c>4</c>, <c>[0, 1, 0]</c>, <c>"uid://…"</c>.</param>
public readonly record struct TimelineKey(float Time, string Value)
{
    /// <summary>How it is got to from the key before, where neither has a handle on that side.</summary>
    public Ease Ease { get; init; }
    /// <summary>The handle of the curve that comes in; null for none.</summary>
    public TimelineHandle? In { get; init; }
    /// <summary>The handle of the curve that goes out.</summary>
    public TimelineHandle? Out { get; init; }

    public static TimelineKey Of(float time, float value, Ease ease = Ease.Linear) => new(time, TimelineText.Of(value)) { Ease = ease };
    public static TimelineKey Of(float time, bool value) => new(time, value ? "true" : "false");
    public static TimelineKey Of(float time, Vector2 value, Ease ease = Ease.Linear) => new(time, TimelineText.Of(value)) { Ease = ease };
    public static TimelineKey Of(float time, Vector3 value, Ease ease = Ease.Linear) =>
        new(time, $"[{TimelineText.Of(value.X)}, {TimelineText.Of(value.Y)}, {TimelineText.Of(value.Z)}]") { Ease = ease };
    public static TimelineKey Of(float time, Quaternion value, Ease ease = Ease.Linear) =>
        new(time, $"[{TimelineText.Of(value.X)}, {TimelineText.Of(value.Y)}, {TimelineText.Of(value.Z)}, {TimelineText.Of(value.W)}]") { Ease = ease };
    /// <summary>A name, a colour as <c>#ffcc66</c>, or an asset as <c>uid://…</c>.</summary>
    public static TimelineKey Of(float time, string text, Ease ease = Ease.Linear) => new(time, TimelineText.Quoted(text)) { Ease = ease };
}

/// <summary>What pulls a curve to it beside a key, counted from the key itself.</summary>
/// <param name="Time">Seconds: below nought for the curve that comes in.</param>
/// <param name="Value">As the JSON of what the field holds, for a vector or a colour each part of it; for a rotation the share of the way to it, <c>0.1</c>.</param>
public readonly record struct TimelineHandle(float Time, string Value)
{
    public static TimelineHandle Of(float time, float value) => new(time, TimelineText.Of(value));
}

/// <summary>A stretch of a track in which something is played: a clip, a sound, another timeline.</summary>
public abstract class TimelineBlock
{
    /// <summary>Its name in the file, for a tool and for what is said of it.</summary>
    public string Id { get; set; } = "";
    /// <summary>Where on the timeline it begins, in seconds.</summary>
    public float At { get; set; }
    /// <summary>Seconds of the timeline; nought for as long as what it plays lasts.</summary>
    public float Length { get; set; }
    /// <summary>How far into what it plays it begins, in seconds.</summary>
    public float From { get; set; }
    /// <summary>How fast it plays it: 2 is twice as fast.</summary>
    public float Speed { get; set; } = 1;

    /// <summary>How long it is on the timeline, where what it plays lasts <paramref name="seconds"/>.</summary>
    public float LengthOf(float seconds) => Length > 0 ? Length : Speed > 0 ? MathF.Max(seconds - From, 0) / Speed : 0;

    /// <summary>How far into what it plays the timeline's <paramref name="time"/> is.</summary>
    public float Inside(float time) => From + (time - At) * Speed;
}

/// <summary>Blocks that take turns, of which one without a length lasts until the next begins.</summary>
internal static class BlocksInTurn
{
    /// <summary>The place of the one whose turn it is at a time, the later of two that share it; below nought for none.</summary>
    /// <param name="blocks">In the order they begin.</param>
    public static int PlaceAt<T>(this List<T> blocks, float time) where T : TimelineBlock
    {
        var at = blocks.Count - 1;
        while (at >= 0 && blocks[at].At > time) at--;
        // One that lasts longer than the next has its turn again after that.
        while (at >= 0 && blocks[at].Length > 0 && time >= blocks[at].At + blocks[at].Length) at--;
        return at;
    }
}
