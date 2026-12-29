// SPDX-License-Identifier: MIT OR Apache-2.0
// Lists that graphs hold, and what a loop goes over.
using System.Numerics;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Physics2D;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.GraphGames.Tests;

using static Steps;

/// <summary>One function for each sort of list there is.</summary>
[ScriptApi]
public static class Shelves
{
    public static ScriptList<float> Numbers(float item) => default;
    public static ScriptList<int> Whole(int item) => default;
    public static ScriptList<bool> Answers(bool item) => default;
    public static ScriptList<string> Texts(string item) => default;
    public static ScriptList<Entity> Things(Entity item) => default;
    public static ScriptList<Vector2> Places(Vector2 item) => default;
    public static ScriptList<Vector3> Points(Vector3 item) => default;
    public static ScriptList<Color> Colours(Color item) => default;
    public static ScriptList<AssetId> Files(AssetId item) => default;
}

internal static class ListTests
{
    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("lists", "Physics2D", "Physics3D");
        InTheWorld(game.World, check);
        Named(game, check);
        InAGraph(game, check);
        Found(game, check);
        CutOff(game, check);
    }

    /// <summary>What a world does with its lists, whoever holds them.</summary>
    private static void InTheWorld(GameWorld world, Action<bool, string> check)
    {
        var lists = world.Lists;
        var kept = lists.Keep<int>();
        kept.Add(3);
        kept.Add(5);
        kept.Add(3);
        check(kept.Remove(3) && !kept.Remove(4) && kept.Count == 2 && kept[0] == 5 && kept.Contains(3), "the first of two that are the same goes out");
        var passes = lists.Pass<int>();
        passes.Fill(kept);
        passes.Add(7);
        check(kept.Count == 2 && passes.Count == 3, "one that was filled from another goes its own way");
        var over = lists.Loop(kept);
        kept.Clear();
        check(over.Count == 2 && kept.Count == 0, "a loop goes over what there was as it began");
        kept.Add(1);
        lists.Done(over);
        check(Assert.Throws(() => over.Contains(5)).Length > 0, "which is gone when the loop is over");
        lists.Loop(kept);
        world.Step();
        check(Assert.Throws(() => passes.Add(1)).Contains("until the frame ends"), "what was given is gone at the frame's end, and says so");
        check(lists.Count == 1 && kept[0] == 1, "and so is what a loop went over that was cut off, but not what is kept");
        lists.LetGo(((IScriptHandle<ScriptList<int>>)kept).Handle);
        check(lists.Count == 0 && Assert.Throws(() => kept.Add(1)).Length > 0, "and go when they are let go of");
        check(default(ScriptList<int>).Count == 0 && !default(ScriptList<int>).Contains(0) && Assert.Throws(() => default(ScriptList<int>).Add(0)).Contains("no list"), "no list holds nothing and takes nothing");
        check(Assert.Throws(() => _ = lists.Pass<int>()[0]).Contains("list of 0"), "there is nothing at a place past its end");

        // Lists that come and go, frame after frame, once there was room for them.
        void Frame()
        {
            for (var each = 0; each < 20; each++)
            {
                var numbers = lists.Pass<int>();
                for (var item = 0; item < 10; item++) numbers.Add(item);
                lists.Done(lists.Loop(numbers));
            }
            world.Step();
        }
        for (var warm = 0; warm < 200; warm++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++) Frame();
        var made = GC.GetAllocatedBytesForCurrentThread() - before;
        check(made == 0, $"lists make no garbage: {made} bytes in 100 frames");
    }

    /// <summary>A list has the same name where the generator writes it and where the engine defines it, and holds what both say.</summary>
    private static void Named(Game game, Action<bool, string> check)
    {
        var api = JsonNode.Parse(game.Graphs.Engine.Describe())!;
        var sorts = api["lists"]!.AsArray().ToDictionary(list => list!["type"]!.GetValue<string>(), list => list!["item"]!.GetValue<string>());
        var shelves = api["functions"]!.AsArray().Where(function => function!["name"]!.GetValue<string>().StartsWith($"{nameof(Shelves)}.")).ToArray();
        check(shelves.Length == sorts.Count && shelves.All(shelf => sorts[shelf!["result"]!.GetValue<string>()] == shelf["params"]![0]!["type"]!.GetValue<string>()),
              $"each sort of list is known by its name: {string.Join(", ", shelves.Select(shelf => shelf!["result"]))}");
    }

    /// <summary>A graph's own lists: filled by its nodes, saved with a scene and read again.</summary>
    private static void InAGraph(Game game, Action<bool, string> check)
    {
        var file = new GraphFile { Name = "keeper" };
        foreach (var (name, type) in ((string, string)[])[("numbers", "NumberList"), ("words", "TextList"), ("things", "ThingList"), ("places", "Vector2List"), ("sounds", "AssetList"), ("empty", "WholeList")])
            file.Variables.Add(new Variable { Name = name, Type = type, Exported = true });
        file.Variables.Add(new Variable { Name = "own", Type = "WholeList" });
        file.Variables.Add(new Variable { Name = "sound", Type = "AssetId", Exported = true });
        file.Variables.Add(new Variable { Name = "count", Type = "int" });
        file.Variables.Add(new Variable { Name = "has", Type = "bool" });
        var steps = On(file, "Timer.Timeout");
        Node The(string name) => steps.Value("var.get", name);
        steps.DoCall("NumberList.add", Of("list", The("numbers")), Is("item", 2.5));
        steps.DoCall("NumberList.add", Of("list", The("numbers")), Is("item", 4));
        steps.DoCall("NumberList.add", Of("list", The("numbers")), Is("item", 2.5));
        steps.DoCall("NumberList.remove", Of("list", The("numbers")), Is("item", 2.5));
        steps.DoCall("TextList.add", Of("list", The("words")), Is("item", "key"));
        steps.DoCall("ThingList.add", Of("list", The("things")), Of("item", steps.This()));
        steps.DoCall("Vector2List.add", Of("list", The("places")), Is("item", Two(3, 4)));
        steps.DoCall("AssetList.add", Of("list", The("sounds")), Of("item", The("sound")));
        steps.DoCall("WholeList.add", Of("list", The("own")), Is("item", 9));
        steps.Do("var.set", "count", Of("value", steps.Call("NumberList.count", Of("list", The("numbers")))));
        steps.Do("var.set", "has", Of("value", steps.Call("TextList.has", Of("list", The("words")), Is("item", "key"))));
        var graph = game.Graph("keeper.fxgraph", file.Write());

        var chest = game.World.Spawn(Transform2D.At(0, 0));
        chest.Name = "Chest";
        var script = chest.AddGraph(graph);
        game.Frames(1);
        var sound = game.Sound("chest.wav", 0.1f);
        script.The<AssetId>("sound") = sound;
        chest.Send(new Timer.Timeout());
        game.Frames(1);
        check(script.The<int>("count") == 2 && script.The<bool>("has"), $"a graph fills its lists and asks them: {script.The<int>("count")}, {game.Said(graph)}");

        var other = game.World.Spawn(Transform2D.At(0, 0)).AddGraph(graph);
        game.Frames(1);
        check(other.The<ulong>("numbers") != 0 && other.The<ulong>("numbers") != script.The<ulong>("numbers"), "each thing's graph has lists of its own");

        const string Saved = "user://chest.scene";
        game.State.SaveScene(Saved, chest);
        var text = game.Application.Files.ReadText(Saved);
        var kept = text.Replace(chest.Uuid.ToString(), "it");
        string Written(Entity thing)
        {
            game.State.SaveScene("user://again.scene", thing);
            return game.Application.Files.ReadText("user://again.scene").Replace(thing.Uuid.ToString(), "it");
        }
        string[] uuids = [chest.Uuid.ToString(), sound.ToString()];
        check(uuids.All(text.Contains) && !text.Contains("\"empty\"") && !text.Contains("\"own\""), $"a scene has a thing and a file by their UUIDs, and no list that is empty or not shown: {text}");
        chest.Despawn();
        game.Frames(1);
        var again = game.State.LoadSceneRoot(Saved);
        check(Written(again) == kept, $"a scene read and written before it starts is the same: {Written(again)} and not {kept}");
        game.Frames(1);
        script = again.Scripts.OfType<GraphScript>().Single();
        ScriptList<T> List<T>(string name) => game.World.Lists.Find<T>(script.The<ulong>(name));
        check(List<float>("numbers").Items.SequenceEqual([4f, 2.5f]) && List<string>("words").Items.SequenceEqual(["key"]) && List<Vector2>("places")[0] == new Vector2(3, 4),
              "a scene's lists are there again");
        check(List<Entity>("things")[0] == again && List<AssetId>("sounds")[0] == sound && script.The<AssetId>("sound") == sound, "a thing in a list is the scene's own, and a file the same");
        check(Written(again) == kept, $"and written the same again: {Written(again)}");

        // Read again while it runs: what the lists hold stays, and one that is new is there.
        var held = script.The<ulong>("numbers");
        file.Variables.Add(new Variable { Name = "later", Type = "NumberList" });
        game.Graphs.Graphs.Reload(graph, file.Write());
        game.Frames(1);
        check(script.The<ulong>("numbers") == held && List<float>("numbers").Count == 2 && script.The<ulong>("later") != 0, "a graph that is read again keeps its lists and gets the new one");

        var before = game.World.Lists.Count;
        again.Despawn();
        game.Frames(1);
        check(game.World.Lists.Count == before - 8, $"a thing's lists go with it: {before} and then {game.World.Lists.Count}");
    }

    /// <summary>The things that functions give a loop.</summary>
    private static void Found(Game game, Action<bool, string> check)
    {
        var world = game.World;
        Entity Coin(float x, float y)
        {
            var coin = world.Spawn(Transform2D.At(x, y), new Collider2D { Extents = new(2, 2) });
            coin.Groups.Add("coins");
            return coin;
        }
        var (first, second, far) = (Coin(1000, 0), Coin(1010, 0), Coin(1500, 0));
        second.SetParent(first);
        second.PutAt(new Vector2(1010, 0));
        var file = new GraphFile { Name = "finder" };
        foreach (var name in (string[])["coins", "inside", "near"]) file.Variables.Add(new Variable { Name = name, Type = "int" });
        file.Variables.Add(new Variable { Name = "first", Type = "fx_scripting_handle" });
        file.Variables.Add(new Variable { Name = "kept", Type = "ThingList" });
        var steps = On(file, "Timer.Timeout");
        var all = steps.Call("Things.InGroup", Is("group", "coins"));
        steps.Do("var.set", "coins", Of("value", steps.Call("ThingList.count", Of("list", all))));
        steps.Do("var.set", "kept", Of("value", all));
        steps.Do("var.set", "first", Of("value", steps.Call("ThingList.at", Of("list", all), Is("index", 0))));
        steps.Do("var.set", "inside", Of("value", steps.Call("ThingList.count", Of("list", steps.Call("Things.ChildrenOf", Of("thing", steps.This()))))));
        steps.Do("var.set", "near", Of("value", steps.Call("ThingList.count", Of("list", steps.Call("PhysicsWorld2D.ThingsNear", Is("place", Two(1000, 0)), Is("reach", 50))))));
        var graph = game.Graph("finder.fxgraph", file.Write());
        var finder = first.AddGraph(graph);
        game.Frames(3);
        first.Send(new Timer.Timeout());
        game.Frames(1);
        check(finder.The<int>("coins") == 3 && finder.The<ulong>("first") == first.Id.Value, $"the things of a group: {finder.The<int>("coins")}, {game.Said(graph)}");
        check(finder.The<int>("inside") == 1, $"what hangs from a thing: {finder.The<int>("inside")}");
        check(finder.The<int>("near") == 2, $"the bodies near a place: {finder.The<int>("near")}");
        game.Frames(3);
        check(finder.Get<ScriptList<Entity>>("kept").Items.SequenceEqual([first, second, far]), "a list that a function gave is there in later frames, once it was put into a variable");
        far.Despawn();
        game.Frames(1);
        long Garbage(int times)
        {
            for (var turn = 0; turn < times; turn++) first.Send(new Timer.Timeout());
            var before = GC.GetAllocatedBytesForCurrentThread();
            world.Step();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Garbage(100);
        check(finder.The<int>("coins") == 2 && finder.The<int>("near") == 2, "one that is gone is in no list");
        Garbage(100);
        var (without, with) = (Garbage(0), Garbage(100));
        check(with <= without, $"400 lists asked for in a frame, for which there was room, make no garbage: {with} bytes, {without} without them");
    }

    /// <summary>Loops that end in the middle, while another graph waits all the time.</summary>
    private static void CutOff(Game game, Action<bool, string> check)
    {
        var world = game.World;
        var sleeping = new GraphFile { Name = "sleeper" };
        Hook(sleeping, "OnStart").Do("flow.wait", "", Is("seconds", 1e6));
        var sleeper = game.Graph("sleeper.fxgraph", sleeping.Write());
        world.Spawn(Transform2D.At(0, 0)).AddGraph(sleeper);

        // Goes over six numbers, one in a frame, and divides by the one it is told to.
        GraphFile Walk()
        {
            var file = new GraphFile { Name = "walker" };
            file.Variables.Add(new Variable { Name = "numbers", Type = "WholeList" });
            file.Variables.Add(new Variable { Name = "by", Type = "int", Default = 1 });
            file.Variables.Add(new Variable { Name = "sum", Type = "int" });
            var steps = Hook(file, "OnStart");
            Node The(string name) => steps.Value("var.get", name);
            foreach (var number in (int[])[1, 2, 3, 4, 5, 6]) steps.DoCall("WholeList.add", Of("list", The("numbers")), Is("item", number));
            var each = steps.Do("flow.for_each", "", Of("list", The("numbers")));
            steps.After("body");
            steps.Do("flow.next_frame", "");
            steps.Do("var.set", "sum", Of("value", steps.Value("math.add", "", Of("a", The("sum")), Of("b", steps.Value("math.div", "", Of("a", each, "item"), Of("b", The("by")))))));
            return file;
        }
        var file = Walk();
        var graph = game.Graph("walker.fxgraph", file.Write());
        GraphScript Walker() => world.Spawn(Transform2D.At(0, 0)).AddGraph(graph);
        int Lists() => world.Lists.Count;
        game.Frames(1);

        var before = Lists();
        var whole = Walker();
        game.Frames(1);
        check(Lists() == before + 2, $"a loop that waits has the list it goes over beside the graph's own: {before}, {Lists()}; {game.Said(graph)}");
        var gone = Walker();
        game.Frames(1);
        gone.Entity.Despawn();
        game.Frames(2);
        check(Lists() == before + 2, $"with a thing goes what its loop went over, though others wait: {before} and then {Lists()}");
        game.Frames(4);
        check(whole.The<int>("sum") == 21 && Lists() == before + 1, $"and a loop that goes on meanwhile goes to its end: {whole.The<int>("sum")}, {Lists() - before} lists");

        var wrong = Walker();
        game.Frames(1);
        wrong.The<int>("by") = 0;
        game.Frames(2);
        check(wrong.The<int>("sum") == 0 && Lists() == before + 2, $"with a run that ends with an error too: {Lists() - before} lists, {game.Said(graph)}");

        var again = Walker();
        game.Frames(1);
        check(Lists() == before + 4, $"one more goes over its own: {Lists() - before}");
        file.Variables.Add(new Variable { Name = "more", Type = "int" });
        game.Graphs.Graphs.Reload(graph, file.Write());
        game.Frames(1);
        check(Lists() == before + 3, $"and with the calls that end as a graph is read again: {Lists() - before}");
        foreach (var one in (GraphScript[])[whole, wrong, again]) one.Entity.Despawn();
        game.Frames(2);
        check(Lists() == before, $"nothing of them is left: {Lists() - before}");

        for (var count = 0; count < 600; count++) world.Spawn(Transform2D.At(0, 0)).AddGraph(sleeper);
        var last = Walker();
        game.Frames(1);
        last.Entity.Despawn();
        game.Frames(6);
        check(Lists() == before, $"nor where very many wait, a few frames later: {Lists() - before}");
    }
}
