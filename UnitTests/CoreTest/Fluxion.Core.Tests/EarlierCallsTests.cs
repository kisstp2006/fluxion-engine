// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime;

internal static partial class Program
{
    /// <summary>With this argument this program is the one that <see cref="EarlierCallsAreReady"/> starts.</summary>
    private const string CallsLate = "--calls-late", Short = "--short";

    private readonly record struct Meeting(int Place, long Who);

    /// <summary>A game that calls something for the first time in the middle of its run, and says how much the runtime had to make ready for it then.</summary>
    private static void CallLate(string[] args)
    {
        using var application = new GameApplication(GameApplicationOptions.FromArguments(args));
        application.SetState(new Playing());
        for (var frame = 0; frame < 40; frame++)
        {
            application.RunFrame();
            Thread.Sleep(5);
        }
        if (args.Contains(Short)) return;
        // Asked once before, so that the asking itself is not counted.
        _ = JitInfo.GetCompiledMethodCount(currentThread: true);
        var before = JitInfo.GetCompiledMethodCount(currentThread: true);
        var met = new Dictionary<Meeting, List<Velocity>>();
        for (var place = 0; place < 9; place++) met[new(place, place)] = [new Velocity { X = place }];
        Console.WriteLine(JitInfo.GetCompiledMethodCount(currentThread: true) - before);
    }

    /// <summary>What one run of a program calls in the middle of it is ready when the next one calls it, also after one that ended before.</summary>
    private static void EarlierCallsAreReady()
    {
        var folder = NewFolder("earlier-calls");
        var kept = Path.Combine(folder, "kept");
        string Runs(params string[] arguments)
        {
            using var program = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [CallsLate, "--headless", "--project", folder, "--user", folder, "--cache", kept, .. arguments]) { RedirectStandardOutput = true, UseShellExecute = false })!;
            var said = program.StandardOutput.ReadToEnd();
            program.WaitForExit();
            Check(program.ExitCode == 0, "it ends well: " + said);
            return said.Trim().Split('\n')[^1];
        }
        var first = int.Parse(Runs());
        var second = int.Parse(Runs());
        Check(first > 10 && second <= 2, $"what the first run called is ready in the second: {first} methods were made ready in its middle, and then {second}");
        Runs(Short);
        var last = int.Parse(Runs());
        Check(last <= 2, $"a run that ended before takes nothing away: {last}");
        var files = Directory.GetFiles(Path.Combine(kept, "EarlierCalls"));
        Check(files.Length == 2, "and nothing is left beside: " + string.Join(", ", files));
        Directory.Delete(folder, recursive: true);
    }
}
