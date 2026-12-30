// SPDX-License-Identifier: MIT OR Apache-2.0
// Graphs called from outside: by code, by the names made of their files, and by the connections of a scene.
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.GraphGames.Tests;

using static Steps;
using Graph = Fluxion.Plugins.Scripting.Graph;

/// <summary>What hears a door, in C#.</summary>
public sealed class Listener : Script
{
    public readonly List<string> Heard = [];

    [Connectable] public void Hear(float speed, string say, Entity by) => Heard.Add($"{say} at {speed} by {by.Name}");

    [Connectable] public void Shut() => Heard.Add("shut");
}

/// <summary>Somebody knocks at a thing.</summary>
[MessageAttribute] public readonly record struct Knock(int Times);

internal static class OutsideTests
{
    private const string Text = "ReflectStr", Thing = "fx_scripting_handle", DoorFile = "Café door.fxgraph";

    /// <summary>What Swing takes, in its order.</summary>
    private readonly record struct SwingGiven(float Speed, EntityId By);
    // As large as what the function takes, and something else.
    private readonly record struct SwungGiven(int Speed, EntityId By);
    private readonly record struct PushedGiven(float Speed, ulong By);
    private readonly record struct TwiceGiven(float Of);

    public static void Run(Action<bool, string> check)
    {
        using (var game = new Game("outside"))
        {
            var door = game.Graph(DoorFile, Door().Write());
            ByCode(game, door, check);
            Waiting(game, door, check);
            ByStruct(game, door, check);
            OfAnotherType(game, check);
            InPlaceOfAnother(game, door, check);
            Messages(game, door, check);
            SentToOne(game, check);
            BeforeItStarts(game, door, check);
            ByItsNames(game, check);
            ByAScene(game, door, check);
            Mended(game, check);
        }
        AfterARename(check);
    }

    private static GraphFile Door()
    {
        var file = new GraphFile { Name = "door" };
        file.Variables.Add(new Variable { Name = "speed", Type = "float", Exported = true });
        file.Variables.Add(new Variable { Name = "said", Type = Text, Exported = true });
        file.Variables.Add(new Variable { Name = "by", Type = Thing, Exported = true });
        file.Variables.Add(new Variable { Name = "marks", Type = "NumberList", Exported = true });
        file.Variables.Add(new Variable { Name = "none", Type = "int" });
        file.Messages.Add(new Message { Name = "Opened", Params = [new("speed", "float"), new("say", Text), new("by", Thing)] });
        file.Messages.Add(new Message { Name = "Shut" });

        var open = Function(file, "Open", "", new("speed", "float", 2), new("say", Text, "creak"), new("by", Thing));
        open.Offered();
        open.Do("var.set", "speed", Of("value", open.Entry, "speed"));
        open.Do("var.set", "said", Of("value", open.Entry, "say"));
        open.Do("var.set", "by", Of("value", open.Entry, "by"));
        open.Do("message.say", "Opened", Of("speed", open.Entry, "speed"), Of("say", open.Entry, "say"), Of("by", open.Entry, "by"));

        var shut = Function(file, "Shut", "");
        shut.Offered();
        shut.Do("var.set", "speed", Is("value", 0));
        shut.Do("message.say", "Shut");

        var swing = Function(file, "Swing", "", new("speed", "float", 2), new("by", Thing));
        swing.Do("var.set", "speed", Of("value", swing.Entry, "speed"));
        swing.Do("var.set", "by", Of("value", swing.Entry, "by"));

        var twice = Function(file, "Twice", "float", new Param("of", "float"));
        twice.Do("return", "", Of("value", twice.Value("math.mul", "", Of("a", twice.Entry, "of"), Is("b", 2))));

        var greets = Function(file, "Greets", Text, new Param("whom", Text));
        greets.Do("return", "", Of("value", greets.Value("text.join", "", Is("pattern", "Hello {whom}"), Of("whom", greets.Entry, "whom"))));

        var slow = Function(file, "Slow", "float", new Param("of", "float"));
        slow.Do("flow.wait", "", Is("seconds", 0.1));
        slow.Do("return", "", Of("value", slow.Entry, "of"));

        var fails = Function(file, "Fails", "int");
        fails.Do("return", "", Of("value", fails.Value("math.div", "", Is("a", 1), Of("b", fails.Value("var.get", "none")))));
        return file;
    }

