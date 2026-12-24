// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Assets.Tests;

/// <summary>The checks of these tests: the first that fails ends them.</summary>
static class Expect
{
    private static int _count;

    public static int Count => _count;

    public static void True(bool condition, string what)
    {
        if (!condition) throw new Exception("check failed: " + what);
        Interlocked.Increment(ref _count);
    }

    public static void Equal<T>(T value, T wanted, string what) => True(EqualityComparer<T>.Default.Equals(value, wanted), $"{what}: {value} and not {wanted}");

    public static void Same<T>(IEnumerable<T> values, IEnumerable<T> wanted, string what)
    {
        var (all, others) = (values.ToList(), wanted.ToList());
        True(all.SequenceEqual(others), $"{what}:\n   {string.Join("\n   ", all)}\n--- and not\n   {string.Join("\n   ", others)}");
    }

    public static void Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); }
        catch (T)
        {
            Interlocked.Increment(ref _count);
            return;
        }
        throw new Exception($"check failed: {what}: no {typeof(T).Name}");
    }
}
