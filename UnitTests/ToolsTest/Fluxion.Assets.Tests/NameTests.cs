// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Generators;

namespace Fluxion.Assets.Tests;

/// <summary>What assets are called in code, and what a move changes there.</summary>
static class NameTests
{
    public static void Run()
    {
        Rule();
        Neighbours();
        Folders();
        Lines();
        Swapped();
        Beside();
    }

    private static void Rule()
    {
        var names = GameAssetNames.Of(["art/hero.png", "art/hero.json", "art/hero_idle-2.png", "art/3d.txt", "art/art.png", "art.png", "door/door/a.glb", "a-b/one.png", "a_b/two.png", "x/a.b.png", "x/a_b.png", "x/ab.png", "x/a/1.png", "é/ő.png"]);
        Expect.Same(names.OrderBy(name => name.Key, StringComparer.Ordinal).Select(name => $"{name.Key} {name.Value}"),
        [
            "a-b/one.png AB.One", "a_b/two.png AB.Two", "art.png ArtPng", "art/3d.txt Art._3d", "art/art.png Art.ArtPng", "art/hero.json Art.HeroJson", "art/hero.png Art.HeroPng",
            "art/hero_idle-2.png Art.HeroIdle2", "door/door/a.glb Door.DoorFolder.A", "x/a.b.png X.ABPng", "x/a/1.png X.A._1", "x/ab.png X.Ab", "é/ő.png É.Ő",
        ], "names in code");
    }

    private static void Neighbours()
    {
        using var project = new TestProject();
        project.Add("art/hero.png", "1");
        project.Add("art/hero.json", "2");
        project.Write("Game/A.cs", "var a = GameAssets.Art.HeroPng; // GameAssets.Art.HeroPngs\nvar b = GameAssets.Art.HeroJson.ToString();\n");
        var index = project.Followed();
        var changes = NameChanges.Of(index, [new("art/hero.json", "data/hero.json")]);
        Expect.Same(changes.CodeNames, [new("art/hero.json", "Art.HeroJson", "Data.Hero"), new ChangedCodeName("art/hero.png", "Art.HeroPng", "Art.Hero")], "a neighbour is called otherwise too");
        Expect.Same(changes.Lines, [new("Game/A.cs", 1, "var a = GameAssets.Art.HeroPng; // GameAssets.Art.HeroPngs", "var a = GameAssets.Art.Hero; // GameAssets.Art.HeroPngs"),
            new NamingLine("Game/A.cs", 2, "var b = GameAssets.Art.HeroJson.ToString();", "var b = GameAssets.Data.Hero.ToString();")], "the lines");
        Expect.Equal(NameChanges.Of(index, [new("art/hero.json", "art/hero.txt")]).Lines.Count, 1, "a new kind in its name");
        Expect.Equal(NameChanges.Of(index, [new("art/hero.json", "art/hero.JSON")]).Lines.Count, 1, "another spelling");
        Expect.Equal(NameChanges.Of(index, []).Lines.Count, 0, "no move");
    }

    private static void Folders()
    {
        using var project = new TestProject();
        project.Add("art/hero.png", "1");
        project.Add("art/people/old.png", "1");
        project.Add("sound/a.ogg", "1");
        project.Write("Game/A.cs", "using static Meadow.GameAssets.Art;\nusing P = Meadow.GameAssets.Art.People;\nusing S = Meadow.GameAssets.Sound;\n");
        project.Write("scene.json", "{ \"a\": \"res://art/hero.png\", \"b\": \"res://sound/a.ogg#x\", \"c\": \"res://art\" }");
        var index = project.Followed();
        var changes = NameChanges.Of(index, [new("art", "nice pictures")]);
        Expect.Same(changes.Texts().Select(text => System.Text.Encoding.UTF8.GetString(text.Now)),
        [
            "using static Meadow.GameAssets.NicePictures;\nusing P = Meadow.GameAssets.NicePictures.People;\nusing S = Meadow.GameAssets.Sound;\n",
            "{ \"a\": \"res://nice pictures/hero.png\", \"b\": \"res://sound/a.ogg#x\", \"c\": \"res://nice pictures\" }",
        ], "a folder with another name");
        changes = NameChanges.Of(index, [new("art/hero.png", "hero.png")]);
        Expect.True(changes.Lines.Count(line => !line.CanChange) == 1 && changes.Texts().Count == 1, "where nobody can say what to write, a person is shown the line");
    }

