// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Scenes;
using Fluxion.Core.World;
using Fluxion.Id;

/// <summary>What a scene knows of the files its instances are made from, and what makes an instance the scene's own or puts one into a world
/// that runs.</summary>
internal static partial class Program
{
    private const string NightLamp = "dddddddd-dddd-4ddd-8ddd-dddddddddddd", Switch = "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee", SpareLamp = "ffffffff-ffff-4fff-8fff-ffffffffffff";

    /// <summary>What <see cref="LampProject"/> has, and a night lamp: a lamp with a switch on its bulb and a spare lamp below it. No code here has
    /// one of the switch's components, which points at the bulb.</summary>
    private static string VariantProject()
    {
        var project = LampProject();
        File.WriteAllText(Path.Combine(project, "night-lamp.json"), $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{NightLamp}}", "name": "Night lamp", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(NightLamp, Bulb)}}", "path": "Bulb", "Placed": { "y": 3 } } ] },
              { "uuid": "{{Switch}}", "parent": "{{InsideOf(NightLamp, Bulb)}}", "name": "Switch", "Placed": { "x": 8 }, "NobodyHasThis": { "lights": "{{InsideOf(NightLamp, Bulb)}}" } },
              { "uuid": "{{SpareLamp}}", "parent": "{{NightLamp}}", "name": "Spare", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(SpareLamp, Bulb)}}", "path": "Bulb", "Placed": { "x": 9 } } ] } ] }
            """);
        return project;
    }

    private static void Prefabs()
    {
        var project = VariantProject();
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources, Problems = [] };
        var saving = new SceneSaveOptions { Resources = resources, Indent = 0 };
        FilesOfVariant(options);
        CalledInTheirTurn(options);
        CalledInTheirFamily(options);
        CalledWhateverTheOrder(options);
        StandInTheirOrder(options);
        MissingInside(project, options, saving);
        MadeOwn(options, saving);
        SpawnedWhileRunning(files, resources, options, saving);
    }

    private static GameWorld Opened(string entities, SceneLoadOptions options)
    {
        var world = new GameWorld();
        Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{entities}} ] }"""), options, "level.json");
        return world;
    }

    private static void FilesOfVariant(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{FirstDesk}}", "instance": "res://night-lamp.json" }""", options);
        var kept = world.ModuleOrAdd<SceneKept>();
        Entity Of(params string[] steps) => world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, steps)));
        var (lamp, bulb, itsSwitch, spare, spareBulb) = (Of(), Of(Bulb), Of(Switch), Of(SpareLamp), Of(SpareLamp, Bulb));
        var (night, plain) = (kept.FileOf(lamp.Id)!, kept.FileOf(lamp.Id)!.Inner!);
        Check(night is { Path: "res://night-lamp.json" } && plain is { Path: "res://lamp.json", Inner: null } && night.Root == Uuid.Parse(NightLamp) && plain.Root == Uuid.Parse(LampRoot) && (night.Name, plain.Name) == ("Night lamp", "Lamp"),
            "an instance of a variant is one of both files, and what each calls it");
        Check(kept.FileOf(spare.Id) is { Path: "res://lamp.json", Inner: null } && kept.FileOf(bulb.Id) is null, "one inside another is of its own file, and a part of none");

        string? In(InstanceFile file, Entity part) => kept.UuidInFileOf(lamp.Id, part.Id, file)?.ToString();
        Check(In(night, lamp) == NightLamp && In(plain, lamp) == LampRoot, "the root has a name in each");
        Check(In(night, bulb) == InsideOf(NightLamp, Bulb) && In(plain, bulb) == Bulb, "a part the base made is one of an instance in the variant, and an entity in the base");
        Check(In(night, itsSwitch) == Switch && In(plain, itsSwitch) is null, "what the variant adds is not in the base");
        Check(In(night, spare) == SpareLamp && In(night, spareBulb) == InsideOf(SpareLamp, Bulb) && In(plain, spareBulb) is null, "nor what an instance in the variant has");
        Check(kept.UuidInFileOf(spare.Id, spareBulb.Id)?.ToString() == Bulb, "an instance in an instance has its own file");
        Check(kept.InstancesOf("res://lamp.json").ToDictionary(each => each.Root, each => each.File) is { Count: 2 } ofLamp && ofLamp[lamp.Id] == plain && ofLamp[spare.Id] == kept.FileOf(spare.Id)
            && kept.InstancesOf("res://night-lamp.json").Single().Root == lamp.Id && !kept.InstancesOf("res://desk.json").Any()
            && kept.InstancedFiles().SetEquals(["res://lamp.json", "res://night-lamp.json"]), "all that are made of a file, by a variant too");
        Check(kept.FileOf(lamp.Id, bulb.Id) == plain && kept.FileOf(lamp.Id, itsSwitch.Id) == night && kept.FileOf(lamp.Id, spareBulb.Id) == night && kept.FileOf(lamp.Id, lamp.Id) == plain && kept.FileOf(spare.Id, bulb.Id) is null, "which file brought a part");
        Check(kept.PathIn(lamp.Id, spareBulb.Id) == "Spare/Bulb" && kept.PathIn(lamp.Id, itsSwitch.Id) == "Bulb/Switch" && kept.PathIn(lamp.Id, lamp.Id) == "", "the way to a part, for people");
    }

    /// <summary>What a file calls its first thing takes no name from what stands before the instance in the scene.</summary>
    private static void CalledInTheirTurn(SceneLoadOptions options)
    {
        const string Plain = """{ "name": "Lamp" }""", PlainNight = """{ "name": "Night lamp" }""";
        using var world = Opened($$"""{{Plain}}, {{PlainNight}}, { "name": "Other", "instance": "res://lamp.json" }, { "instance": "res://night-lamp.json" }, { "instance": "res://lamp.json" }, { "name": "Night lamp" }""", options);
        Check(string.Join('|', ((Entity[])[.. world.Roots]).Select(static root => root.Name)) is "Lamp|Night lamp|Other|Night lamp 2|Lamp 2|Night lamp 3", $"names are given in the order of the list, not {string.Join('|', ((Entity[])[.. world.Roots]).Select(static root => root.Name))}");
    }

    /// <summary>Only what has the same parent can take a name from it: nothing does that stands elsewhere in a world that runs, whatever waits there for its parent.</summary>
    private static void CalledInTheirFamily(SceneLoadOptions options)
    {
        using var world = Opened("""{ "name": "Lamp" }, { "name": "Night lamp" }, { "name": "Spare" }""", options);
        var shelf = Scene.Load(world, Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{FirstDesk}}", "name": "Shelf" }, { "parent": "{{FirstDesk}}", "instance": "res://lamp.json" }, { "parent": "{{FirstDesk}}", "instance": "res://night-lamp.json" },
              { "parent": "{{FirstDesk}}", "instance": "res://night-lamp.json" } ] }
            """), options, "shelf.json")[0];
        Check(string.Join('|', ((Entity[])[.. shelf.Children]).Select(static child => child.Name)) is "Lamp|Night lamp|Night lamp 2", $"names of instances in a family: {string.Join('|', ((Entity[])[.. shelf.Children]).Select(static child => child.Name))}");
        Check(shelf.Children[1].FindPath("Spare").IsAlive && world.Roots[0].Name == "Lamp", "and of what is in them");
        var alone = Scene.Load(world, options.Files!.ReadBytes("res://night-lamp.json"), new SceneLoadOptions { Files = options.Files, Resources = options.Resources, Instance = Uuid.Parse(SecondDesk) }, "res://night-lamp.json")[0];
        Check(alone.Name == "Night lamp 2", "one that is read by itself has its name among the roots");
    }

    /// <summary>What the scene hangs in an instance is called as it says, where the part that was called so is taken out or has another name, also when the
    /// instance comes later in the list.</summary>
    private static void CalledWhateverTheOrder(SceneLoadOptions options)
    {
        const string First = "13131313-1313-4313-8313-131313131313", Inner = "14141414-1414-4414-8414-141414141414", Innermost = "15151515-1515-4515-8515-151515151515";
        string[] things =
        [
            $$"""{ "uuid": "{{First}}", "parent": "{{FirstDesk}}", "name": "Bulb" }""",
            $$"""{ "uuid": "{{Innermost}}", "parent": "{{Inner}}", "name": "Bulb" }""",
            $$"""{ "uuid": "{{Inner}}", "parent": "{{InsideOf(SecondDesk, Bulb)}}", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(Inner, Bulb)}}", "path": "Bulb", "deleted": true } ] }""",
            $$"""{ "uuid": "{{FirstDesk}}", "name": "One", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(FirstDesk, Bulb)}}", "path": "Bulb", "deleted": true } ] }""",
            $$"""{ "uuid": "{{SecondDesk}}", "name": "Two", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(SecondDesk, Bulb)}}", "path": "Bulb", "name": "Glow" } ] }""",
            $$"""{ "parent": "{{SecondDesk}}", "name": "Bulb" }""",
        ];
        foreach (var order in new[] { things, [.. things.Reverse()] })
        {
            using var world = Opened(string.Join(',', order), options);
            Check(world.FindUuid(Uuid.Parse(First)).Name == "Bulb" && world.FindUuid(Uuid.Parse(Innermost)).Name == "Bulb" && world.FindByName("Two").FindPath("Bulb").IsAlive
                && world.FindByName("Two").FindPath("Glow/Lamp/Bulb") is { IsAlive: true } found && found.Uuid == Uuid.Parse(Innermost), "a name that is free is given, whatever comes first in the list");
        }
    }

    /// <summary>What an instance is without leaves its room to others, and still they stand in the order of the list.</summary>
    private static void StandInTheirOrder(SceneLoadOptions options)
    {
        var withoutBulb = $$"""{ "uuid": "{{FirstDesk}}", "name": "First", "instance": "res://lamp.json", "changes": [ { "uuid": "{{InsideOf(FirstDesk, Bulb)}}", "path": "Bulb", "deleted": true } ] }""";
        using var world = Opened($$"""{{withoutBulb}}, { "name": "Second", "instance": "res://lamp.json" }, { "name": "Third", "instance": "res://lamp.json" }, { "name": "Fourth" }""", options);
        Check(string.Join('|', ((Entity[])[.. world.Roots]).Select(static root => root.Name)) is "First|Second|Third|Fourth", "what hangs from nothing stands as the scene has it");
    }

    /// <summary>What stands in for an instance whose file is not there is a part of the instance around it like any other: a scene that has this
    /// says nothing of it.</summary>
    private static void MissingInside(string project, SceneLoadOptions options, SceneSaveOptions saving)
    {
        const string Hook = "12121212-1212-4212-8212-121212121212";
        File.WriteAllText(Path.Combine(project, "wall.json"), $$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{NightLamp}}", "name": "Wall" }, { "uuid": "{{Hook}}", "parent": "{{NightLamp}}", "name": "Hook", "instance": "res://nothing.json" } ] }""");
        using var world = Opened($$"""{ "uuid": "{{FirstDesk}}", "instance": "res://wall.json" }""", options);
        var (wall, hook) = (world.Roots[0], world.Roots[0].Children[0]);
        Check(hook.Uuid.ToString() == InsideOf(FirstDesk, Hook) && world.Module<SceneKept>().InstanceAround(hook.Id) == wall.Id, "what stands in for a missing file is a part of the instance around it");
        var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(!saved.Contains("Hook") && !saved.Contains("changes"), $"and it is saved as nothing that differs: {saved}");
        Check(options.Problems!.Any(static problem => problem.Kind == SceneProblemKind.MissingFile), "it is told of");
        options.Problems!.Clear();
        using var without = Opened($$"""{ "uuid": "{{SecondDesk}}", "instance": "res://wall.json", "changes": [ { "uuid": "{{InsideOf(SecondDesk, Hook)}}", "path": "Hook", "deleted": true } ] }""", options);
        Check(options.Problems.Count == 0 && without.Roots[0].Children.Count == 0, "but not where the scene has taken it out");
    }

    /// <summary>Everything the entities of a world have, by their UUIDs: what an instance is made of is no part of it.</summary>
    private static SortedDictionary<string, string> AllIn(GameWorld world)
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var ahead = new Queue<Entity>();
        foreach (var root in world.Tree.ChildrenOf(default)) ahead.Enqueue(root);
        while (ahead.TryDequeue(out var entity))
        {
            all[entity.Uuid.ToString()] = SceneParts.All(entity);
            foreach (var child in entity.Children) ahead.Enqueue(child);
        }
        return all;
    }

    private static void SameWorld(SortedDictionary<string, string> wanted, GameWorld world, string what)
    {
        var found = AllIn(world);
        var other = wanted.Keys.Union(found.Keys).FirstOrDefault(key => wanted.GetValueOrDefault(key) != found.GetValueOrDefault(key));
        Check(other is null, other is null ? what : $"{what}: {wanted.GetValueOrDefault(other) ?? "nothing"} is {found.GetValueOrDefault(other) ?? "gone"}");
    }

    private static void MadeOwn(SceneLoadOptions options, SceneSaveOptions saving)
    {
        var bulbHere = InsideOf(FirstDesk, Bulb);
        using var world = Opened($$"""
            { "uuid": "{{FirstDesk}}", "instance": "res://night-lamp.json", "changes": [ { "uuid": "{{bulbHere}}", "path": "Bulb", "groups": ["here"] } ] },
            { "uuid": "{{Hand}}", "parent": "{{bulbHere}}", "name": "Hand", "Follows": { "target": "{{InsideOf(FirstDesk, SpareLamp, Bulb)}}" } }
            """, options);
        var kept = world.ModuleOrAdd<SceneKept>();
        var lamp = world.FindUuid(Uuid.Parse(FirstDesk));
        var before = AllIn(world);
        // What is kept as its text names others as its own file does, until it is the scene's.
        foreach (var (uuid, all) in before.ToList()) before[uuid] = all.Replace(InsideOf(NightLamp, Bulb), bulbHere);
        Check(Throws<InvalidOperationException>(() => kept.MakeOwn(world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, SpareLamp))).Id)), "an instance inside another is of that one's file");
        Check(Throws<InvalidOperationException>(() => kept.MakeOwn(world.FindUuid(Uuid.Parse(Hand)).Id)), "what is no instance cannot be made the scene's own");

        // A part is written by itself with all it has here, and nothing of the world is otherwise for it.
        var untouched = Encoding.UTF8.GetString(Scene.Save(world, saving));
        foreach (var part in (string[])[bulbHere, InsideOf(FirstDesk, SpareLamp), InsideOf(FirstDesk, SpareLamp, Bulb)])
        {
            var alone = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = world.FindUuid(Uuid.Parse(part)).Id, Indent = saving.Indent, Resources = saving.Resources }));
            using var other = new GameWorld();
            Scene.Load(other, Encoding.UTF8.GetBytes(alone), new SceneLoadOptions { Files = options.Files, Resources = options.Resources, Problems = [] }, "part.json");
            var found = AllIn(other);
            Check(found.ContainsKey(part) && found.All(each => before[each.Key].Replace("\"here\"", "") == each.Value.Replace("\"here\"", "") || each.Value.Contains("Follows")), $"a part written by itself is what it is here: {alone}");
            Check(part != InsideOf(FirstDesk, SpareLamp) || alone.Contains("\"instance\""), "and one that is an instance stays one");
        }
        Same(untouched, Encoding.UTF8.GetString(Scene.Save(world, saving)), "what is written after it is what was written before");

        // The variant's own things become the scene's, and it is an instance of what the variant was one of.
        kept.MakeOwn(lamp.Id);
        var once = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(kept.FileOf(lamp.Id) is { Path: "res://lamp.json", Inner: null } && !once.Contains("night-lamp"), "one level only: " + once);
        Check(once.Contains($"\"uuid\":\"{InsideOf(FirstDesk, Switch)}\"") && once.Contains($"\"lights\": \"{bulbHere}\""), "what no code here knows points where it did: " + once);
        SameAgain(once, "a variant made the scene's own is what it was, read again");

        kept.MakeOwn(lamp.Id);
        var twice = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(kept.FileOf(lamp.Id) is null && kept.InstanceAround(world.FindUuid(Uuid.Parse(bulbHere)).Id).IsNone, "then it is no instance");
        var spare = world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, SpareLamp)));
        Check(kept.InstanceOf(spare.Id) is not null && kept.InstanceAround(spare.Id).IsNone && twice.Split("\"instance\"").Length == 2, "the one inside stays one: " + twice);
        SameAgain(twice, "and is whole without the file");

        kept.MakeOwn(spare.Id);
        var whole = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(!whole.Contains("\"instance\"") && !whole.Contains("\"changes\""), "nothing is left of any file: " + whole);
        SameAgain(whole, "and all is there");

        void SameAgain(string saved, string what)
        {
            SameWorld(before, world, what + ", in the world it is in");
            using var again = new GameWorld();
            Scene.Load(again, Encoding.UTF8.GetBytes(saved), options, "level.json");
            SameWorld(before, again, what);
            Same(saved, Encoding.UTF8.GetString(Scene.Save(again, saving)), "written again it is the same to the byte");
        }
    }

    private static void SpawnedWhileRunning(GameFiles files, ResourceManager resources, SceneLoadOptions options, SceneSaveOptions saving)
    {
        using var world = new GameWorld();
        var shelf = world.Spawn();
        var lamp = Scene.Spawn(world, files, "res://lamp.json", resources, shelf.Id);
        var other = Scene.Spawn(world, files, "res://lamp.json", resources);
        Check(lamp.Parent == shelf && lamp.Name == "Lamp" && lamp.FindPath("Bulb").IsAlive && lamp.Uuid != other.Uuid, "a prefab put into a world that runs, each with a name of its own");
        Check(lamp.InstancePath() == "res://lamp.json" && lamp.FindPath("Bulb").InstancePath() == "" && shelf.InstancePath() == "", "a script asks what it is an instance of");
        lamp.Get<Placed>().Value.Position = new Vector2(1, 40);
        var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(saved.Split("\"instance\"").Length == 3 && saved.Contains("\"Placed\":{\"y\":40}") && !saved.Contains("Bulb"), "it is saved as what is otherwise in it: " + saved);

        other.MakeOwn();
        lamp.FindPath("Bulb").MakeOwn();
        saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
        Check(other.InstancePath() == "" && saved.Split("\"instance\"").Length == 2 && saved.Contains("\"name\":\"Bulb\""), "one made its own is saved whole, and a part of one is left as it is: " + saved);
        var before = AllIn(world);
        using var again = new GameWorld();
        Scene.Load(again, Encoding.UTF8.GetBytes(saved), options, "saved.json");
        SameWorld(before, again, "a saved world with instances made while it ran, read again");
        Check(Throws<SceneException>(() => Scene.Spawn(world, files, "res://nowhere.json", resources)), "a prefab that is not there");
    }
}
