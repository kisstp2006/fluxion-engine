// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Plays other timelines inside this one.</summary>
public sealed class SubTimelineTrack : TimelineTrack
{
    internal const string KindName = "timeline";

    public override string Kind => KindName;

    /// <summary>In the order they begin.</summary>
    public List<SubTimelineBlock> Blocks { get; } = [];

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks"))
        {
            var made = BlockFields.Read(block, new SubTimelineBlock { Timeline = block.Asset("timeline") });
            foreach (var (theirs, ours) in block.Texts("roles")) made.Roles[theirs] = ours;
            Blocks.Add(made);
        }
        Sort(Blocks, static block => block.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("blocks", Blocks, static (json, block) =>
    {
        BlockFields.Write(json, block);
        json.Text("timeline", block.Timeline);
        if (block.Roles.Count == 0) return;
        json.Object("roles", json =>
        {
            foreach (var (theirs, ours) in block.Roles) json.Json(theirs, TimelineText.Quoted(ours));
        });
    });

    protected internal override bool NeedsRole => false;

    protected internal override void ReadAhead(TimelineAssets assets)
    {
        foreach (var block in Blocks) assets.Of<Timeline>(block.Timeline);
    }

    protected internal override TrackPlaying? Bind(TrackBinder binder) => SubTimelinePlaying.Of(this, binder);
}

/// <summary>A timeline that a <see cref="SubTimelineTrack"/> plays.</summary>
public sealed class SubTimelineBlock : TimelineBlock
{
    /// <summary>Its file, <c>uid://…</c>.</summary>
    public string Timeline { get; set; } = "";
    /// <summary>Which of this timeline's roles has each of the other's, by the other's name for it. One that is not here is given to the role of the
    /// same name, and without one it is as the other's file says. So a take can be exchanged for another that has the same roles.</summary>
    public Dictionary<string, string> Roles { get; } = new(StringComparer.Ordinal);
}
