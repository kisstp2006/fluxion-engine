// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Scripting;

/// <summary>Has programs that this one started end with it, with all that they started in their turn, however this one ends:
/// Windows ends a job's programs when its last handle is closed, and this program holds the only one. Disposed, it ends them at once.
/// <code>
/// using var together = new EndsWithUs();
/// together.Take(build);
/// </code></summary>
internal sealed partial class EndsWithUs : IDisposable
{
    /// <summary>Windows' JOBOBJECT_EXTENDED_LIMIT_INFORMATION: its number, its size in words of eight bytes, and the one with the flags.</summary>
    private const int Limits = 9, LimitWords = 18, FlagsWord = 2;
    private const ulong EndWhenClosed = 0x2000;

    /// <summary>For those that last as long as this program.</summary>
    public static EndsWithUs Always { get; } = new();

    private nint _job = OperatingSystem.IsWindows() ? NewJob() : 0;

    public void Take(Process program)
    {
        // One that has ended already, or a job Windows refuses, changes nothing: the program ends by itself, only later.
        if (OperatingSystem.IsWindows() && _job != 0 && !program.HasExited) AssignProcessToJobObject(_job, program.Handle);
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows() && _job != 0) CloseHandle(_job);
        _job = 0;
    }

    private static unsafe nint NewJob()
    {
        var job = CreateJobObjectW(0, 0);
        var limits = stackalloc ulong[LimitWords];
        limits[FlagsWord] = EndWhenClosed;
        return job != 0 && SetInformationJobObject(job, Limits, limits, LimitWords * sizeof(ulong)) ? job : 0;
    }

    [LibraryImport("kernel32")]
    private static partial nint CreateJobObjectW(nint security, nint name);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetInformationJobObject(nint job, int kind, void* limits, uint size);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint program);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
