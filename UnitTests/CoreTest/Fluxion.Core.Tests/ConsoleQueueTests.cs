// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text;
using Fluxion.Core.Diagnostics;

internal static partial class Program
{
    /// <summary>A console as Windows holds it while text is picked in it: who writes to it waits until it is let go.</summary>
    private sealed class HeldConsole : TextWriter
    {
        public readonly ManualResetEventSlim Free = new(true);
        public readonly StringBuilder Seen = new();
        public bool IsGone;

        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => Write(value.ToString());
        public override void Write(string? value)
        {
            Free.Wait();
            if (IsGone) throw new IOException("The handle is invalid.");
            lock (Seen) Seen.Append(value);
        }
        public override void WriteLine(string? value) => Write(value + "\n");

        public string[] Lines
        {
            get { lock (Seen) return Seen.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries); }
        }
    }

    /// <summary>A click into the console window does not stop the game: what it writes waits.</summary>
    private static void ConsoleDoesNotHoldTheGame()
    {
        const int Lines = 1_000, LongestMilliseconds = 1_000;
        var ages = TimeSpan.FromSeconds(30);
        var painted = new List<ConsoleColor?>();
        var queue = new ConsoleQueue(colour => { lock (painted) painted.Add(colour); });
        var console = new HeldConsole();
        var output = new QueuedConsole(queue, console);

        output.WriteLine("first");
        output.Write("sec");
        output.Write('o');
        output.WriteLine("nd".AsSpan());
        Check(queue.Finish(ages) && console.Lines is ["first", "second"], "what is written to a console is there, in order: " + string.Join(", ", console.Lines));

        console.Free.Reset();
        var began = Stopwatch.GetTimestamp();
        for (var line = 0; line < Lines; line++) output.WriteLine($"line {line}");
        var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        Check(took < LongestMilliseconds, $"{Lines} lines to a console that is held cost the game {took:0} ms");
        Check(console.Lines.Length == 2 && !queue.Finish(TimeSpan.FromMilliseconds(20)), "none of them is there yet, and who waits for them waits no longer than it says");
        console.Free.Set();
        Check(queue.Finish(ages) && console.Lines[2..].SequenceEqual(Enumerable.Range(0, Lines).Select(line => $"line {line}")), "all of them come in their order as it is let go");

        console.Free.Reset();
        console.Seen.Clear();
        for (var line = 0; line < ConsoleQueue.MostWaiting + Lines; line++) output.WriteLine($"line {line}");
        console.Free.Set();
        Check(queue.Finish(ages) && console.Lines.Contains($"line {ConsoleQueue.MostWaiting + Lines - 1}") && console.Lines.Any(line => line.Contains("were left out"))
              && console.Lines.Length <= ConsoleQueue.MostWaiting + 2, $"of too many the oldest are left out, and it says so: {console.Lines.Length} lines");

        QueuedConsole.Colour = ConsoleColor.Red;
        output.WriteLine("a fault");
        QueuedConsole.Colour = null;
        output.WriteLine("no fault");
        Check(queue.Finish(ages) && painted is [ConsoleColor.Red, null], "a text has its own colour, and the next one the console's");

        console.IsGone = true;
        output.WriteLine("nobody hears this");
        console.IsGone = false;
        output.WriteLine("but this");
        Check(queue.Finish(ages) && console.Lines[^1] == "but this", "a console that is gone for a while ends nothing");
    }
}
