// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker;

// make-samples <folder of the templates>: writes the pictures and sounds of the samples there again. The same code makes the
// same files, to the byte.
if (args is not [var templates] || !Directory.Exists(templates))
{
    Console.Error.WriteLine("make-samples <Code/Tools/ProjectTool/Templates>");
    return 1;
}
var cards = Path.Combine(templates, "cards", "Assets");
Write(Path.Combine(cards, "Cards.png"), CardPictures.Sheet());
Write(Path.Combine(templates, "cards", "template.png"), CardPictures.Preview());
foreach (var (name, sound) in CardSounds.All()) Write(Path.Combine(cards, name + ".wav"), sound.ToWav());
foreach (var (name, sound) in RoomSounds.All()) Write(Path.Combine(templates, "room", "Assets", "Sounds", name + ".wav"), sound.ToWav());
Write(Path.Combine(templates, "materials", "Assets", "Form.glb"), GalleryForm.Make());
return 0;

static void Write(string file, byte[] bytes)
{
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllBytes(file, bytes);
    Console.WriteLine($"{file}, {bytes.Length} bytes");
}
