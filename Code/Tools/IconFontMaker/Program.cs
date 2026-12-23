// SPDX-License-Identifier: MIT OR Apache-2.0
// make-icon-font FOLDER: makes an icon font of the drawings in a folder and, for the engine's own, its names in the code.
using System.Globalization;
using Fluxion.IconFontMaker;

string? Option(string name) => Array.IndexOf(args, name) is > 0 and var at && at + 1 < args.Length ? args[at + 1] : null;
float Amount(string name, float otherwise) => Option(name) is { } said ? float.Parse(said, CultureInfo.InvariantCulture) : otherwise;

if (args is not [var folder, ..] || !Directory.Exists(folder))
{
    Console.WriteLine($"""
        usage: make-icon-font FOLDER [--code FILE] [--margin UNITS] [--pen TIMES]
          FOLDER     where the drawings are: {IconSet.FontFile} and {IconSet.OrderFile} go beside them
          --code     the file for the icons' names in C#
          --margin   what is left out around each drawing, so that it is larger in the font
          --pen      how many times as wide the lines are drawn, for a font of small sizes
        """);
    return 2;
}
var icons = IconSet.Make(folder, Amount("--margin", 0), Amount("--pen", 1));
File.WriteAllText(Path.Combine(folder, IconSet.OrderFile), string.Concat(icons.Names.Select(name => name + "\n")));
File.WriteAllBytes(Path.Combine(folder, IconSet.FontFile), icons.Font);
if (Option("--code") is { } code) File.WriteAllText(code, icons.Code);
Console.WriteLine($"{icons.Names.Count} icons, {(icons.Font.Length + 1023) / 1024} KB");
return 0;
