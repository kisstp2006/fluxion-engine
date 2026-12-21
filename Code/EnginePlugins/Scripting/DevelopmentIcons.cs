// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Plugins.Scripting;

/// <summary>During a development run Windows sees the host executable. Give the window the icons
/// MSBuild embedded in the game assembly, just as a standalone launch would.</summary>
internal sealed partial class DevelopmentIcons : IDisposable
{
    private const uint SetIcon = 0x0080; // WM_SETICON
    private const nuint Small = 0, Large = 1;
    private nint _large, _small;

    internal DevelopmentIcons(string assemblyPath)
    {
        ExtractIconExW(assemblyPath, 0, out _large, out _small, 1);
    }

    internal void Apply(nuint window)
    {
        if (_small != 0) SendMessageW(window, SetIcon, Small, _small);
        if (_large != 0) SendMessageW(window, SetIcon, Large, _large);
    }

    public void Dispose()
    {
        if (_small != 0) DestroyIcon(_small);
        if (_large != 0) DestroyIcon(_large);
        _small = _large = 0;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconExW(string file, int index, out nint large, out nint small, uint count);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nuint window, uint message, nuint kind, nint icon);

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint icon);
}
