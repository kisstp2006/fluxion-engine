// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Diagnostics;

/// <summary>How long the calling thread was at work: what it waited, for the graphics card or another thread, and when others had the
/// processor are left out.</summary>
internal static partial class ThreadWork
{
    /// <summary>What Windows takes for the thread that calls.</summary>
    private const nint CallingThread = -2;

    private static readonly double TicksOfCycle = Measured();

    /// <summary>Since the thread began, in ticks of <see cref="Stopwatch"/>.</summary>
    public static long Ticks => (long)(Cycles() * TicksOfCycle);

    /// <summary>A thread's work is counted in the processor's steady cycles: how many ticks one is, tried by working for a moment. The
    /// shortest try is the one that nothing broke in on.</summary>
    private static double Measured()
    {
        const int Tries = 5;
        var moment = Stopwatch.Frequency / 2000;
        var least = double.MaxValue;
        for (var at = 0; at < Tries; at++)
        {
            var (began, cycles) = (Stopwatch.GetTimestamp(), Cycles());
            long took;
            while ((took = Stopwatch.GetTimestamp() - began) < moment) { }
            least = Math.Min(least, took / (double)Math.Max(Cycles() - cycles, 1));
        }
        return least;
    }

    private static ulong Cycles() => QueryThreadCycleTime(CallingThread, out var cycles) ? cycles : 0;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryThreadCycleTime(nint thread, out ulong cycles);
}
