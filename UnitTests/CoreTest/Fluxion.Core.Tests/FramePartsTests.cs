// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Diagnostics;

internal static partial class Program
{
    private sealed class NamedWithin;

    /// <summary>What the parts of a frame take is counted once each, those within others too, and only while a report is kept, on the thread it is kept for.</summary>
    private static void PartsOfFrames()
    {
        const string Outer = "outer", Inner = "inner", Waiting = "waiting", Elsewhere = "elsewhere";
        const double Short = 2, Long = 12, AsMeasured = 1.05;
        const int Frames = 100;
        using (FrameParts.Of(Outer)) { }
        Check(!FrameParts.AreKept && FrameParts.OfFrame.Count == 0, "no part is counted while no report is kept");
        FrameParts.Begin();
        try
        {
            var whole = Stopwatch.GetTimestamp();
            using (FrameParts.Of(Outer))
            {
                Busy(Short);
                using (FrameParts.Of(Inner)) Busy(Long);
                using (FrameParts.Of(Inner)) Busy(Long);
            }
            var took = Stopwatch.GetTimestamp() - whole;
            var (outer, inner) = (FrameParts.OfFrame[Outer], FrameParts.OfFrame[Inner]);
            Check(outer.Times == 1 && inner.Times == 2 && Milliseconds(inner.Ticks) >= Long * 2 && Milliseconds(outer.Ticks) >= Short && outer.Ticks + inner.Ticks <= took,
                  $"a part with others in it counts only its own time, and those of one name together: {Milliseconds(outer.Ticks):F1} and {Milliseconds(inner.Ticks):F1} of {Milliseconds(took):F1} ms");
            using (FrameParts.Of(Waiting)) Thread.Sleep((int)Long);
            var waited = FrameParts.OfFrame[Waiting];
            Check(Milliseconds(waited.Ticks) >= Long - 1 && Milliseconds(waited.Worked) < Long / 4 && Milliseconds(inner.Worked) > Long && inner.Worked <= inner.Ticks * AsMeasured,
                  $"what a part waits is no work of its thread: {Milliseconds(waited.Worked):F1} of {Milliseconds(waited.Ticks):F1}, and {Milliseconds(inner.Worked):F1} of {Milliseconds(inner.Ticks):F1} where it is busy");
            var thread = new Thread(static () => { using (FrameParts.Of(Elsewhere)) { } });
            thread.Start();
            thread.Join();
            Check(!FrameParts.OfFrame.ContainsKey(Elsewhere), "what another thread does meanwhile is no part of the frame");
            var within = new NamedWithin();
            using (FrameParts.Of(within)) { }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < Frames; frame++)
                using (FrameParts.Of(within)) { }
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(made == 0 && FrameParts.OfFrame["Program.NamedWithin"].Times == Frames + 1,
                  $"what is named after its kind and the one that has it is counted without garbage, which the report would take for the game's: {made} bytes");
            FrameParts.AddCard("shade", 2);
            FrameParts.AddCard("shade", 6);
            Check(FrameParts.OfCard.SequenceEqual([("shade", 4.0, 2.0, 6.0, 6.0)]), "a pass on the card has its mean, its quickest tenth, its middle and its most");
        }
        finally
        {
            FrameParts.End();
            FrameParts.OfFrame.Clear();
        }

        static double Milliseconds(long ticks) => Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds;
        static void Busy(double milliseconds)
        {
            for (var began = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(began).TotalMilliseconds < milliseconds;) Thread.SpinWait(50);
        }
    }
}
