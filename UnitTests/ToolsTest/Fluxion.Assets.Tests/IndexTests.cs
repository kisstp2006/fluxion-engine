// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.Assets.Tests;

/// <summary>What an index finds, and how it follows what happens to the files.</summary>
static class IndexTests
{
    public static void Run()
    {
        Uses();
        LongTexts();
        Places();
        Unused();
        Beside();
        Problems();
        Doubled();
        MovedWithoutId();
        Lookalikes();
        Held();
        Changes();
        Broken();
    }

    private static IEnumerable<string> Users(AssetIndex index, AssetId id) => index.UsedBy(id).Select(user => $"{user.Path} {user.Kind}");

    private static void Uses()
    {
        using var project = new TestProject();
        var hero = project.Add("art/hero idle.png", "picture");
        var metal = project.Add("art/metal.mat3d", "{}");
        var door = project.Add("models/door.glb", "model");
        project.Write("models/door.glb.import", $$"""{ "materials": [{ "name": "a", "material": "{{metal}}" }] }""");
        var strange = project.Add("képek/é.png", "p");
        var main = project.Add("scenes/main.json", $$"""{ "a": "{{hero}}", "b": "{{door}}#mesh/0", "c": "res://art/metal.mat3d", "d": "res:\/\/no" }""");
        project.Write("scenes/other.txt", "see res://art/metal.mat3d, or res://scenes/main.json.");
        project.Write("scenes/escaped.json", """{ "a": "res://k\u00e9pek/\u00E9.png", "embedded": "{\"a\":\"res://art/hero idle.png\"}" }""");
        project.Write("Game/A.cs", "var a = Meadow.GameAssets\n    .Art // no\n; var b = GameAssets . Art\n  . HeroIdle.ToString(); MyGameAssets.Models.Door();");
        project.Write("unknown.kind", hero.ToString().ToUpperInvariant().Replace("UID", "uid"));
        project.Write("bin/built.json", hero.ToString());
        project.Write(".hidden/x.json", hero.ToString());
        project.Write("binary.dat", "\0" + hero);
        project.Write("street.json", $$"""{ "entities": [ { "instance" : "{{main}}" }, { "instance": "{{door}}", "changes": [ { "Lamp": { "of": "{{door}}", "instances": "{{hero}}", "is": "instance" } } ] } ] }""");
        var index = project.Followed();

        Expect.Same(Users(index, hero), ["Game/A.cs Code", "scenes/escaped.json Path", "scenes/main.json Link", "street.json Link", "unknown.kind Link"], "who uses a picture");
        Expect.Same(Users(index, metal), ["models/door.glb Link", "scenes/main.json Path", "scenes/other.txt Path"], "an import file's uses are the asset's beside it");
        Expect.Same(Users(index, door), ["scenes/main.json Link", "street.json Link", "street.json Instance"], "a part counts for its file, and a longer word is not GameAssets");
        Expect.Same(Users(index, main), ["scenes/other.txt Path", "street.json Instance"], "a path at the end of a sentence, and an instance");
        Expect.Same(Users(index, strange), ["scenes/escaped.json Path"], "a path with letters written as numbers");
        Expect.Same(index.Uses(main).Select(file => file.Path), ["art/hero idle.png", "art/metal.mat3d", "models/door.glb"], "what a scene uses");
        Expect.Same(index.Uses("Game/A.cs").Select(file => file.Id), [hero], "what code uses");
        Expect.Equal(index.CodeNameOf("art/hero idle.png"), "Art.HeroIdle", "its name in code");
        Expect.Equal(index.Files.Count, 11, "files without those beside them, hidden ones and built ones");
        Expect.Equal(index.Find("res://models/door.glb")!.Id, door, "a file by its path");
        var database = new AssetDatabase(project.Root);
        database.Take(index.Assets);
        Expect.Same(database.List(), new AssetDatabase(project.Root).List(), "a database that took over what the index knows");
    }

