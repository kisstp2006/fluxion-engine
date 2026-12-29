// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Curves;

internal static partial class Program
{
    /// <summary>The way between two keys along a cubic curve, against the plain sum of its four points and a search by halving alone.</summary>
    private static void CubicCurves()
    {
        StraightHandlesAreAStraightWay();
        ATimeIsFoundToTheLastDigit();
        TimeNeverRunsBack();
        CurvesPassTheirEnds();
        AWayAlongACurveLeavesNoGarbage();
    }

    private static void StraightHandlesAreAStraightWay()
    {
        for (var step = 0; step <= 100; step++)
        {
            var time = step / 100f;
            var along = CubicCurve.Along(time, CubicCurve.StraightHandle, 1 - CubicCurve.StraightHandle);
            Check(MathF.Abs(along - time) < 1e-6f, $"{time} of a straight way is as far along: {along}");
            var value = CubicCurve.Value(along, 2, 2 + 8 * CubicCurve.StraightHandle, 10 - 8 * CubicCurve.StraightHandle, 10);
            Check(MathF.Abs(value - (2 + 8 * time)) < 5e-6f, $"and gives {2 + 8 * time}: {value}");
        }
    }

    private static readonly (float First, float Second)[] CurveHandles =
        [(0, 0), (0, 1), (1, 0), (1, 1), (0.5f, 0.5f), (1f / 3, 2f / 3), (0.42f, 0.58f), (0.9f, 0.1f), (0, 0.001f), (0.999f, 1), (1e-20f, 1 - 1e-7f), (0.7f, 0.2f)];

    /// <summary>The hard ones among them: time that stands still at a key or in the middle, where a step by how fast it passes leads nowhere.</summary>
    private static void ATimeIsFoundToTheLastDigit()
    {
        foreach (var (first, second) in CurveHandles)
            foreach (var time in (float[])[1e-30f, 1e-12f, 1e-6f, 0.001f, 0.1f, 0.25f, 0.5f - 1e-7f, 0.5f, 0.5f + 1e-7f, 0.75f, 0.9f, 0.999f, 1 - 6e-8f])
            {
                double low = 0, high = 1;
                for (var halving = 0; halving < 200; halving++)
                {
                    var middle = (low + high) / 2;
                    if (TimeAlong(middle, first, second) < time) low = middle;
                    else high = middle;
                }
                double along = CubicCurve.Along(time, first, second);
                // Where time all but stands still many places have it: then what counts is that the time there is right.
                var isRight = Math.Abs(along - high) < 2e-7 || Math.Abs(TimeAlong(along, first, second) - time) < 1e-7;
                Check(isRight, $"time {time} between handles at {first} and {second} is {high} along, not {along}");
            }
    }

    private static double TimeAlong(double along, double first, double second)
    {
        var left = 1 - along;
        return 3 * left * left * along * first + 3 * left * along * along * second + along * along * along;
    }

    private static void TimeNeverRunsBack()
    {
        foreach (var (first, second) in (ReadOnlySpan<(float, float)>)[.. CurveHandles, (-3, 4), (5, -5), (2, 2), (-1, -1), (float.PositiveInfinity, float.NegativeInfinity)])
        {
            float before = 0, most = 0;
            for (var step = 1; step <= 1000; step++)
            {
                var along = CubicCurve.Along(step / 1000f, first, second);
                Check(along >= before && along <= 1, $"handles at {first} and {second}: {along} comes after {before}");
                most = MathF.Max(most, along - before);
                before = along;
            }
            Check(before == 1, "and ends at the end");
        }
    }

    private static void CurvesPassTheirEnds()
    {
        Check(CubicCurve.Along(-1, 0.2f, 0.8f) == 0 && CubicCurve.Along(0, 0, 1) == 0 && CubicCurve.Along(1, 0, 1) == 1 && CubicCurve.Along(7, 0.2f, 0.8f) == 1 && CubicCurve.Along(float.NaN, 0.2f, 0.8f) == 0, "a time before and after");
        Vector4 first = new(0.1f, 7, -3, 1e6f), second = new(0.3f, -7, 5, 1), high = new(100);
        Check(CubicCurve.Value(0, first, high, -high, second) == first && CubicCurve.Value(1, first, high, -high, second) == second, "at a key it is the key's value to the last bit");
        Check(CubicCurve.Value(0.5f, 0, 0, 1, 1) == 0.5f && CubicCurve.Value(0.5f, 0, 1, 1, 0) == 0.75f, "between, toward its handles");
    }

    private static void AWayAlongACurveLeavesNoGarbage()
    {
        var sum = 0f;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 1000; step++) sum += CubicCurve.Value(CubicCurve.Along(step / 1000f, 0.9f, 0.1f), 0, 2, -1, 1);
        Check(GC.GetAllocatedBytesForCurrentThread() == before && sum > 0, "no garbage");
    }
}
