// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>Plays sounds where the role is, each by a player of its own that is there while the sound is: the role's own <c>AudioPlayer</c> is left
/// alone, and how it is heard from afar is as the role's.</summary>
public sealed class SoundTrack : TimelineTrack
{
    internal const string KindName = "sound";

    public override string Kind => KindName;

    /// <summary>In the order they begin; several may sound at once.</summary>
    public List<SoundBlock> Blocks { get; } = [];

    public override float End => Blocks.Count == 0 ? 0 : Blocks.Max(static block => block.At + block.Length);

    protected internal override void Read(TimelineObject json)
    {
        foreach (var block in json.List("blocks"))
            Blocks.Add(BlockFields.Read(block, new SoundBlock
            {
                Sound = block.Asset("sound"), Bus = block.Text("bus"), VolumeDb = block.Number("volume_db"), Loop = block.Flag("loop"),
            }));
        Sort(Blocks, static block => block.At);
    }

    protected internal override void Write(TimelineWriter json) => json.List("blocks", Blocks, static (json, block) =>
    {
        BlockFields.Write(json, block);
        json.Text("sound", block.Sound);
        json.Text("bus", block.Bus);
        json.Number("volume_db", block.VolumeDb);
        json.Flag("loop", block.Loop);
    });

    protected internal override void ReadAhead(TimelineAssets assets)
    {
        if (!assets.Application.Plugins.TryGetService<Sounds>(out var sounds)) return;
        foreach (var block in Blocks) assets.Later(() => SoundPlaying.Load(sounds, block.Sound, out _));
    }

    protected internal override TrackPlaying? Bind(TrackBinder binder) => SoundPlaying.Of(this, binder);
}

/// <summary>A sound that a <see cref="SoundTrack"/> plays. Its speed is its pitch too.</summary>
public sealed class SoundBlock : TimelineBlock
{
    /// <summary>The sound's file, <c>uid://…</c>.</summary>
    public string Sound { get; set; } = "";
    /// <summary>The bus it goes to, by its name; empty for the master.</summary>
    public string Bus { get; set; } = "";
    /// <summary>0 plays it as loud as it is; -6 about half as loud.</summary>
    public float VolumeDb { get; set; }
    /// <summary>From its start again at its end, for as long as the block is.</summary>
    public bool Loop { get; set; }
}
