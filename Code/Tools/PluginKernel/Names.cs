// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Plugins.Kernel;

/// <summary>The names of C# code as the cards write them.</summary>
internal static class Names
{
    /// <summary><c>KeySet</c> as <c>keySet</c>.</summary>
    public static string StartSmall(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary><c>LinesPanel</c> as <c>lines-panel</c>.</summary>
    public static string WithDashes(string name)
    {
        var text = new StringBuilder();
        foreach (var letter in name)
        {
            if (char.IsUpper(letter) && text.Length > 0) text.Append('-');
            text.Append(char.ToLowerInvariant(letter));
        }
        return text.ToString();
    }
}
