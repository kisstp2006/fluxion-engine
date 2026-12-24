// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.Assets.Tests;

/// <summary>Moves and copies with what lies beside a file: all of it or nothing.</summary>
static class FileTests
{
    public static void Run()
    {
        Moves();
        Copies();
        Refused();
        Spelled();
    }

    private static string[] All(TestProject project) =>
        [.. Directory.EnumerateFileSystemEntries(project.Root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(project.Root, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    private static void Moves()
    {
        using var project = new TestProject();
        var (hero, door) = (project.Add("art/hero.png", "1"), project.Add("art/doors/door.glb", "2"));
        project.Write("art/hero.png.import", "{}");
        var assets = new AssetDatabase(project.Root);
        AssetFiles.Move(assets, "res://art/hero.png", "people/kings/knight.png");
        Expect.Equal(assets.PathOf(hero), "res://people/kings/knight.png", "it is found at its new place");
        Expect.True(!assets.TryFindId("art/hero.png", out _), "and not at the old one");
        Expect.True(project.Has("people/kings/knight.png.import") && project.Has("people/kings/knight.png.uid"), "with what lay beside it");
        AssetFiles.Move(assets, "art", "Art");
        Expect.Equal(assets.PathOf(door), "res://Art/doors/door.glb", "a folder spelled otherwise");
        AssetFiles.Move(assets, "Art/doors/door.glb", "Art/doors/Door.glb");
        Expect.True(Directory.GetFiles(project.Whole("Art/doors")).Any(file => file.EndsWith("Door.glb", StringComparison.Ordinal)), "a file spelled otherwise");
        AssetFiles.Move(assets, "Art", "people/art");
        Expect.Equal(assets.PathOf(door), "res://people/art/doors/Door.glb", "a folder into another");
        Expect.Same(assets.List(), new AssetDatabase(project.Root).List(), "a database made anew says the same");
        AssetFiles.Move(assets, "people/art", ".old/art");
        Expect.True(assets.PathOf(door) is null && assets.Count == 1, "into a folder nothing is looked for in");
    }

    private static void Copies()
    {
        using var project = new TestProject();
        var hero = project.Add("art/hero.png", "1");
        project.Write("art/hero.png.import", "{ \"a\": 1 }");
        project.Add("art/people/king.json", hero.ToString());
        project.Write("art/note.txt", "x");
        var assets = new AssetDatabase(project.Root);
        AssetFiles.Copy(assets, "art/hero.png", "art/hero 2.png");
        Expect.True(assets.TryFindId("art/hero 2.png", out var copy) && copy != hero && assets.PathOf(hero) == "res://art/hero.png", "a copy has an id of its own");
        Expect.Equal(project.Text("art/hero 2.png.import"), "{ \"a\": 1 }", "and the same import settings");
        AssetFiles.Copy(assets, "art/note.txt", "note.txt");
        Expect.True(!project.Has("note.txt.uid"), "one without an id gets none");
        AssetFiles.Copy(assets, "art", "more/art");
        Expect.True(assets.TryFindId("more/art/people/king.json", out _) && assets.Count == 6, "a folder with all in it");
        Expect.Same(assets.List(), new AssetDatabase(project.Root).List(), "a database made anew says the same");
        Expect.Equal(project.Text("more/art/people/king.json"), hero.ToString(), "what it names stays named");
    }

    private static void Refused()
    {
        using var project = new TestProject();
        project.Add("a.png", "1");
        project.Add("b.png", "2");
        project.Write("c.png.uid", "left over");
        project.Add("folder/inner/d.png", "3");
        project.Write("e.png", "4");
        project.Write("held.png", "5");
        project.Write("held.png.import", "{}");
        project.Write("folder/held.png", "5");
        var assets = new AssetDatabase(project.Root);
        var before = All(project);
        foreach (var act in (Action<AssetDatabase, string, string>[])[AssetFiles.Move, AssetFiles.Copy])
        {
            Expect.Throws<IOException>(() => act(assets, "a.png", "b.png"), "over another file");
            Expect.Throws<IOException>(() => act(assets, "e.png", "c.png"), "over what is left beside one that is gone");
            Expect.Throws<IOException>(() => act(assets, "a.png", "folder"), "over a folder");
            Expect.Throws<IOException>(() => act(assets, "folder", "folder/inner/folder"), "into itself");
            Expect.Throws<FileNotFoundException>(() => act(assets, "no.png", "x.png"), "one that is not there");
            Expect.Throws<ArgumentException>(() => act(assets, "a.png", "../a.png"), "out of the project");
            Expect.Throws<ArgumentException>(() => act(assets, "", "x"), "the project itself");
            foreach (var name in (string[])["x.png ", "x.", "two:2.png", "a?.png", "new folder /x.png", "new./x.png"])
                Expect.Throws<ArgumentException>(() => act(assets, "a.png", name), $"a name Windows would change, \"{name}\"");
            using (File.Open(project.Whole("held.png.import"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Expect.Throws<IOException>(() => act(assets, "held.png", "new/deep/held.png"), "one with a held file beside it");
            using (File.Open(project.Whole("folder/held.png"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Expect.Throws<IOException>(() => act(assets, "folder", "new/folder"), "a folder with a held file in it");
            Expect.Same(All(project), before, "after which all is as it was");
        }
        Expect.Throws<IOException>(() => AssetFiles.Copy(assets, "a.png", "a.png"), "a copy over itself");
    }

    /// <summary>A folder that is there is spelled as the disk has it, whatever was typed.</summary>
    private static void Spelled()
    {
        using var project = new TestProject();
        var hero = project.Add("hero.png", "1");
        project.Add("People/king.png", "2");
        project.Write("m.json", "{ \"a\": \"res://hero.png\" }");
        var assets = new AssetDatabase(project.Root);
        Expect.Equal(assets.Count, 2, "what is there");
        var changes = NameChanges.Of(project.Followed(), [new("hero.png", "people/hero.png")]);
        AssetFiles.Move(assets, "hero.png", "people/hero.png");
        Expect.Equal(assets.PathOf(hero), "res://People/hero.png", "where it is");
        Expect.Equal(System.Text.Encoding.UTF8.GetString(changes.Texts().Single().Now), "{ \"a\": \"res://People/hero.png\" }", "and what is written of it");
        AssetFiles.Copy(assets, "PEOPLE/hero.png", "PEOPLE/New/hero.png");
        Expect.Same(assets.List(), new AssetDatabase(project.Root).List(), "a database made anew says the same");
        AssetFiles.Move(assets, "People", "people");
        Expect.Equal(assets.PathOf(hero), "res://people/hero.png", "the folder itself may be spelled otherwise");
    }
}
