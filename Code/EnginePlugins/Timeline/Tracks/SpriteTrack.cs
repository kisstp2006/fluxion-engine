// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Plays animations of the role's <c>AnimatedSprite2D</c>, by their names among its frames.</summary>
public sealed class SpriteTrack : TimelineTrack
{
    internal const string KindName = "sprite";

    public override string Kind => KindName;

    /// <summary>In the order they begin; where two share a time, the later has it.</summary>
    public List<SpriteBlock> Blocks { get; } = [];

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks")) Blocks.Add(BlockFields.Read(block, new SpriteBlock { Animation = block.Name("animation") }));
        Sort(Blocks, static block => block.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("blocks", Blocks, static (json, block) =>
    {
        BlockFields.Write(json, block);
        json.Text("animation", block.Animation);
    });

    protected internal override TrackPlaying? Bind(TrackBinder binder) => SpritePlaying.Of(this, binder);
}

/// <summary>An animation that a <see cref="SpriteTrack"/> plays.</summary>
public sealed class SpriteBlock : TimelineBlock
{
    /// <summary>Its name in the sprite's frames.</summary>
    public string Animation { get; set; } = "";
}
