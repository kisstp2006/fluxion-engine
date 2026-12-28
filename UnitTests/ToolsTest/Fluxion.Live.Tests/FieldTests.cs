// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>What a thing of the running world has.</summary>
internal static class FieldTests
{
    private static JsonNode? At(string? json, params string[] path)
    {
        var node = json is null ? null : JsonNode.Parse(json);
        foreach (var key in path) node = node is JsonArray list ? list[int.Parse(key)] : node?[key];
        return node;
    }

    private static void IsJson(string? found, string? wanted, string what) =>
        Check(JsonNode.DeepEquals(found is null ? null : JsonNode.Parse(found), wanted is null ? null : JsonNode.Parse(wanted)), $"{what}: {found}, not {wanted}");

    public static void Told()
    {
        using var game = new Watched();
        var (lamp, stone) = (game.World.Named("Lamp"), game.World.Named("Stone"));
        lamp.Add(new Lantern());
        stone.Add(new Weight { Grams = 40 });
        lamp.AddScript<Door>();
        game.Live.Pick([lamp.Id.Value, stone.Id.Value]);
        game.Until(() => game.Things.Count >= 2, "both that are picked are told");
        var json = game.Things.LastOf(thing => thing.Id == lamp.Id.Value)!.Json;
        IsJson(json, """{"name":"Lamp","Lantern":{"oil":1,"glow":{"strength":3,"reach":7}},"scripts":[{"type":"Fluxion.Live.Tests.Door","enabled":true,"pause":"pausable","Keys":2,"Sign":"closed","Codes":[1,2,3]}]}""", "as a scene has a thing, with every field");
        var before = game.Things.Count;
        game.Rest();
        Same(game.Things.Count, before, "what stands still is told once");
        lamp.Get<Lantern>().Value.Glow.Reach = 9;
        game.Until(() => At(game.Things.Last?.Json, "Lantern", "glow", "reach")?.GetValue<float>() == 9, "a field the game changed");
        lamp.GetScript<Door>()!.Keys--;
        game.Until(() => At(game.Things.Last?.Json, "scripts", "0", "Keys")?.GetValue<int>() == 1, "and one of a script");
        lamp.Name = "Other";
        game.Until(() => At(game.Things.Last?.Json, "name")?.GetValue<string>() == "Other", "its name");
        stone.Despawn();
        game.Until(() => game.Things.Last is { Json: null } gone && gone.Id == stone.Id.Value, "that it is gone");
        before = game.Things.Count;
        game.Rest(0.2);
        Same(game.Things.Count, before, "once");
        game.Live.Pick([]);
        game.Rest(0.1);
        lamp.Name = "Unseen";
        game.Rest();
        Same(game.Things.Count, before, "one that is not picked any more is not told");
        // One that moves all the time is told ten times a second and not in each frame.
        lamp.AddScript<Turning>();
        game.Live.Pick([lamp.Id.Value]);
        game.Until(() => game.Things.Count > before, "it moves");
        before = game.Things.Count;
        game.Rest(1);
        Check(game.Things.Count - before is >= 5 and <= 12, $"some ten times a second: {game.Things.Count - before}");
    }

