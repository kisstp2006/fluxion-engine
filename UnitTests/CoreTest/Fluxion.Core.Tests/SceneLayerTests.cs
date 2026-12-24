// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.Tests.Scenes;
using Fluxion.Core.World;
using Fluxion.Id;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Tests.Scenes
{
    /// <summary>Points at an entity from a script.</summary>
    public sealed class Watches : Script
    {
        public GameEntity Target;
        public int Seen;
    }

    public sealed class LandScript : Script { }
}

/// <summary>The layers of a scene: made when a viewpoint comes near, with the same UUIDs each time, and let go when it is far.</summary>
internal static partial class Program
{
    private const string IslandRoot = "10000000-0000-4000-8000-000000000001", Palm = "10000000-0000-4000-8000-000000000002", Hut = "10000000-0000-4000-8000-000000000003";
    private const string Island = "20000000-0000-4000-8000-000000000001", Flag = "20000000-0000-4000-8000-000000000002", LookOut = "20000000-0000-4000-8000-000000000003";
    private const string Cellar = "20000000-0000-4000-8000-000000000004", Player = "20000000-0000-4000-8000-000000000005", Port = "20000000-0000-4000-8000-000000000006";
    private const string CellarUid = "uid://40000000-0000-4000-8000-000000000001";
    private const string Barrel = "30000000-0000-4000-8000-000000000001", Rat = "30000000-0000-4000-8000-000000000002";

    private static string IslandProject()
    {
        var project = NewFolder("scene-layers");
        void Write(string name, string entities) => File.WriteAllText(Path.Combine(project, name), $$"""{ "fluxion_scene": 3, "entities": [ {{entities}} ] }""");
        Write("island.json", $$"""
            { "uuid": "{{IslandRoot}}", "name": "Island", "Marked": {}, "Transform3D": { "position": { "x": 3 } }, "groups": ["land"], "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.LandScript" } ] },
            { "uuid": "{{Palm}}", "parent": "{{IslandRoot}}", "name": "Palm", "Placed": { "x": 1, "y": 2 }, "Follows": { "target": "{{InsideOf(Hut, LampRoot)}}" } },
            { "uuid": "{{Hut}}", "parent": "{{IslandRoot}}", "name": "Hut", "instance": "res://hut.json", "SceneLayer": { "within": 5 }, "Transform3D": { "position": { "x": 10 } } }
            """);
        Write("hut.json", $$"""{ "uuid": "{{Shade}}", "name": "Hut" }, { "uuid": "{{LampRoot}}", "parent": "{{Shade}}", "name": "Bed", "Placed": {} }""");
        Write("cellar.json", $$"""{ "uuid": "{{Barrel}}", "name": "Barrel", "Placed": { "x": 3 } }, { "uuid": "{{Rat}}", "name": "Rat", "Follows": { "target": "{{Player}}" } }""");
        File.WriteAllText(Path.Combine(project, "cellar.json.uid"), CellarUid);
        Write("level.json", $$"""
            { "uuid": "{{Player}}", "name": "Player", "Transform3D": {} },
            { "uuid": "{{LookOut}}", "name": "Watcher", "Follows": { "target": "{{InsideOf(Island, Palm)}}", "_distance": 7 },
              "scripts": [ { "type": "Fluxion.Core.Tests.Scenes.Watches", "Target": "{{Flag}}", "Seen": 4 } ] },
            { "uuid": "{{Island}}", "name": "Far island", "instance": "res://island.json", "Transform3D": { "position": { "x": 500 } },
              "SceneLayer": { "within": 50, "beyond": 80, "size": { "x": 20, "y": 2, "z": 20 } },
              "changes": [ { "uuid": "{{InsideOf(Island, Palm)}}", "path": "Palm", "Placed": { "y": 6 } }, { "uuid": "{{InsideOf(Island, Hut, LampRoot)}}", "path": "Hut/Bed", "Placed": { "x": 8 } } ] },
            { "uuid": "{{Flag}}", "parent": "{{InsideOf(Island, Palm)}}", "name": "Flag", "Marked": {} },
            { "uuid": "{{Cellar}}", "name": "Cellar", "SceneLayer": { "scene": "{{CellarUid}}", "load": "by_code" } },
            { "uuid": "{{Port}}", "name": "Port", "instance": "res://hut.json", "Transform3D": { "position": { "x": -300 } }, "SceneLayer": { "within": 20, "from_start": true } }
            """);
        return project;
    }

