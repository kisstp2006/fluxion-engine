// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Audio;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Sounds on a timeline, mixed here a frame's worth at a time, so that what is heard goes on with the game as it does from a loudspeaker.</summary>
internal static class SoundTests
{
    private const int SampleRate = 48000;
    private const float Heard = 0.1f;

    public static void Run()
    {
        SoundsAtItsTime();
        IsHeldAndSought();
        FollowsHowFastItGoes();
        IsHeardFromTheRole();
        SaysWhatIsWrong();
    }

    /// <summary>A game whose sounds are mixed as it goes.</summary>
    private sealed class Hall : IDisposable
    {
        private readonly float[] _mixed = new float[2 * (int)(SampleRate * Game.Eighth)];

        public Hall()
        {
            Game = new Game();
            Sounds = Game.MixSounds();
            // Each second of it as loud as its number, in tenths and one more: where it is can be heard.
            var samples = new float[SampleRate * 2];
            for (var at = 0; at < samples.Length; at++) samples[at] = 0.2f * (1 + at / SampleRate);
            Steps = Game.Write("steps.wav", Wav.Write<float>(samples, WavEncoding.F32, 1, SampleRate));
        }

        public Game Game { get; }
        public Sounds Sounds { get; }
        public string Steps { get; }

        /// <summary>Some frames of the game: how loud the last was at its end.</summary>
        public float Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                Game.Frames(1);
                Sounds.Device.Mix(2, SampleRate, _mixed);
            }
            return MathF.Max(MathF.Abs(_mixed[^1]), MathF.Abs(_mixed[^2]));
        }

        public void Dispose() => Game.Dispose();
    }

    private static Timeline Of(float length, params SoundBlock[] blocks)
    {
        var track = new SoundTrack { Id = "a" };
        track.Blocks.AddRange(blocks);
        return new Timeline { Length = length, Tracks = { track } };
    }

    private static long CountOf(GameWorld world) => world.Entities.Query<AudioPlayer>().Count();

    private static AudioPlayer Playing(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<AudioPlayer>()) return chunk.Column<AudioPlayer>(0)[0];
        throw new InvalidOperationException("no sound is played");
    }

    private static void SoundsAtItsTime()
    {
        using var hall = new Hall();
        var player = hall.Game.Play(Of(4, new SoundBlock { At = 0.5f, Length = 1.5f, Sound = hall.Steps }));
        Check(hall.Frames(3) < Heard, "silent before its time");
        var before = Text(Scene.Save(hall.Game.World, new SceneSaveOptions { Resources = hall.Game.Application.Resources }));
        Check(hall.Frames(2) is > Heard and < 0.3f, "heard at its time, from its start");
        Check(!Text(Scene.Save(hall.Game.World, new SceneSaveOptions { Resources = hall.Game.Application.Resources })).Contains("AudioPlayer") && before.Contains("TimelinePlayer"), "what plays it is in no saved scene");
        Check(hall.Frames(8) > 0.3f, "and on into its second second");
        Near(Playing(hall.Game.World).Position, player.Get<TimelinePlayer>().Value.Time - 0.5f, "along with the timeline", tolerance: 0.13f);
        Check(hall.Frames(6) < Heard && CountOf(hall.Game.World) == 0, "and silent at the block's end, with nothing left over");

        player.Get<TimelinePlayer>().Value.Seek(0.75f);
        Check(hall.Frames(2) > Heard, "sought into, it sounds on");
        player.Despawn();
        Check(hall.Frames(2) < Heard && CountOf(hall.Game.World) == 0, "until its player is gone");

        var skipped = hall.Game.Play(Of(4, new SoundBlock { At = 0.5f, Sound = hall.Steps }));
        hall.Frames(1);
        skipped.Get<TimelinePlayer>().Value.Skip();
        Check(hall.Frames(2) < Heard && CountOf(hall.Game.World) == 0, "what is skipped is not heard");
    }

    private static void IsHeldAndSought()
    {
        using var hall = new Hall();
        var player = hall.Game.Play(Of(4, new SoundBlock { At = 0, Sound = hall.Steps }));
        Check(hall.Frames(3) > Heard, "it plays");
        player.Get<TimelinePlayer>().Value.Pause();
        Check(hall.Frames(3) < Heard, "held, it is silent");
        var held = Playing(hall.Game.World).Position;
        player.Get<TimelinePlayer>().Value.Play();
        Check(hall.Frames(2) > Heard && Playing(hall.Game.World).Position > held, "and goes on from there");
        player.Get<TimelinePlayer>().Value.Seek(1.25f);
        Check(hall.Frames(2) > 0.3f, "sought to another time it is there at once");
        player.Get<TimelinePlayer>().Value.Seek(0);
        Check(hall.Frames(2) is > Heard and < 0.3f, "and back");

        using var pose = new TimelinePose(hall.Game.Application, hall.Game.World);
        var still = hall.Game.World.Spawn();
        var count = hall.Game.World.Entities.Count;
        pose.Show(Of(4, new SoundBlock { At = 0, Sound = hall.Steps }), still.Id, 1);
        Check(hall.Game.World.Entities.Count == count && pose.Problems.Count == 0, "a time that is shown still starts no sound");
    }

    private static void FollowsHowFastItGoes()
    {
        using var hall = new Hall();
        var player = hall.Game.Play(Of(8, new SoundBlock { At = 0, Length = 8, Sound = hall.Steps, Loop = true, Speed = 0.5f }));
        player.Get<TimelinePlayer>().Value.Speed = 3;
        hall.Frames(2);
        Check(Playing(hall.Game.World).Pitch == 1.5f, "as fast as the block and the player say");
        hall.Game.World.Time.Scale = 0.5f;
        hall.Frames(1);
        Check(Playing(hall.Game.World).Pitch == 0.75f, "and the game");
        player.Get<TimelinePlayer>().Value.IgnoresTimeScale = true;
        hall.Frames(1);
        Check(Playing(hall.Game.World).Pitch == 1.5f, "unless its player does not care");
        hall.Game.World.Time.Scale = 1;
        var voice = Playing(hall.Game.World).Voice;
        hall.Frames(10);
        Check(Playing(hall.Game.World).Voice == voice, "round and round it is one sound, never begun again");
        player.Get<TimelinePlayer>().Value.Speed = -1;
        Check(hall.Frames(2) < Heard, "backward it is silent");
    }

    private static void IsHeardFromTheRole()
    {
        using var hall = new Hall();
        var world = hall.Game.World;
        world.Spawn(Transform2D.At(0, 0), new AudioListener2D());
        var bell = hall.Game.Spawn("Bell", Transform2D.At(10000, 0));
        bell.Add(new AudioSpatial2D());
        var timeline = Of(4, new SoundBlock { At = 0, Sound = hall.Steps, Bus = "Bells" });
        timeline.Roles.Add(new TimelineRole("bell") { Entity = world.Tree.UuidOrNew(bell.Id) });
        timeline.Tracks[0].Role = "bell";
        hall.Game.Play(timeline);
        Check(hall.Frames(2) < Heard, "too far away it is not heard");
        bell.Get<Transform2D>().Value.X = 0;
        Check(hall.Frames(4) > Heard, "near it is");
        Check(Playing(world).Bus == hall.Sounds.BusNamed("Bells"), "over its bus");
        bell.Enabled = false;
        Check(hall.Frames(2) < Heard, "one that is switched off makes no sound");
    }

    private static void SaysWhatIsWrong()
    {
        using var hall = new Hall();
        var player = hall.Game.Play(Of(1, new SoundBlock { At = 0, Sound = "uid://11111111-2222-4333-8444-555555555555" }));
        hall.Frames(2);
        Check(hall.Game.Timelines.ProblemsOf(player.Id).Count() == 1 && player.Get<TimelinePlayer>().Value.Time > 0, "a sound that cannot be had is told of, and the timeline goes on");

        using var silent = new Game();
        var there = silent.Play(Of(1, new SoundBlock { At = 0, Sound = hall.Steps }));
        silent.Frames(2);
        Check(silent.Timelines.ProblemsOf(there.Id).Single().Value.Contains("Audio plugin is not enabled"), "a game with no sound says so");
    }
}
