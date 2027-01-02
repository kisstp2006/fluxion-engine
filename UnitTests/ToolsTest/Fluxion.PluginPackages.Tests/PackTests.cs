// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Compression;
using static Fluxion.PluginPackages.Tests.Trial;

namespace Fluxion.PluginPackages.Tests;

internal static class PackTests
{
    public static void DescribesItself()
    {
        var (folder, _, _) = Plugin();
        var about = new PluginPacker(folder).Describe();
        Check(about is { Id: "acme.dialogue", Author: "Acme", License: "MIT" }, "what its file says");
        Check(about is { Name: "Dialogue", Version: "1.2.0", Description: "People \"talk\".", OldestEngine: "1.0", LicenseFile: "LICENSE" }, $"and what its code and its files say: {about}");
        Check(about.Plugins is ["Dialogue"], "by what it is switched on");
        Check(PackageDescription.Of(about.ToJson()).ToJson().AsSpan().SequenceEqual(about.ToJson()), "written and read, it is the same");
        File.Delete(Path.Combine(folder, "package.json"));
        Check(new PluginPacker(folder).Describe() is { Id: "dialogue", Name: "Dialogue", Version: "1.2.0" }, "a plugin without the file is described too");
        Check(Refused(() => PackageDescription.Of("""{ "fluxion_package": 2 }"""u8), "a newer form").Contains("newer"), "a newer form is said to be one");
        Refused(() => PackageDescription.Of("no json"u8), "what is no description");
    }

    public static void RefusesWhatIsNotWhole()
    {
        var right = new PackageDescription { Id = "acme.dialogue", Name = "Dialogue", Version = "1.2.0-beta.1", OldestEngine = "1.0" };
        Check(!right.Faults().Any(), "nothing is wrong with a right one");
        PackageDescription[] wrong =
        [
            right with { Id = "" }, right with { Id = "Acme" }, right with { Id = "../up" }, right with { Id = ".acme" }, right with { Id = "a..b" }, right with { Name = " " }, right with { Version = "1" }, right with { Version = "1.x" },
            right with { Version = "1.2.0/../.." }, right with { OldestEngine = "new" }, right with { AcceptLicense = true },
        ];
        foreach (var about in wrong) Check(about.Faults().Count() == 1, $"one thing is wrong with {about}");
        var (folder, _, _) = Plugin();
        File.Delete(Path.Combine(folder, "LICENSE"));
        Write(folder, "package.json", """{ "fluxion_package": 1, "id": "acme.dialogue", "license_file": "LICENSE" }""");
        Check(Refused(() => new PluginPacker(folder).Pack(NewFolder("out"), PackedCode.Source), "a license that is not there").Contains("LICENSE"), "the missing file is named");
    }

    public static void GoesIntoOneOfNuGets()
    {
        var folder = Plugin().Folder;
        Write(folder, "package.json", """{ "fluxion_package": 1, "id": "acme.dialogue", "author": "Acme & Sons", "license": "MIT", "web": "https://acme.example/dialogue", "example": false }""");
        var package = Packed(folder);
        using (var opened = PluginPackage.Open(package)) Check(!opened.Files.Any(file => file.Part == PackagePart.Example), "an example that the description leaves out stays here");
        var made = NuGetPackage.Make(package);
        using (var zip = System.IO.Compression.ZipFile.OpenRead(made))
        {
            string[] names = [.. zip.Entries.Select(entry => entry.FullName)];
            Check(names.Contains("acme.dialogue.nuspec") && names.Contains("[Content_Types].xml") && names.Contains("LICENSE") && names.Contains("fluxion/acme.dialogue-1.2.0.fxpackage"), "what nuget.org reads and the plugin: " + string.Join(", ", names));
            using var manifest = new StreamReader(zip.GetEntry("acme.dialogue.nuspec")!.Open());
            var said = manifest.ReadToEnd();
            Check(said.Contains("<authors>Acme &amp; Sons</authors>") && said.Contains("<license type=\"expression\">MIT</license>") && said.Contains("<tags>fluxion-plugin</tags>"), "what it says of itself: " + said);
        }
        var taken = NuGetPackage.TakeOut(made, NewFolder("taken out"));
        Check(File.ReadAllBytes(taken).AsSpan().SequenceEqual(File.ReadAllBytes(package)), "the plugin's package comes out as it went in");
        Refused(() => NuGetPackage.TakeOut(package, NewFolder("nothing")), "a package that is none of NuGet's");
    }

