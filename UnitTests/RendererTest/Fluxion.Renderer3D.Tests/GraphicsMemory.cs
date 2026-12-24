// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

/// <summary>How much of the graphics cards this process has, as Windows counts it: asked of DXGI, as no graphics API but
/// OpenGL says it itself.</summary>
static unsafe partial class GraphicsMemory
{
    /// <summary>Where the methods asked stand in their interfaces' tables.</summary>
    private const int QueryInterface = 0, Release = 2, EnumAdapters1 = 12, QueryVideoMemoryInfo = 14;
    /// <summary>A card's own memory, and the computer's that it uses.</summary>
    private static readonly int[] Segments = [0, 1];

    private struct VideoMemoryInfo
    {
        public ulong Budget, CurrentUsage, AvailableForReservation, CurrentReservation;
    }

    [LibraryImport("dxgi")]
    private static partial int CreateDXGIFactory1(in Guid interfaceId, out nint factory);

    /// <summary>In bytes, on all the cards together.</summary>
    public static long Used()
    {
        if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out var factory) < 0) return 0;
        var used = 0L;
        nint adapter;
        for (var index = 0u; ((delegate* unmanaged<nint, uint, nint*, int>)MethodOf(factory, EnumAdapters1))(factory, index, &adapter) >= 0; index++)
        {
            var newer = new Guid("645967a4-1392-4310-a798-8053ce3e93fd");
            nint asked;
            if (((delegate* unmanaged<nint, Guid*, nint*, int>)MethodOf(adapter, QueryInterface))(adapter, &newer, &asked) >= 0)
            {
                foreach (var segment in Segments)
                {
                    VideoMemoryInfo info;
                    if (((delegate* unmanaged<nint, uint, int, VideoMemoryInfo*, int>)MethodOf(asked, QueryVideoMemoryInfo))(asked, 0, segment, &info) >= 0) used += (long)info.CurrentUsage;
                }
                LetGo(asked);
            }
            LetGo(adapter);
        }
        LetGo(factory);
        return used;
    }

    private static void* MethodOf(nint instance, int index) => (*(void***)instance)[index];

    private static void LetGo(nint instance) => ((delegate* unmanaged<nint, uint>)MethodOf(instance, Release))(instance);
}
