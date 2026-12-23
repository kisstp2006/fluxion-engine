// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Plugins.Kernel;

/// <summary>A version of a plugin, or of what plugins are written against. A new first number may break what was built on
/// the one before; the others only add and mend. While the first is still 0, the second counts as the first.</summary>
public readonly record struct PluginVersion(int Major, int Minor, int Patch) : IComparable<PluginVersion>
{
    private const int MostNumbers = 3;

    /// <summary>One to three numbers with dots between them; those left out are 0.</summary>
    public static PluginVersion Parse(string text)
    {
        var numbers = new int[MostNumbers];
        var parts = text.Split('.');
        var right = parts.Length <= MostNumbers;
        for (var index = 0; right && index < parts.Length; index++)
            right = int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]);
        return right ? new(numbers[0], numbers[1], numbers[2]) : throw new FormatException($"\"{text}\" is not a version such as 1.2 or 1.2.3");
    }

    /// <summary>Whether this one does for somebody who was written against <paramref name="wanted"/>.</summary>
    public bool Serves(PluginVersion wanted) =>
        Major == wanted.Major && (Major != 0 || Minor == wanted.Minor) && CompareTo(wanted) >= 0;

    public int CompareTo(PluginVersion other) => (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
}
