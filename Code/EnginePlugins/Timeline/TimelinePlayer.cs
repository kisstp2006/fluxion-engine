// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline;

/// <summary>What <see cref="TimelinePlayer.Play"/> and the others asked the timelines' next pass for.</summary>
public enum TimelineRequest : byte { None, Play, Stop, Seek, Skip }

/// <summary>
/// Plays a <see cref="Timeline"/> from its entity: the entities that its roles name in the file are found in the scene or in the instance of the
/// prefab where this one stands, and <see cref="Roles"/> gives a role to another. It moves on once a frame, after players, animators and tweens,
/// over which it has the last word, and before the scripts, which have it over the timeline.
/// <code>
/// ref var player = ref door.Find&lt;TimelinePlayer&gt;();
/// player.Play();
/// player.Seek(4.5f);
/// </code>
/// It is held while its entity does not run, as in a paused world, unless a <see cref="Processing"/> on it or above it says otherwise. What it moves
/// goes back as the timeline's <see cref="Timeline.AtEnd"/> says when it is over; when its entity goes, all but what is to be kept goes back.
/// </summary>
[Component(Name = "TimelinePlayer", SnakeCaseFields = true)]
[ScriptApi, GraphNode("Timeline player", "Timelines", Icon = "timeline", Words = "cutscene film sequence")]
public struct TimelinePlayer
{
    /// <summary>The most roles that the component gives to others; <see cref="Timelines.Put"/> gives any number.</summary>
    public const int MostRoles = 8;

    public Handle<Timeline> Timeline;
    /// <summary>Whether it starts by itself the first time the game runs its entity.</summary>
    public bool Autoplay;
    public LoopMode Loop;
    /// <summary>2 is twice as fast; below nought it goes backwards.</summary>
    public float Speed = 1;
    /// <summary>Whether it goes on in real time, however fast <c>Time.Scale</c> has the game go: the opening of a pause menu.</summary>
    public bool IgnoresTimeScale;
    /// <summary>Held where it is while on.</summary>
    public bool Paused;
    /// <summary>The roles that another has than the file says.</summary>
    public RolesGiven Roles;
    /// <summary>Whether it plays, held or not, and at once from a play.</summary>
    [Result] public bool Playing;
    /// <summary>Seconds into the timeline, as it was last shown.</summary>
    [Result, Unit("s")] public float Time;
    [Browsable(false)] public TimelineRequest Request;
    /// <summary>Where a play or a seek asked to go, in seconds.</summary>
    [Browsable(false), Unit("s")] public float From;
    /// <summary>Where play is in its round, there and back again being one: <see cref="Time"/> but for one that goes back and forth.</summary>
    [Browsable(false), Unit("s")] public float Position;
    /// <summary>Whether what is just where it stands is still to be passed.</summary>
    [Browsable(false)] public bool Fresh;
    /// <summary>Whether the pass has looked at it yet, and so at <see cref="Autoplay"/>.</summary>
    [Browsable(false)] public bool Started;

    /// <summary>A <see cref="From"/> that asks for the start, or for the end when it goes backwards.</summary>
    internal const float FromItsStart = -1;

    public TimelinePlayer() { }

    /// <summary>A player of <paramref name="timeline"/>.</summary>
    public static TimelinePlayer Of(Handle<Timeline> timeline, bool autoplay = false) => new() { Timeline = timeline, Autoplay = autoplay };

    /// <summary>Goes on from where <see cref="Pause"/> held it, or else plays from the start: from the end when it goes backwards.</summary>
    [GraphNode("Play the timeline", Icon = "playButton", Words = "start cutscene film scene", IsCommon = true)]
    public void Play()
    {
        if (!Playing || !Paused) (Request, From) = (TimelineRequest.Play, FromItsStart);
        (Playing, Paused) = (true, false);
    }

    /// <summary>Holds it where it is.</summary>
    [GraphNode("Hold the timeline", Words = "pause cutscene")]
    public void Pause() => Paused = true;

    /// <summary>Ends it now, back at its start and saying nothing. What it moved goes back, or stays as it is with
    /// <see cref="TimelineEnd.Keep"/>.</summary>
    [GraphNode("Stop the timeline", Words = "end cutscene")]
    public void Stop() => (Request, Playing, Paused) = (TimelineRequest.Stop, false, false);

    /// <summary>To <paramref name="to"/> seconds in, playing or held as it is, and passing over the marks between. One that does not play is held
    /// there.</summary>
    [GraphNode("Go to a place in the timeline", Words = "seek jump time")]
    public void Seek(float to)
    {
        From = MathF.Max(to, 0);
        if (!Playing) Paused = true;
        Playing = true;
        if (Request is not (TimelineRequest.Play or TimelineRequest.Skip)) Request = TimelineRequest.Seek;
    }

    /// <summary>To its end at once, for someone who has seen it: of the marks it passes only those that are always said are, and it is over as if it
    /// had been played. Nothing for one that does not play.</summary>
    [GraphNode("Go to the timeline's end", Icon = "jumpForward", Words = "skip cutscene")]
    public void Skip()
    {
        if (Playing) (Request, Paused) = (TimelineRequest.Skip, false);
    }

    /// <summary>It came to its end, or to its start played backwards, and does not loop; or it was skipped.</summary>
    [GraphNode("The timeline is over", "Timelines", Icon = "timeline", Words = "finished ended cutscene", IsCommon = true)]
    [Message] public readonly record struct Finished;

    /// <summary>Play passed a mark: one of an <see cref="Tracks.EventTrack"/>'s.</summary>
    [Message, GraphNode("The timeline comes to a mark", "Timelines", Icon = "flag", Words = "marker reached event", IsCommon = true)]
    public readonly record struct MarkReached(int Name, float Number, int Text)
    {
        public string NameText => AnimationNames.TextOf(Name);
        public string TextValue => AnimationNames.TextOf(Text);

        /// <summary>Whether it is the mark of that name.</summary>
        public bool Is(string name) => NameText == name;
    }
}

/// <summary>A role's name in a component, kept as its number while the game runs; a scene has the name.</summary>
public readonly record struct RoleName(int Number) : ISceneNamed<RoleName>
{
    public static implicit operator RoleName(string name) => new(AnimationNames.Intern(name));

    public override string ToString() => AnimationNames.TextOf(Number);

    static RoleName ISceneNamed<RoleName>.Read(SceneReader reader, ref Utf8JsonReader json, string key) => reader.Text(ref json, key);

    static void ISceneNamed<RoleName>.Write(SceneWriter writer, RoleName role) => writer.TextValue(role.ToString());
}

/// <summary>Who has a role in place of the one that the timeline's file names.</summary>
public struct RoleGiven
{
    public RoleName Role;
    public EntityId Entity;
}

/// <summary>The roles that a <see cref="TimelinePlayer"/> gives to others.</summary>
[InlineArray(TimelinePlayer.MostRoles)]
public struct RolesGiven
{
    private RoleGiven _first;
}