    public static void TellsWhatIsNotForOthers()
    {
        var folder = Plugin().Folder;
        Check(new PluginPacker(folder).Secrets() is [], "a plugin that has nothing of this computer");
        Write(folder, "Engine/Places.cs", $"const string Mine = @\"{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures")}\";");
        Write(folder, "Assets/service.key", "a key");
        Check(new PluginPacker(folder).Secrets() is ["Assets/service.key", "Engine/Places.cs"], "a path of this computer and a key are told: " + string.Join(", ", new PluginPacker(folder).Secrets()));
    }

    public static void IsPackedAndOpened()
    {
        var (folder, model, _) = Plugin();
        var made = new PluginPacker(folder).Pack(NewFolder("out"), PackedCode.Source, file => file.Path == "Example/talk.json");
        Check(Path.GetFileName(made) == "acme.dialogue-1.2.0.fxpackage", "the file is called as the plugin and its version: " + made);
        using var package = PluginPackage.Open(made);
        string[] files = [.. package.Files.Select(file => file.Path)];
        Check(files.Order(StringComparer.Ordinal).SequenceEqual(((string[])["LICENSE", "package.json", "Engine/DialoguePlugin.cs", "Editor/Dialogue.Editor.csproj", "Editor/DialogueEditor.cs", "Assets/door.glb"]).Order(StringComparer.Ordinal)),
            "all but what was left out and what a build made: " + string.Join(", ", files));
        Check(package.Files.Single(file => file.Part == PackagePart.Assets) is { Id: { } id, Beside.Count: 2, IsCode: false } && id == model, "an asset has its id and its import with it");
        Check(package.About is { Name: "Dialogue", Plugins: ["Dialogue"] }, "the description in it is whole");
        Check(package.Files.Where(file => file.IsCode).All(file => file.Part is PackagePart.Engine or PackagePart.Editor), "what runs is told apart");
        Check(PluginPackage.Open(folder).Files.Count == 7, "a folder is opened as a package is");
    }

    public static void RefusesPaths()
    {
        foreach (var path in (string[])["../out.txt", "Assets/../../out.txt", "/out.txt", "C:/out.txt", "Assets\\..\\out.txt", "Assets/con.png", "Assets/a.", "Assets/ b", "Assets/a:b", "a//b", new string('a', 300)])
            Check(Refused(() => PluginPackage.Open(Zip(path)), path).Contains("Nothing was installed") || path.Length > 200, "it is said that nothing was done");
        Refused(() => PluginPackage.Open(Zip("Assets/A.png", "Assets/a.png")), "two that are one file");
        Refused(() => PluginPackage.Open(Path.Combine(NewFolder("empty"), "none.fxpackage")), "a file that is not there");
        var none = Path.Combine(NewFolder("no zip"), "a.fxpackage");
        File.WriteAllText(none, "no zip");
        Refused(() => PluginPackage.Open(none), "what is no zip");
        using (PluginPackage.Open(Zip("Assets/Ünnep/ajtó 2.png"))) Check(true, "letters of every language may be in a name");
    }

    private static string Zip(params string[] paths)
    {
        var file = Path.Combine(NewFolder("zip"), "a.fxpackage");
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var path in paths.Append("package.json"))
            using (var writer = new StreamWriter(zip.CreateEntry(path).Open())) writer.Write("""{ "fluxion_package": 1, "id": "a", "name": "A", "version": "1.0" }""");
        return file;
    }
}
