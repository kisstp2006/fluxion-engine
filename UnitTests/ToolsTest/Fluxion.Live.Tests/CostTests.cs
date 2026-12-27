// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Play;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>What looking into a game costs it, with very much in its world.</summary>
internal static class CostTests
{
    private const int Many = 100_000, Frames = 600;

    public static void Run()
    {
        using var game = new Watched();
        var crowd = game.World.Named("Crowd");
        for (var each = 0; each < Many; each++)
        {
            var person = game.World.Named(each % 1000 == 0 ? "Guard" : "Person");
            person.Add(new Weight { Grams = each });
            if (each % 2 == 0) person.SetParent(crowd);
        }
        game.Rest(0.2);
        var unasked = Measure(game);
        game.Live.WatchFigures(true);
        game.Live.Open(LiveGame.Top, 0, 200);
        game.Live.Open(crowd.Id.Value, 1000, 200);
        game.Live.Pick([crowd.Id.Value, crowd.Children[7].Id.Value]);
        game.Until(() => game.Rows.LastOf(rows => rows.Parent == crowd.Id.Value) is { Rows.Count: 200 } && game.Rows.LastOf(rows => rows.Parent == 0) is { Rows.Count: 200 } && game.Things.Count >= 2, "the lists of a large world");
        game.Rest(0.5);
        var watched = Measure(game);

        var frames = game.Application.FrameCount;
        game.Live.Find("guard", [], 2000);
        game.Until(() => game.Found.Last is { IsDone: true, HasMore: false } found && found.Rows.Count(row => !row.IsPassed) == Many / 1000, "all that are looked for in it");
        frames = game.Application.FrameCount - frames;
        Console.WriteLine($"  looked through for a name in {frames} frames");
        Check(frames < 240, "a few seconds of a game");
        var searching = Measure(game);
        game.Live.Dispose();
        game.Until(() => !Core.Diagnostics.Live.IsWatched, "the editor goes");
        game.Rest(0.2);
        var alone = Measure(game);
        foreach (var (how, frame) in (((string, Frame)[])[("alone", alone), ("with an editor that asks nothing", unasked), ("looked into", watched), ("looked through", searching)]))
            Console.WriteLine($"  a frame of a world of {Many:N0}, {how}: {frame.Mean:0.000} ms, at most {frame.Longest:0.00}, {frame.Bytes} bytes");
        Check(unasked.Mean - alone.Mean < 0.1 && unasked.Bytes <= alone.Bytes, "an editor that asks nothing costs nothing");
        Check(watched.Mean - alone.Mean < 0.2, "looking into it takes less than a fifth of a millisecond of a frame");
        Check(watched.Bytes - alone.Bytes < 100, "and hardly any memory while nothing changes");
        Check(searching.Mean - alone.Mean < 0.2, "nor more while a name is looked for");
    }

    private readonly record struct Frame(double Mean, double Longest, long Bytes);

    /// <summary>The time of a frame that does nothing else, and the memory it takes.</summary>
    private static Frame Measure(Watched game)
    {
        var (longest, all, bytes) = (0.0, 0.0, GC.GetAllocatedBytesForCurrentThread());
        for (var frame = 0; frame < Frames; frame++)
        {
            var began = Stopwatch.GetTimestamp();
            game.Application.RunFrame();
            var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            (longest, all) = (Math.Max(longest, took), all + took);
            if (frame % 5 == 0) Thread.Sleep(1);
        }
        return new(all / Frames, longest, (GC.GetAllocatedBytesForCurrentThread() - bytes) / Frames);
    }
}
