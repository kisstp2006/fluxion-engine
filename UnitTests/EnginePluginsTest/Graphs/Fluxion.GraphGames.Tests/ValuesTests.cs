// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;

namespace Fluxion.GraphGames.Tests;

using static Steps;
using Graph = Fluxion.Plugins.Scripting.Graph;

/// <summary>What a scene, an editor and a saved game give a graph's variables stays theirs: when it is spent, when it is given while the game runs, when the
/// graph is broken at first, and when it is taken off its thing and put on again.</summary>
internal static class ValuesTests
{
    private const string Text = "ReflectStr", Thing = "fx_scripting_handle", Room = "res://room.scene", Saved = "user://saved.scene";

    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("values");
        game.Graph("walker.fxgraph", Walker());
        var failed = new List<string>();
        foreach (var test in (Action<Game, Action<bool, string>>[])[SpentAndSaved, GivenAsItRuns, BrokenAtFirst, PutOnAgain, NewerStarts])
        {
            try
            {
                test(game, check);
            }
            catch (Exception wrong)
            {
                failed.Add($"{test.Method.Name}: {wrong.Message}");
            }
        }
        check(failed.Count == 0, string.Join("\n  ", failed));
    }

    /// <summary>Walks on by its speed in each frame, once it began.</summary>
    private static string Walker()
    {
        var graph = new GraphFile { Name = "walker" };
        graph.Variables.Add(new Variable { Name = "speed", Type = "float", Default = 1, Exported = true });
        graph.Variables.Add(new Variable { Name = "coins", Type = "int", Exported = true });
        graph.Variables.Add(new Variable { Name = "said", Type = Text, Default = "hello", Exported = true });
        graph.Variables.Add(new Variable { Name = "place", Type = "Vector2", Default = Two(3, 4), Exported = true });
        graph.Variables.Add(new Variable { Name = "friend", Type = Thing, Exported = true });
        graph.Variables.Add(new Variable { Name = "sound", Type = "AssetId", Exported = true });
        graph.Variables.Add(new Variable { Name = "notes", Type = "NumberList", Exported = true });
        graph.Variables.Add(new Variable { Name = "guests", Type = "ThingList", Exported = true });
        graph.Variables.Add(new Variable { Name = "starts", Type = "int" });
        graph.Variables.Add(new Variable { Name = "way", Type = "float" });
        var start = Hook(graph, "OnStart");
        start.Do("var.set", "starts", Of("value", start.Value("math.add", "", Of("a", start.Value("var.get", "starts")), Is("b", 1))));
        start.Do("var.set", "way", Is("value", 0));
        var update = Hook(graph, "OnUpdate");
        update.Do("var.set", "way", Of("value", update.Value("math.add", "", Of("a", update.Value("var.get", "way")), Of("b", update.Value("var.get", "speed")))));
        return graph.Write();
    }

    private static Graph Walking(Game game) => game.Graphs.Graphs.Find("res://walker.fxgraph")!;

    private const string Guest = "11111111-1111-4111-8111-111111111111", Host = "22222222-2222-4222-8222-222222222222";

    /// <summary>A scene of a thing with the graph, and of its friend below it.</summary>
    private static string RoomOf(AssetId graph, string given) => $$"""
        { "fluxion_scene": 3, "entities": [
          { "uuid": "{{Host}}", "name": "Host", "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{graph}}", {{given}} } ] },
          { "uuid": "{{Guest}}", "name": "Guest", "parent": "{{Host}}" } ] }
        """;

    private static GraphScript On(Entity thing) => thing.Scripts.OfType<GraphScript>().Single();

    private static string Look(Game game, GraphScript script) => string.Join("; ", script.Get<float>("speed"), script.Get<int>("coins"), script.Get<string>("said"), script.Get<Vector2>("place"),
        script.Get<Entity>("friend") is { IsNone: false } friend ? friend.Name : "nobody", script.Get<AssetId>("sound").IsNone ? "silent" : "a sound", string.Join(',', script.Get<ScriptList<float>>("notes").Items.ToArray()),
        string.Join(',', script.Get<ScriptList<Entity>>("guests").Items.ToArray().Select(static guest => guest.Name)));

    /// <summary>A thing of a scene of its own has spent what that gives it, and is saved so.</summary>
    private static void SpentAndSaved(Game game, Action<bool, string> check)
    {
        var graph = Walking(game);
        var sound = game.Sound("step.wav", 0.1f);
        game.File("room.scene", System.Text.Encoding.UTF8.GetBytes(RoomOf(graph.Asset, $$"""
            "speed": 3, "coins": 5, "said": "rich", "place": { "X": 1, "Y": 2 }, "friend": "{{Guest}}", "sound": "{{sound}}", "notes": [ 1, 2 ], "guests": [ "{{Guest}}" ]
            """)));
        game.File("level.scene", System.Text.Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "33333333-3333-4333-8333-333333333333", "name": "Room", "instance": "{{Room}}" } ] }
            """));
        var room = game.State.LoadSceneRoot("res://level.scene");
        game.Frames(2);
        const string Rich = "3; 5; rich; <1, 2>; Guest; a sound; 1,2; Guest";
        check(Look(game, On(room)) == Rich, $"a thing begins with what its scene gives it: {Look(game, On(room))}");
        game.State.SaveScene(Saved, room);
        check(!game.Application.Files.ReadText(Saved).Contains("coins"), $"what it has still is not saved anew: {game.Application.Files.ReadText(Saved)}");

        // Each back at what the graph itself says.
        var script = On(room);
        script.Set("speed", 1);
        script.Set("coins", 0);
        script.Set("said", "hello");
        script.The<Vector2>("place") = new(3, 4);
        script.Set("friend", default(Entity));
        script.The<AssetId>("sound") = default;
        script.Get<ScriptList<float>>("notes").Clear();
        script.Get<ScriptList<Entity>>("guests").Clear();
        const string Poor = "1; 0; hello; <3, 4>; nobody; silent; ; ";
        check(Look(game, script) == Poor, $"it spends all of it: {Look(game, script)}");
        game.State.SaveScene(Saved, room);
        room.Despawn();
        game.Frames(2);
        room = game.State.LoadSceneRoot(Saved);
        check(On(room).Get<int>("coins") == 0, "what was saved is there at once");
        game.Frames(2);
        check(Look(game, On(room)) == Poor, $"and is as it was left: {Look(game, On(room))}, of {game.Application.Files.ReadText(Saved)}");
        room.Despawn();
        game.Frames(1);
    }

    /// <summary>A value that an editor gives a thing of the game that runs is there in the next frame.</summary>
    private static void GivenAsItRuns(Game game, Action<bool, string> check)
    {
        var thing = game.World.Spawn();
        var friend = game.World.Spawn();
        (thing.Name, friend.Name) = ("Walker", "Friend");
        friend.Uuid = Fluxion.Id.Uuid.FromGuid(Guid.NewGuid());
        var script = thing.AddGraph(Walking(game));
        game.Frames(1);
        var before = script.The<float>("way");
        Give("""{ "speed": 50, "said": "faster" }""");
        game.Frames(1);
        check(script.The<float>("way") == before + 50 && script.Get<string>("said") == "faster", $"a value given while it runs counts from the next frame on: {script.The<float>("way") - before} further");
        Give($$"""{ "friend": "{{friend.Uuid}}", "guests": [ "{{friend.Uuid}}" ], "notes": [ 7, 8 ] }""");
        Give("""{ "notes": [ 9 ] }""");
        check(script.Get<Entity>("friend") == friend && script.Get<ScriptList<Entity>>("guests").Items.SequenceEqual([friend]) && script.Get<ScriptList<float>>("notes").Items.SequenceEqual([9f]),
              $"a thing, a list of things and a list in place of another: {Look(game, script)}");
        Give("""{ "friend": null, "guests": [], "notes": [] }""");
        check(Look(game, script) == "50; 0; faster; <3, 4>; nobody; silent; ; ", $"and none of them again: {Look(game, script)}");
        check(script.Get<int>("starts") == 1, "it goes on, and does not begin anew");

        void Give(string json) => SceneParts.Give(script, json, game.World);
    }

    /// <summary>A graph with a mistake as the game begins: mended, it begins as if it had just been put on.</summary>
    private static void BrokenAtFirst(Game game, Action<bool, string> check)
    {
        var asset = game.File("broken.fxgraph", "{ half a graph"u8.ToArray());
        game.File("hall.scene", System.Text.Encoding.UTF8.GetBytes(RoomOf(asset, $$""" "speed": 3, "friend": "{{Guest}}", "notes": [ 4 ] """)));
        var room = game.State.LoadSceneRoot("res://hall.scene");
        game.Frames(3);
        var script = On(room);
        game.State.SaveScene(Saved, room);
        var kept = string.Concat(game.Application.Files.ReadText(Saved).Where(static letter => !char.IsWhiteSpace(letter)));
        check(!script.Graph!.HasCode && kept.Contains("\"speed\":3") && kept.Contains("\"notes\":[4]") && kept.Contains($"\"friend\":\"{Guest}\""), $"what a scene gives a graph with a mistake is kept, and saved: {kept}");

        check(game.Graphs.Graphs.Reload(script.Graph!, Walker()), "it is mended");
        check(script.Get<float>("speed") == 3 && script.Get<int>("starts") == 0, "its values are there at once");
        game.Frames(1);
        check(script.Get<int>("starts") == 1 && script.The<float>("way") == 3, $"and it begins in the next frame: {script.Get<int>("starts")} times, {script.The<float>("way")} on its way");
        game.Frames(4);
        check(Look(game, script) == "3; 0; hello; <3, 4>; Guest; silent; 4; " && script.The<float>("way") == 15 && script.Get<int>("starts") == 1, $"with all that the scene gave it: {Look(game, script)}; {script.The<float>("way")}");
        check(game.Graphs.Graphs.Reload(script.Graph!, Walker()), "another change of it");
        game.Frames(1);
        check(script.Get<int>("starts") == 1 && script.The<float>("way") == 18, "has it go on");
        room.Despawn();
        game.Frames(1);
    }

    /// <summary>The graph says other start values while the game runs: what holds the one it said before has the new one, and what was given or changed stays.</summary>
    private static void NewerStarts(Game game, Action<bool, string> check)
    {
        static string Door(double opening, string said, JsonNode place)
        {
            var graph = new GraphFile { Name = "opener" };
            graph.Variables.Add(new Variable { Name = "opening", Type = "float", Default = opening, Exported = true });
            graph.Variables.Add(new Variable { Name = "said", Type = Text, Default = said, Exported = true });
            graph.Variables.Add(new Variable { Name = "place", Type = "Vector2", Default = place, Exported = true });
            graph.Variables.Add(new Variable { Name = "notes", Type = "NumberList", Exported = true });
            return graph.Write();
        }
        var opener = game.Graph("opener.fxgraph", Door(0, "hello", Two(3, 4)));
        Entity Loaded(string name, string given)
        {
            game.File(name, System.Text.Encoding.UTF8.GetBytes(RoomOf(opener.Asset, given)));
            return game.State.LoadSceneRoot("res://" + name);
        }
        // The scene gives the first another value, and the second the very one that the graph has.
        var (other, same) = (Loaded("other.scene", """ "opening": 3, "said": "rich" """), Loaded("same.scene", """ "opening": 0, "said": "hello", "place": { "x": 3 } """));
        var (never, changed, byHand, off) = (game.World.Spawn(), game.World.Spawn(), game.World.Spawn(), game.World.Spawn());
        foreach (var thing in (Entity[])[never, changed, byHand, off]) thing.AddGraph(opener);
        game.Frames(2);
        On(changed).Set("opening", 7);
        On(changed).The<Vector2>("place") = new(1, 1);
        On(changed).Get<ScriptList<float>>("notes").Add(5);
        SceneParts.Give(On(byHand), """{ "opening": 0, "said": "hello" }""", game.World);
        var taken = On(off);
        taken.Set("said", "off");
        taken.Remove();
        game.Frames(2);

        static string Look(GraphScript script) => $"{script.Get<float>("opening")}; {script.Get<string>("said")}; {script.Get<Vector2>("place")}; {string.Join(',', script.Get<ScriptList<float>>("notes").Items.ToArray())}";
        void Are(string never_, string changed_, string byHand_, string other_, string same_, string when)
        {
            var (held, wanted) = (string.Join(" | ", ((Entity[])[never, changed, byHand, other, same]).Select(static thing => Look(On(thing)))), string.Join(" | ", never_, changed_, byHand_, other_, same_));
            check(held == wanted, $"{when}:\n    {held}\n  and not\n    {wanted}");
        }
        check(game.Graphs.Graphs.Reload(opener, Door(1, "good day", Two(5, 6))), "it has other start values");
        Are("1; good day; <5, 6>; ", "7; good day; <1, 1>; 5", "0; hello; <5, 6>; ", "3; rich; <5, 6>; ", "0; hello; <3, 4>; ", "each has the new ones where nobody gave it anything");
        check(game.Graphs.Graphs.Reload(opener, Door(2, "bye", Two(7, 8))), "and others again");
        game.Frames(2);
        Are("2; bye; <7, 8>; ", "7; bye; <1, 1>; 5", "0; hello; <7, 8>; ", "3; rich; <7, 8>; ", "0; hello; <3, 4>; ", "and once more");
        off.AddScript(taken);
        game.Frames(1);
        check(Look(taken) == "2; off; <7, 8>; ", $"one that was off its thing meanwhile has them too, and what it was changed to: {Look(taken)}");
        foreach (var thing in (Entity[])[never, changed, byHand, off, other, same]) thing.Despawn();
        game.Frames(1);
    }

    /// <summary>A graph that is taken off its thing and put on again holds what it held, as a C# script does.</summary>
    private static void PutOnAgain(Game game, Action<bool, string> check)
    {
        var (thing, friend) = (game.World.Spawn(), game.World.Spawn());
        friend.Name = "Friend";
        var script = thing.AddGraph(Walking(game));
        game.Frames(1);
        script.Set("speed", 6);
        script.Set("said", "játék");
        script.Set("friend", friend);
        script.Get<ScriptList<float>>("notes").Add(5);
        script.Get<ScriptList<Entity>>("guests").Add(friend);
        var (all, lists) = (Look(game, script), game.World.Lists.Count);
        script.Remove();
        game.Frames(2);
        check(script.Instance is null && game.World.Lists.Count < lists, "what was made for one that is taken off is let go of");
        friend.AddScript(script);
        game.Frames(1);
        check(Look(game, script) == all && script.Get<int>("starts") == 2 && script.The<float>("way") == 6, $"put on again, and on another thing, it has what it had and begins: {Look(game, script)}; {script.Get<int>("starts")}");
        check(game.World.Lists.Count == lists, "with lists of its own");
        thing.Despawn();
        friend.Despawn();
        game.Frames(1);
    }
}