    /// <summary>A name that lies across two pieces of a long file is found, once and whole.</summary>
    private static void LongTexts()
    {
        const int Piece = 1024 * 1024;
        using var project = new TestProject();
        var ids = new List<AssetId>();
        var text = new System.Text.StringBuilder("[");
        for (var place = Piece - 9000; place < Piece + 13_000; place += 47)
        {
            ids.Add(new(Fluxion.Id.Uuid.Random()));
            text.Append(' ', place - text.Length).Append('"').Append(ids[^1]).Append("\",");
        }
        text.Append(' ', Piece * 3 - text.Length).Append("\"res://at the end.json\"]");
        project.Write("long.json", text.ToString());
        project.Write("at the end.json", "{}");
        var index = project.Followed();
        Expect.Equal(index.Problems.Count, ids.Count, "names in a long file");
        Expect.True(ids.All(id => index.UsedBy(id).Count == 1), "each found once");
        Expect.Equal(index.UsedBy("at the end.json").Count, 1, "one at the end of it");
    }

    private static void Places()
    {
        using var project = new TestProject();
        var hero = project.Add("art/hero.png", "picture");
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var scene = $$"""
            {
              "fluxion_scene": 3,
              // Árvíz: {{hero}}
              "entities": [
                { "uuid": "{{first}}", "name": "Door", "sprite": { "texture": "{{hero}}" } },
                { "sprite": { "é": 1, "texture": "res://art/hero.png" }, "uuid": "{{second}}" }
              ]
            }
            """.ReplaceLineEndings("\r\n");
        project.Write("main.json", "\uFEFF" + scene);
        project.Write("Game/A.cs", "class A\n{\n    AssetId a = GameAssets.Art.Hero; // " + new string('x', 500) + "\n}");
        project.Write("other.glb", "x");
        project.Write("other.glb.import", $"\n\"{hero}\"");
        var index = project.Followed();
        Expect.Same(index.PlacesIn("main.json", hero).Select(place => (place.Line, place.Entity, place.EntityName, place.Kind)),
            [(3, null, null, UseKind.Link), (5, first, "Door", UseKind.Link), (6, second, null, UseKind.Path)], "where a scene names a picture");
        var place = index.PlacesIn("Game/A.cs", hero).Single();
        Expect.Equal((place.Line, place.Column), (3, 28), "where code does");
        Expect.True(place.Text.StartsWith("AssetId a = GameAssets.Art.Hero; // xx", StringComparison.Ordinal) && place.Text.Length <= 200, "a long line is cut: " + place.Text);
        Expect.Equal(index.PlacesIn("other.glb", hero).Single().File, "other.glb.import", "in the import settings");
        project.Write("main.json", scene[..^20]);
        Expect.Equal(index.PlacesIn("main.json", hero).Count, 3, "places in a broken scene, read as it is now");
        project.Delete("main.json");
        Expect.Equal(index.PlacesIn("main.json", hero).Count, 0, "none in one that is gone");
    }

    private static void Unused()
    {
        using var project = new TestProject();
        var used = project.Add("art/used.png", "1");
        project.Add("art/unused.png", "2");
        var next = project.Add("scenes/next.json", $"\"{used}\"");
        var main = project.Add("scenes/main.json", $"\"{next}\"");
        project.Add("scenes/old.json", "\"res://art/unused.png\"");
        project.Add("levels/1.json", "{}");
        project.Add("music/a.ogg", "3");
        project.Add("icons/one.png", "4");
        project.Add("code.png", "5");
        project.Write("Game/A.cs", "using static GameAssets.Icons; Load($\"res://levels/{number}.json\"); Load(\"res://music/\" + name); Draw(GameAssets.Code);");
        var index = project.Followed();
        Expect.Same(index.NotUsed([main]).Select(file => file.Path), ["art/unused.png", "scenes/old.json"], "what nothing uses, nor what is used by that alone");
        Expect.True(index.NotUsed([]).Any(file => file.Path == "scenes/main.json"), "a scene that is no root");
    }

