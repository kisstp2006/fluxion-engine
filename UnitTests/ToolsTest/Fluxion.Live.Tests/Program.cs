// SPDX-License-Identifier: MIT OR Apache-2.0
// A running game looked into as an editor does: here in this program, with both ends of the wire, and then as a program of its own.
using System.Diagnostics;

namespace Fluxion.Live.Tests;

internal static class Program
{
    private static int _checks;

    private static async Task<int> Main(string[] args)
    {
        // Played by the last test, it is the game.
        if (args.Contains("--supervised")) return Environment.GetEnvironmentVariable(ShownGame.Variable) is null ? PlayedGame.Run(args) : ShownGame.Run(args);
        if (args is ["speed"])
        {
            PictureTests.Speed();
            return 0;
        }
        var (watch, only) = (Stopwatch.StartNew(), args.ToHashSet());
        foreach (var (name, test) in ((string, Action)[])
                 [
                     ("joining", StateTests.Joins), ("held, a frame, speed", StateTests.HeldAndPaced), ("held by faults", StateTests.HeldByFaults), ("figures", StateTests.Figures), ("another world", StateTests.AnotherWorld),
                     ("held in the middle of a frame", StateTests.HeldMidFrame), ("the ends of it", StateTests.Ends), ("plugins' own words", StateTests.PluginsWords),
                     ("lists", TreeTests.Lists), ("windows of long lists", TreeTests.Windows), ("looking for things", TreeTests.Search), ("where a thing hangs", TreeTests.Ways),
                     ("fields told", FieldTests.Told), ("fields changed", FieldTests.Changed), ("parts and scripts", FieldTests.PartsAndScripts), ("what is refused", FieldTests.Refused),
                     ("parts of plugins that are off", FieldTests.PartsOfPluginsThatAreOff),
                     ("private fields", FieldTests.Own), ("files read again", FileTests.ReadAgain), ("files that are scenes", FileTests.Scenes), ("files not saved yet", FileTests.LaidOver),
                     ("a free camera", CameraTests.InSpace), ("a free camera in other worlds", CameraTests.Elsewhere),
                     ("what is done to a picture", PictureTests.Records), ("its picture shown here", PictureTests.Shown), ("its picture shown by nobody", PictureTests.NotShown),
                     ("what it costs", CostTests.Run),
                 ])
        {
            if (only.Count > 0 && !only.Contains(name)) continue;
            test();
            Console.WriteLine($"  {watch.Elapsed.TotalSeconds,5:0.0} s  {name}");
        }
        if (only.Count == 0)
        {
            await PlayedGame.Test();
            Console.WriteLine($"  {watch.Elapsed.TotalSeconds,5:0.0} s  a game of its own");
        }
        Console.WriteLine($"Fluxion.Live: {_checks} checks passed");
        return 0;
    }

    public static void Check(bool condition, string what)
    {
        _checks++;
        if (!condition) throw new InvalidOperationException("check failed: " + what);
    }

    public static TFault Throws<TFault>(Action act, string what) where TFault : Exception
    {
        try
        {
            act();
        }
        catch (TFault fault)
        {
            Check(true, what);
            return fault;
        }
        throw new InvalidOperationException("check failed: " + what);
    }

    public static void Same<T>(T found, T wanted, string what) => Check(EqualityComparer<T>.Default.Equals(found, wanted), $"{what}: {found}, not {wanted}");
}
