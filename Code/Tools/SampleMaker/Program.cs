// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker;

// make-samples <folder of the templates>: writes the pictures and sounds of the samples there again. The same code makes the
// same files, to the byte.
if (args is not [var templates] || !Directory.Exists(templates))
{
    Console.Error.WriteLine("make-samples <Code/Tools/ProjectTool/Templates>");
    return 1;
}
var cards = Directory.CreateDirectory(Path.Combine(templates, "cards", "Assets")).FullName;
File.WriteAllBytes(Path.Combine(cards, "Cards.png"), CardPictures.Sheet());
File.WriteAllBytes(Path.Combine(templates, "cards", "template.png"), CardPictures.Preview());
foreach (var (name, sound) in CardSounds.All()) File.WriteAllBytes(Path.Combine(cards, name + ".wav"), Sound.Wave(sound));
Console.WriteLine($"Written to {cards}");
return 0;