    /// <summary>What a model and a MaterialX document name from their own folder.</summary>
    private static void Beside()
    {
        using var project = new TestProject();
        var chair = project.Add("models/chair/scene.gltf", """
            { "buffers": [{ "uri": "scene.bin" }, { "uri": "data:application/octet-stream;base64,AAAA" }], "images": [{ "uri" : "textures/dark%20wood.png" }, { "uri": "..\/k\u00e9p.png" },
              { "uri": "C:\\work\\seat.png" }, { "uri": "https://example.com/a.png" }, { "uri": "gone.png" }, { "name": "uri" }] }
            """);
        project.Add("models/chair/scene.bin", "\0");
        var wood = project.Add("models/chair/textures/dark wood.png", "1");
        project.Add("models/kép.png", "2");
        project.Add("models/chair/seat.png", "3");
        project.Add("models/chair/unused.png", "4");
        project.Add("paints/red.mtlx", """
            <?xml version="1.0"?>
            <materialx fileprefix="maps/"><!-- <input type="filename" value="no.png"/> -->
              <nodegraph fileprefix='../models/chair/textures/'><image><input name="file" type="filename" value="dark wood.png" /></image></nodegraph>
              <image><input value="r&amp;d.png" type="filename"/><input type="float" value="1"/></image>
            </materialx>
            """);
        project.Add("paints/maps/r&d.png", "5");
        // The same form, made of nodes for the 2D world and for the whole picture; what else such a file names, it names by an id.
        var nodes = project.Add("nodes/shapes.fxs", "// none");
        var glow = project.Add("paints/glow.graph2d", $"<materialx><image name=\"a\"><input name=\"file\" type=\"filename\" value=\"../models/kép.png\"/></image><fluxion_code fluxion_file=\"{nodes}\"/></materialx>");
        var rain = project.Add("paints/rain.graphpass", "<materialx><image name=\"a\"><input name=\"file\" type=\"filename\" value=\"maps/r&amp;d.png\"/></image></materialx>");
        var main = project.Add("main.json", $$"""{ "a": "{{chair}}", "b": "res://paints/red.mtlx#Red", "c": "{{glow}}", "d": "{{rain}}" }""");
        var index = project.Followed();
        Expect.Same(index.Uses(chair).Select(file => file.Path), ["models/chair/scene.bin", "models/chair/seat.png", "models/chair/textures/dark wood.png", "models/kép.png"], "what a model names");
        Expect.Same(index.Uses("paints/red.mtlx").Select(file => file.Path), ["models/chair/textures/dark wood.png", "paints/maps/r&d.png"], "what a MaterialX document names");
        Expect.Same(index.Uses(glow).Select(file => file.Path), ["models/kép.png", "nodes/shapes.fxs"], "what a graph of the 2D world names");
        Expect.Same(index.Uses(rain).Select(file => file.Path), ["paints/maps/r&d.png"], "and one over the whole picture");
        Expect.Same(Users(index, wood), ["models/chair/scene.gltf Beside", "paints/red.mtlx Beside"], "who names a picture so");
        Expect.Same(index.NotUsed([main]).Select(file => file.Path), ["models/chair/unused.png"], "a model's own files are used where it is");
        Expect.Same(index.Problems.Select(problem => (problem.Kind, problem.Path, problem.Name)), [(IndexProblemKind.MissingAsset, "models/chair/scene.gltf", "res://models/chair/gone.png")], "and one that is not there is told");
        Expect.Equal(index.PlacesIn("paints/red.mtlx", wood).Single().Line, 3, "with its place");
        index.Keep();
        Expect.Same(Users(project.Open(), wood), ["models/chair/scene.gltf Beside", "paints/red.mtlx Beside"], "also after a new start");
    }

