// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker;
using Fluxion.SampleMaker.ThirdPerson;

// make-samples <folder of the templates> [a template]: writes the pictures, sounds and models of the samples there again, or of that one
// alone. The same code makes the same files, to the byte.
Dictionary<string, Func<IEnumerable<(string File, byte[] Bytes)>>> samples = new()
{
    ["2d-graphs"] = () => [("template.png", GraphPicture.Preview())],
    ["cards"] = () =>
    [
        ("Assets/Cards.png", CardPictures.Sheet()), ("template.png", CardPictures.Preview()),
        .. CardSounds.All().Select(each => ($"Assets/{each.Name}.wav", each.Sound.ToWav())),
    ],
    ["immediate-tour"] = () => [("template.png", ImmediateTourPictures.Preview())],
    ["light"] = Fluxion.SampleMaker.Booths.BoothFiles.All,
    ["physics"] = Fluxion.SampleMaker.Playground.PlaygroundFiles.All,
    ["platformer"] = Fluxion.SampleMaker.Platformer.PlatformerFiles.All,
    ["plugin"] = () => [("template.png", PluginPicture.Preview())],
    ["room"] = () => RoomSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
    ["materials"] = () => [("Assets/Form.glb", GalleryForm.Make())],
    ["shaders"] = Fluxion.SampleMaker.Showcase.ShowcaseFiles.All,
    ["third-person"] = () =>
    [
        ("Assets/Paths.png", IslandPictures.PathsFromAbove()), ("Assets/Light.png", IslandPictures.Light()), ("Assets/Halo.png", IslandPictures.Halo()), ("template.png", IslandPictures.Preview()),
        .. IslandForms.All().Concat(HeroForms.All()).Select(each => ($"Assets/Forms/{each.Name}.glb", each.Form.ToGlb(each.Name))),
        .. IslandSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
    ],
    ["timeline"] = () => RoomSounds.All().Where(each => each.Name == "DoorMoves").Select(each => ($"Assets/{each.Name}.wav", each.Sound.ToWav())),
    ["top-down"] = Fluxion.SampleMaker.TopDown.TopDownFiles.All,
    ["ui-tour"] = InterfaceTourPictures.All,
    ["vr"] = () => [("Assets/Floor.png", VrPictures.Floor()), ("template.png", VrPictures.Preview())],
};
if (args is not [var templates, .. var named] || !Directory.Exists(templates) || named.Except(samples.Keys).Any())
{
    Console.Error.WriteLine($"make-samples <Code/Tools/ProjectTool/Templates> [{string.Join('|', samples.Keys)}]");
    return 1;
}
foreach (var (sample, files) in samples.Where(each => named.Length == 0 || named.Contains(each.Key)))
    foreach (var (name, bytes) in files())
    {
        var file = Path.Combine(templates, sample, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
        Console.WriteLine($"{file}, {bytes.Length} bytes");
    }
return 0;
