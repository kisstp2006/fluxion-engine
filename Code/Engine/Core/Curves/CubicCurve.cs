// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Core.Curves;

/// <summary>
/// The way between two keys along a cubic curve: from the first key toward a handle, and to the second from another. Both time and value go along the curve, so what is
/// there at a time takes two steps: how far <see cref="Along"/> the curve the time is, then the <see cref="Value(float, float, float, float, float)"/> there. The times of
/// the handles are held between the keys', so that time never runs back and there is one value for each.
/// </summary>
public static class CubicCurve
{
    /// <summary>Where a handle stands that does not bend the curve: a third of the straight way from its key.</summary>
    public const float StraightHandle = 1f / 3;

    /// <summary>How near the time asked for is good enough, of the time between the keys: far below what a float tells apart.</summary>
    private const double NearEnough = 1e-14;

    /// <summary>More steps than any curve takes: halving alone gets below what a double tells apart in as many.</summary>
    private const int MostSteps = 64;

    /// <summary>How far along the curve, from nought to one, a time is. All times are shares of the time between the keys, nought at the first and one at the second.</summary>
    /// <param name="time">The time asked for; before the first key it is the start and after the second the end.</param>
    /// <param name="firstHandle">The time of the handle that leaves the first key.</param>
    /// <param name="secondHandle">The time of the handle that comes to the second key.</param>
    public static float Along(float time, float firstHandle, float secondHandle)
    {
        if (!(time > 0)) return 0;
        if (time >= 1) return 1;
        // ((cube * along + square) * along + slope) * along is the time that far along the curve.
        double first = Math.Clamp(firstHandle, 0, 1), second = Math.Clamp(secondHandle, 0, 1);
        var slope = 3 * first;
        var square = 3 * (second - first) - slope;
        var cube = 1 - slope - square;
        double low = 0, high = 1, along = time;
        for (var step = 0; step < MostSteps; step++)
        {
            var past = ((cube * along + square) * along + slope) * along - time;
            if (Math.Abs(past) <= NearEnough) break;
            if (past > 0) high = along;
            else low = along;
            // Newton's step, by how fast time passes there; where that leads out of what is left, half of it.
            along -= past / ((3 * cube * along + 2 * square) * along + slope);
            if (!(along > low && along < high)) along = (low + high) / 2;
        }
        return (float)along;
    }

    /// <summary>The value so far along the curve: of the first key at nought, of the second at one, drawn toward each handle's between.</summary>
    public static float Value(float along, float first, float firstHandle, float secondHandle, float second) =>
        Value(along, new Vector4(first), new Vector4(firstHandle), new Vector4(secondHandle), new Vector4(second)).X;

    /// <summary>The same of up to four numbers at once.</summary>
    public static Vector4 Value(float along, Vector4 first, Vector4 firstHandle, Vector4 secondHandle, Vector4 second)
    {
        var left = 1 - along;
        return first * (left * left * left) + firstHandle * (3 * left * left * along) + secondHandle * (3 * left * along * along) + second * (along * along * along);
    }
}
