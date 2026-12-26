// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Id;

namespace Fluxion.Core.Tests.Scenes
{
    public sealed class Hums : Script
    {
        public int Pitch = 1;
        public string Tune = "low";
    }

    public sealed class Blinks : Script
    {
        public float Pause_ = 2;
    }
}

/// <summary>What a scene changes inside an instance: written as the changed fields alone, by each part's UUID with its path
/// beside it, and read back.</summary>
internal static partial class Program
{
    private const string LampRoot = "11111111-1111-4111-8111-111111111111", Bulb = "22222222-2222-4222-8222-222222222222", Shade = "33333333-3333-4333-8333-333333333333";
    private const string Desk = "44444444-4444-4444-8444-444444444444", DeskLamp = "55555555-5555-4555-8555-555555555555";
    private const string FirstDesk = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", SecondDesk = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", Hand = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";

    /// <summary>A lamp with a bulb and a shade, and a desk with a lamp on it whose bulb the desk changes, points at and hangs a
    /// tag from.</summary>
    private static string LampProject()
    {
        var project = NewFolder("changed-instances");
        File.WriteAllText(Path.Combine(project, "lamp.json"), $$"""
            {
              "fluxion_scene": 3,
              "entities": [
                { "uuid": "{{LampRoot}}", "name": "Lamp", "Placed": { "x": 1, "y": 2 }, "Marked": {} },
                { "uuid": "{{Bulb}}", "parent": "{{LampRoot}}", "name": "Bulb", "groups": ["lights", "warm"], "Placed": { "x": 5 }, "Marked": {},
                  "Follows": { "target": "{{LampRoot}}", "_distance": 7 },
                  "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.Hums", "Pitch": 3 }, { "type": "Fluxion.Core.Tests.Scenes.Hums", "Pitch": 4 }, { "type": "Fluxion.Core.Tests.Scenes.Blinks" } ] },
                { "uuid": "{{Shade}}", "parent": "{{LampRoot}}", "name": "Shade", "enabled": false, "Placed": {} }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(project, "desk.json"), $$"""
            {
              "fluxion_scene": 3,
              "entities": [
                { "uuid": "{{Desk}}", "name": "Desk", "Follows": { "target": "{{InsideOf(DeskLamp, Bulb)}}" } },
                { "uuid": "{{DeskLamp}}", "parent": "{{Desk}}", "name": "Lamp on desk", "instance": "res://lamp.json",
                  "changes": [ { "uuid": "{{InsideOf(DeskLamp, Bulb)}}", "path": "Bulb", "Placed": { "y": 6 } } ] },
                { "uuid": "66666666-6666-4666-8666-666666666666", "parent": "{{InsideOf(DeskLamp, Bulb)}}", "name": "Tag" }
              ]
            }
            """);
        return project;
    }

    private static string InsideOf(string instance, params ReadOnlySpan<string> steps)
    {
        var uuid = Uuid.Parse(instance);
        foreach (var step in steps) uuid = Uuid.FromName(uuid, Uuid.Parse(step).ToByteArray());
        return uuid.ToString();
    }

    private static void ChangesInsideInstances()
    {
        using var files = new GameFiles(LampProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        var saving = new SceneSaveOptions { Resources = resources };
        var plain = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstDesk}}", "instance": "res://desk.json" }, { "uuid": "{{SecondDesk}}", "name": "Other desk", "instance": "res://desk.json" } ] }
            """;
        string saved;
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(plain), options, "level.json");
            var bulb = world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp, Bulb)));
            var desk = world.FindUuid(Uuid.Parse(FirstDesk));
            Check(!bulb.IsNone && bulb.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Position == new System.Numerics.Vector2(5, 6), "a scene inside a scene inside a scene is changed by the one that holds it");
            Check(desk.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target == bulb.Id && bulb.FindPath("Tag").IsAlive,
                "what a file points at and hangs in its own instance is found where the file is an instance itself");
            var (kept, lampOnDesk) = (world.ModuleOrAdd<SceneKept>(), world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp))));
            Check(kept.UuidInFileOf(desk.Id, bulb.Id) == Uuid.Parse(InsideOf(DeskLamp, Bulb)) && kept.UuidInFileOf(lampOnDesk.Id, bulb.Id) == Uuid.Parse(Bulb) && kept.UuidInFileOf(desk.Id, lampOnDesk.Id) == Uuid.Parse(DeskLamp),
                "a part is known by what each of the files it comes through calls it");
            Check(kept.UuidInFileOf(desk.Id, desk.Id) == Uuid.Parse(Desk) && kept.UuidInFileOf(bulb.Id, desk.Id) is null && kept.UuidInFileOf(world.FindUuid(Uuid.Parse(SecondDesk)).Id, bulb.Id) is null, "the instance itself is the root there, and what is no part of it has no name in its file");
            var allOfBulb = SceneParts.All(bulb);
            Check(allOfBulb.Contains("\"name\":\"Bulb\"") && allOfBulb.Contains("\"groups\":[\"lights\",\"warm\"]") && allOfBulb.Contains("\"x\":5") && allOfBulb.Contains("\"y\":6") && allOfBulb.Contains("\"_distance\":7")
                  && allOfBulb.Contains(FirstDesk) == false && allOfBulb.Contains(InsideOf(FirstDesk, DeskLamp)) && allOfBulb.Contains("\"Pitch\":4") && !allOfBulb.Contains("enabled\":false"), "all that a part has, from each file it comes through: " + allOfBulb);
            Check(SceneParts.All(world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp, Shade)))).Contains("\"enabled\":false"), "a part that its file switches off");

            var before = world.Entities.Count;
            var untouched = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(world.Entities.Count == before && !untouched.Contains("changes") && untouched.Contains("\"name\": \"Other desk\"") && !untouched.Contains("\"name\": \"Desk\""),
                "an instance nothing was changed in is its file alone, and saving leaves the world as it was: " + untouched);

            var placed = bulb.Get<Fluxion.Core.Tests.Scenes.Placed>();
            placed.Value.Position.X = 0;
            bulb.Remove<Fluxion.Core.Tests.Scenes.Marked>();
            bulb.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target = default;
            bulb.Add(new Fluxion.Core.Tests.Scenes.Look { Layer = 9 });
            bulb.Groups.Remove("warm");
            bulb.Groups.Add("cold");
            bulb.Name = "Bright bulb";
            var hums = bulb.Scripts.OfType<Fluxion.Core.Tests.Scenes.Hums>().ToList();
            hums[1].Tune = "high";
            bulb.GetScript<Fluxion.Core.Tests.Scenes.Blinks>()!.Remove();
            var shade = world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp, Shade)));
            shade.Enabled = true;
            shade.AddScript(new Fluxion.Core.Tests.Scenes.Blinks { Pause_ = 5 });
            var hand = world.Spawn(new Fluxion.Core.Tests.Scenes.Follows { Target = shade.Id });
            world.Tree.TrySetUuid(hand.Id, Uuid.Parse(Hand));
            hand.SetParent(bulb);
            world.FindUuid(Uuid.Parse(InsideOf(SecondDesk, DeskLamp, Shade))).Despawn();
            saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
        }
        Check(saved.Contains($"\"uuid\": \"{InsideOf(FirstDesk, DeskLamp, Bulb)}\"") && saved.Contains("\"path\": \"Lamp on desk/Bulb\"") && saved.Contains("\"x\": 0")
              && !saved.Contains("\"y\"") && !saved.Contains("\"_distance\"") && !saved.Contains("\"Pitch\""), "a part by its UUID and its path, and the changed fields alone: " + saved);
        Check(saved.Contains("\"removed_groups\"") && saved.Contains("\"Fluxion.Core.Tests.Scenes.Blinks\"") && saved.Contains("\"deleted\": true"), "what is taken off is named: " + saved);

        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(saved), options, "level.json");
            var bulb = world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp, Bulb)));
            var shade = world.FindUuid(Uuid.Parse(InsideOf(FirstDesk, DeskLamp, Shade)));
            Check(bulb.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Position == new System.Numerics.Vector2(0, 6) && !bulb.Has<Fluxion.Core.Tests.Scenes.Marked>() && bulb.Get<Fluxion.Core.Tests.Scenes.Look>().Value.Layer == 9
                  && bulb.Get<Fluxion.Core.Tests.Scenes.Follows>().Value is { Distance: 7, Target.IsNone: true }, "fields put back to their defaults, a component taken off, one added, a link emptied: " + bulb.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Position + bulb.Has<Fluxion.Core.Tests.Scenes.Marked>() + bulb.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Distance + bulb.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target);
            Check(bulb.Name == "Bright bulb" && bulb.Groups.Contains("cold") && bulb.Groups.Contains("lights") && !bulb.Groups.Contains("warm"), "a name and groups");
            var hums = bulb.Scripts.OfType<Fluxion.Core.Tests.Scenes.Hums>().ToList();
            Check(hums is [{ Pitch: 3, Tune: "low" }, { Pitch: 4, Tune: "high" }] && bulb.GetScript<Fluxion.Core.Tests.Scenes.Blinks>() is null, "the second script of a type changed, another taken off");
            Check(shade.Enabled && shade.GetScript<Fluxion.Core.Tests.Scenes.Blinks>()?.Pause_ == 5, "a part switched on again, with a script of its own");
            var hand = world.FindUuid(Uuid.Parse(Hand));
            Check(hand.Parent == bulb && hand.Get<Fluxion.Core.Tests.Scenes.Follows>().Value.Target == shade.Id, "a child hung in the instance, which points at a part");
            Check(world.FindUuid(Uuid.Parse(InsideOf(SecondDesk, DeskLamp, Shade))).IsNone && world.FindUuid(Uuid.Parse(InsideOf(SecondDesk, DeskLamp, Bulb))).IsAlive, "a deleted part");
            Check(Encoding.UTF8.GetString(Scene.Save(world, saving)) == saved, "written again it is the same to the byte");

            // The same scene a second time in the world, where every UUID is taken.
            var again = Scene.Load(world, Encoding.UTF8.GetBytes(saved), options, "level.json");
            var secondBulb = again[0].FindPath("Lamp on desk/Bright bulb");
            Check(secondBulb.IsAlive && secondBulb != bulb && secondBulb.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Position.X == 0 && secondBulb.Children.Count == 2,
                "a scene read twice changes the parts of its own instances");
        }
        LostChanges(files, options, saving);
        ChangesOfWhatCannotBeRead();
        KeepsWhatIsLocked();
    }

    /// <summary>A file that is missing or broken for a while costs nothing of what a scene says of its instances.</summary>
    private static void ChangesOfWhatCannotBeRead()
    {
        var project = LampProject();
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        var lamp = Path.Combine(project, "lamp.json");
        var bulbUuid = InsideOf(FirstDesk, Bulb);
        var scene = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstDesk}}", "instance": "res://lamp.json", "removed": ["Marked"], "changes": [ { "uuid": "{{bulbUuid}}", "path": "Bulb", "Placed": { "y": 9 } }, { "uuid": "{{InsideOf(FirstDesk, Shade)}}", "path": "Shade", "deleted": true } ] },
              { "uuid": "{{Hand}}", "parent": "{{bulbUuid}}", "name": "Hand" } ] }
            """;
        var saving = new SceneSaveOptions { Resources = resources };
        SceneLoadOptions Listing() => new() { Files = files, Resources = resources, Problems = [] };
        string wanted, broken, missing;
        var text = File.ReadAllText(lamp);
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), Listing(), "level.json");
            wanted = Encoding.UTF8.GetString(Scene.Save(world, saving));
            File.WriteAllText(lamp, "{ half a file");
            broken = Encoding.UTF8.GetString(Scene.Save(world, saving));
        }
        File.Delete(lamp);
        using (var world = new GameWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), Listing(), "level.json");
            missing = Encoding.UTF8.GetString(Scene.Save(world, saving));
        }
        File.WriteAllText(lamp, text);
        foreach (var (saved, when) in ((string, string)[])[(missing, "is missing"), (broken, "was broken since")])
        {
            using var world = new GameWorld();
            Scene.Load(world, Encoding.UTF8.GetBytes(saved), Listing(), "level.json");
            Same(wanted, Encoding.UTF8.GetString(Scene.Save(world, saving)), $"a scene saved while an instance's file {when} loses none of its changes, nor what hangs in it: {saved}");
        }

        using var moved = new GameWorld();
        Scene.Load(moved, Encoding.UTF8.GetBytes(scene), Listing(), "level.json");
        var hung = moved.Spawn();
        hung.SetParent(moved.FindUuid(Uuid.Parse(FirstDesk)));
        moved.FindUuid(Uuid.Parse(bulbUuid)).SetParent(hung);
        var warnings = Log.WarningCount;
        Scene.Save(moved, saving);
        Check(Log.WarningCount == warnings + 1, "a part hung elsewhere in its instance, which no scene can say, is said");
    }

    private static void LostChanges(GameFiles files, SceneLoadOptions options, SceneSaveOptions saving)
    {
        const string Change = """{ "uuid": "77777777-7777-4777-8777-777777777777", "path": "Arm/Old bulb", "Placed": { "x": 3 } }""";
        var scene = $$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{FirstDesk}}", "instance": "res://lamp.json", "changes": [ {{Change}} ] } ] }""";
        using var world = new GameWorld();
        var warnings = Log.WarningCount;
        Scene.Load(world, Encoding.UTF8.GetBytes(scene), options, "level.json");
        Check(Log.WarningCount == warnings + 1, "a change whose part is gone is said");
        var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = saving.Resources, Indent = 0 }));
        Check(saved.Contains(Change.Replace(" ", "").Replace("Oldbulb", "Old bulb")), "and kept: " + saved);
        var problems = new List<SceneProblem>();
        using var listed = new GameWorld();
        Scene.Load(listed, Encoding.UTF8.GetBytes(scene), new SceneLoadOptions { Files = files, Resources = saving.Resources, Problems = problems }, "level.json");
        Check(problems is [{ Kind: SceneProblemKind.MissingEntity, Place: "/entities/0/changes/0" }], "and listed: " + string.Join("; ", problems));

        using var still = new GameWorld();
        var withoutCode = new SceneLoadOptions { Files = files, Resources = saving.Resources, Problems = [], WithoutCode = true };
        var bulbUuid = InsideOf(FirstDesk, Bulb);
        var tuned = $$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{FirstDesk}}", "instance": "res://lamp.json", "changes": [ { "uuid": "{{bulbUuid}}", "path": "Bulb", "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.Hums", "Tune": "high" } ] } ] } ] }""";
        Scene.Load(still, Encoding.UTF8.GetBytes(tuned), withoutCode, "level.json");
        saved = Encoding.UTF8.GetString(Scene.Save(still, new SceneSaveOptions { Resources = saving.Resources, Indent = 0 }));
        Check(saved == tuned.Replace(" ", ""), "a world without the game's code keeps the changes to scripts as they are: " + saved);
    }

    /// <summary>A tool keeps in the file which entities a click in its view passes over.</summary>
    private static void KeepsWhatIsLocked()
    {
        var scene = $$"""{"fluxion_scene":3,"entities":[{"uuid":"{{FirstDesk}}","name":"Wall","locked":true,"icon":"Door"}]}""";
        var problems = new List<SceneProblem>();
        foreach (var options in (SceneLoadOptions[])[new(), new() { Problems = problems }, new() { Problems = problems, WithoutCode = true }])
        {
            using var world = new GameWorld();
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), options, "level.json");
            var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 }));
            Check(saved == scene, "a locked entity is written back as it was: " + saved);
        }
        Check(problems.Count == 0, "and is no fault: " + string.Join("; ", problems));
    }
}
