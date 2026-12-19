// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fluxion.Core.Configuration;

namespace Fluxion.Core.Time;

/// <summary>Holds a frame back until its time, so a game that need not draw faster than <see cref="MaxFramesPerSecond"/>
/// leaves the processor to sleep instead of spinning: the wait is a high-resolution timer's, not a loop's.</summary>
public sealed partial class FramePacer : IDisposable
{
    /// <summary>At most this many frames a second; 0 leaves it to the screen's vertical sync.</summary>
    public static readonly IntCVar MaxFramesPerSecond = new("app.max_fps", 0,
        "At most this many frames a second; 0 leaves it to the screen's vertical sync.", CVarFlags.Save, 0, 1000);

    private const uint HighResolution = 0x2, AllAccess = 0x1F0003, Infinite = 0xFFFFFFFF;
    private const long TicksPerSecond = 10_000_000;
    private nint _timer;

    public FramePacer()
    {
        if (OperatingSystem.IsWindows()) _timer = CreateWaitableTimerExW(0, 0, HighResolution, AllAccess);
    }

    /// <summary>How long a frame takes at least, in <see cref="Stopwatch"/> ticks; 0 for no limit.</summary>
    public static long FrameTicks => MaxFramesPerSecond.Value > 0 ? Stopwatch.Frequency / MaxFramesPerSecond.Value : 0;

    /// <summary>Waits until <paramref name="timestamp"/>, a <see cref="Stopwatch"/> time; at once when it has passed.</summary>
    public void WaitUntil(long timestamp)
    {
        var left = timestamp - Stopwatch.GetTimestamp();
        if (left <= 0) return;
        // Relative times are negative, in hundreds of nanoseconds.
        var due = -(left * TicksPerSecond / Stopwatch.Frequency);
        if (_timer != 0 && SetWaitableTimerEx(_timer, due, 0, 0, 0, 0, 0))
        {
            WaitForSingleObject(_timer, Infinite);
            return;
        }
        Thread.Sleep(TimeSpan.FromTicks(-due));
    }

    public void Dispose()
    {
        if (_timer == 0) return;
        CloseHandle(_timer);
        _timer = 0;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimerEx(nint timer, in long due, int period, nint routine, nint argument, nint wakeContext, uint tolerableDelay);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
