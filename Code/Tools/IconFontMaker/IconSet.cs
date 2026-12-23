// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.IconFontMaker;

/// <summary>A program's icons: each drawing under a folder a character of one font, and a constant in the code.</summary>
internal sealed record IconSet(IReadOnlyList<string> Names, byte[] Font, string Code)
{
    /// <summary>The names in the order of their characters. A new drawing's goes to its end, so that an icon keeps its
    /// character for as long as there is one.</summary>
    internal const string OrderFile = "Icons.txt";
    internal const string FontFile = "Icons.ttf", CodeFile = "Code/Engine/Core/Graphics/Icons.Names.cs";
    /// <summary>The first icon's character: from here to U+F5FF is private, and no font the engine draws with has any of it.</summary>
    internal const char First = '\uF000';
    private const char Last = '\uF5FF';

    internal static IconSet Make(string folder, float margin = 0, float pen = 1)
    {
        var drawings = Directory.EnumerateFiles(folder, "*.svg", SearchOption.AllDirectories).ToDictionary(path => Path.GetFileNameWithoutExtension(path));
        var order = Path.Combine(folder, OrderFile);
        var known = File.Exists(order) ? File.ReadAllLines(order) : [];
        if (known.FirstOrDefault(name => !drawings.ContainsKey(name)) is { } gone) throw new FormatException($"{gone} is in {OrderFile} and has no drawing");
        string[] names = [.. known, .. drawings.Keys.Except(known).Order(StringComparer.Ordinal)];
        if (names.Length > Last - First + 1) throw new FormatException($"{names.Length} icons are more than there are characters for");
        var font = TrueTypeWriter.Write([.. names.Select(name => (SvgDrawing.Read(File.ReadAllText(drawings[name]), out var side, margin, pen), side))], First);
        return new(names, font, CodeOf(names));
    }

    private static string CodeOf(string[] names)
    {
        var code = new StringBuilder("""
            // SPDX-License-Identifier: MIT OR Apache-2.0
            // Written by Code/Tools/IconFontMaker from the drawings in Data/Base/Icons.
            namespace Fluxion.Core.Graphics;

            public static partial class Icons
            {

            """.ReplaceLineEndings("\n"));
        for (var index = 0; index < names.Length; index++) code.Append($"    public const string {Constant(names[index])} = \"\\u{First + index:X4}\";\n");
        return code.Append("}\n").ToString();
    }

    private static string Constant(string name) => string.Concat(name.Split('_', '-').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
}
