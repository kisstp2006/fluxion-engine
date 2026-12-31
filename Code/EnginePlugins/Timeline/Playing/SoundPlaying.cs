// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Audio;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Plays a track's sounds, each by an entity of its own that hangs from the role while the sound is, is heard from where the role is, and is in no
/// scene that is saved.</summary>
internal sealed class SoundPlaying : TrackPlaying
{
    /// <summary>The seconds that a sound may be ahead or behind before it is put right: the ear hears each time that it is.</summary>
    private const float MostDrift = 0.1f;
    private const float LeastPitch = 0.01f;

    private sealed class Block(SoundBlock given, AudioClipId clip, float seconds)
    {
        public readonly SoundBlock Given = given;
        public readonly AudioClipId Clip = clip;
        public readonly float Seconds = seconds;
        /// <summary>What plays it now; none while it does not.</summary>
        public Entity Player;
        /// <summary>How far into the sound it was as last laid.</summary>
        public float Inside;

        public float End => Given.At + (Given.Length > 0 ? Given.Length : Given.Loop ? float.PositiveInfinity : Given.LengthOf(Seconds));
        /// <summary>Where in the sound's file that is.</summary>
        public float InFile(float inside) => Given.Loop ? inside % Seconds : inside;
    }

    private readonly GameWorld _world;
    private readonly Sounds _sounds;
    private readonly EntityId _role;
    private readonly List<Block> _blocks = [];

    private SoundPlaying(GameWorld world, Sounds sounds, EntityId role) => (_world, _sounds, _role) = (world, sounds, role);

    public static TrackPlaying? Of(SoundTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("the track has no sounds");
        if (!binder.Application.Plugins.TryGetService<Sounds>(out var sounds)) return binder.Refuse("the Audio plugin is not enabled");
        var made = new SoundPlaying(binder.World, sounds, binder.Entity);
        foreach (var given in track.Blocks)
        {
            if (Load(sounds, given.Sound, out var why) is { } clip) made._blocks.Add(new Block(given, clip, sounds.SecondsOf(clip)));
            else if (binder.Why is null) binder.Refuse(why);
        }
        return binder.IsStill || made._blocks.Count == 0 ? null : made;
    }

    /// <summary>Reads a sound's file, which only the game's thread can: null for one that cannot be had.</summary>
    public static AudioClipId? Load(Sounds sounds, string name, out string why)
    {
        why = "";
        try
        {
            if (name.Length > 0) return sounds.Load(name);
            why = "no sound file is set";
        }
        catch (Exception failed) when (failed is IOException or NotSupportedException or UnauthorizedAccessException or AudioException)
        {
            why = failed.Message;
        }
        return null;
    }

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        var isHeard = moment.Speed >= 0 && _world.Entities.IsActive(_role);
        foreach (var block in _blocks)
        {
            if (!isHeard || moment.Time < block.Given.At || moment.Time >= block.End) End(block);
            else Play(block, moment);
        }
    }

    private void Play(Block block, in TimelineMoment moment)
    {
        var inside = block.Given.Inside(moment.Time);
        if (block.Player.IsAlive) Follow(block, inside, moment);
        else if (moment.Speed > 0) Begin(block, inside, moment);
        block.Inside = inside;
    }

    private void Begin(Block block, float inside, in TimelineMoment moment)
    {
        var given = block.Given;
        // What play came to by itself is heard from its start, though the frame is some milliseconds past it.
        var from = !moment.Leapt && inside - given.From < MostDrift ? given.From : inside;
        var player = new AudioPlayer
        {
            Clip = block.Clip, Bus = _sounds.BusNamed(given.Bus), VolumeDb = given.VolumeDb, Loop = given.Loop, Pitch = PitchOf(given, moment), Started = true,
        };
        player.Play(block.InFile(from));
        // Whether it is held is the timeline's to say, and not of where the role hangs.
        block.Player = _world.Spawn(player, new Processing { Mode = ProcessingMode.Always });
        block.Player.IsSaved = false;
        block.Player.SetParent(_world.EntityOf(_role));
        CopySpace();

        void CopySpace()
        {
            var role = _world.EntityOf(_role);
            if (role.TryGet<AudioSpatial2D>(out var in2D))
            {
                block.Player.Add(new Transform2D());
                block.Player.Add(in2D.Value);
            }
            if (role.TryGet<AudioSpatial3D>(out var in3D))
            {
                block.Player.Add(new Transform3D());
                block.Player.Add(in3D.Value);
            }
        }
    }

    private static void Follow(Block block, float inside, in TimelineMoment moment)
    {
        ref var player = ref block.Player.Get<AudioPlayer>().Value;
        player.Paused = moment.Speed == 0;
        if (moment.Speed > 0) player.Pitch = PitchOf(block.Given, moment);
        if (moment.Leapt || inside < block.Inside)
        {
            if (player.Playing) player.Seek(block.InFile(inside));
            else player.Play(block.InFile(inside));
        }
        // Where the sound was as it was last looked at, against where it was to be then.
        else if (player.Playing && player.Request == AudioRequest.None && Apart(block, player.Position, block.InFile(block.Inside)) > MostDrift) player.Seek(block.InFile(inside));
    }

    /// <summary>How far apart two times of the sound are, the shorter way round for one that goes round.</summary>
    private static float Apart(Block block, float first, float second)
    {
        var apart = MathF.Abs(first - second);
        return block.Given.Loop ? MathF.Min(apart, block.Seconds - apart) : apart;
    }

    private static float PitchOf(SoundBlock given, in TimelineMoment moment) => MathF.Max(given.Speed * moment.Speed, LeastPitch);

    private static void End(Block block)
    {
        if (block.Player.IsAlive) block.Player.Despawn();
        block.Player = default;
    }

    public override void Lift() { }

    public override void PutBack() => Leave();

    public override void Leave()
    {
        foreach (var block in _blocks) End(block);
    }
}
