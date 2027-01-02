// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Project;

/// <summary>The order of versions as <c>1.0.0-alpha.2</c>, which NuGet has too: number by number, and what stands behind a dash comes before the version without it.
/// <code>
/// VersionNumber.Compare("1.0.0-alpha.2", "1.0.0") &lt; 0
/// </code></summary>
public static class VersionNumber
{
    /// <summary>Below nought where <paramref name="one"/> is the earlier, above it where it is the later. Numbers that are missing at the end are noughts.</summary>
    public static int Compare(string one, string other)
    {
        var ((numbers, mark), (otherNumbers, otherMark)) = (Parted(one), Parted(other));
        if (ComparePart(numbers, otherNumbers, "0") is var byNumber and not 0) return byNumber;
        if (mark.Length == 0 || otherMark.Length == 0) return otherMark.Length.CompareTo(mark.Length);
        // Of two that begin alike the longer one is the later: "alpha.1" is behind "alpha".
        return ComparePart(mark, otherMark, missing: "");
    }

    /// <summary>A version in its numbers and its mark; what stands behind a plus says only how it was built.</summary>
    private static (string Numbers, string Mark) Parted(string version)
    {
        var built = version.IndexOf('+');
        if (built >= 0) version = version[..built];
        var dash = version.IndexOf('-');
        return dash < 0 ? (version, "") : (version[..dash], version[(dash + 1)..]);
    }

    private static int ComparePart(string one, string other, string missing)
    {
        var (parts, others) = (one.Split('.'), other.Split('.'));
        for (var at = 0; at < Math.Max(parts.Length, others.Length); at++)
        {
            var (part, its) = (at < parts.Length ? parts[at] : missing, at < others.Length ? others[at] : missing);
            var (isNumber, isItsNumber) = (int.TryParse(part, out var number), int.TryParse(its, out var itsNumber));
            var order = isNumber && isItsNumber ? number.CompareTo(itsNumber)
                // Nothing comes before a number, and that before a word.
                : isNumber != isItsNumber && part.Length > 0 && its.Length > 0 ? (isNumber ? -1 : 1)
                : string.Compare(part, its, StringComparison.OrdinalIgnoreCase);
            if (order != 0) return order;
        }
        return 0;
    }
}
