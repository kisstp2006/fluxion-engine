// SPDX-License-Identifier: MIT OR Apache-2.0
// The graphs of two small games, of what a beginner finds in the list of nodes and nothing else.
using Fluxion.Graph.Compiler;

namespace Fluxion.GraphGames.Tests;

using static Steps;

internal static class PlayedGraphs
{
    public const double WalkingSpeed = 120, JumpSpeed = 300, DoorSeconds = 0.5, DoorAngle = 90;

    /// <summary>Walks with left and right, jumps from the ground, and begins the level anew when it falls out of it.</summary>
    public static string Player(string level, double lowest)
    {
        var graph = new GraphFile { Name = "player" };
        graph.Variables.Add(new Variable { Name = "jumps", Type = "int" });
        graph.Variables.Add(new Variable { Name = "jump_sound", Type = "AssetId", Exported = true });
        var steps = Hook(graph, "OnFixedUpdate");
        var self = steps.This();
        var walk = steps.Call("InputActions.Axis", Is("negative", "left"), Is("positive", "right"));
        var speed = steps.Value("math.mul", "", Of("a", walk), Is("b", WalkingSpeed));
        var falls = steps.Record("break", "Vector2", Of("value", steps.Call("Physics2D.Velocity", Of("body", self))));
        steps.DoCall("Physics2D.SetVelocity", Of("body", self), Of("velocity", steps.Record("make", "Vector2", Of("X", speed), Of("Y", falls, "Y"))));

        var fell = Hook(graph, "OnUpdate");
        var where = fell.Record("break", "Vector2", Of("value", fell.Call("Moving2D.PlaceIn2D", Of("thing", fell.This()))));
        fell.If(fell.Value("compare.gt", "", Of("a", where, "Y"), Is("b", lowest)));
        fell.DoCall("GameState.ChangeScene", Is("path", level));

        steps.If(steps.Value("logic.and", "", Of("a", steps.Call("InputActions.JustPressed", Is("action", "jump"))),
                                              Of("b", steps.Call("Physics2D.IsOnGround", Of("body", self)))));
        var jump = steps.Record("make", "Vector2", Of("X", speed), Is("Y", -JumpSpeed));
        steps.DoCall("Physics2D.SetVelocity", Of("body", self), Of("velocity", jump));
        steps.DoCall("Sound.Play", Of("sound", steps.Value("var.get", "jump_sound")));
        steps.Do("var.set", "jumps", Of("value", steps.Value("math.add", "", Of("a", steps.Value("var.get", "jumps")), Is("b", 1))));
        return graph.Write();
    }

    /// <summary>Goes when the player touches it: a sound, one more saved, and the score shows it.</summary>
    public static string Coin()
    {
        var graph = new GraphFile { Name = "coin" };
        graph.Variables.Add(new Variable { Name = "sound", Type = "AssetId", Exported = true });
        var steps = On(graph, "Collider2D.ContactBegan");
        steps.If(steps.Call("Things.IsInGroup", Of("thing", steps.Heard("Collider2D.ContactBegan"), "Body"), Is("group", "player")));
        steps.DoCall("Sound.Play", Of("sound", steps.Value("var.get", "sound")), Is("pitch", 1.5));
        steps.DoCall("SavedValues.SetNumber", Is("name", "coins"),
                     Of("value", steps.Value("math.add", "", Of("a", steps.Call("SavedValues.Number", Is("name", "coins"), Is("otherwise", 0))), Is("b", 1))));
        var coins = steps.Call("SavedValues.Number", Is("name", "coins"), Is("otherwise", 0));
        steps.DoCall("ControlExtensions.SetUiText", Of("entity", steps.Call("GameWorld.FindByName", Is("name", "Score"))),
                     Of("text", steps.Value("text.join", "", Is("pattern", "Coins: {coins:0}"), Of("coins", coins))));
        steps.DoCall("Entity.Despawn", Of("self", steps.This()));
        return graph.Write();
    }

    /// <summary>On a door's area: opens the leaf beside it for the player, waits until nobody is there, and closes it.</summary>
    public static string Door()
    {
        var graph = new GraphFile { Name = "door" };
        graph.Variables.Add(new Variable { Name = "open", Type = "bool", Exported = true });
        graph.Variables.Add(new Variable { Name = "sound", Type = "AssetId", Exported = true });
        var steps = On(graph, "Area3D.BodyEntered");
        steps.If(steps.Value("logic.and", "", Of("a", steps.Call("Things.IsInGroup", Of("thing", steps.Heard("Area3D.BodyEntered"), "Body"), Is("group", "player"))),
                                              Of("b", steps.Value("logic.not", "", Of("a", steps.Value("var.get", "open"))))));
        steps.Do("var.set", "open", Is("value", true));
        var leaf = steps.Call("GameWorld.FindByName", Is("name", "Leaf"));
        steps.DoCall("Sound.PlaySound", Of("thing", leaf), Of("sound", steps.Value("var.get", "sound")));
        steps.DoCall("Gliding3D.TurnTo", Of("thing", leaf), Is("degrees", Three(0, DoorAngle, 0)), Is("seconds", DoorSeconds), Is("ease", "QuadInOut"));
        steps.Do("flow.wait_until", "", Of("condition", steps.Value("logic.not", "", Of("a", steps.Call("Physics3D.HasOverlappingBodies", Of("area", steps.This()))))));
        steps.DoCall("Gliding3D.TurnTo", Of("thing", leaf), Is("degrees", Three(0, 0, 0)), Is("seconds", DoorSeconds), Is("ease", "QuadInOut"));
        steps.Do("var.set", "open", Is("value", false));
        return graph.Write();
    }
}
