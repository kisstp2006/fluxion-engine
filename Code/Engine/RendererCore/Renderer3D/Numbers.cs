// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Renderer3D;

/// <summary>The smallest numbers taken for something rather than nothing, so that nothing is divided by nought.</summary>
internal static class Least
{
    /// <summary>A length, or any amount divided by.</summary>
    public const float Length = 1e-6f;
    /// <summary>A length squared, or an area: <see cref="Length"/> squared.</summary>
    public const float Squared = 1e-12f;
    /// <summary>How near a camera's near plane may be, and how small a sensor, in metres.</summary>
    public const float Near = 1e-4f;
    /// <summary>A size anything is made with, in metres, and an angle, in radians.</summary>
    public const float Size = 1e-3f;
}

/// <summary>Bits kept in whole words, one a slot.</summary>
internal static class SlotBits
{
    private const int LongBits = 64, IntBits = 32;

    public static int LongsFor(int slots) => (slots + LongBits - 1) / LongBits;

    public static int IntsFor(int slots) => (slots + IntBits - 1) / IntBits;

    public static void Set(this ulong[] words, int slot, bool on)
    {
        var bit = 1UL << (slot % LongBits);
        ref var word = ref words[slot / LongBits];
        word = on ? word | bit : word & ~bit;
    }

    public static void Set(this uint[] words, int slot, bool on)
    {
        var bit = 1u << (slot % IntBits);
        ref var word = ref words[slot / IntBits];
        word = on ? word | bit : word & ~bit;
    }

    public static bool Has(this ulong[] words, int slot) => (words[slot / LongBits] >> (slot % LongBits) & 1) != 0;

    public static bool Has(this uint[] words, int slot) => (words[slot / IntBits] >> (slot % IntBits) & 1) != 0;

    /// <summary>The slots whose bit is on, in order.</summary>
    public static OnSlots On(this ulong[] words) => new(words);

    public struct OnSlots(ulong[] words)
    {
        private int _word = -1;
        private ulong _bits;

        public readonly OnSlots GetEnumerator() => this;

        public readonly int Current => _word * LongBits + BitOperations.TrailingZeroCount(_bits);

        public bool MoveNext()
        {
            // The slot last given is the lowest bit still on.
            _bits &= _bits - 1;
            while (_bits == 0)
            {
                if (++_word >= words.Length) return false;
                _bits = words[_word];
            }
            return true;
        }
    }
}

/// <summary>How many groups of a compute shader's threads a job takes.</summary>
internal static class ThreadGroups
{
    /// <summary>The groups of <paramref name="side"/> that cover <paramref name="count"/>, the last perhaps in part.</summary>
    public static uint For(uint count, uint side) => (count + side - 1) / side;

    public static int For(int count, int side) => (count + side - 1) / side;
}

internal static class Axes
{
    /// <summary>How near to straight up, as a cosine, a way is before up no longer gives it a side.</summary>
    private const float NearlyUp = 0.9f;

    /// <summary>An axis well away from <paramref name="way"/>, to build a frame round it with: up, or forward for a way
    /// that is nearly up itself.</summary>
    public static Vector3 Beside(Vector3 way) => MathF.Abs(way.Y) > NearlyUp ? Vector3.UnitZ : Vector3.UnitY;
}

internal static class Exposures
{
    /// <summary>The nits that just white out a sensor at an EV100 of nought, with 0.65 of the light let through the
    /// lens (Lagarde and de Rousiers 2014).</summary>
    private const float WhiteAtNought = 1.2f;

    public static float NitsAt(float ev100) => WhiteAtNought * MathF.Pow(2, ev100);
}

/// <summary>Numbers that look drawn by chance and are the same each run (Marsaglia's xorshift).</summary>
internal struct XorShift(uint seed)
{
    /// <summary>Knuth's multiplier, which sets seeds that follow one another far apart.</summary>
    private const uint Spread = 2654435761;
    /// <summary>The bits a float keeps exactly, and one more than the most they hold.</summary>
    private const uint KeptBits = (1 << 24) - 1;
    private const float Steps = 1 << 24;

    private uint _state = seed * Spread;

    /// <summary>The next, from nought up to but not one.</summary>
    public float Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return (_state & KeptBits) / Steps;
    }
}
