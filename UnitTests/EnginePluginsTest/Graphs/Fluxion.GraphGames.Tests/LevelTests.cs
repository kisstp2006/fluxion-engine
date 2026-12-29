// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics2D;
using Fluxion.Plugins.Scripting;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace Fluxion.GraphGames.Tests;

internal static class LevelTests
{
    private const double Lowest = 400;

    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("level", "Physics2D", "UI");
        var world = game.World;
        foreach (var action in (string[])["left", "right", "jump"]) game.Application.Input.Actions.Add(new InputActionDefinition(action, []));
        var (jumpSound, coinSound) = (game.Sound("jump.wav", 0.2f), game.Sound("coin.wav", 0.2f));
        const string Level = "user://level.scene";
        var playing = game.Graph("player.fxgraph", PlayedGraphs.Player(Level, Lowest));
        var coins = game.Graph("coin.fxgraph", PlayedGraphs.Coin());

        world.Spawn(Transform2D.At(0, 10), new Collider2D { Extents = new(200, 10) }).Name = "Floor";
        var player = world.Spawn(Transform2D.At(0, -8), new RigidBody2D { LockRotation = true, GravityScale = 10 }, new Collider2D { Extents = new(8, 8) });
        (player.Name, var walks) = ("Player", player.AddGraph(playing));
        player.Groups.Add("player");
        var score = world.Spawn(new Control(), new Label());
        score.Name = "Score";
        var coin = world.Spawn(Transform2D.At(60, -8), new Collider2D { Extents = new(6, 6), Sensor = true });
        var given = coin.AddGraph(coins);
        game.Frames(3);
        (walks.The<AssetId>("jump_sound"), given.The<AssetId>("sound")) = (jumpSound, coinSound);
        // What the scene is begun anew from: the player alone.
        game.State.SaveScene(Level, player);

        float X() => player.Get<Transform2D>().Value.X;
        float Y() => player.Get<Transform2D>().Value.Y;
        InputAction Action(string name) => game.Application.Input.Actions[name];
        string Wrong() => game.Said(playing) + game.Said(coins);

        game.Frames(10);
        check(MathF.Abs(X()) < 0.5f && MathF.Abs(Y() + 8) < 1, $"a player who is told nothing stands: {X()}, {Y()}; {Wrong()}");
        Action("right").Press();
        game.Seconds(0.25f);
        check(MathF.Abs(X() - (float)PlayedGraphs.WalkingSpeed * 0.25f) < 6, $"right takes it to the right at its speed: {X()}; {Wrong()}");

        Action("right").Release();
        Action("jump").Press();
        game.Frames(2);
        check(walks.The<int>("jumps") == 1 && Y() < -9 && game.Playing == 1, $"a jump goes up from the ground and is heard: {walks.The<int>("jumps")} jumps, at {Y()}, {game.Playing} sounds; {Wrong()}");
        Action("jump").Release();
        game.Frames(2);
        Action("jump").Press();
        game.Frames(2);
        check(walks.The<int>("jumps") == 1, "in the air there is no other");
        Action("jump").Release();
        game.Seconds(1);
        check(MathF.Abs(Y() + 8) < 1 && game.Playing == 0, $"it comes down again, and the sound has gone with its end: at {Y()}, {game.Playing} sounds");

        check(coin.IsAlive, "a coin out of reach stays");
        Action("right").Press();
        game.Seconds(0.3f);
        Action("right").Release();
        check(!coin.IsAlive && game.Application.Saved.Number("coins") == 1, $"one that is touched goes and is counted: at {X()}; {Wrong()}");
        check(score.UiText() == "Coins: 1", $"and the score shows it: \"{score.UiText()}\"");

        // Out of the level.
        var kept = world.Spawn();
        kept.IsSaved = false;
        player.PutAt(new Vector2(500, 0));
        game.Seconds(2);
        check(!player.IsAlive && !score.IsAlive && kept.IsAlive, $"who falls out of the level begins it anew, and what no scene keeps stays: {Wrong()}");
        var again = world.FindByName("Player");
        check(!again.IsNone && MathF.Abs(again.PlaceIn2D().X) < 1, "at the start");
        check(game.Application.Saved.Number("coins") == 1, "with what was saved");

        game.Dispose();
        using var later = game.Open();
        check(later.Saved.Number("coins") == 1 && later.Saved.Number("lives", 3) == 3, "which the next run finds too");
    }
}