    private static void Problems()
    {
        using var project = new TestProject();
        var gone = new AssetId(Fluxion.Id.Uuid.Random());
        project.Write("art/hero.png", "1");
        project.Write("data.json", $$"""{ "a": "{{gone}}", "b": "res://art/no.png", "c": "res://art", "d": "res://art/hero.png", "f": "res://art/hero.png.import", "e": "uid://00000000-0000-0000-0000-000000000000" }""");
        project.Write("art/hero.png.import", "{ }");
        project.Write("README.md", "Put it at res://art/anything.png");
        project.Write("Game/A.cs", "// res://no.png");
        project.Write("art/lost.png.uid", gone.ToString());
        var index = project.Followed();
        Expect.Same(index.Problems.Select(problem => (problem.Kind, problem.Path, problem.Name)),
            [(IndexProblemKind.LostId, "art/lost.png", null), (IndexProblemKind.MissingAsset, "data.json", "res://art/no.png"), (IndexProblemKind.MissingAsset, "data.json", gone.ToString())], "what is wrong");
        project.Write("art/lost.png", "back");
        project.Write("art/no.png", "new");
        index.Follow(["art/lost.png", project.Whole("art/no.png")]);
        Expect.Equal(index.Problems.Count, 0, "and nothing once both are there");
    }

    private static void Doubled()
    {
        using var project = new TestProject();
        var hero = project.Add("z/hero.png", "1");
        project.Write("main.json", $"\"{hero}\"");
        project.Followed().Keep();
        // Copied in Explorer while no editor was open.
        project.Copy("z/hero.png", "a.png");
        project.Copy("z/hero.png.uid", "a.png.uid");
        var index = project.Followed();
        Expect.Equal(index.Find(hero)!.Path, "z/hero.png", "the file known before keeps the id");
        var problem = index.Problems.Single();
        Expect.Equal((problem.Path, problem.Other, problem.IsSure), ("a.png", "z/hero.png", true), "the copy is told");
        var changes = index.PutRight(index.Problems);
        Expect.True(changes.Added.Count == 1 && index.Problems.Count == 0 && project.Text("z/hero.png.uid").Contains(hero.ToString()), "it gets an id of its own");
        Expect.Same(Users(index, hero), ["main.json Link"], "what names the first still does");

        project.Copy("z/hero.png", "b.png");
        project.Copy("z/hero.png.uid", "b.png.uid");
        index = AssetIndex.Open(project.Root, project.Kept + " fresh");
        index.Follow(null);
        problem = index.Problems.Single();
        Expect.True(!problem.IsSure && problem.Path == "z/hero.png", "nobody knows whose it is");
        index.Keep();
        index = AssetIndex.Open(project.Root, project.Kept + " fresh");
        Expect.True(!index.Problems.Single().IsSure, "nor after a new start");
        index.PutRight([problem with { Path = problem.Other!, Other = problem.Path }]);
        Expect.Equal(index.Find(hero)!.Path, "z/hero.png", "a person picks");

        // A move by copying: for a while there are two.
        project.Copy("z/hero.png", "moved.png");
        project.Copy("z/hero.png.uid", "moved.png.uid");
        index.Follow(["moved.png"]);
        project.Delete("z/hero.png");
        project.Delete("z/hero.png.uid");
        changes = index.Follow(["z/hero.png"]);
        Expect.True(changes.Moved.Single() == (hero, "z/hero.png") && index.Problems.Count == 0, "the one left has the id");
        Expect.Equal(index.PutRight([problem]).Paths.Count, 0, "a problem of before is passed over");
        Expect.Equal(index.Find(hero)!.Path, "moved.png", "and nothing is changed");
    }

