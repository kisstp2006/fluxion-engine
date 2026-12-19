// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fluxion.Core.World;

/// <summary>What is kept under a name within a scope, a parent's children or the whole world, found by a piece of a
/// path as well as by a string. Open addressing over a power-of-two array, probed one slot on; a removal moves the
/// ones after it back, so no slot is ever a tombstone. Names are the game's own, never an attacker's: they are hashed a
/// word at a time, not with a key.</summary>
internal sealed class NameTable<TValue>
{
    private const int FirstCapacity = 16;
    /// <summary>Grows when more than this many quarters of its slots are taken.</summary>
    private const int FullQuarters = 3;
    private const int Quarters = 4;
    /// <summary>2^64 over the golden ratio: odd, its bits spread.</summary>
    private const ulong Spread = 0x9E3779B97F4A7C15;
    private const int Rotation = 31;
    private const int CharsPerWord = sizeof(ulong) / sizeof(char);
    private const int HalfWord = 32;

    private struct Entry
    {
        /// <summary>Null in a free slot.</summary>
        public string? Name;
        public ulong Scope;
        public int Hash;
        public TValue Value;
    }

    private Entry[] _entries = new Entry[FirstCapacity];
    // The string last asked for by reference, and where it was found: a game asks for the same name again and again,
    // with the same literal, and then no hashing or comparing is needed. The slot still holding that entry's own
    // string, in that scope, is proof it is the same entry.
    private string? _lastAsked;
    private string? _lastFound;
    private ulong _lastScope;
    private int _lastSlot;

    public int Count { get; private set; }

    /// <summary>Each word multiplied into the hash and turned, then every bit stirred into the low ones a slot is
    /// picked by.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Hash(ulong scope, ReadOnlySpan<char> name)
    {
        var hash = (scope ^ (ulong)name.Length) * Spread;
        var words = MemoryMarshal.Cast<char, ulong>(name);
        foreach (var word in words) hash = BitOperations.RotateLeft((hash ^ word) * Spread, Rotation);
        foreach (var letter in name[(words.Length * CharsPerWord)..]) hash = BitOperations.RotateLeft((hash ^ letter) * Spread, Rotation);
        hash ^= hash >> HalfWord;
        hash *= Spread;
        return (int)(hash ^ (hash >> HalfWord));
    }

    /// <summary>The slot holding <paramref name="name"/> in <paramref name="scope"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int SlotOf(ulong scope, ReadOnlySpan<char> name, int hash)
    {
        var entries = _entries;
        var mask = entries.Length - 1;
        for (var at = hash & mask; ; at = (at + 1) & mask)
        {
            ref var entry = ref entries[at];
            if (entry.Name is null) return -1;
            if (entry.Hash == hash && entry.Scope == scope && name.SequenceEqual(entry.Name)) return at;
        }
    }

    public bool TryGetValue(ulong scope, ReadOnlySpan<char> name, out TValue value)
    {
        var at = SlotOf(scope, name, Hash(scope, name));
        if (at < 0)
        {
            value = default!;
            return false;
        }
        value = _entries[at].Value;
        return true;
    }

    /// <summary><see cref="TryGetValue(ulong, ReadOnlySpan{char}, out TValue)"/> for a string, which, asked for again,
    /// is found again without hashing.</summary>
    public bool TryGetValue(ulong scope, string name, out TValue value)
    {
        var entries = _entries;
        var at = _lastSlot;
        if (!ReferenceEquals(name, _lastAsked) || scope != _lastScope || !ReferenceEquals(entries[at].Name, _lastFound) ||
            entries[at].Scope != scope)
        {
            at = SlotOf(scope, name, Hash(scope, name));
            if (at < 0)
            {
                value = default!;
                return false;
            }
            _lastAsked = name;
            _lastScope = scope;
            _lastSlot = at;
            _lastFound = entries[at].Name;
        }
        value = entries[at].Value;
        return true;
    }

    /// <summary>The value under <paramref name="name"/> in <paramref name="scope"/>, put there as the default when it
    /// was not. Good until the table next changes.</summary>
    public ref TValue GetOrAdd(ulong scope, string name)
    {
        var hash = Hash(scope, name);
        var at = SlotOf(scope, name, hash);
        if (at >= 0) return ref _entries[at].Value;
        if ((Count + 1) * Quarters > _entries.Length * FullQuarters) Grow();
        var mask = _entries.Length - 1;
        at = hash & mask;
        while (_entries[at].Name is not null) at = (at + 1) & mask;
        _entries[at] = new Entry { Name = name, Scope = scope, Hash = hash };
        Count++;
        return ref _entries[at].Value;
    }

    public void Set(ulong scope, string name, TValue value) => GetOrAdd(scope, name) = value;

    public bool Remove(ulong scope, ReadOnlySpan<char> name)
    {
        var at = SlotOf(scope, name, Hash(scope, name));
        if (at < 0) return false;
        var entries = _entries;
        var mask = entries.Length - 1;
        var hole = at;
        for (var next = (hole + 1) & mask; entries[next].Name is not null; next = (next + 1) & mask)
        {
            // One whose own slot is not between the hole and where it is would be lost past the hole: move it back.
            var home = entries[next].Hash & mask;
            if (((next - home) & mask) < ((next - hole) & mask)) continue;
            entries[hole] = entries[next];
            hole = next;
        }
        entries[hole] = default;
        Count--;
        return true;
    }

    private void Grow()
    {
        var old = _entries;
        _entries = new Entry[old.Length * 2];
        // A free slot holds no name and scope 0: forget the last string, or one asked for in scope 0 would match it.
        _lastAsked = null;
        var mask = _entries.Length - 1;
        foreach (ref readonly var entry in old.AsSpan())
        {
            if (entry.Name is null) continue;
            var at = entry.Hash & mask;
            while (_entries[at].Name is not null) at = (at + 1) & mask;
            _entries[at] = entry;
        }
    }
}
