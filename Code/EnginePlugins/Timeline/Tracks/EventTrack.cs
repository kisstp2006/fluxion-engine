// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Says something to the game at times of the timeline: <see cref="TimelinePlayer.MarkReached"/>, sent to the track's role, or without one to
/// the player's entity.</summary>
public sealed class EventTrack : TimelineTrack
{
    internal const string KindName = "event";

    public override string Kind => KindName;

    /// <summary>In the order of their times.</summary>
    public List<TimelineMark> Marks { get; } = [];

    public override float End => Marks.Count == 0 ? 0 : Marks[^1].At;

    protected internal override void Read(TimelineObject json)
    {
        foreach (var mark in json.List("marks"))
            Marks.Add(new TimelineMark(mark.Time("at"), mark.Name("name")) { Number = mark.Number("number"), Text = mark.Text("text"), Always = mark.Flag("always") });
        Sort(Marks, static mark => mark.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("marks", Marks, static (json, mark) =>
    {
        json.Json("at", TimelineText.Of(mark.At));
        json.Text("name", mark.Name);
        json.Number("number", mark.Number);
        json.Text("text", mark.Text);
        json.Flag("always", mark.Always);
    });

    protected internal override bool NeedsRole => Role.Length > 0;

    protected internal override TrackPlaying? Bind(TrackBinder binder) => binder.IsStill ? null : new EventPlaying(binder.World, binder.Entity, this);
}

/// <summary>A time at which something is said to the game.</summary>
/// <param name="At">Seconds.</param>
/// <param name="Name">What is said: <c>door_opens</c>.</param>
public readonly record struct TimelineMark(float At, string Name)
{
    public string Name { get; init; } = Name;
    /// <summary>A number that goes with it, for the game to make of what it wants.</summary>
    public float Number { get; init; }
    /// <summary>A text that goes with it.</summary>
    public string Text { get; init; } = "";
    /// <summary>Whether it is said too where <see cref="TimelinePlayer.Skip"/> passes over it: that a door is open now, and not that it creaks.</summary>
    public bool Always { get; init; }
}
