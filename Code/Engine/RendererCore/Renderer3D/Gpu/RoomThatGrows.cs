// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Renderer3D;

/// <summary>Items one after another in memory that grows where it is, so that however many there are, room for more copies none of
/// them: its addresses are set aside from the start, and memory is put behind them as it is asked for.</summary>
internal sealed unsafe class RoomThatGrows<T> : IDisposable where T : unmanaged
{
    /// <summary>The addresses set aside, which cost nothing until there is memory behind them.</summary>
    private const nuint MostBytes = uint.MaxValue - PieceBytes + 1;
    /// <summary>Memory is asked for in pieces of so many bytes.</summary>
    private const nuint PieceBytes = 64 << 10;

    private T* _items;
    /// <summary>The bytes there is memory behind.</summary>
    private nuint _bytes;

    public long Bytes => (long)_bytes;

    public RoomThatGrows(int length)
    {
        // Elsewhere than on Windows a large room of noughts is given its memory as it is touched.
        _items = OperatingSystem.IsWindows() ? (T*)AddressSpace.SetAside(MostBytes) : (T*)NativeMemory.AllocZeroed(MostBytes);
        if (_items is null) throw new OutOfMemoryException();
        Grow(length);
    }

    /// <summary>How many items there is memory for, nought in each until it is written.</summary>
    public int Length { get; private set; }

    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Length, nameof(index));
            return ref _items[index];
        }
    }

    public Span<T> Slice(int from, int count) => new Span<T>(_items, Length).Slice(from, count);

    /// <summary>Has room for <paramref name="length"/> items at least.</summary>
    public void Grow(int length)
    {
        if (length <= Length) return;
        // An eighth more, as asking takes a while however little it is for.
        var asked = (nuint)length * (nuint)sizeof(T);
        var bytes = Math.Max(asked, Math.Min(asked + _bytes / 8, MostBytes)) / PieceBytes * PieceBytes;
        if (bytes < asked) bytes += PieceBytes;
        if (_items is null || bytes > MostBytes) throw new OutOfMemoryException($"A list of {length} items of {sizeof(T)} bytes is past what one holds.");
        if (OperatingSystem.IsWindows() && !AddressSpace.PutMemoryBehind((byte*)_items + _bytes, bytes - _bytes)) throw new OutOfMemoryException();
        _bytes = bytes;
        Length = (int)Math.Min(bytes / (nuint)sizeof(T), int.MaxValue);
    }

    /// <summary>Lets go of the memory: whoever has the list says when, as with its buffer on the graphics card.</summary>
    public void Dispose()
    {
        if (_items is null) return;
        if (OperatingSystem.IsWindows()) AddressSpace.LetGo(_items);
        else NativeMemory.Free(_items);
        _items = null;
        (_bytes, Length) = (0, 0);
    }
}

/// <summary>Windows' own addresses and the memory behind them.</summary>
internal static unsafe partial class AddressSpace
{
    private const uint Commit = 0x1000, Reserve = 0x2000, Release = 0x8000, ReadAndWrite = 0x04;

    public static void* SetAside(nuint bytes) => VirtualAlloc(null, bytes, Reserve, ReadAndWrite);
    public static bool PutMemoryBehind(void* first, nuint bytes) => VirtualAlloc(first, bytes, Commit, ReadAndWrite) is not null;
    public static void LetGo(void* first) => VirtualFree(first, 0, Release);

    [LibraryImport("kernel32.dll")]
    private static partial void* VirtualAlloc(void* address, nuint bytes, uint how, uint protection);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool VirtualFree(void* address, nuint bytes, uint how);
}
