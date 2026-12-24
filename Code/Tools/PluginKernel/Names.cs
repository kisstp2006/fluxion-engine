// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.RegularExpressions;

namespace Fluxion.Plugins.Kernel;

/// <summary>The names of C# code as the cards write them.</summary>
internal static partial class Names
{
    /// <summary>A class as an attribute names it, <c>IGives`1[[Thing, Acme, Version=1.0.0.0, …]]</c>, the way .NET writes it
    /// when it runs, <c>IGives`1[Thing]</c>.</summary>
    public static string WithoutDlls(string name) => OpenedTwice().Replace(DllAndClose().Replace(name, ""), "");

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

    /// <summary>The DLL of a class between brackets, with the bracket that ends it.</summary>
    [GeneratedRegex(@", [^\[\],]+, Version=[^\[\],]+, Culture=[^\[\],]+, PublicKeyToken=[^\[\],]+\]")]
    private static partial Regex DllAndClose();

    /// <summary>The bracket that such a class begins with, after that of the list or a comma.</summary>
    [GeneratedRegex(@"(?<=[\[,])\[")]
    private static partial Regex OpenedTwice();
}
