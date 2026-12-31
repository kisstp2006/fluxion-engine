// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Keeps a lens sharp on one thing after another, wherever they go: that of the camera whose role the track has, and without a role those of the cameras of all shots of the timeline.
/// Such a camera has a <c>DepthOfField3D</c>. Between two targets that do not meet the lens is as the camera says.</summary>
public sealed class FocusTrack : TimelineTrack
{
    internal const string KindName = "focus";

    public override string Kind => KindName;

    /// <summary>In the order they begin. Where one is still there as the next begins, the lens goes over to that across the time that they share.</summary>
    public List<FocusBlock> Blocks { get; } = [];

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override bool NeedsRole => Role.Length > 0;

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks"))
            Blocks.Add(BlockFields.Read(block, new FocusBlock
            {
                Target = block.Text("target"), Bone = block.Text("bone"), Humanoid = block.Text("humanoid"), Point = block.Vector("point"),
            }));
        Sort(Blocks, static block => block.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("blocks", Blocks, static (json, block) =>
    {
        BlockFields.Write(json, block);
        json.Text("target", block.Target);
        json.Text("bone", block.Bone);
        json.Text("humanoid", block.Humanoid);
        json.Vector("point", block.Point);
    });

    protected internal override TrackPlaying? Bind(TrackBinder binder) => FocusPlaying.Of(this, binder);

    /// <summary>What the lens is sharp on at a time: the place of the target, below nought for none, and of the one that it comes from, with how much of the way from there is gone.</summary>
    public (int To, int From, float Share) At(float time)
    {
        var to = Blocks.PlaceAt(time);
        for (var from = to - 1; from >= 0; from--)
        {
            var (start, end) = (Blocks[to].At, Blocks[from].At + Blocks[from].Length);
            if (end <= time) continue;
            var share = (time - start) / (end - start);
            return (to, from, share * share * (3 - 2 * share));
        }
        return (to, -1, 1);
    }
}

/// <summary>A target of a <see cref="FocusTrack"/>: without a length it lasts until the next begins, or to the end of the timeline.</summary>
public sealed class FocusBlock : TimelineBlock
{
    /// <summary>What is sharp, by its role.</summary>
    public string Target { get; set; } = "";
    /// <summary>The bone of it that is, by its name in the model; empty for the target itself.</summary>
    public string Bone { get; set; } = "";
    /// <summary>The same for a person, by the name that such a bone has in all of them, <c>head</c>.</summary>
    public string Humanoid { get; set; } = "";
    /// <summary>A place beside it, as seen from it.</summary>
    public Vector3 Point { get; set; }
}
