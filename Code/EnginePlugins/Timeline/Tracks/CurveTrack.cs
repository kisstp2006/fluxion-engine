// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Keys that move nothing by themselves, for the tracks that follow them (<see cref="KeyedTrack.Follows"/>): one flicker for all the lamps of a hall.</summary>
public sealed class CurveTrack : ValueTrack
{
    internal const string KindName = "curve";

    public override string Kind => KindName;

    /// <summary>What people call it.</summary>
    public string Name { get; set; } = "";

    protected internal override void Read(TimelineObject json)
    {
        Name = json.Text("name");
        base.Read(json);
    }

    protected internal override void Write(TimelineWriter json)
    {
        json.Text("name", Name);
        base.Write(json);
    }

    protected internal override bool NeedsRole => false;

    protected internal override TrackPlaying? Bind(TrackBinder binder) => null;
}