    private static void Lines()
    {
        using var project = new TestProject();
        project.Add("art/hero.png", "1");
        var code = "\uFEFF// é GameAssets.Art.Hero GameAssets.Art.Hero\r\nvar a = GameAssets\r\n    .Art\r\n    .Hero\r\n    .ToString();\r\n// GameAssets.Art.Hero";
        project.Write("Game/A.cs", code);
        var index = project.Followed();
        var changes = NameChanges.Of(index, [new("art/hero.png", "art/knight.png")]);
        Expect.Same(changes.Lines.Select(line => line.Line), [1, 3, 6], "each line once");
        var texts = changes.Texts(line => line.Line != 1);
        Expect.Equal(System.Text.Encoding.UTF8.GetString(texts.Single().Now), "\uFEFF// é GameAssets.Art.Hero GameAssets.Art.Hero\r\nvar a = GameAssets\r\n    .Art.Knight\r\n    .ToString();\r\n// GameAssets.Art.Knight",
            "a line taken out stays, and so does every other byte");
        Expect.True(texts[0].Before.AsSpan().SequenceEqual(File.ReadAllBytes(project.Whole("Game/A.cs"))), "with the text as it was, for undo");
        Expect.Equal(changes.Texts(_ => false).Count, 0, "all taken out");
        using (File.Open(project.Whole("Game/A.cs"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Expect.Same(NameChanges.Of(index, [new("art/hero.png", "art/knight.png")]).NotRead, ["Game/A.cs"], "a file that cannot be read is told");
    }

    private static void Swapped()
    {
        using var project = new TestProject();
        project.Add("a.png", "1");
        project.Add("b.png", "2");
        project.Write("Game/A.cs", "f(GameAssets.A, GameAssets.B, \"res://a.png\", 'res://b.png')");
        var changes = NameChanges.Of(project.Followed(), [new("a.png", "b.png"), new("b.png", "a.png")]);
        Expect.Equal(System.Text.Encoding.UTF8.GetString(changes.Texts().Single().Now), "f(GameAssets.B, GameAssets.A, \"res://b.png\", 'res://a.png')", "two files that change their names");
    }

    /// <summary>What names a file from its own folder still does when either is moved.</summary>
    private static void Beside()
    {
        using var project = new TestProject();
        const string Chair = "{ \"buffers\": [{ \"uri\": \"scene.bin\" }],\n\"images\": [{ \"uri\": \"maps/wood.png\" }, { \"uri\": \"gone.png\" }] }";
        project.Add("chair/scene.gltf", Chair);
        project.Add("chair/scene.bin", "\0");
        project.Add("chair/maps/wood.png", "1");
        const string Paint = "<materialx><a fileprefix=\"../chair/maps/\"><input type=\"filename\" value=\"wood.png\"/></a>\n<b fileprefix=\"../chair/maps/wo\"><input type=\"filename\" value=\"od.png\"/></b></materialx>";
        project.Add("paints/red.mtlx", Paint);
        var index = project.Followed();

        Expect.Same(Changed(new("chair/maps/wood.png", "chair/maps/old & dark.png")),
            ["chair/scene.gltf: " + Chair.Replace("wood.png", "old%20%26%20dark.png"), "paints/red.mtlx: " + Paint.Replace("\"wood.png", "\"old &amp; dark.png")], "a picture with another name");
        Expect.Equal(NameChanges.Of(index, [new("chair/maps/wood.png", "a.png")]).Lines.Count(line => !line.CanChange), 1, "a person looks where nobody can say what to write");
        Expect.Same(Changed(new("chair/scene.gltf", "models/chair.gltf")), ["models/chair.gltf: " + Chair.Replace("scene.bin", "../chair/scene.bin").Replace("maps/", "../chair/maps/")], "a model that goes alone");
        Expect.Same(Changed(new("paints/red.mtlx", "other/deep/red.mtlx")), ["other/deep/red.mtlx: " + Paint.Replace("\"wood.png", "\"../../../chair/maps/wood.png")], "a document that goes alone");
        Expect.Equal(NameChanges.Of(index, [new("paints/red.mtlx", "red.mtlx")]).Lines.Count(line => !line.CanChange), 2, "a prefix that leads out of the project then");
        Expect.Equal(NameChanges.Of(index, [new("chair", "models/chair"), new("paints", "models/paints")]).Lines.Count, 0, "all that goes together");

        IEnumerable<string> Changed(PathMove move) => NameChanges.Of(index, [move]).Texts().Select(text => $"{text.FileNow}: {System.Text.Encoding.UTF8.GetString(text.Now)}");
    }
}
