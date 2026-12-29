// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline;
using Fluxion.Renderer3D;
using NightFalls;

namespace Fluxion.Samples.Tests;

/// <summary>The house where night falls, watched to its end and once more.</summary>
[Plays("timeline", nameof(NightFalls))]
internal static class NightFallsPlay
{
    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var world = game.State!.World;
        var night = world.FindByName("Night falls");
        var (sun, lamp, door, room, stars) = (world.FindByName("Sun"), world.FindByName("Lamp light"), world.FindByName("Door"), world.FindByName("Room light"), world.FindScript<Stars>()!.Entity);
        float Time() => night.Get<TimelinePlayer>().Value.Time;
        float Sunlight() => sun.Get<DirectionalLight3D>().Value.Illuminance;
        float DoorTurn() => MathF.Abs(door.Get<Transform3D>().Value.RotationDegrees.Y);
        int StarsOut()
        {
            var seen = 0;
            foreach (var star in stars.Children) seen += star.Enabled ? 1 : 0;
            return seen;
        }
        bool DoorSounds()
        {
            foreach (var part in door.Children)
                if (part.Has<AudioPlayer>()) return true;
            return false;
        }
        void Until(float seconds) => game.Until(() => Time() >= seconds, $"{seconds} s into it");

        Until(0.1f);
        var evening = Sunlight();
        Check.True(evening > 0 && !lamp.Enabled && DoorTurn() == 0 && StarsOut() == 0, "it begins by itself, in the evening, with the lamp off and the door shut");
        var problems = string.Join("; ", world.Module<Timelines>().ProblemsOf(night.Id).Select(problem => $"{problem.Key} {problem.Value}"));
        Check.True(problems.Length == 0, "each track moves something: " + problems);
        game.Picture(pictures, "night 0");

        Until(3);
        Check.True(Sunlight() < evening && Sunlight() > evening / 2, $"the sun is weaker, but its curve keeps it up for long: {Sunlight()} of {evening}");
        game.Picture(pictures, "night 3");
        Until(6.05f);
        Check.True(lamp.Enabled, "the lamp goes on");
        game.Picture(pictures, "night 6");
        Until(6.2f);
        Check.True(!lamp.Enabled, "and off, as it flickers");
        Until(7.6f);
        Check.True(lamp.Enabled && Sunlight() == 0, "and shines as the sun is down");
        Check.True(room.Get<PointLight3D>().Value.Intensity == 0 && !DoorSounds(), "the house is still shut and dark");

        Until(8.7f);
        Check.True(DoorTurn() is > 10 and < 90 && room.Get<PointLight3D>().Value.Intensity > 0, $"the door is on its way, and light comes out of it: {DoorTurn()}°");
        Check.True(DoorSounds(), "which is heard");
        game.Picture(pictures, "night door");
        Until(9);
        game.Picture(pictures, "night 9");
        Check.True(StarsOut() == 0, "no star is out yet");
        Until(10);
        Check.True(StarsOut() is var some && some > 0 && some < stars.Children.Count, $"the stars come out one after another: {some}");
        Until(12);
        const int FramesAfter = 120;
        game.Frames(FramesAfter);
        Check.True(StarsOut() == stars.Children.Count && lamp.Enabled && MathF.Abs(DoorTurn() - 100) < 0.1f, $"at its end it holds all as it is: {StarsOut()} stars, the door at {DoorTurn()}°");
        game.Picture(pictures, "night 12");

        game.Press(Key.Space);
        game.Frames(2);
        Check.True(Time() < 1 && Sunlight() >= evening && !lamp.Enabled && DoorTurn() == 0 && StarsOut() == 0, $"the space bar plays it from its start, with nothing left of the night: {Time()} s, {StarsOut()} stars");
        night.Get<TimelinePlayer>().Value.Skip();
        game.Until(() => StarsOut() == stars.Children.Count, "who skips it sees the stars come out too");
        Check.True(lamp.Enabled && MathF.Abs(DoorTurn() - 100) < 0.1f, "and the night as it is at its end");
        game.Press(Key.Escape);
        Check.True(game.QuitRequested, "and Esc ends the game");
    }
}