    private static void MovedWithoutId()
    {
        using var project = new TestProject();
        var hero = project.Add("art/hero.png", "picture");
        project.Write("art/hero.png.import", "{ }");
        var text = project.Add("text.json", "[1, 2, 3]");
        var index = project.Followed();
        project.Move("art/hero.png", "people/knight.png");
        project.Move("text.json", "data.json");
        // As Git writes a file anew: only its text says that it is the same.
        File.SetLastWriteTimeUtc(project.Whole("data.json"), DateTime.UtcNow.AddDays(-1));
        var changes = index.Follow([project.Whole("art/hero.png"), project.Whole("people"), "text.json", "data.json"]);
        Expect.True(changes.Gone.ToHashSet().SetEquals([hero, text]), "both ids have no file");
        Expect.True(index.Problems.All(problem => problem.IsSure) && index.Problems.Count == 2, "it is known where they are");
        changes = index.PutRight(index.Problems);
        Expect.True(index.Find(hero)?.Path == "people/knight.png" && index.Find(text)?.Path == "data.json" && index.Problems.Count == 0, "their ids are brought to them");
        Expect.True(project.Has("people/knight.png.uid") && project.Has("people/knight.png.import") && !project.Has("art/hero.png.uid") && !project.Has("art/hero.png.import"), "with the import settings");

        // Two that could be it: nobody guesses.
        project.Delete("data.json");
        project.Write("one.json", "[1, 2, 3]");
        project.Write("two.json", "[1, 2, 3]");
        index.Follow(null);
        Expect.True(index.Problems.Single() is { IsSure: false, Other: null }, "of two like it none is taken");
        // One that was there all the time is not where it went.
        project.Delete("two.json");
        index.Follow(null);
        project.Add("last.json", "[4, 5]");
        project.Write("same.json", "[4, 5]");
        index.Follow(null);
        project.Delete("last.json");
        index.Follow(null);
        Expect.True(index.Problems.Single(problem => problem.Path == "last.json").Other is null, "a copy that was there before is not it");
    }

    /// <summary>Files of one pack often have one size and one time: such a file is not taken for the one that went.</summary>
    private static void Lookalikes()
    {
        const int Long = 400_000;
        var rows = new string('r', Long);
        foreach (var (name, first, second) in new[] { (".tga", "grass1", "stone1"), (".json", "[1, 2]", "[3, 4]"), (".wav", rows, rows[..(Long / 3)] + new string('s', Long / 3) + rows[..(Long - Long / 3 * 2)]) })
        {
            using var project = new TestProject();
            var time = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Write("grass", first);
            project.Add("names.json", "{}");
            File.WriteAllText(project.Whole("grass" + name + ".uid"), new AssetId(Fluxion.Id.Uuid.Random()) + "\n");
            var index = project.Followed();
            project.Delete("grass" + name);
            index.Follow(null);
            Write("stone", second);
            index.Follow(null);
            Expect.True(index.Problems.Single() is { Kind: IndexProblemKind.LostId, Other: null, IsSure: false }, $"another {name} of the same size and time is not the one that went");
            Write("turf", first);
            index.Follow(null);
            Expect.True(index.Problems.Single() is { IsSure: true } found && found.Other == "turf" + name, $"the {name} itself is");

            void Write(string file, string text)
            {
                project.Write(file + name, text);
                File.SetLastWriteTimeUtc(project.Whole(file + name), time);
            }
        }
    }

