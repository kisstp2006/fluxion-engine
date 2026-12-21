// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>One bit for each key the platform names, from nought to <see cref="Key.Menu"/>: held in place, so a
/// frame's key edges allocate nothing.</summary>
internal struct KeyBits
{
    /// <summary>One past the highest key.</summary>
    public const int Span = (int)Key.Menu + 1;
    private const int BitsPerWord = sizeof(ulong) * 8;
    private const int WordCount = (Span + BitsPerWord - 1) / BitsPerWord;

    [InlineArray(WordCount)]
    private struct Words
    {
        private ulong _element;
    }

    private Words _words;

    /// <summary>The key's bit, or false for <see cref="Key.Unknown"/> and a key past the span.</summary>
    public static bool TryIndex(Key key, out int index)
    {
        index = (int)key;
        return (uint)index < Span;
    }

    public readonly bool Contains(int index) => (_words[index / BitsPerWord] & Bit(index)) != 0;
    public void Add(int index) => _words[index / BitsPerWord] |= Bit(index);
    public void Remove(int index) => _words[index / BitsPerWord] &= ~Bit(index);

    public void UnionWith(in KeyBits other)
    {
        for (var word = 0; word < WordCount; word++) _words[word] |= other._words[word];
    }

    public readonly bool IsEmpty
    {
        get
        {
            for (var word = 0; word < WordCount; word++)
                if (_words[word] != 0) return false;
            return true;
        }
    }

    private static ulong Bit(int index) => 1UL << (index % BitsPerWord);
}