    private static Entity Named(Game game, string name)
    {
        var thing = game.World.Spawn(Transform2D.At(0, 0));
        thing.Name = name;
        thing.Uuid = Fluxion.Id.Uuid.FromGuid(Guid.NewGuid());
        return thing;
    }

    private static void ByCode(Game game, Graph door, Action<bool, string> check)
    {
        var (cafe, guest) = (Named(game, "Cafe door"), Named(game, "Guest"));
        var script = cafe.AddGraph(door);
        game.Frames(1);
        check(GraphScript.Of(cafe, door.Asset) == script && GraphScript.Of(guest, door.Asset) is null, "a thing's graph is found by its file");
        check(Assert.Throws(() => GraphScript.On(guest, door.Asset)).Contains("Guest"), "and is asked of one that has it");
        check(script.Call("Open", 2.5f, "squeak", guest), "a function is called by its name");
        check(script.Get<float>("speed") == 2.5f && script.Get<string>("said") == "squeak" && script.Get<Entity>("by") == guest, $"with a number, a text and a thing: {script.Get<float>("speed")}, {script.Get<string>("said")}");
        check(script.Call("Open") && script.Get<float>("speed") == 2 && script.Get<string>("said") == "creak" && script.Get<Entity>("by").IsNone, "what is left out has the function's default");
        check(script.Call("Open", 3) && script.Get<float>("speed") == 3 && script.Call("Open", 1.5) && script.Get<float>("speed") == 1.5f, "a whole number and a double are numbers too");
        check(!script.Call("Slam"), "no such function");
        check(!script.Call("Open", "fast") && !script.Call("Open", 1f, "a", guest, 4) && script.Get<float>("speed") == 1.5f, "what a function does not take is not given it");
        check(script.Call<float>("Twice", 21) == 42 && script.Call<string>("Greets", "Ada") == "Hello Ada", "one gives a number, and one a text");
        check(Assert.Throws(() => script.Call<string>("Twice", 21)).Contains("a number") && Assert.Throws(() => script.Call<int>("Slam")).Contains("no function"), "a result of another sort, or of no function, throws");
        check(Assert.Throws(() => script.Call<int>("Fails")).Length > 0 && game.Said(door).Contains("division by zero"), $"so does one that fails, which is said at its node: {game.Said(door)}");

        script.Set("speed", 7);
        script.Set("said", "hm");
        script.Set("by", cafe);
        check(script.Get<float>("speed") == 7 && script.Get<string>("said") == "hm" && script.Get<Entity>("by") == cafe, "variables are given values");
        check(Assert.Throws(() => script.Set("speed", "fast")).Contains("a number") && Assert.Throws(() => script.Get<int>("said")).Contains("a text") && Assert.Throws(() => script.Get<float>("sped")).Contains("no variable"),
              "and what is no such value, or no variable, throws");
        var marks = game.World.Lists.Pass<float>();
        marks.Add(4);
        script.Set("marks", marks);
        game.Frames(1);
        check(script.Get<ScriptList<float>>("marks").Items.SequenceEqual([4f]), "a list is given what another holds, and keeps it");
    }

    private static void Waiting(Game game, Graph door, Action<bool, string> check)
    {
        var cafe = Named(game, "Slow door");
        var script = cafe.AddGraph(door);
        game.Frames(1);
        var gives = script.CallAsync<float>("Slow", 7);
        check(!gives.IsCompleted && Assert.Throws(() => script.Call<float>("Slow", 7)).Contains("CallAsync"), "what waits gives nothing at once, and says so");
        game.Seconds(0.2f);
        check(gives.IsCompletedSuccessfully && gives.Result == 7, "but in the end");
        check(script.CallAsync<float>("Twice", 4) is { IsCompletedSuccessfully: true, Result: 8 }, "one that does not wait gives it at once");
        var cut = script.CallAsync<float>("Slow", 7);
        cafe.Despawn();
        game.Frames(2);
        check(cut.IsCanceled, "with the thing goes what is waited for");
    }