    private static void Held()
    {
        using var project = new TestProject();
        var hero = project.Add("hero.png", "1");
        project.Write("main.json", $"\"{hero}\"");
        var index = project.Followed();
        project.Write("main.json", "\"nothing\"");
        using (File.Open(project.Whole("main.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var changes = index.Follow(["main.json"]);
            Expect.Same(changes.NotRead, ["main.json"], "a file another program holds is told");
            Expect.Equal(index.UsedBy(hero).Count, 1, "and is as it was");
        }
        Expect.Equal(index.Follow([]).NotRead.Count, 0, "the next time it is read");
        Expect.Equal(index.UsedBy(hero).Count, 0, "as it is now");
        // Two changes of one length at one time.
        var time = DateTime.UtcNow;
        project.Write("main.json", $"\"{hero}\"");
        File.SetLastWriteTimeUtc(project.Whole("main.json"), time);
        index.Follow(null);
        project.Write("main.json", $"\"{new AssetId(Fluxion.Id.Uuid.Random())}\"");
        File.SetLastWriteTimeUtc(project.Whole("main.json"), time);
        index.Follow(null);
        Expect.Equal(index.UsedBy(hero).Count, 0, "a second change right after the first is seen");
    }

    private static void Changes()
    {
        using var project = new TestProject();
        var hero = project.Add("art/hero.png", "1");
        var door = project.Add("art/door.png", "2");
        project.Write("Game/A.cs", "GameAssets.Art.Hero");
        var index = project.Followed();
        Expect.True(index.Follow(null).IsEmpty && index.Follow(["art/hero.png", "art"]).IsEmpty, "nothing happened");
        project.Write("art/hero.png.import", "{}");
        project.Write("art/door.png", "other");
        project.Write("Game/A.cs", "GameAssets.Art.Door");
        var changes = index.Follow(["art/hero.png.import", "art/door.png", "Game/A.cs"]);
        Expect.True(changes.Changed.ToHashSet().SetEquals([hero, door]) && changes.Added.Count + changes.Moved.Count + changes.Gone.Count == 0, "a changed import file changes its asset");
        Expect.Equal(changes.Paths.Count, 3, "code is among the paths");
        project.Move("art", "Pictures");
        changes = index.Follow([project.Whole("art"), project.Whole("Pictures")]);
        Expect.True(changes.Moved.ToHashSet().SetEquals([(hero, "art/hero.png"), (door, "art/door.png")]) && changes.Gone.Count == 0, "a folder with another name");
        Expect.Equal(index.CodeNameOf("Pictures/hero.png"), "Pictures.Hero", "and names in code");
        Directory.Move(project.Whole("Pictures"), project.Whole("x"));
        Directory.Move(project.Whole("x"), project.Whole("pictures"));
        changes = index.Follow(null);
        Expect.True(changes.Moved.Count == 2 && index.Find(hero)!.Path == "pictures/hero.png", "one that is only spelled otherwise");
        Directory.Delete(project.Whole("pictures"), recursive: true);
        changes = index.Follow(["pictures"]);
        Expect.True(changes.Gone.Count == 2 && index.Files.Count == 1, "a folder that is gone");

        for (var number = 0; number < 260; number++) project.Write($"many/{number}.json", $"[{number}]");
        project.Write("many/last.json.uid", hero.ToString());
        project.Write("many/last.json", "[]");
        using var cancel = new CancellationTokenSource();
        Expect.Throws<OperationCanceledException>(() => index.Follow(null, cancel.Token, new Cancelling(cancel)), "a comparison that is stopped");
        Expect.True(index.Files.Count is > 1 and < 260, "keeps what it has read");
        changes = index.Follow(["many/0.json"]);
        Expect.True(changes.Paths.Count == 261 && changes.Added.Count == 1, "and the next tells all of it");
        var folder = new DirectoryInfo(project.Root);
        folder.MoveTo(project.Root + " away");
        Expect.Throws<DirectoryNotFoundException>(() => index.Follow(null), "a drive that is away");
        Expect.Equal(index.Files.Count, 262, "is not a project without files");
        folder.MoveTo(project.Root);
    }

    private sealed class Cancelling(CancellationTokenSource source) : IProgress<(int, int)>
    {
        public void Report((int, int) value) => source.Cancel();
    }

    private static void Broken()
    {
        using var project = new TestProject();
        var hero = project.Add("hero.png", "1");
        project.Write("main.json", $"\"{hero}\"");
        project.Followed().Keep();
        var file = Path.Combine(project.Kept, "assets.index");
        var whole = File.ReadAllBytes(file);
        Expect.Equal(project.Open().Files.Count, 2, "what was kept is there before anything is looked at");
        for (var length = 0; length < whole.Length; length += 41)
        {
            File.WriteAllBytes(file, whole[..length]);
            Expect.Equal(project.Open().Files.Count, 0, "half a kept file counts as none");
        }
        whole[whole.Length / 2] ^= 1;
        File.WriteAllBytes(file, whole);
        var index = project.Followed();
        Expect.Equal(index.UsedBy(hero).Count, 1, "and all is found again");
        index.Keep();
        Expect.Equal(project.Open().UsedBy(hero).Count, 1, "and kept again");
    }
}