    public static void Changed()
    {
        using var game = new Watched();
        var lamp = game.World.Named("Lamp");
        lamp.Add(new Lantern());
        var door = lamp.AddScript<Door>();
        var id = lamp.Id.Value;

        var answer = game.Set(id, "Lantern/oil", "0.5");
        Check(answer is { Was: "1", Now: "0.5", Wrong: null, IsGone: false } && lamp.Get<Lantern>().Value.Oil == 0.5f, "a field: " + answer);
        answer = game.Set(id, "Lantern/oil", null);
        Check(answer is { Was: "0.5", Now: "1" } && lamp.Get<Lantern>().Value.Oil == 1, "put back as the code has it: " + answer);
        answer = game.Set(id, "Lantern/glow/reach", "11");
        Check(answer is { Was: "7", Now: "11" } && lamp.Get<Lantern>().Value.Glow is { Strength: 3, Reach: 11 }, "a part of a field, its other parts as they are: " + answer);
        answer = game.Set(id, "Lantern/glow/reach", null);
        Check(answer is { Now: "7" } && lamp.Get<Lantern>().Value.Glow is { Strength: 3, Reach: 7 }, "and put back: " + answer);
        answer = game.Set(id, "Lantern/glow", """{"strength":1,"reach":2}""");
        Check(lamp.Get<Lantern>().Value.Glow is { Strength: 1, Reach: 2 }, "a whole one: " + answer);

        answer = game.Set(id, "Lantern/farthest", "50");
        Check(answer is { Was: null, Now: "50" } && lamp.Get<Lantern>().Value.Farthest == 50, "one that was without an end: " + answer);
        answer = game.Set(id, "Lantern/farthest", null);
        Check(answer is { Was: "50", Now: null } && lamp.Get<Lantern>().Value is { Farthest: float.PositiveInfinity, Glow.Strength: 1 }, "and is so again, which no JSON can say: " + answer);

        answer = game.Set(id, "scripts/0/Keys", "9");
        Check(answer is { Was: "2", Now: "9" } && door.Keys == 9, "a script's field by its place: " + answer);
        answer = game.Set(id, "scripts/Fluxion.Live.Tests.Door/Sign", "\"nyitva\"");
        Check(answer is { Was: "\"closed\"", Now: "\"nyitva\"" } && door.Sign == "nyitva", "or by its type: " + answer);
        answer = game.Set(id, "scripts/0/Codes/1", "20");
        Check(answer is { Was: "2", Now: "20" } && door.Codes.SequenceEqual([1, 20, 3]), "an item of a list: " + answer);
        game.Set(id, "scripts/0/Codes/3", "4");
        Check(door.Codes.SequenceEqual([1, 20, 3, 4]), "one more at its end");
        game.Set(id, "scripts/0/Codes/0", null);
        Check(door.Codes.SequenceEqual([20, 3, 4]), "and one less");
        answer = game.Set(id, "scripts/0/Codes", null);
        Check(door.Codes.SequenceEqual([1, 2, 3]), "the list as the code has it: " + answer);
        answer = game.Set(id, "scripts/0/enabled", "false");
        Check(answer is { Was: "true", Now: "false" } && !door.Enabled, "a script switched off: " + answer);
        Check(ReferenceEquals(lamp.GetScript<Door>(), door), "it is the same script all along");

        answer = game.Set(id, "name", "\"Old lamp\"");
        Check(answer is { Was: "\"Lamp\"", Now: "\"Old lamp\"" } && lamp.Name == "Old lamp", "its name: " + answer);
        answer = game.Set(id, "enabled", "false");
        Check(answer is { Was: "true", Now: "false" } && !lamp.Enabled, "switched off: " + answer);
        answer = game.Set(id, "enabled", null);
        Check(answer is { Was: "false", Now: "true" } && lamp.Enabled, "and on: " + answer);
        answer = game.Set(id, "groups", """["lamps","old"]""");
        Check(answer.Was is null && lamp.World.Tree.GroupsOf(lamp.Id).ToArray().SequenceEqual(["lamps", "old"]), "its groups: " + answer);
        answer = game.Set(id, "groups", null);
        Check(answer.Now is null && lamp.World.Tree.GroupsOf(lamp.Id).Length == 0, "and none: " + answer);
    }

    public static void PartsAndScripts()
    {
        using var game = new Watched();
        var stone = game.World.Named("Stone");
        var id = stone.Id.Value;
        var answer = game.Set(id, "Lantern", """{"oil":0.25}""");
        Check(answer.Was is null && stone.Get<Lantern>().Value is { Oil: 0.25f, Glow.Reach: 7 }, "a component put on: " + answer);
        answer = game.Set(id, "Lantern/enabled", "false");
        Check(answer is { Was: "true", Now: "false" } && stone.Has<Lantern>() == false, "and switched off: " + answer);
        game.Set(id, "Lantern/enabled", "true");
        answer = game.Set(id, "Lantern", null);
        Check(answer.Now is null && !stone.Has<Lantern>(), "and taken off: " + answer);
        game.Set(id, "Lantern", answer.Was);
        Check(stone.Get<Lantern>().Value is { Oil: 0.25f, Glow.Reach: 7 }, "what it was is what puts it back");
        game.Set(id, "Lantern", """{"glow":{"strength":8,"reach":8}}""");
        Check(stone.Get<Lantern>().Value is { Oil: 1, Glow.Reach: 8 }, "another whole one: what it does not say is as the code has it");

        answer = game.Set(id, "scripts/0", """{"type":"Fluxion.Live.Tests.Door","Keys":5}""");
        var door = stone.GetScript<Door>();
        Check(answer.Was is null && door is { Keys: 5, Sign: "closed", IsAttached: true }, "a script put on: " + answer);
        game.Set(id, "scripts/1", """{"type":"Fluxion.Live.Tests.Door","Keys":6}""");
        answer = game.Set(id, "scripts/Fluxion.Live.Tests.Door#2/Keys", "7");
        Check(answer is { Was: "6", Now: "7" } && door!.Keys == 5, "the second of a type: " + answer);
        answer = game.Set(id, "scripts/0", null);
        Check(!door!.IsAttached && stone.GetScript<Door>()!.Keys == 7, "the first one taken off: " + answer);
        answer = game.Set(id, "scripts/0", """{"type":"Fluxion.Live.Tests.Turning"}""");
        Check(stone.GetScript<Door>() is null && stone.GetScript<Turning>() is not null, "another in its place: " + answer);
        // One that no scene could make is there all the same, but its fields are only to be read.
        var hinge = game.World.Named("Hinge");
        var squeaking = hinge.AddScript(new Hinge(3));
        answer = game.Set(hinge.Id.Value, "scripts/0/enabled", "false");
        Check(answer is { Was: "true", Now: "false" } && !squeaking.Enabled, "a script no scene could make: " + answer);
        answer = game.Set(hinge.Id.Value, "scripts/0/Squeak", "1.5");
        Check(answer.Wrong?.Contains("Squeak") == true && squeaking.Squeak == 3, "whose fields nothing here can change: " + answer);
        game.Live.Pick([hinge.Id.Value], own: true);
        game.Until(() => At(game.Things.Last?.Own, "0", "Squeak")?.GetValue<string>() == "3", "but they are told");
        game.Set(id, "scripts/0", """{"type":"Fluxion.Live.Tests.Hinge"}""");
        Check(stone.GetScript<Turning>() is not null, "one that cannot be made takes no other's place");
        answer = game.Set(id, "", null);
        Check(!stone.IsAlive && answer.Now is null && At(answer.Was, "name")?.GetValue<string>() == "Stone", "the whole thing gone, and what it was: " + answer);
    }

