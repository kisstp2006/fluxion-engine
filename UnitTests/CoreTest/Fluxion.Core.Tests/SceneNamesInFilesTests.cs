// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Id;

/// <summary>An entity found by what a scene's file calls it, by one that the file is made for: whatever the world calls both, as an instance's
/// parts have other UUIDs in the world than in their file.</summary>
internal static partial class Program
{
    private const string House = "50000000-0000-4000-8000-000000000001", HouseDesk = "50000000-0000-4000-8000-000000000002", HouseNight = "50000000-0000-4000-8000-000000000003";
    private const string Village = "60000000-0000-4000-8000-000000000001", VillageHouse = "60000000-0000-4000-8000-000000000002";
    private const string VillageUid = "uid://60000000-0000-4000-8000-000000000009";

    private static void NamesInFiles()
    {
        var project = VariantProject();
        // A desk with a lamp on it, and a night lamp, which is a variant of the lamp, in a house: three files deep.
        File.WriteAllText(Path.Combine(project, "house.json"), $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{House}}", "name": "House" },
              { "uuid": "{{HouseDesk}}", "parent": "{{House}}", "name": "Desk", "instance": "res://desk.json" },
              { "uuid": "{{HouseNight}}", "parent": "{{House}}", "name": "Night", "instance": "res://night-lamp.json" } ] }
            """);
        // A scene that hangs from a layer as a file of its own, with a house in it.
        File.WriteAllText(Path.Combine(project, "village.json"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{Village}}", "name": "Well" }, { "uuid": "{{VillageHouse}}", "name": "House", "instance": "res://house.json" } ] }
            """);
        File.WriteAllText(Path.Combine(project, "village.json.uid"), VillageUid);
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        NamedInAPlainScene(options);
        NamedInTwoInstances(options);
        NamedInAVariant(options);
        NamedThreeFilesDeep(options);
        NamedInALayersOwnFile(options);
        NamedOnceMovedElsewhere(options);
        ManyNamesCostLittle(options);
        NamedInALayerThatComes();
    }

    /// <summary>Asks as <paramref name="near"/> for what a file calls <paramref name="inFile"/>, and holds what is found against the UUID it has in
    /// the world; empty for nothing.</summary>
    private static void FindsAsCalled(GameWorld world, string near, string inFile, string wanted, string what)
    {
        var from = world.FindUuid(Uuid.Parse(near));
        Check(from.IsAlive, $"{what}: the one that asks is there");
        var found = world.ModuleOrAdd<SceneKept>().FindAsFileCalls(from.Id, Uuid.Parse(inFile));
        var called = found.IsNone ? "" : world.Tree.UuidOf(found).ToString();
        Check(called == wanted, $"{what}: found {(called.Length == 0 ? "nothing" : called)}, not {(wanted.Length == 0 ? "nothing" : wanted)}");
    }

    private static void NamedInAPlainScene(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{Hand}}", "name": "Player" }, { "uuid": "{{Switch}}", "name": "Door" }, { "uuid": "{{FirstDesk}}", "instance": "res://desk.json" }""", options);
        FindsAsCalled(world, Hand, Switch, Switch, "a scene opened by itself calls its things as the world does");
        FindsAsCalled(world, Hand, Hand, Hand, "one asks for itself");
        FindsAsCalled(world, Hand, InsideOf(FirstDesk, DeskLamp, Bulb), InsideOf(FirstDesk, DeskLamp, Bulb), "a scene has a name for the parts of its instances");
        FindsAsCalled(world, Hand, Bulb, "", "what stands in no lamp knows of no bulb");
        FindsAsCalled(world, Hand, SecondDesk, "", "what is nowhere");
        var kept = world.Module<SceneKept>();
        Check(kept.FindAsFileCalls(world.FindUuid(Uuid.Parse(Hand)).Id, default).IsNone, "no name finds nothing");
        Check(kept.FindAsFileCalls(default, Uuid.Parse(Switch)) == world.FindUuid(Uuid.Parse(Switch)).Id, "asked by nobody, the world's own name is right");
        world.FindUuid(Uuid.Parse(Switch)).Despawn();
        world.Tree.Sweep();
        FindsAsCalled(world, Hand, Switch, "", "what was there and is gone");
    }

    private static void NamedInTwoInstances(SceneLoadOptions options)
    {
        using var world = Opened($$"""
            { "uuid": "{{FirstDesk}}", "instance": "res://desk.json" }, { "uuid": "{{SecondDesk}}", "instance": "res://desk.json" }, { "uuid": "{{Hand}}", "parent": "{{InsideOf(SecondDesk, DeskLamp)}}", "name": "Hand" }
            """, options);
        foreach (var desk in (string[])[FirstDesk, SecondDesk])
        {
            var (lamp, bulb) = (InsideOf(desk, DeskLamp), InsideOf(desk, DeskLamp, Bulb));
            FindsAsCalled(world, desk, Desk, desk, "the instance is its file's root");
            FindsAsCalled(world, desk, DeskLamp, lamp, "an instance in the instance");
            FindsAsCalled(world, desk, InsideOf(DeskLamp, Bulb), bulb, "a part of that one, as the outer file calls it");
            FindsAsCalled(world, bulb, InsideOf(DeskLamp, Shade), InsideOf(desk, DeskLamp, Shade), "asked by a part, as the outer file calls it");
            FindsAsCalled(world, bulb, Shade, InsideOf(desk, DeskLamp, Shade), "and as its own file does");
            FindsAsCalled(world, bulb, LampRoot, lamp, "the root of its own file");
            FindsAsCalled(world, lamp, Bulb, bulb, "asked by the inner instance");
            FindsAsCalled(world, bulb, Desk, desk, "the root of the outer file");
            FindsAsCalled(world, desk, Bulb, "", "a name of the inner file alone is none in the outer one");
        }
        FindsAsCalled(world, Hand, Bulb, InsideOf(SecondDesk, DeskLamp, Bulb), "what the scene hangs in an instance is near its parts too");
        FindsAsCalled(world, Hand, FirstDesk, FirstDesk, "and knows the scene's names");
    }

    private static void NamedInAVariant(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{FirstDesk}}", "instance": "res://night-lamp.json" }, { "uuid": "{{SecondDesk}}", "instance": "res://lamp.json" }""", options);
        var bulb = InsideOf(FirstDesk, Bulb);
        FindsAsCalled(world, FirstDesk, LampRoot, FirstDesk, "the root as the file calls it that the variant is of");
        FindsAsCalled(world, FirstDesk, NightLamp, FirstDesk, "and as the variant does");
        FindsAsCalled(world, FirstDesk, Bulb, bulb, "a part as the first file calls it");
        FindsAsCalled(world, FirstDesk, InsideOf(NightLamp, Bulb), bulb, "the same part as the variant calls it");
        FindsAsCalled(world, FirstDesk, Switch, InsideOf(FirstDesk, Switch), "what the variant adds");
        FindsAsCalled(world, InsideOf(FirstDesk, Switch), InsideOf(SpareLamp, Bulb), InsideOf(FirstDesk, SpareLamp, Bulb), "a part of an instance that the variant adds");
        FindsAsCalled(world, SecondDesk, InsideOf(NightLamp, Bulb), "", "what is of the first file alone has no names of the variant");
    }

    private static void NamedThreeFilesDeep(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{FirstDesk}}", "instance": "res://house.json" }, { "uuid": "{{SecondDesk}}", "instance": "res://house.json" }""", options);
        foreach (var house in (string[])[FirstDesk, SecondDesk]) NamedInAHouse(world, house);
    }

    private static void NamedInAHouse(GameWorld world, string house)
    {
        var (deepBulb, nightBulb) = (InsideOf(house, HouseDesk, DeskLamp, Bulb), InsideOf(house, HouseNight, Bulb));
        FindsAsCalled(world, house, InsideOf(HouseDesk, DeskLamp, Bulb), deepBulb, "as the house calls a bulb of a lamp on its desk");
        FindsAsCalled(world, deepBulb, InsideOf(DeskLamp, Shade), InsideOf(house, HouseDesk, DeskLamp, Shade), "as the desk calls a shade");
        FindsAsCalled(world, deepBulb, InsideOf(HouseNight, Bulb), nightBulb, "one part of the house asks for another");
        FindsAsCalled(world, nightBulb, InsideOf(NightLamp, Bulb), nightBulb, "as the variant calls it that stands in the house");
        FindsAsCalled(world, house, InsideOf(HouseNight, SpareLamp, Bulb), InsideOf(house, HouseNight, SpareLamp, Bulb), "a lamp in the variant in the house");
    }

    /// <summary>What a layer's own file makes keeps its UUIDs, and is a part of the layer: the instances in it still have names of their own.</summary>
    private static void NamedInALayersOwnFile(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{Cellar}}", "name": "Far away", "SceneLayer": { "scene": "{{VillageUid}}", "load": "always" } }""", options);
        FindsAsCalled(world, VillageHouse, Village, Village, "in the layer's own file");
        NamedInAHouse(world, VillageHouse);
    }

    /// <summary>A game hangs a part of an instance elsewhere, as a sword from a rack in a hand: it knows its own all the same.</summary>
    private static void NamedOnceMovedElsewhere(SceneLoadOptions options)
    {
        using var world = Opened($$"""{ "uuid": "{{FirstDesk}}", "instance": "res://house.json" }, { "uuid": "{{Hand}}", "name": "Hand" }""", options);
        var (lamp, shade) = (InsideOf(FirstDesk, HouseDesk, DeskLamp), InsideOf(FirstDesk, HouseDesk, DeskLamp, Shade));
        world.FindUuid(Uuid.Parse(shade)).SetParent(world.FindUuid(Uuid.Parse(Hand)));
        FindsAsCalled(world, shade, Bulb, InsideOf(FirstDesk, HouseDesk, DeskLamp, Bulb), "what was taken out of its lamp still finds the lamp's bulb");
        FindsAsCalled(world, shade, InsideOf(HouseDesk, DeskLamp), lamp, "and what the house calls so");
        FindsAsCalled(world, FirstDesk, InsideOf(HouseDesk, DeskLamp, Shade), shade, "and the house finds it where it is");
    }

    private static void NamedInALayerThatComes()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        Scene.Load(world, files.ReadBytes("res://level.json"), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "level.json");
        var layers = world.Module<SceneLayers>();
        var (player, palm, bed) = (world.FindUuid(Uuid.Parse(Player)), InsideOf(Island, Palm), InsideOf(Island, Hut, LampRoot));
        layers.AddViewpoint(player);
        world.Step();
        FindsAsCalled(world, Island, Palm, "", "a part of a layer that is away");
        FindsAsCalled(world, Island, InsideOf(Hut, LampRoot), "", "and a part of a layer in it");
        var layer = layers.Of(world.FindUuid(Uuid.Parse(Island)))!;
        for (var time = 0; time < 2; time++)
        {
            player.Get<Transform3D>().Value.Position = new Vector3(445, 0, 0);
            Check(RunsUntil(world, resources, () => layer.IsHere), "the layer comes: " + layer.State + layer.Error);
            FindsAsCalled(world, Island, Palm, palm, "is found once it has come, each time");
            FindsAsCalled(world, palm, InsideOf(Hut, LampRoot), "", "the layer inside is still away");
            player.Get<Transform3D>().Value.Position = new Vector3(508, 0, 0);
            Check(RunsUntil(world, resources, () => layers.Of(world.FindUuid(Uuid.Parse(InsideOf(Island, Hut))))!.IsHere), "the layer inside comes");
            FindsAsCalled(world, palm, InsideOf(Hut, LampRoot), bed, "and a part of the layer inside it, though it was asked for in vain before");
            player.Get<Transform3D>().Value.Position = default;
            Check(RunsUntil(world, resources, () => layer.State == LayerState.Away), "the layer goes");
            FindsAsCalled(world, Island, Palm, "", "and is not found once it is gone");
        }

        // Without time a layer is made step by step, and what is not shown yet is not found by what is.
        layers.MakingTime = TimeSpan.Zero;
        layer.IsWanted = true;
        var foundEarly = 0;
        Check(RunsUntil(world, resources, () =>
        {
            if (layer.State == LayerState.Making && !world.Module<SceneKept>().FindAsFileCalls(world.FindUuid(Uuid.Parse(Island)).Id, Uuid.Parse(Palm)).IsNone) foundEarly++;
            return layer.IsHere;
        }) && foundEarly == 0, $"a part of a layer that is not whole yet was found {foundEarly} times");
    }

    /// <summary>A thousand houses, each of which asks for a part three files deep, and for one that no file has.</summary>
    private static void ManyNamesCostLittle(SceneLoadOptions options)
    {
        const int Houses = 1000, MostMilliseconds = 1000;
        using var world = Opened(string.Join(", ", Enumerable.Repeat("""{ "instance": "res://house.json" }""", Houses)), options);
        var kept = world.Module<SceneKept>();
        var roots = ((Entity[])[.. world.Roots]).Select(static root => root.Id).ToArray();
        var (deep, nowhere) = (Uuid.Parse(InsideOf(HouseDesk, DeskLamp, Bulb)), Uuid.Parse(SecondDesk));
        // Its own work, not the clock: other programs may hold the machine meanwhile.
        var started = Environment.CpuUsage.TotalTime;
        foreach (var root in roots)
        {
            Check(world.Tree.UuidOf(kept.FindAsFileCalls(root, deep)).ToString() == InsideOf(world.Tree.UuidOf(root).ToString(), HouseDesk, DeskLamp, Bulb), "each house its own bulb");
            Check(kept.FindAsFileCalls(root, nowhere).IsNone, "and none has what no file has");
        }
        var first = (Environment.CpuUsage.TotalTime - started).TotalMilliseconds;
        started = Environment.CpuUsage.TotalTime;
        foreach (var root in roots) kept.FindAsFileCalls(root, nowhere);
        var again = (Environment.CpuUsage.TotalTime - started).TotalMilliseconds;
        Console.WriteLine($"{Houses} houses of {world.Entities.Count / Houses} entities each ask by a file's names: {first:0.0} ms, and again in vain {again:0.0} ms");
        Check(first < MostMilliseconds, $"{Houses} instances are asked in {first:0} ms of work");
    }
}
