// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;

namespace Fluxion.GraphGames.Tests;

using static Steps;
using Graph = Fluxion.Plugins.Scripting.Graph;

/// <summary>What a graph does last, as its thing goes, its state is left or the game ends: it reaches there what a C# script does.</summary>
internal static class EndingTests
{
    private const int Frames = 5;

    public static void Run(Action<bool, string> check)
    {
        SaysGoodbye(check);
        StateLeft(check);
        GameOver(check);
        BeforeItBegan(check);
    }

    /// <summary>Counts its frames, and as it stops saves how many, whether it is the player, and how many it noted.</summary>
    private static string Keeper()
    {
        var graph = new GraphFile { Name = "keeper" };
        graph.Variables.Add(new Variable { Name = "frames", Type = "float" });
        graph.Variables.Add(new Variable { Name = "notes", Type = "NumberList" });
        var update = Hook(graph, "OnUpdate");
        update.Do("var.set", "frames", Of("value", update.Value("math.add", "", Of("a", update.Value("var.get", "frames")), Is("b", 1))));
        update.DoCall("NumberList.add", Of("list", update.Value("var.get", "notes")), Is("item", 1));
        var stop = Hook(graph, "OnStop");
        stop.DoCall("SavedValues.SetNumber", Is("name", "best"), Of("value", stop.Value("var.get", "frames")));
        stop.DoCall("SavedValues.SetYes", Is("name", "is player"), Of("value", stop.Call("Things.IsInGroup", Of("thing", stop.This()), Is("group", "player"))));
        stop.DoCall("SavedValues.SetNumber", Is("name", "notes"), Of("value", stop.Call("NumberList.count", Of("list", stop.Value("var.get", "notes")))));
        return graph.Write();
    }

    private static Graph Play(Game game)
    {
        var graph = game.Graph("keeper.fxgraph", Keeper());
        var player = game.World.Spawn(Transform2D.At(0, 0));
        player.Groups.Add("player");
        player.AddGraph(graph);
        game.Frames(Frames);
        return graph;
    }

    private static string Kept(GameApplication game) => $"{game.Saved.Number("best")} frames, {game.Saved.Number("notes")} notes, player: {game.Saved.IsYes("is player")}";

    private static void StateLeft(Action<bool, string> check)
    {
        using var game = new Game("left");
        var graph = Play(game);
        game.Application.SetState(new Playing());
        check(Kept(game.Application) == $"{Frames} frames, {Frames} notes, player: True", $"a graph saves what it wants to as its state is left: {Kept(game.Application)}; {game.Said(graph)}");
        check(GameState.Running is null && GameWorld.Running is null, "and no state runs once it is left");
    }

    private static void GameOver(Action<bool, string> check)
    {
        using (var game = new Game("over")) Play(game);
        using var again = new Game("over", again: true);
        check(Kept(again.Application) == $"{Frames} frames, {Frames} notes, player: True", $"and as the game ends: {Kept(again.Application)}");
    }

    /// <summary>What was made for a graph whose world goes before it could begin is let go of with the world.</summary>
    private static void BeforeItBegan(Action<bool, string> check)
    {
        using var game = new Game("unbegun");
        var script = game.World.Spawn().AddGraph(game.Graph("keeper.fxgraph", Keeper()));
        script.Set("frames", 3);
        check(script.Instance is not null, "a graph has its variables before it begins, where they are asked for");
        game.Application.SetState(new Playing());
        check(script.Instance is null, "and none once its world is gone");
    }

    /// <summary>A message in OnStop is heard while the thing lives, and so is one said after the graph was taken off.</summary>
    private static void SaysGoodbye(Action<bool, string> check)
    {
        const string Text = "ReflectStr";
        var file = new GraphFile { Name = "guest" };
        file.Messages.Add(new Message { Name = "Left", Params = [new("say", Text)] });
        var stop = Hook(file, "OnStop");
        stop.Do("message.say", "Left", Is("say", "goodbye"));
        using var game = new Game("goodbye");
        var graph = game.Graph("guest.fxgraph", file.Write());
        var heard = new List<string>();
        var (stays, goes) = (Guest("stays"), Guest("goes"));
        game.Frames(1);
        stays.Scripts.OfType<GraphScript>().Single().Remove();
        goes.Despawn();
        game.Frames(3);
        check(heard.SequenceEqual(["stays: goodbye"]), $"what a graph says as it is taken off is heard while its thing lives: {string.Join("; ", heard)}; {game.Said(graph)}");

        Entity Guest(string name)
        {
            var guest = game.World.Spawn();
            guest.Name = name;
            guest.AddGraph(graph);
            guest.Connect((Entity thing, in GraphSaying said) => heard.Add($"{thing.Name}: {said.Get<string>("say")}"));
            return guest;
        }
    }
}
