// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;

namespace Fluxion.PluginPackages;

/// <summary>What may be the path of a file in a package. A package comes from anywhere, and is to write nothing outside of its own folder.</summary>
internal static class PackagePath
{
    private const int Longest = 180;
    private static readonly SearchValues<char> NotInNames = SearchValues.Create([.. Path.GetInvalidFileNameChars(), '\\']);
    /// <summary>Names that Windows keeps for devices, with any ending.</summary>
    private static readonly HashSet<string> Devices = new(
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. "0123456789¹²³".SelectMany(number => (string[])["COM" + number, "LPT" + number])], StringComparer.OrdinalIgnoreCase);

    /// <summary>The path as it is, with <c>/</c> between its names, or an exception that says what is wrong with it.</summary>
    public static string Checked(string path)
    {
        if (path.Length > Longest) throw new PackageException($"The package has a file whose path is longer than {Longest} signs: {path[..Longest]}…");
        foreach (var name in path.Split('/'))
            if (name is "" or "." or ".." || name.AsSpan().ContainsAny(NotInNames) || name.EndsWith('.') || name.EndsWith(' ') || name.StartsWith(' ') || Devices.Contains(name.Split('.')[0].TrimEnd()))
                throw new PackageException($"The package has a file that may not be written: \"{path}\". Nothing was installed.");
        return path;
    }
}
