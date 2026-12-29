// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Audio;

/// <summary>
/// Sounds played by their asset, in one call: what graphs do it by, and a C# script that has no <see cref="AudioPlayer"/> of its own to keep.
/// <code>
/// SoundsOfThings.Play(CoinSound);
/// Entity.PlaySound(DoorSound, volume: 0.8f);
/// </code></summary>
[ScriptApi(Name = "Sound"), GraphNode("", "Sound", Icon = "volumeHigh")]
public static class SoundsOfThings
{
    private const float DecibelsOfTenTimes = 20;

    /// <summary>Plays a sound once, as loud wherever the player is. More of the same can play at a time.</summary>
    /// <param name="volume">1 as loud as the file is, 0 not at all.</param>
    /// <param name="pitch">Above 1 faster and higher, below 1 slower and lower.</param>
    [GraphNode("Play a sound", Words = "audio noise music once effect", IsCommon = true)]
    public static void Play([AssetFilter(".wav", ".ogg", ".mp3")] AssetId sound, float volume = 1, float pitch = 1) =>
        Made(ApiCall.Current<GameWorld>(), sound, volume, pitch);

    /// <summary>Plays a sound once from where a thing is, and goes with it while it plays: quieter the farther the listener is.</summary>
    [GraphNode("Play a sound from a thing", Words = "audio noise at place once effect 3d 2d spatial")]
    public static void PlaySound(this Entity thing, [AssetFilter(".wav", ".ogg", ".mp3")] AssetId sound, float volume = 1, float pitch = 1)
    {
        var playing = Made(thing.World, sound, volume, pitch);
        playing.SetParent(thing);
        if (thing.Has<Transform3D>())
        {
            playing.Add(new Transform3D());
            playing.Add(new AudioSpatial3D());
        }
        else if (thing.Has<Transform2D>())
        {
            playing.Add(new Transform2D());
            playing.Add(new AudioSpatial2D());
        }
    }

    /// <summary>Gives a thing's own sound another file: it is heard when the thing plays it next.</summary>
    [GraphNode("Change a thing's sound", Words = "audio clip file set")]
    public static void SetSound(this Entity thing, [AssetFilter(".wav", ".ogg", ".mp3")] AssetId sound) =>
        thing.Get<AudioPlayer>().Value.Clip = SoundsOf(thing.World).Load(sound);

    private static Sounds SoundsOf(GameWorld world) => world.TryGetModule<WorldSounds>(out var module) ? module.Sounds
        : throw new InvalidOperationException("this world has no sound: the Audio plugin is off");

    /// <summary>A thing that plays a sound and goes at its end; no scene keeps it.</summary>
    private static Entity Made(GameWorld world, AssetId sound, float volume, float pitch)
    {
        var player = new AudioPlayer { Clip = SoundsOf(world).Load(sound), VolumeDb = InDecibels(volume), Pitch = pitch };
        player.Play();
        var playing = world.Spawn(player);
        playing.IsSaved = false;
        playing.Connect(GoesAtItsEnd);
        return playing;
    }

    private static readonly MessageHandler<AudioPlayer.Finished> GoesAtItsEnd = static (Entity playing, in AudioPlayer.Finished _) => playing.Despawn();

    private static float InDecibels(float volume) => volume > 0 ? Math.Clamp(DecibelsOfTenTimes * MathF.Log10(volume), Sounds.SilentDb, Sounds.LoudestDb) : Sounds.SilentDb;
}
