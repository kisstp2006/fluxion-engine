// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Kernel;

/// <summary>Has Windows look over a DLL that is new on the computer, as it does before one is used. That takes up to seconds, and where .NET itself loads the
/// DLL, no thread can have memory tidied until it is over, so that the window stands still. Here it is only opened, which holds up nobody.</summary>
public static partial class FirstLook
{
    private const uint ReadOnly = 0x02, AsImage = 0x01000000;

    /// <summary>Returns once the DLL is looked over. One that cannot be opened is left to who loads it.</summary>
    public static void At(string dll)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using var file = File.OpenHandle(dll, share: FileShare.Read | FileShare.Delete);
            var image = CreateFileMappingW(file, 0, ReadOnly | AsImage, 0, 0, 0);
            if (image != 0) CloseHandle(image);
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The same for all DLLs that lie in a folder, as at the end of a build: whoever starts the program then need not wait for it.</summary>
    public static void AtAllIn(string folder) => Parallel.ForEach(Directory.EnumerateFiles(folder, "*.dll"), At);

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateFileMappingW(SafeHandle file, nint attributes, uint protection, uint sizeHigh, uint sizeLow, nint name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
