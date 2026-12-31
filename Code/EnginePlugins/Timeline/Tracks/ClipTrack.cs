// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Plays clips of animation libraries on the role and what is under it, over what its own player or animator does.</summary>
public sealed class ClipTrack : TimelineTrack
{
    internal const string KindName = "clip";
    private const string MaskField = "mask";

    public override string Kind => KindName;

    /// <summary>In the order they begin. Where one is still going as the next begins, the first goes over into the second across the time that they
    /// share.</summary>
    public List<ClipBlock> Blocks { get; } = [];

    /// <summary>What the clips move of all that they could, as a wave of an arm while another track has the figure walk; null for all of it. Its paths begin at the role.</summary>
    public AnimationMask? Mask { get; set; }

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks"))
        {
            var made = new ClipBlock { Library = block.Asset("library"), Clip = block.Name("clip"), Fade = block.Seconds("fade") };
            made.FadeOut = block.Has("fade_out") ? block.Seconds("fade_out") : made.Fade;
            Blocks.Add(BlockFields.Read(block, made));
        }
        Sort(Blocks, static block => block.At);
        if (json.Has(MaskField)) Mask = AnimationFile.ReadMask(json.Object(MaskField).AllJson);
    }

    protected internal override void Write(TimelineWriter json)
    {
        if (Mask is { } mask) json.Object(MaskField, inside => Write(inside, mask));
        json.List("blocks", Blocks, static (json, block) =>
        {
            BlockFields.Write(json, block);
            json.Text("library", block.Library);
            json.Text("clip", block.Clip);
            json.Number("fade", block.Fade);
            json.Number("fade_out", block.FadeOut, block.Fade);
        });
    }

    /// <summary>What <see cref="AnimationFile.ReadMask"/> reads, as people write it.</summary>
    private static void Write(TimelineWriter json, AnimationMask mask)
    {
        json.Text("name", mask.Name);
        json.Texts("humanoid", mask.Humanoid);
        if (mask.Bones.Count > 0) json.Json("bones", $"[ {string.Join(", ", mask.Bones.Select(static of => $"{{ \"target\": {TimelineText.Quoted(of.Target)}, \"bone\": {TimelineText.Quoted(of.Bone)} }}"))} ]");
        json.Texts("targets", mask.Targets);
        if (!mask.Below) json.Json("below", "false");
    }

    protected internal override void ReadAhead(TimelineAssets assets)
    {
        foreach (var block in Blocks) assets.Of<AnimationLibrary>(block.Library);
    }

    protected internal override TrackPlaying? Bind(TrackBinder binder) => ClipPlaying.Of(this, binder);
}

/// <summary>A clip that a <see cref="ClipTrack"/> plays.</summary>
public sealed class ClipBlock : TimelineBlock
{
    /// <summary>The <c>.anim</c> library, <c>uid://…</c>, or a model's animations, <c>uid://…#animations</c>.</summary>
    public string Library { get; set; } = "";
    /// <summary>The clip's name in it.</summary>
    public string Clip { get; set; } = "";
    /// <summary>The seconds it takes to come in over what the role did.</summary>
    public float Fade { get; set; }
    /// <summary>The seconds it takes to go out again at its end; in a file the same as <see cref="Fade"/>, where it says nothing else.</summary>
    public float FadeOut { get; set; }
}

/// <summary>What every block has in a file.</summary>
internal static class BlockFields
{
    public static T Read<T>(TimelineObject json, T block) where T : TimelineBlock
    {
        (block.Id, block.At, block.Length, block.From, block.Speed) = (json.Text("id"), json.Time("at"), json.Seconds("length"), json.Seconds("from"), json.Number("speed", 1));
        return block.Speed > 0 ? block : throw json.Wrong("speed", "must be greater than 0");
    }

    public static void Write(TimelineWriter json, TimelineBlock block)
    {
        json.Text("id", block.Id);
        json.Json("at", TimelineText.Of(block.At));
        json.Number("length", block.Length);
        json.Number("from", block.From);
        json.Number("speed", block.Speed, 1);
    }
}
