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
    /// <summary>In the file's order: of two that move one thing, the later has the last word.</summary>
    public List<TimelineTrack> Tracks { get; } = [];

    /// <summary>What it is called in what is said of it: its file.</summary>
    internal string Source { get; set; } = "a timeline";

    /// <summary>The role of that name, or null.</summary>
    public TimelineRole? RoleOf(string name) => Roles.Find(role => role.Name == name);

    /// <summary>The track of that id, or null.</summary>
    public TimelineTrack? TrackOf(string id) => Tracks.Find(track => track.Id == id);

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
