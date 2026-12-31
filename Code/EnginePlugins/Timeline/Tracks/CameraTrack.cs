// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Says which camera sees, shot by shot, in 2D and in 3D, whatever the cameras' own priorities are. Between two shots that do not meet they say it again.</summary>
public sealed class CameraTrack : TimelineTrack
{
    internal const string KindName = "camera";

    public override string Kind => KindName;

    /// <summary>In the order they begin; where two share a time the later one is seen.</summary>
    public List<CameraBlock> Blocks { get; } = [];

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks")) Blocks.Add(BlockFields.Read(block, new CameraBlock { Camera = block.Text("camera") }));
        Sort(Blocks, static block => block.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("blocks", Blocks, static (json, block) =>
    {
        BlockFields.Write(json, block);
        json.Text("camera", block.Camera);
    });

    protected internal override bool NeedsRole => false;

    protected internal override TrackPlaying? Bind(TrackBinder binder) => CameraPlaying.Of(this, binder);

    /// <summary>The place of the shot that is seen at a time; below nought for none.</summary>
    public int ShotAt(float time) => Blocks.PlaceAt(time);
}

/// <summary>A shot of a <see cref="CameraTrack"/>: without a length it lasts until the next begins, or to the end of the timeline.</summary>
public sealed class CameraBlock : TimelineBlock
{
    /// <summary>The camera, by its role.</summary>
    public string Camera { get; set; } = "";
}
