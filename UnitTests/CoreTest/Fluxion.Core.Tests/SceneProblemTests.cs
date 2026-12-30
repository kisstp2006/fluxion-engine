// SPDX-License-Identifier: MIT OR Apache-2.0
// Scenes that are wrong and open all the same, as a tool opens them: each
// fault listed with its place and the rest right, the first thrown where no
// list is given, and scenes read with none of the game's code run.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Faulty;
using Fluxion.Core.Tests.Renamed;
using Fluxion.Core.Tests.Scenes;

namespace Fluxion.Core.Tests.Faulty
{
    public sealed class Refuses : Script
    {
        public static int Made;

        public Refuses()
        {
            Made++;
            throw new InvalidOperationException("not today");
        }
    }

    public sealed class Bearer : Script
    {
        public int Weight = 1;
        public Hinge Hinge;
        public List<int> Loads = [1];
    }
}

internal static partial class Program
{
    private const string FirstUuid = "11111111-1111-4111-8111-111111111111", SecondUuid = "22222222-2222-4222-8222-222222222222",
        ThirdUuid = "33333333-3333-4333-8333-333333333333", NobodyUuid = "99999999-9999-4999-8999-999999999999";
    private static readonly string BearerType = typeof(Bearer).FullName!, RefusesType = typeof(Refuses).FullName!;