    /// <summary>Runs frames until <paramref name="isSo"/>; false when it is not within a few seconds.</summary>
    private static bool RunsUntil(GameWorld world, ResourceManager resources, Func<bool> isSo)
    {
        const int MostSeconds = 20;
        for (var started = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(started).TotalSeconds < MostSeconds; Thread.Sleep(1))
        {
            resources.Update();
            world.Step();
            if (isSo()) return true;
        }
        return false;
    }

    private static void LayersComeAndGo()
    {
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        var saving = new SceneSaveOptions { Resources = resources };
        var whole = new SceneLoadOptions { Files = files, Resources = resources };
        var level = files.ReadBytes("res://level.json");
        string wholeText;
        using (var tool = new GameWorld())
        {
            Scene.Load(tool, level, whole, "level.json");
            Check(!tool.FindUuid(Uuid.Parse(Flag)).IsNone && !tool.FindUuid(Uuid.Parse(Rat)).IsNone && !tool.FindUuid(Uuid.Parse(InsideOf(Island, Hut, LampRoot))).IsNone,
                "a tool opens a scene with all its layers there");
            wholeText = Encoding.UTF8.GetString(Scene.Save(tool, saving));
            Check(!wholeText.Contains("Barrel"), "what a layer's own file has is not written with the scene");
        }

        using var world = new GameWorld();
        Scene.Load(world, level, new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "level.json");
        GameEntity Named(string uuid) => world.FindUuid(Uuid.Parse(uuid));
        var layers = world.Module<SceneLayers>();
        var (island, player, watcher) = (Named(Island), Named(Player), Named(LookOut));
        var layer = layers.Of(island)!;
        string SavedNow()
        {
            ref var placed = ref player.Get<Transform3D>().Value;
            var at = placed.Position;
            placed.Position = default;
            var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
            player.Get<Transform3D>().Value.Position = at;
            return Saved(saved, whole);
        }

        var heard = "";
        island.Connect((GameEntity _, in LayerCame _) => heard += "came ");
        island.Connect((GameEntity _, in LayerGoing _) => heard += "going ");
        layers.AddViewpoint(player);
        for (var frame = 0; frame < 5; frame++) world.Step();
        Check(island.IsAlive && island.Children.Count == 0 && !island.Has<Marked>() && island.Name == "Far island" && layer.State == LayerState.Away, "a far layer is its entity alone");
        Check(watcher.Get<Follows>().Value.Target.IsNone && watcher.GetScript<Watches>()!.Target.IsNone && Named(Flag).IsNone, "links into a layer are empty until it comes");
        Check(!Named(InsideOf(Port, LampRoot)).IsNone, "a layer from the start is there though nothing is near");
        Same(wholeText, SavedNow(), "a scene whose layers are away is saved whole");

        player.Get<Transform3D>().Value.Position = new Vector3(445, 0, 0);
        Check(RunsUntil(world, resources, () => layer.IsHere), "a layer comes when a viewpoint is near: " + layer.State + layer.Error);
        var palm = Named(InsideOf(Island, Palm));
        Check(!palm.IsNone && palm.Get<Placed>().Value.Position == new Vector2(1, 6) && Named(Flag).Parent == palm && island.Has<Marked>() && island.IsActive, "it has its parts by the same UUIDs, changed, with what hangs in them");
        Check(watcher.Get<Follows>().Value is var follows && follows.Target == palm.Id && watcher.GetScript<Watches>()! is { Seen: 4 } watches && watches.Target == Named(Flag), "the links into it are filled");
        Check(Named(InsideOf(Island, Hut, LampRoot)).IsNone && palm.Get<Follows>().Value.Target.IsNone, "a layer inside a layer waits for its own distance");
        Same(wholeText, SavedNow(), "a scene some of whose layers are there is saved the same");

        player.Get<Transform3D>().Value.Position = new Vector3(508, 0, 0);
        var hut = layers.Of(Named(InsideOf(Island, Hut)))!;
        Check(RunsUntil(world, resources, () => hut.IsHere) && Named(InsideOf(Island, Hut, LampRoot)) is { IsNone: false } bed && palm.Get<Follows>().Value.Target == bed.Id && bed.Get<Placed>().Value.Position.X == 8,
            "the layer inside comes too, and the change the scene makes in it");
        Same(wholeText, SavedNow(), "a scene whose layers have come is saved the same");

        player.Get<Transform3D>().Value.Position = new Vector3(425, 0, 0);
        for (var frame = 0; frame < 5; frame++) world.Step();
        Check(layer.IsHere && !hut.IsHere, "a layer stays until every viewpoint is beyond its distance");
        layer.Kept = "the chest is open";
        player.Get<Transform3D>().Value.Position = default;
        Check(RunsUntil(world, resources, () => layer.State == LayerState.Away) && !palm.IsAlive && Named(Flag).IsNone && island.IsAlive && !island.Has<Marked>() && !island.Groups.Contains("land"),
            "a far layer is let go, and its entity stays");
        world.Step();
        Check(watcher.Get<Follows>().Value is var emptied && emptied.Target.IsNone && watcher.GetScript<Watches>()!.Target.IsNone, "the links into it are emptied");
        Check(heard == "came going ", "its entity is told that it came and that it goes: " + heard);
        Same(wholeText, SavedNow(), "a scene whose layers have gone is saved whole");

        using (var readying = layers.ReadyAt(new Vector3(500, 0, 0)))
        {
            Check(RunsUntil(world, resources, () => readying.IsReady) && readying.Progress == 1 && layer.IsHere && Named(InsideOf(Island, Palm)).Get<Placed>().Value.Position.Y == 6, "a place is made ready before a jump, and the layer comes again as it was");
            Check((string)layer.Kept! == "the chest is open" && !palm.IsAlive, "what a game keeps of a layer outlasts it");
        }
        // One the game has given another target is the game's own.
        watcher.Get<Follows>().Value.Target = player.Id;
        Check(RunsUntil(world, resources, () => !layer.IsHere) && watcher.Get<Follows>().Value.Target == player.Id, "a link the game has changed is left alone");

        var cellar = layers.Of(Named(Cellar))!;
        cellar.IsWanted = true;
        Check(RunsUntil(world, resources, () => cellar.IsHere) && Named(Barrel).Parent == cellar.Entity && Named(Rat).Get<Follows>().Value.Target == player.Id, "a layer by code hangs a scene of its own, whose entities keep their UUIDs");
        cellar.IsWanted = false;
        Check(RunsUntil(world, resources, () => !cellar.IsHere) && Named(Barrel).IsNone && cellar.Entity.IsAlive, "and goes when the code says so");

        layers.MakingTime = TimeSpan.Zero;
        layer.IsWanted = true;
        var frames = 0;
        var wasHidden = true;
        Check(RunsUntil(world, resources, () => { frames += layer.State == LayerState.Making ? 1 : 0; wasHidden &= layer.IsHere || !AnyActive(island.Children); return layer.IsHere; }) && frames > 2 && wasHidden,
            $"without time a layer is made step by step, {frames} frames, and is hidden until all of it is there");
        LayersThatFailOrFall();
        ManyLayersCostLittle();
    }

