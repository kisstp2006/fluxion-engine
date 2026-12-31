// SPDX-License-Identifier: MIT OR Apache-2.0
// Films of a game: what they are written as, and whole ones, made by a game in a program of its own as an editor has them made. This program is that game.
using System.Diagnostics;

namespace Fluxion.Films.Tests;

internal static class Program
{
    private static int _checks;

    private static async Task<int> Main(string[] args)
    {
        if (args.Contains("--supervised")) return FilmedGame.Run(args);
        var (watch, only) = (Stopwatch.StartNew(), args.ToHashSet());
        foreach (var (name, test) in ((string, Func<Task>)[])
                 [
                     ("light", Done(FileTests.Light)), ("colours of a video", Done(FileTests.Colours)), ("small pictures", Done(FileTests.Small)), ("rates", Done(FileTests.Rates)),
                     ("sound", Done(FileTests.Sound)), ("a video", Done(FileTests.Video)), ("the order", Done(FileTests.Order)),
                     ("pictures", FilmTests.Pictures), ("twice the same", FilmTests.TwiceTheSame), ("steps", FilmTests.Steps), ("a stretch", FilmTests.Stretch), ("stopped", FilmTests.Stopped),
                     ("paused", FilmTests.Paused), ("a whole video", FilmTests.WholeVideo), ("no place for it", FilmTests.NoPlace),
                 ])
        {
            if (only.Count > 0 && !only.Contains(name)) continue;
            await test();
            Console.WriteLine($"  {watch.Elapsed.TotalSeconds,5:0.0} s  {name}");
        }
        Console.WriteLine($"Fluxion.Films: {_checks} checks passed");
        return 0;
    }

    private static Func<Task> Done(Action test) => () =>
    {
        test();
        return Task.CompletedTask;
    };

    public static void Check(bool condition, string what)
    {
        _checks++;
        if (!condition) throw new InvalidOperationException("check failed: " + what);
    }

    public static void Near(double value, double expected, double tolerance, string what) => Check(Math.Abs(value - expected) <= tolerance, $"{what}: {value} and not {expected}");
}
