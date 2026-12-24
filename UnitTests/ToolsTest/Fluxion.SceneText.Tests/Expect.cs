// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText.Tests;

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

    public static void Equal<T>(T value, T wanted, string what) =>
        True(EqualityComparer<T>.Default.Equals(value, wanted), $"{what}: {value} and not {wanted}");

    public static void SameBytes(byte[] value, byte[] wanted, string what)
    {
        if (!value.AsSpan().SequenceEqual(wanted))
        {
            var place = value.AsSpan().CommonPrefixLength(wanted);
            throw new Exception($"check failed: {what}: other bytes from {place}:\n{Around(value, place)}\n--- and not\n{Around(wanted, place)}");
        }
        Interlocked.Increment(ref _count);
    }

    /// <summary>The text of a scene, with its line breaks as they are.</summary>
    public static void Text(SceneFile file, string wanted, string what) => SameBytes(file.ToBytes(), Encoding.UTF8.GetBytes(wanted), what);

    public static T Throws<T>(Action action, string what) where T : Exception
    {
        try
        {
            action();
        }
        catch (T expected)
        {
            Interlocked.Increment(ref _count);
            return expected;
        }
        throw new Exception($"check failed: {what}: no {typeof(T).Name}");
    }

    private static string Around(byte[] text, int place)
    {
        const int Before = 120, After = 200;
        return Encoding.UTF8.GetString(text.AsSpan(Math.Max(place - Before, 0)..Math.Min(place + After, text.Length)));
    }
}
