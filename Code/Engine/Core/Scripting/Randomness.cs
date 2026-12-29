// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scripting;

/// <summary>
/// Random numbers for scripts of every language: one sequence a thread, started from the clock and again from
/// <see cref="Seed"/>, so runs seeded alike draw alike. SplitMix64, quick and even, but not for secrets.
/// <code>
/// if (Randomness.Chance(0.25f)) Drop(Randomness.Int(1, 4));
/// </code>
/// </summary>
[ScriptApi, GraphNode("", "Random", Icon = "shuffle")]
public static class Randomness
{
    private const ulong Step = 0x9E3779B97F4A7C15UL, FirstMix = 0xBF58476D1CE4E5B9UL, SecondMix = 0x94D049BB133111EBUL;
    /// <summary>A float's 24 bits of precision, as a scale from them to [0, 1).</summary>
    private const float FloatScale = 1f / (1 << 24);
    private const int FloatShift = 64 - 24, HalfShift = 32;

    [ThreadStatic] private static ulong _state;
    [ThreadStatic] private static bool _seeded;

    /// <summary>Starts this thread's sequence again from <paramref name="seed"/>.</summary>
    [GraphNode("Begin chance anew from a number", Words = "seed same repeat")]
    public static void Seed(ulong seed)
    {
        _state = seed;
        _seeded = true;
    }

    /// <summary>A number from nought up to one, one left out.</summary>
    [GraphNode("Random part of one", Words = "chance 0 1 fraction")]
    public static float Float() => (Next() >> FloatShift) * FloatScale;

    /// <summary>A number from <paramref name="min"/> up to <paramref name="max"/>.</summary>
    [GraphNode("Random number between two", Words = "range")]
    public static float Range(float min, float max) => min + (max - min) * Float();

    /// <summary>A whole number from <paramref name="min"/> up to <paramref name="max"/>, <paramref name="max"/> left
    /// out; <paramref name="min"/> when there is none between.</summary>
    [GraphNode("Random whole number below", Words = "range dice index")]
    public static int Int(int min, int max)
    {
        if (max <= min) return min;
        var span = (ulong)((long)max - min);
        return (int)(min + (long)(((Next() >> HalfShift) * span) >> HalfShift));
    }

    /// <summary>True as often as <paramref name="probability"/> says: half the time for 0.5.</summary>
    [GraphNode("By chance", Words = "luck perhaps probability percent maybe", IsCommon = true)]
    public static bool Chance(float probability) => Float() < probability;

    private static ulong Next()
    {
        if (!_seeded) Seed((ulong)System.Diagnostics.Stopwatch.GetTimestamp() ^ (ulong)Environment.CurrentManagedThreadId << HalfShift);
        var mixed = _state += Step;
        mixed = (mixed ^ (mixed >> 30)) * FirstMix;
        mixed = (mixed ^ (mixed >> 27)) * SecondMix;
        return mixed ^ (mixed >> 31);
    }
}