    private static void ByStruct(Game game, Graph door, Action<bool, string> check)
    {
        var cafe = Named(game, "Fast door");
        var script = cafe.AddGraph(door);
        var (swing, twice) = (script.Function<SwingGiven>("Swing"), script.Function<float>("Twice"));
        game.Frames(1);
        swing.Call(new(5, cafe.Id));
        check(script.Get<float>("speed") == 5 && script.Get<Entity>("by") == cafe && twice.Call<float>(4) == 8, "a function that is looked up once takes a struct, or its only value");
        script.Function("Shut").Call();
        check(script.Get<float>("speed") == 0, "one that takes nothing");
        check(Assert.Throws(() => script.Function<double>("Twice").Call(4)).Contains("Twice") && Assert.Throws(() => script.Function<(float, EntityId)>("Swing").Call(default)).Contains("struct"),
              "one given another struct says what it takes");
        check(script.Function<TwiceGiven>("Twice").Call<float>(new(3)) == 6, "a single value may stand in a struct too");
        check(Assert.Throws(() => script.Function<int>("Twice").Call(2)).Contains("of: float") && Assert.Throws(() => script.Function<SwungGiven>("Swing").Call(new(2, cafe.Id))).Contains("speed: float")
              && Assert.Throws(() => script.Function<PushedGiven>("Swing").Call(new(2, 7))).Contains("Swing") && Assert.Throws(() => script.Function<int>("Shut").Call(1)).Contains("Shut"), "so does one whose values are as large and of other types");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var turn = 0; turn < 1000; turn++) swing.Call(new(twice.Call<float>(turn), cafe.Id));
        var made = GC.GetAllocatedBytesForCurrentThread() - before;
        check(made == 0 && script.Get<float>("speed") == 1998, $"2000 calls make no garbage: {made} bytes");
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var turn = 0; turn < 1000; turn++)
        {
            script.Set("speed", script.Get<float>("speed") + 1);
            script.Set("by", script.Get<Entity>("by"));
        }
        made = GC.GetAllocatedBytesForCurrentThread() - before;
        check(made == 0 && script.Get<float>("speed") == 2998 && script.Get<Entity>("by") == cafe, $"nor do a thousand numbers and things that variables are given: {made} bytes");
    }

    /// <summary>A function that takes something else since its graph was read again.</summary>
    private static void OfAnotherType(Game game, Action<bool, string> check)
    {
        var graph = game.Graph("counts.fxgraph", Counts("int").Write());
        var script = Named(game, "Counter").AddGraph(graph);
        game.Frames(1);
        var count = script.Function<int>("Count");
        check(count.Call<int>(4) == 4, "a whole number is given as one");
        check(game.Graphs.Graphs.Reload(graph, Counts("float").Write()), "the graph is read again");
        check(Assert.Throws(() => count.Call(4)).Contains("of: float") && script.Function<float>("Count").Call<float>(4) == 4, "what was looked up before is not given a number of another sort without a word");
    }

    private static GraphFile Counts(string type)
    {
        var file = new GraphFile { Name = "counts" };
        var count = Function(file, "Count", type, new Param("of", type));
        count.Do("return", "", Of("value", count.Entry, "of"));
        return file;
    }

    /// <summary>One is taken off a thing and another put on in the same frame.</summary>
    private static void InPlaceOfAnother(Game game, Graph door, Action<bool, string> check)
    {
        var cafe = Named(game, "Mended door");
        var older = cafe.AddGraph(door);
        game.Frames(1);
        older.Remove();
        check(GraphScript.Of(cafe, door.Asset) is null, "one that was taken off is not found, though the frame goes on");
        var newer = cafe.AddGraph(door);
        check(GraphScript.On(cafe, door.Asset) == newer && GraphScript.On(cafe, door.Asset).Call("Open", 8) && newer.Get<float>("speed") == 8, "the one in its place is");
    }

    private static void Messages(Game game, Graph door, Action<bool, string> check)
    {
        var (cafe, other) = (Named(game, "Loud door"), Named(game, "Other door"));
        var (script, second) = (cafe.AddGraph(door), other.AddGraph(door));
        game.Frames(1);
        var heard = new List<string>();
        script.Raised += heard.Add;
        cafe.Connect((Entity thing, in GraphSaying said) => heard.Add(said.Name == "Opened" ? $"{thing.Name}: {said.Get<string>("say")} at {said.Get<float>("speed")} by {said.Get<Entity>("by").Name}" : said.Name));
        script.Call("Open", 4, "bang", other);
        second.Call("Open");
        script.Call("Shut");
        game.Frames(1);
        check(heard.SequenceEqual(["Opened", "Shut", "Loud door: bang at 4 by Other door", "Shut"]), $"its messages come to who listens to its thing: {string.Join("; ", heard)}");

        // Many of them, frame after frame: their values lie where those of the frames before did.
        var shut = second.Function("Shut");
        for (var warm = 0; warm < 4; warm++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10; frame++) Frame();
        var made = GC.GetAllocatedBytesForCurrentThread() - before;
        check(made == 0, $"messages make no garbage: {made} bytes");

        void Frame()
        {
            for (var turn = 0; turn < 100; turn++) shut.Call();
            game.World.Step();
        }
    }

    /// <summary>One graph sends a message of the game's to a thing of its choice, whose graph waits for it.</summary>
    private static void SentToOne(Game game, Action<bool, string> check)
    {
        var knocks = new GraphFile { Name = "knocks" };
        knocks.Variables.Add(new Variable { Name = "whom", Type = Thing, Exported = true });
        var starts = Hook(knocks, "OnStart");
        starts.Do("send", nameof(Knock), Of("of", starts.Value("var.get", "whom")), Of("payload", starts.Record("make", nameof(Knock), Is("Times", 3))));

        var waits = new GraphFile { Name = "waits" };
        waits.Variables.Add(new Variable { Name = "times", Type = "int" });
        waits.Variables.Add(new Variable { Name = "is late", Type = "bool" });
        var begins = Hook(waits, "OnStart");
        var wait = begins.Do("event.wait", nameof(Knock), Is("seconds", 0.2));
        begins.After("late").Do("var.set", "is late", Is("value", true));
        begins.After("came", wait).Do("var.set", "times", Of("value", begins.Record("break", nameof(Knock), Of("value", wait, "payload")), "Times"));

        var graph = game.Graph("waits.fxgraph", waits.Write());
        var (told, other) = (Named(game, "Told").AddGraph(graph), Named(game, "Other").AddGraph(graph));
        game.Frames(1);
        Named(game, "Knocker").AddGraph(game.Graph("knocks.fxgraph", knocks.Write())).Set("whom", told.Entity);
        game.Frames(3);
        check(told.Get<int>("times") == 3 && other.Get<int>("times") == 0, $"a message is sent to one thing, which waited for it: {told.Get<int>("times")}, {other.Get<int>("times")}; {game.Said(graph)}");
        game.Seconds(0.3f);
        check(other.Get<bool>("is late") && !told.Get<bool>("is late"), "and another one waits no longer than it says");
    }

    private static void BeforeItStarts(Game game, Graph door, Action<bool, string> check)
    {
        var cafe = Named(game, "Early door");
        var script = cafe.AddGraph(door);
        script.Set("speed", 6);
        script.Get<ScriptList<float>>("marks").Add(9);
        check(script.Call<float>("Twice", 2) == 4 && script.Get<float>("speed") == 6, "a graph is given values and called before its first frame");
        game.Frames(1);
        check(script.Get<float>("speed") == 6 && script.Get<ScriptList<float>>("marks")[0] == 9, "and starts with them");
        var lists = game.World.Lists.Count;
        var gone = Named(game, "Gone door").AddGraph(door);
        gone.Set("speed", 1);
        check(game.World.Lists.Count == lists + 1, "one more list");
        gone.Entity.Despawn();
        game.Frames(1);
        check(game.World.Lists.Count == lists, "what was made for one that never started is let go of");
    }

    /// <summary>By the names that the generator makes of a graph's file, <c>garden gate.fxgraph</c> beside this one.</summary>
    private static void ByItsNames(Game game, Action<bool, string> check)
    {
        foreach (var end in (string[])[".uid", ""]) game.File("garden gate.fxgraph" + end, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "garden gate.fxgraph" + end)));
        var gate = Named(game, "Gate");
        gate.AddGraph(game.Graphs.Graphs.Load(GameGraphs.GardenGate.File));
        GameGraphs.GardenGate.OpenWide(gate);
        check(GameGraphs.GardenGate.Speed.Get(gate) == 2.5f && GameGraphs.GardenGate.Notes.Get(gate).Items.SequenceEqual(["wide \"open\""]), "a graph's function has a name in code, with its defaults");
        GameGraphs.GardenGate.OpenWide(gate, newNote: "again", speed: 4);
        check(GameGraphs.GardenGate.Speed.Get(gate) == 4 && GameGraphs.GardenGate.Notes.Get(gate)[1] == "again", "and its parameters theirs");
        GameGraphs.GardenGate.Speed.Set(gate, 1);
        check(GameGraphs.GardenGate.On(gate).Get<float>("speed") == 1 && GameGraphs.GardenGate.Twice(gate, 4) == 8 && GameGraphs.GardenGate.TwiceAsync(gate, 5).Result == 10, "so do its variables, and what gives something");
        check(GameGraphs.GardenGate.Messages.OpenedWide == "Opened wide" && Assert.Throws(() => GameGraphs.GardenGate.OpenWide(Named(game, "Bush"))).Contains("Bush"), "and its messages; a thing without the graph is told of");
        var taken = typeof(GameGraphs.TooLarge).GetMethod("Count")!.GetParameters();
        check(taken.Select(static each => each.HasDefaultValue ? $"{each.DefaultValue}" : "").SequenceEqual(["", "", "", "", "", "", "-7", "255"]), "a default that its type has no room for is none in code: " + string.Join(", ", taken.Select(each => each.ToString())));
    }

    private const string Saved = "user://cafe.scene";

    /// <summary>A door that a bell and another door listen to: said in a scene alone.</summary>
    private static void ByAScene(Game game, Graph door, Action<bool, string> check)
    {
        var (cafe, bell, back) = (Named(game, "Front door"), Named(game, "Bell"), Named(game, "Back door"));
        bell.SetParent(cafe);
        back.SetParent(cafe);
        cafe.AddGraph(door);
        back.AddGraph(door);
        bell.AddScript<Listener>();
        var connections = game.World.ModuleOrAdd<SceneConnections>();
        var (opened, listener) = ($"{door.Asset}.Opened", typeof(Listener).FullName);
        connections.Add(cafe, new(opened, bell.Uuid, listener + ".Hear") { With = """{"speed": {"from": "speed"}, "say": {"from": "say"}, "by": {"sender": true}}""" });
        connections.Add(cafe, new(opened, back.Uuid, $"{door.Asset}.Open", Later: true) { With = """{"speed": 5, "by": {"from": "by"}}""" });
        connections.Add(cafe, new("Timer.Timeout", null, $"{door.Asset}.Shut"));
        connections.Add(cafe, new($"{door.Asset}.Shut", bell.Uuid, listener + ".Shut"));
        check(connections.Of(cafe).Count == 4, "connections name a graph's messages and functions by its file");
        Plays(game, cafe, door.Asset, check);
        foreach (var (says, why) in ((SceneConnection, string)[])
                 [
                     (new($"{door.Asset}.Slammed", null, "Entity.Despawn"), "no message 'Slammed'"), (new(opened, null, $"{door.Asset}.Slam"), "no function 'Slam'"),
                     (new(opened, null, $"{door.Asset}.Twice"), "not callable from outside"), (new(opened, null, $"{AssetId.Scheme}nothing.Open"), "not a file ID"),
                     (new(opened, null, $"{door.Asset}.Open") { With = """{"loud": 1}""" }, "no parameter 'loud'"), (new(opened, null, $"{door.Asset}.Open") { With = """{"speed": "a"}""" }, "requires a number"),
                 ])
        {
            var said = Heard(() => connections.Add(bell, says));
            check(said.Contains(why), $"a scene that says what is not there is told so: {said}");
        }
        game.State.SaveScene(Saved, cafe);
        var text = game.Application.Files.ReadText(Saved);
        check(text.Contains($"\"on\":\"{opened}\"") && text.Contains($"\"call\":\"{door.Asset}.Open\""), $"and they are saved so: {text}");

        // Read again while it plays: the rows find what is there now.
        var newer = Door();
        newer.Function("Open")!.Name = "Fling";
        var lost = Heard(() => game.Graphs.Graphs.Reload(door, newer.Write()));
        check(lost.Contains("no function 'Open'"), $"a function that went by another name is told of: {lost}");
        game.Graphs.Graphs.Reload(door, Door().Write());
        Plays(game, cafe, door.Asset, check);
    }

    /// <summary>A scene's connection to a graph that has a problem, until it is mended.</summary>
    private static void Mended(Game game, Action<bool, string> check)
    {
        var asset = game.File("Broken door.fxgraph", "no graph"u8.ToArray());
        var (broken, timer) = (Named(game, "Broken door"), Named(game, "Timer"));
        var graph = game.Graphs.Graphs.Load(asset);
        var said = Heard(() => game.World.ModuleOrAdd<SceneConnections>().Add(timer, new("Timer.Timeout", broken.Uuid, $"{asset}.Open") { With = """{"speed": 4}""" }));
        check(!graph.HasCode && said.Contains("could not be compiled"), $"a connection to a graph with a problem says so: {said}");
        check(game.Graphs.Graphs.Reload(graph, Door().Write()), "it is mended");
        var script = broken.AddGraph(graph);
        game.Frames(1);
        timer.Send(new Timer.Timeout());
        game.Frames(1);
        check(script.Get<float>("speed") == 4, "and the connection is as good as any");
    }

    /// <summary>What a tree of <see cref="ByAScene"/> does when its door is opened and its timer is up.</summary>
    private static void Plays(Game game, Entity cafe, AssetId door, Action<bool, string> check)
    {
        game.Frames(1);
        var (bell, back) = (Child(cafe, "Bell").Scripts.OfType<Listener>().Single(), GraphScript.On(Child(cafe, "Back door"), door));
        bell.Heard.Clear();
        back.Set("speed", 0);
        GraphScript.On(cafe, door).Call("Open", 3, "squeak", bell.Entity);
        game.Frames(2);
        check(bell.Heard.SequenceEqual(["squeak at 3 by Front door"]), $"a graph's message calls a C# method with its values: {string.Join("; ", bell.Heard)}");
        check(back.Get<float>("speed") == 5 && back.Get<string>("said") == "creak" && back.Get<Entity>("by") == bell.Entity, "and at the frame's end another graph's function, with a value, a default and what the message holds");
        cafe.Send(new Timer.Timeout());
        game.Frames(2);
        check(bell.Heard.Count == 2 && bell.Heard[1] == "shut" && GraphScript.On(cafe, door).Get<float>("speed") == 0, "the engine's message calls a graph's function");
    }

    private static Entity Child(Entity of, string name)
    {
        foreach (var child in of.Children)
            if (child.Name == name) return child;
        throw new Exception($"{of} has no {name}");
    }

    /// <summary>The same scene in a game that is started again, once the graph's file has another name.</summary>
    private static void AfterARename(Action<bool, string> check)
    {
        var folder = Game.FolderOf("outside");
        foreach (var end in (string[])["", ".uid"]) File.Move(Path.Combine(folder, DoorFile + end), Path.Combine(folder, "Old gate.fxgraph" + end));
        using var game = new Game("outside", again: true);
        var before = game.Application.Files.ReadText(Saved);
        var cafe = game.State.LoadSceneRoot(Saved);
        var door = cafe.Scripts.OfType<GraphScript>().Single().Asset;
        game.Frames(1);
        check(GraphScript.On(cafe, door).Graph!.Path == "res://Old gate.fxgraph", "a graph whose file has another name is found");
        game.State.SaveScene("user://again.scene", cafe);
        var after = game.Application.Files.ReadText("user://again.scene");
        check(after == before, $"the scene is written as it was, byte for byte: {after}");
        Plays(game, cafe, door, check);
    }

    /// <summary>What the log says meanwhile.</summary>
    internal static string Heard(Action action)
    {
        var said = new Ear();
        Core.Diagnostics.Log.AddWriter(said);
        try
        {
            action();
        }
        finally
        {
            Core.Diagnostics.Log.RemoveWriter(said);
        }
        return string.Join("; ", said.Heard);
    }

    private sealed class Ear : Core.Diagnostics.LogWriter
    {
        public readonly List<string> Heard = [];

        public override void Write(in Core.Diagnostics.LogEntry entry) => Heard.Add(entry.Text);
    }
}
