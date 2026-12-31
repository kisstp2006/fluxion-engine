// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Memory;

/// <summary>A large array that is needed for a short while, as when something is loaded: given back to the system the moment it is let go
/// of. The runtime would keep the memory of an array of its own long after, for the game to have it all the while. What it holds is
/// anything until it is written.</summary>
public sealed unsafe class WorkMemory<T>(int length) : IDisposable where T : unmanaged
{
    private T* _items = (T*)NativeMemory.Alloc((nuint)length, (nuint)sizeof(T));

    ~WorkMemory() => Free();

    /// <summary>Nought once it is let go of.</summary>
    public int Length { get; private set; } = length;

    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Length, nameof(index));
            return ref _items[index];
        }
    }

    /// <summary>Good for as long as this is held and not let go of.</summary>
    public Span<T> AsSpan() => new(_items, Length);

    public Span<T> AsSpan(int start, int count) => AsSpan().Slice(start, count);

    public void Dispose()
    {
        Free();
        GC.SuppressFinalize(this);
    }

    private void Free()
    {
        NativeMemory.Free(_items);
        _items = null;
        Length = 0;
    }
}