    /// <summary>A component that needs a plugin which is off is there as its text, and is changed like any other.</summary>
    public static void PartsOfPluginsThatAreOff()
    {
        using var game = new Watched();
        var stone = game.World.Named("Stone");
        var id = stone.Id.Value;
        var answer = game.Set(id, "MusicBox", """{"tune":"uid://0f8fad5b-d9cb-469f-a165-70867728950e"}""");
        Check(answer is { Was: null, Wrong: null } && At(answer.Now, "tune") is not null && !stone.Has<MusicBox>(), "one put on: " + answer);
        answer = game.Set(id, "MusicBox/volume", "0.5");
        Check(answer is { Now: "0.5", Wrong: null }, "a field of it: " + answer);
        answer = game.Set(id, "MusicBox/enabled", "false");
        Check(answer is { Was: "true", Now: "false", Wrong: null }, "switched off: " + answer);
        answer = game.Set(id, "MusicBox/enabled", null);
        Check(answer is { Was: "false", Now: "true", Wrong: null }, "and on: " + answer);
        answer = game.Set(id, "MusicBox", """{"tune":"uid://0f8fad5b-d9cb-469f-a165-70867728950e","volume":3}""");
        Check(At(answer.Now, "volume")?.GetValue<float>() == 3 && answer.Wrong is null, "a whole other one: " + answer);
        answer = game.Set(id, "MusicBox", null);
        Check(answer is { Now: null, Wrong: null }, "and taken off: " + answer);
        answer = game.Set(id, "MusicBox/volume", "2");
        Check(answer.Wrong?.Contains("MusicBox") == true, "then it has none: " + answer);
    }

    public static void Refused()
    {
        using var game = new Watched();
        var lamp = game.World.Named("Lamp");
        lamp.Add(new Lantern());
        var door = lamp.AddScript<Door>();
        var id = lamp.Id.Value;
        foreach (var (path, json, says) in ((string, string?, string)[])
                 [
                     ("Lantern/oil", "\"much\"", "oil"), ("Lantern/glow/reach", "[]", "reach"), ("Lantern/wick", "1", "wick"), ("Weight/grams", "3", "Weight"), ("Nothing/at", "3", "Nothing"), ("Nothing", "{}", "Nothing"),
                     ("scripts/4/Keys", "1", "4"), ("scripts/Game.Missing/Keys", "1", "Game.Missing"), ("scripts/1", """{"type":"Game.Missing"}""", "Game.Missing"), ("scripts/0/Keys", "\"two\"", "Keys"),
                     ("scripts/0/Codes/9", "1", "3"), ("scripts", "[]", "one by one"), ("", "{}", "whole"), ("name", "4", ""),
                 ])
        {
            var answer = game.Set(id, path, json);
            Check(answer is { Wrong: { } wrong, IsGone: false } && wrong.Contains(says), $"{path} = {json} is refused, and why: {answer}");
        }
        Check(lamp.IsAlive && lamp.Name == "Lamp" && lamp.Get<Lantern>().Value is { Oil: 1, Glow.Reach: 7 } && door is { Keys: 2 } && lamp.Scripts.Count == 1 && !lamp.Has<Weight>(), "and nothing is changed by it");
        lamp.Despawn();
        Check(game.Set(id, "name", "\"Gone\"") is { IsGone: true, Wrong: null }, "one that is gone is said to be");
    }

    public static void Own()
    {
        using var game = new Watched();
        var lamp = game.World.Named("Lamp");
        var door = lamp.AddScript<Door>();
        game.Live.Pick([lamp.Id.Value]);
        game.Until(() => game.Things.Last is { Own: null }, "private fields are told only where they are asked for");
        game.Live.Pick([lamp.Id.Value], own: true);
        game.Until(() => At(game.Things.Last?.Own, "0", "_knocks")?.GetValue<string>() == "0", "then as words");
        Check(At(game.Things.Last!.Own, "0") is JsonObject fields && fields.Count == 2 && fields.ContainsKey("Visitor"), "those no scene has, by the names in the code: " + game.Things.Last!.Own);
        door.Knock("Ödön");
        game.Until(() => At(game.Things.Last?.Own, "0", "Visitor")?.GetValue<string>() == "Ödön" && At(game.Things.Last?.Own, "0", "_knocks")?.GetValue<string>() == "1", "and again when they change");
    }
}