    private static void FaultsListed()
    {
        var project = NewFolder("faulty-scenes");
        File.WriteAllText(Path.Combine(project, "part.json"), """
            { "fluxion_scene": 3, "entities": [ { "uuid": "12121212-1212-4121-8121-121212121212", "name": "part", "Placed": { "x": 1, "turn": "far" } } ] }
            """);
        File.WriteAllText(Path.Combine(project, "torn.json"), "{ \"fluxion_scene\": 3, \"entities\": [ { \"name\": ");
        var scene = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstUuid}}", "name": "first", "groups": [ "good", 5 ],
                "Placed": { "x": "far", "y": 2, "scale_x": 3, "wobble": 1 },
                "Gateway": { "opening": 40, "hinge": { "turn": "round", "rusty": true, "squeaks": 1 }, "weather": "hail" },
                "Look": { "picture": "uid://{{NobodyUuid}}", "layer": 4 },
                "Follows": { "target": "{{NobodyUuid}}" }, "Marked": 3, "Unheard": { "of": 1 } },
              { "uuid": "{{SecondUuid}}", "parent": "{{NobodyUuid}}", "name": "second",
                "scripts": [ { "type": "{{BearerType}}", "Weight": "heavy", "Hinge": { "Turn": 2, "Rusty": 7 }, "Loads": [ 1, "x" ], "Gone": 1, "enabled": false },
                  { "type": "Game.Lost", "Kept": 1 }, { "type": "{{RefusesType}}", "Kept": 2 }, "none", { "type": "{{BearerType}}", "Weight": 9 } ] },
              7,
              { "uuid": "{{ThirdUuid}}", "parent": "{{ThirdUuid}}", "name": "third" },
              { "uuid": "{{FirstUuid}}", "name": "twin" },
              { "uuid": 3, "name": "no name of its own", "enabled": "yes" },
              { "uuid": "44444444-4444-4444-8444-444444444444", "name": "missing", "instance": "res://nowhere.json", "Placed": { "x": 6 } },
              { "uuid": "55555555-5555-4555-8555-555555555555", "parent": "44444444-4444-4444-8444-444444444444", "name": "torn", "instance": "res://torn.json" },
              { "uuid": "66666666-6666-4666-8666-666666666666", "name": "whole", "instance": "res://part.json" }
            ] }
            """;
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = TestWorld();
        var warnings = Log.WarningCount;
        var problems = new List<SceneProblem>();
        var roots = Scene.Load(world, Encoding.UTF8.GetBytes(scene), new SceneLoadOptions { Files = files, Resources = resources, Problems = problems }, "faulty.json");

        string[] expected =
        [
            "/entities/2 WrongValue", "/entities/5/uuid WrongValue", "/entities/4/uuid WrongValue", "/entities/6/instance MissingFile", "/entities/7/instance MissingFile",
            "res://part.json: /entities/0/Placed/turn WrongValue",
            "/entities/0/groups WrongValue", "/entities/0/Placed/x WrongValue", "/entities/0/Placed/wobble UnknownField",
            "/entities/0/Gateway/hinge/turn WrongValue", "/entities/0/Gateway/hinge/squeaks UnknownField", "/entities/0/Gateway/weather WrongValue",
            "/entities/0/Look/picture MissingFile", "/entities/0/Follows/target MissingEntity", "/entities/0/Marked WrongValue", "/entities/0/Unheard UnknownComponent",
            "/entities/1/parent MissingEntity", "/entities/1/scripts/0/Weight WrongValue", "/entities/1/scripts/0/Hinge/Rusty WrongValue", "/entities/1/scripts/0/Loads WrongValue",
            "/entities/1/scripts/0/Gone UnknownField", "/entities/1/scripts/1 UnknownScript", "/entities/1/scripts/2 FailedScript",
            "/entities/1/scripts/3 WrongValue", "/entities/3/parent WrongValue", "/entities/5/enabled WrongValue",
        ];
        var listed = problems.Select(problem => $"{problem.Place} {problem.Kind}").ToList();
        Check(listed.SequenceEqual(expected), "each fault with its place, in order:\n" + string.Join("\n", problems));
        Check(problems.Single(problem => problem.Place == "/entities/0/Placed/x") is { Message: "Expected a number" } wrong && wrong.Entity.ToString() == FirstUuid, "what is wrong, and with which entity");
        Check(problems.Single(problem => problem.Kind == SceneProblemKind.FailedScript).Message.Contains("not today"), "what a constructor said");
        Check(problems.Single(problem => problem.Place == "/entities/6/instance").Message.StartsWith("The instanced scene 'res://nowhere.json' could not be read"), "which file is missing");
        Check(Log.WarningCount == warnings, "and nothing said twice, in the log too");

        var first = world.FindByName("first");
        Check(roots.Count == 7 && first.Uuid.ToString() == FirstUuid && world.Tree.GroupsOf(first.Id).ToArray().SequenceEqual(["good"]), "the rest opens");
        Check(first.Get<Placed>().Value is { Position: { X: 0, Y: 2 }, Scale: { X: 3, Y: 1 } }, "a wrong value leaves its field's default, and the others are read");
        Check(first.Get<Gateway>().Value is { Opening: 40, Weather: Weather.Clear, Hinge: { Turn: 0, Rusty: true } }, "in a struct's value too");
        Check(first.Get<Look>().Value is { Layer: 4 } look && !look.Picture.IsNone && !first.Has<Marked>(), "a missing file's id is kept");
        var second = world.FindByName("second");
        var bearer = second.GetScript<Bearer>()!;
        Check(second.Scripts.Count == 2 && bearer is { Weight: 1, Hinge: { Turn: 2, Rusty: false }, Loads: [1], Enabled: false } && second.Scripts[1] is Bearer { Weight: 9 }, "the scripts there are");
        Check(world.FindByName("third").Parent.IsNone && world.FindByName("twin").Uuid.ToString() != FirstUuid, "one that hangs from itself is a root, and a second of a UUID has its own");
        var missing = world.FindByName("missing");
        Check(missing.Uuid.ToString() == "44444444-4444-4444-8444-444444444444" && missing.Get<Placed>().Value.Position.X == 6 && world.FindByName("torn").Parent == missing,
              "an instance that is not there is an empty entity with its UUID, its name and its children");
        Check(world.FindByName("whole").Get<Placed>().Value.Position.X == 1, "and one that has a fault is there but for it");
        var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = resources, Indent = 0 }));
        Check(saved.Contains("\"instance\":\"res://nowhere.json\"") && saved.Contains("\"Unheard\":{ \"of\": 1 }") && saved.Contains("\"Kept\": 1 }") && saved.Contains("\"Kept\": 2 }"),
              "what could not be made is written back as it was: " + saved);

        using var strict = TestWorld();
        var thrown = Catch<SceneException>(() => Scene.Load(strict, Encoding.UTF8.GetBytes(scene), new SceneLoadOptions { Files = files, Resources = resources }, "faulty.json"));
        Check(thrown?.Message == "faulty.json: /entities/2: Expected an entity object" && strict.Entities.Count == 0, "with no list the first is thrown: " + thrown?.Message);
        foreach (var none in (string[])["", "[]", "{ \"fluxion_scene\": 2 }", "{ \"fluxion_scene\": 3, \"entities\": [ {", "{ \"fluxion_scene\": 3, \"entities\": 4 }"])
            Check(Throws<SceneException>(() => Scene.Load(strict, Encoding.UTF8.GetBytes(none), new SceneLoadOptions { Problems = problems })), "what is no scene is thrown all the same: " + none);
    }

    /// <summary>A game opens a scene with a script that is wrong: what does not fit has its default, and each fault is said once.</summary>
    private static void WrongScriptsPlayed()
    {
        const string Doors = "{ \"uuid\": \"" + SecondUuid + "\", \"name\": \"door\", ";
        var project = NewFolder("wrong-scripts");
        File.WriteAllText(Path.Combine(project, "door.json"), $$"""
            { "fluxion_scene": 3, "entities": [ {{Doors}} "scripts": [
              { "Weight": "heavy", "type": "{{BearerType}}", "Hinge": { "Turn": 2, "Rusty": 7 }, "Loads": [ 4, "x" ], "enabled": "no", "pause": "sometimes" },
              { "type": "{{RefusesType}}", "Kept": 2 }, { "type": "{{BearerType}}", "Weight": 9 } ] } ] }
            """);
        var scene = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstUuid}}", "name": "gate", "instance": "res://door.json", "scripts": [ { "type": "{{BearerType}}", "Weight": 3 }, { "type": "{{BearerType}}", "Weight": [] } ] },
              { "uuid": "{{ThirdUuid}}", "name": "last", "scripts": [ { "type": "{{BearerType}}", "Weight": 5 } ] } ] }
            """;
        using var files = new GameFiles(project, TestUserFolder);
        using var world = TestWorld();
        var log = new Errors();
        var said = log.Said;
        Log.AddWriter(log);
        try
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), new SceneLoadOptions { Files = files }, "level.json");
            var gate = world.FindByName("gate");
            Check(gate.Scripts.Count == 2 && gate.Scripts[0] is Bearer { Weight: 3, Hinge: { Turn: 2, Rusty: false }, Loads: [1], Enabled: true } && gate.Scripts[1] is Bearer { Weight: 9 } && world.FindByName("last").GetScript<Bearer>() is { Weight: 5 },
                "what fits is read, and the rest has its default or what the instance's own scene gave it");
            string[] wanted = ["door.json: /entities/0/scripts/0/Weight: ", "/scripts/0/Hinge/Rusty: ", "/scripts/0/Loads: ", "/scripts/0/enabled: ", "/scripts/0/pause: ", "/scripts/1: The constructor of ", "level.json: /entities/0/scripts/1/Weight: "];
            Check(said.Count == wanted.Length && wanted.Zip(said).All(pair => pair.Second.Contains(pair.First)) && said[0].Contains("door (") && said[0].Contains("Bearer") && said[5].Contains("not today"), "with the scene, the thing, the script and the field: " + string.Join("\n", said));
            Check(Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions())).Contains("last") && world.Module<SceneKept>().UnknownScriptsOf(gate.Id) is [var kept] && kept.Contains("\"Kept\": 2"), "a script that was not made is kept as its text");
            Scene.Load(world, files.ReadBytes("res://door.json"), new SceneLoadOptions { Files = files, Instance = EntityTree.NewUuid() }, "res://door.json");
            Check(said.Count == wanted.Length, "and not said again when the scene is made once more: " + string.Join("\n", said));
        }
        finally
        {
            Log.RemoveWriter(log);
        }
    }

    private static void ReadWithoutCode()
    {
        var project = NewFolder("codeless-scenes");
        File.WriteAllText(Path.Combine(project, "part.json"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "12121212-1212-4121-8121-121212121212", "name": "part", "Placed": { "x": 1, "turn": 2 },
              "scripts": [ { "type": "{{RefusesType}}", "Weight": 1, "Hinge": { "Turn": 1 } }, { "type": "{{BearerType}}" } ] } ] }
            """);
        var scene = $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{FirstUuid}}", "name": "first", "Placed": { "x": 3 }, "Unheard": { "of": 1 }, "Marked": {},
                "scripts": [ { "type": "{{RefusesType}}", "Kept": 2 }, { "type": "{{BearerType}}", "Weight": "heavy" } ] },
              { "uuid": "{{SecondUuid}}", "name": "second", "instance": "res://part.json", "Placed": { "turn": 5 },
                "scripts": [ { "type": "{{RefusesType}}", "Hinge": { "Rusty": true } } ] }
            ] }
            """;
        using var files = new GameFiles(project, TestUserFolder);
        using var world = TestWorld();
        var problems = new List<SceneProblem>();
        Refuses.Made = 0;
        // This assembly once more, as a game's code is loaded: its components then stand for their names until it goes.
        var game = new AssemblyLoadContext("game", isCollectible: true);
        var code = game.LoadFromAssemblyPath(Assembly.GetExecutingAssembly().Location);
        RuntimeHelpers.RunModuleConstructor(code.ManifestModule.ModuleHandle);
        Check(SceneComponents.Find("Placed")!.Type.Assembly == code, "the game's components are here");
        Scene.Load(world, Encoding.UTF8.GetBytes(scene), new SceneLoadOptions { Files = files, Problems = problems, WithoutCode = true });

        var kept = world.Module<SceneKept>();
        var first = world.FindByName("first");
        Check(problems.Count == 0 && Refuses.Made == 0 && first.Scripts.Count == 0, "no script is made: " + string.Join("\n", problems));
        Check(kept.UnknownOf(first.Id).Select(held => held.Key).SequenceEqual(["Placed", "Unheard", "Marked"]) && kept.UnknownOf(first.Id)[0].Value == "{ \"x\": 3 }",
              "a component of the game's is kept as its text, in order");
        Check(kept.UnknownScriptsOf(first.Id).SequenceEqual([$$"""{ "type": "{{RefusesType}}", "Kept": 2 }""", $$"""{ "type": "{{BearerType}}", "Weight": "heavy" }"""]), "and so its scripts");
        var second = world.FindByName("second");
        Check(kept.UnknownOf(second.Id).Single() is { Key: "Placed", Value: """{"x":1,"turn":5}""" }, "an instance's is given over its own scene's, field by field");
        Check(kept.UnknownScriptsOf(second.Id) is [var refuses, var bearer] && refuses == "{\"type\":\"" + RefusesType + "\",\"Weight\":1,\"Hinge\":{\"Turn\":1,\"Rusty\":true}}" && bearer.Contains(BearerType),
              "and its scripts, one of a type for one of that type");
        var saved = Scene.Save(world);
        using var again = TestWorld();
        Scene.Load(again, saved, new SceneLoadOptions { Files = files, WithoutCode = true });
        static string Packed(byte[] json) => string.Concat(Encoding.UTF8.GetString(json).Where(letter => !char.IsWhiteSpace(letter)));
        Check(Packed(Scene.Save(again)) == Packed(saved), "and all of it is written back, the same however often");
        game.Unload();
        Check(SceneComponents.Find("Placed")!.Type == typeof(Placed), "once it goes they are the test's own again");
    }
}
