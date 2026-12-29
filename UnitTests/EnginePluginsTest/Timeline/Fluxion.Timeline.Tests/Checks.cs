// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Timelines.Tests;

/// <summary>What every group of tests here checks with.</summary>
internal static class Checks
{
    public static int Count { get; private set; }

    public static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("check failed: " + what);
        Count++;
    }

    public static void Near(float value, float expected, string what, float tolerance = 0.0005f) =>
        Check(MathF.Abs(value - expected) <= tolerance, $"{what}: {value} is not {expected}");

    public static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
}
