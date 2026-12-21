// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Text;

/// <summary>A number a check compares with its limit, as <c>check(Limit.Below(trail, most), what)</c> says it, kept
/// until the check is made: a failure then says the number against its limit, and a pass within
/// <see cref="NearShare"/> of its limit is listed as near it. Only for a check's own condition, since what is compared
/// is said with the next check made.</summary>
static class Limit
{
    /// <summary>How close to its limit, as a share of the limit, a passing number is said to be near it.</summary>
    public const double NearShare = 0.05;

    private static readonly List<(double Value, string Relation, double Limit, bool Passed)> Pending = [];

    public static bool Below(double value, double limit) => Compared(value, "<", limit, value < limit);

    public static bool AtMost(double value, double limit) => Compared(value, "<=", limit, value <= limit);

    public static bool Above(double value, double limit) => Compared(value, ">", limit, value > limit);

    public static bool AtLeast(double value, double limit) => Compared(value, ">=", limit, value >= limit);

    /// <summary>Whether every channel of <paramref name="apart"/> is at most <paramref name="allowed"/>'s; said by the
    /// channel nearest its limit, or farthest past it.</summary>
    public static bool AtMost(Vector3 apart, Vector3 allowed)
    {
        var passed = apart.X <= allowed.X && apart.Y <= allowed.Y && apart.Z <= allowed.Z;
        var worst = 0;
        for (var channel = 1; channel < 3; channel++)
            if (apart[channel] * allowed[worst] > apart[worst] * allowed[channel]) worst = channel;
        return Compared(apart[worst], "<=", allowed[worst], passed);
    }

    /// <summary><paramref name="passed"/>, for something other than a check: what it compared is not said.</summary>
    public static bool NotChecked(bool passed)
    {
        lock (Pending) Pending.Clear();
        return passed;
    }

    /// <summary>What was compared since the last check, as " [283 against &lt; 191]", or nothing; and whether a
    /// comparison that passed was near its limit. Forgets it.</summary>
    public static string Take(out bool near)
    {
        near = false;
        lock (Pending)
        {
            if (Pending.Count == 0) return "";
            var said = new StringBuilder(" [");
            for (var index = 0; index < Pending.Count; index++)
            {
                var (value, relation, limit, passed) = Pending[index];
                near |= passed && limit != 0 && Math.Abs(limit - value) <= NearShare * Math.Abs(limit);
                if (index > 0) said.Append("; ");
                said.Append(CultureInfo.InvariantCulture, $"{value:G5} against {relation} {limit:G5}");
            }
            Pending.Clear();
            return said.Append(']').ToString();
        }
    }

    private static bool Compared(double value, string relation, double limit, bool passed)
    {
        lock (Pending) Pending.Add((value, relation, limit, passed));
        return passed;
    }
}
