// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.AreaLobeFitter;

/// <summary>Nelder and Mead's downhill simplex: a few numbers moved until what they cost stops falling.</summary>
internal static class Simplex
{
    private const double Reflection = -1, Expansion = -2, OutsideContraction = -0.5, InsideContraction = 0.5, Shrink = 0.5;
    private const double SmallestStep = 0.1;

    public static double[] Minimised(Func<double[], double> cost, double[] start, double step, int iterations)
    {
        var count = start.Length;
        var corners = new double[count + 1][];
        var costs = new double[count + 1];
        for (var corner = 0; corner <= count; corner++)
        {
            corners[corner] = (double[])start.Clone();
            if (corner > 0) corners[corner][corner - 1] += step * Math.Max(Math.Abs(start[corner - 1]), SmallestStep);
            costs[corner] = cost(corners[corner]);
        }
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            Array.Sort(costs, corners);
            var middle = new double[count];
            for (var corner = 0; corner < count; corner++)
                for (var number = 0; number < count; number++) middle[number] += corners[corner][number] / count;
            var worst = corners[count];
            double[] Along(double reach) => [.. middle.Select((value, number) => value + reach * (worst[number] - value))];
            var reflected = Along(Reflection);
            var reflectedCost = cost(reflected);
            if (reflectedCost < costs[0])
            {
                var expanded = Along(Expansion);
                var expandedCost = cost(expanded);
                (corners[count], costs[count]) = expandedCost < reflectedCost ? (expanded, expandedCost) : (reflected, reflectedCost);
            }
            else if (reflectedCost < costs[count - 1])
            {
                (corners[count], costs[count]) = (reflected, reflectedCost);
            }
            else
            {
                var contracted = Along(reflectedCost < costs[count] ? OutsideContraction : InsideContraction);
                var contractedCost = cost(contracted);
                if (contractedCost < Math.Min(reflectedCost, costs[count]))
                {
                    (corners[count], costs[count]) = (contracted, contractedCost);
                }
                else
                {
                    var best = corners[0];
                    for (var corner = 1; corner <= count; corner++)
                    {
                        corners[corner] = [.. corners[corner].Select((value, number) => best[number] + Shrink * (value - best[number]))];
                        costs[corner] = cost(corners[corner]);
                    }
                }
            }
        }
        Array.Sort(costs, corners);
        return corners[0];
    }
}