    private static void LayersThatFailOrFall()
    {
        var project = IslandProject();
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        // The outer one goes by code while a viewpoint stands in the one inside it.
        Scene.Load(world, Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{Island}}", "name": "Island", "instance": "res://island.json", "SceneLayer": { "load": "by_code" }, "Transform3D": {} },
              { "uuid": "{{Port}}", "name": "Late", "instance": "res://late.json", "SceneLayer": { "load": "by_code" } },
              { "uuid": "{{Cellar}}", "name": "Edge", "instance": "res://hut.json", "Transform3D": { "position": { "x": -200 } }, "SceneLayer": { "within": 50 } } ] }
            """), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "level.json");
        var layers = world.Module<SceneLayers>();
        LoadedLayer Of(string uuid) => layers.Of(world.FindUuid(Uuid.Parse(uuid)))!;
        var walker = world.Spawn(Transform3D.At(10, 0, 0));
        layers.AddViewpoint(walker);
        var island = Of(Island);
        island.IsWanted = true;
        var (hut, errors) = (InsideOf(Island, Hut), Log.ErrorCount);
        Check(RunsUntil(world, resources, () => island.IsHere && Of(hut).IsHere), "a layer in a layer is there");
        island.IsWanted = false;
        Check(RunsUntil(world, resources, () => island.State == LayerState.Away), "the outer one goes, though someone stands in the inner one");
        for (var frame = 0; frame < 10; frame++) world.Step();
        Check(Log.ErrorCount == errors && layers.Layers.Count() == 3, "and the inner one goes with it and is not made again");

        var late = Of(Port);
        late.IsWanted = true;
        Check(RunsUntil(world, resources, () => late.Error is not null) && late.State == LayerState.Away, "a layer whose file is missing says so");
        File.Copy(Path.Combine(project, "hut.json"), Path.Combine(project, "late.json"), overwrite: true);
        late.IsWanted = false;
        world.Step();
        late.IsWanted = true;
        Check(RunsUntil(world, resources, () => late.IsHere) && late.Error is null, "and comes when it is wanted anew and its file is there");

        var edge = Of(Cellar);
        walker.Get<Transform3D>().Value.Position = new Vector3(-150, 0, 0);
        Check(RunsUntil(world, resources, () => edge.IsHere), "a layer at the edge of its distance");
        walker.Get<Transform3D>().Value.Position = new Vector3(-148, 0, 0);
        for (var frame = 0; frame < 5; frame++) world.Step();
        Check(edge.State == LayerState.Here, "is not let go at the first step back where nothing is said of it");
    }

    /// <summary>Layers that are far cost no memory each frame.</summary>
    private static void ManyLayersCostLittle()
    {
        const int Count = 2000, Frames = 300, MostBytesAFrame = 4096;
        using var files = new GameFiles(IslandProject(), TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = new GameWorld();
        var entities = Enumerable.Range(1, Count).Select(at => $$"""{ "name": "Far", "instance": "res://hut.json", "Transform3D": { "position": { "x": {{at * 1000}} } }, "SceneLayer": {} }""");
        Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{string.Join(", ", entities)}} ] }"""),
            new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true });
        world.Module<SceneLayers>().AddViewpoint(world.Spawn(new Transform3D()));
        for (var frame = 0; frame < Frames; frame++) world.Step();
        var (before, started) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.GetTimestamp());
        for (var frame = 0; frame < Frames; frame++) world.Step();
        var (bytes, time) = ((GC.GetAllocatedBytesForCurrentThread() - before) / Frames, Stopwatch.GetElapsedTime(started).TotalMilliseconds / Frames);
        Console.WriteLine($"{Count} layers that are far: {time:0.000} ms and {bytes} bytes a frame");
        Check(bytes < MostBytesAFrame, $"{Count} layers that are far take {bytes} bytes a frame");
    }

    private static bool AnyActive(EntityChildren entities)
    {
        foreach (var entity in entities)
            if (entity.IsActive) return true;
        return false;
    }

    /// <summary>A scene as a tool saves it once it has opened it whole: two that say the same are then the same text.</summary>
    private static string Saved(string scene, SceneLoadOptions options)
    {
        using var world = new GameWorld();
        Scene.Load(world, Encoding.UTF8.GetBytes(scene), options);
        return Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = options.Resources }));
    }

    private static void Same(string wanted, string found, string what) => Check(wanted == found, what + (wanted == found ? "" : $"\n{wanted}\n---- and not\n{found}"));
}
