// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Entity = Fluxion.Core.World.Entity;

namespace Fluxion.GraphGames.Tests;

/// <summary>How somebody goes, and where to: what a game makes of its own.</summary>
public enum Gait { Slow, VeryFast }

public readonly record struct Frame(float X, float Y, float Width, float Height);

public record struct Route
{
    public Vector2 Goal;
    public Color Light;
    public Gait Gait;
    public EntityId Guide;
    public AssetId Sound;
    [FormerName("Length")] public int Steps;
}

[ScriptApi]
public static class Routes
{
    public static int Steps(Route route) => route.Steps;
    public static float Width(Frame frame) => frame.Width;
    public static bool IsFast(Gait gait) => gait == Gait.VeryFast;
}

/// <summary>A script with the fields that the graph has variables of.</summary>
public sealed class Wanderer : Script
{
    public Vector2 Place = new(3, 4);
    public Vector3 Point = new(5, 6, 7);
    public Quaternion Turn = Quaternion.Identity;
    public Color Shade = Color.Black;
    public Gait Gait;
    public Frame Frame;
    public Route Route;
    public float Speed = 1;
    public AssetId Sound;
}

/// <summary>A graph's variable takes a value in every form in which scenes have one, and is written as a field of a C# script is: from a scene, over what a prefab
/// gave it, and while the game runs.</summary>
internal static class FormsTests
{
    private const string Guest = "11111111-1111-4111-8111-111111111111", Host = "22222222-2222-4222-8222-222222222222", Room = "33333333-3333-4333-8333-333333333333";
    private const string Hall = "res://hall.scene", House = "res://house.scene", Saved = "user://saved.scene";

    /// <param name="From">What it holds before, which is what the graph says too.</param>
    private readonly record struct Form(string Variable, string Given, object From, object Now);

    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("forms");
        var graph = game.Graph("walking.fxgraph", Written()).Asset;
        var sound = game.Sound("step.wav", 0.1f);
        var part = game.Application.Files.Assets.AddPart(sound, "beat/0");
        var forms = Forms(sound, part);

        var failed = new List<string>();
        foreach (var form in forms)
            if (Tried(() => InAScene(game, graph, form)) is { } wrong) failed.Add($"{form.Variable} {form.Given}: {wrong}");
        check(failed.Count == 0, $"{forms.Length - failed.Count} of {forms.Length} forms are taken from a scene. Not:\n    {string.Join("\n    ", failed)}");
        failed.Clear();
        foreach (var form in forms)
            if (Tried(() => OverAPrefab(game, graph, form)) is { } wrong) failed.Add($"{form.Variable} {form.Given}: {wrong}");
        check(failed.Count == 0, $"{forms.Length - failed.Count} of {forms.Length} forms are taken over what a prefab gives. Not:\n    {string.Join("\n    ", failed)}");
        failed.Clear();
        foreach (var form in forms)
            if (Tried(() => AsItRuns(game, form)) is { } wrong) failed.Add($"{form.Variable} {form.Given}: {wrong}");
        check(failed.Count == 0, $"{forms.Length - failed.Count} of {forms.Length} forms are taken while the game runs. Not:\n    {string.Join("\n    ", failed)}");
        WrittenAsAField(game, graph, sound, part, check);
        KeptUntilItRuns(game, check);
        WhatFits(game, check);
    }

    private static string? Tried(Func<string?> test)
    {
        try
        {
            return test();
        }
        catch (Exception wrong)
        {
            return wrong.Message;
        }
    }

    private static string Written()
    {
        var graph = new GraphFile { Name = "walking" };
        void Add(string name, string type, JsonNode? value = null) => graph.Variables.Add(new Variable { Name = name, Type = type, Default = value, Exported = true });
        Add("Place", "Vector2", Steps.Two(3, 4));
        Add("Point", "Vector3", Steps.Three(5, 6, 7));
        Add("Turn", "Quaternion", new JsonObject { ["W"] = 1 });
        Add("Shade", "Color", new JsonObject { ["A"] = 1 });
        Add("Gait", "Gait");
        Add("Frame", "Frame", new JsonObject { ["X"] = 1, ["Y"] = 2, ["Width"] = 3, ["Height"] = 4 });
        Add("Route", "Route", new JsonObject { ["Goal"] = Steps.Two(8, 9), ["Steps"] = 2 });
        Add("Speed", "float", 1);
        Add("Sound", "AssetId");
        Add("places", "Vector2List");
        return graph.Write();
    }

    private static Form[] Forms(AssetId sound, AssetId part)
    {
        var (place, point, shade) = (new Vector2(3, 4), new Vector3(5, 6, 7), Color.Black);
        var (frame, route) = (new Frame(1, 2, 3, 4), new Route { Goal = new(8, 9), Steps = 2 });
        return
        [
            // As the engine's own parts have them, as a C# script's fields, and as the nodes' records.
            new("Place", """{ "x": 1, "y": 2 }""", place, new Vector2(1, 2)),
            new("Place", "[ 1, 2 ]", place, new Vector2(1, 2)),
            new("Place", """{ "X": 1, "Y": 2 }""", place, new Vector2(1, 2)),
            // Some fields alone: the others stay.
            new("Place", """{ "x": 1 }""", place, new Vector2(1, 4)),
            new("Place", """{ "Y": 1 }""", place, new Vector2(3, 1)),
            new("Point", """{ "x": 1, "y": 2, "z": 3 }""", point, new Vector3(1, 2, 3)),
            new("Point", "[ 1, 2, 3 ]", point, new Vector3(1, 2, 3)),
            new("Point", """{ "y": 1 }""", point, new Vector3(5, 1, 7)),
            new("Turn", "[ 0, 1, 0, 0 ]", Quaternion.Identity, new Quaternion(0, 1, 0, 0)),
            new("Turn", """{ "x": 0, "y": 1, "z": 0, "w": 0 }""", Quaternion.Identity, new Quaternion(0, 1, 0, 0)),
            new("Shade", """{ "r": 1, "g": 0.5, "b": 0.25, "a": 0.75 }""", shade, new Color(1, 0.5f, 0.25f, 0.75f)),
            new("Shade", """{ "R": 1, "G": 0.5, "B": 0.25, "A": 0.75 }""", shade, new Color(1, 0.5f, 0.25f, 0.75f)),
            new("Shade", "[ 1, 0.5, 0.25, 0.75 ]", shade, new Color(1, 0.5f, 0.25f, 0.75f)),
            new("Shade", """{ "g": 0.5 }""", shade, new Color(0, 0.5f, 0)),
            new("Gait", "\"very_fast\"", Gait.Slow, Gait.VeryFast),
            new("Gait", "\"VeryFast\"", Gait.Slow, Gait.VeryFast),
            new("Gait", "1", Gait.Slow, Gait.VeryFast),
            new("Frame", """{ "Width": 9 }""", frame, new Frame(1, 2, 9, 4)),
            new("Frame", """{ "x": 5, "height": 6 }""", frame, new Frame(5, 2, 3, 6)),
            new("Frame", "[ 5, 6, 7, 8 ]", frame, new Frame(5, 6, 7, 8)),
            new("Route", """{ "Goal": [ 1, 2 ], "Gait": "very_fast" }""", route, new Route { Goal = new(1, 2), Gait = Gait.VeryFast, Steps = 2 }),
            new("Route", """{ "goal": { "x": 1 }, "light": { "g": 1 } }""", route, new Route { Goal = new(1, 9), Light = new(0, 1, 0, 0), Steps = 2 }),
            new("Route", """{ "Length": 7 }""", route, new Route { Goal = new(8, 9), Steps = 7 }),
            new("Route", $$"""{ "Guide": "{{Guest}}" }""", route, $"{route.Goal} led by {Guest}"),
            new("Route", $$"""{ "Sound": "{{sound}}" }""", route, new Route { Goal = new(8, 9), Steps = 2, Sound = sound }),
            new("Sound", $"\"{sound}\"", AssetId.None, sound),
            new("Sound", "\"res://step.wav\"", AssetId.None, sound),
            new("Sound", $"\"{sound}#beat/0\"", AssetId.None, part),
            // With what people leave in what they write by hand.
            new("Speed", "/* faster */ 2", 1f, 2f),
            new("Place", "[ 1, 2, ]", place, new Vector2(1, 2)),
        ];
    }

    /// <summary>A scene with the graph on a thing, and somebody below it.</summary>
    private static byte[] SceneOf(AssetId graph, string given) => Encoding.UTF8.GetBytes($$"""
        { "fluxion_scene": 3, "entities": [
          { "uuid": "{{Host}}", "name": "Host", "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{graph}}"{{(given.Length > 0 ? ", " + given : "")}} } ] },
          { "uuid": "{{Guest}}", "name": "Guest", "parent": "{{Host}}" } ] }
        """);

    private static GraphScript On(Entity thing) => thing.Scripts.OfType<GraphScript>().Single();

    private static EntityId BelowOf(Entity thing)
    {
        foreach (var below in thing.Children) return below.Id;
        return default;
    }

    private static object Held(GraphScript script, string variable) => variable switch
    {
        "Place" => script.Get<Vector2>(variable),
        "Point" => script.Get<Vector3>(variable),
        "Turn" => script.Get<Quaternion>(variable),
        "Shade" => script.Get<Color>(variable),
        "Gait" => script.Get<Gait>(variable),
        "Frame" => script.Get<Frame>(variable),
        "Route" => script.Get<Route>(variable),
        "Speed" => script.Get<float>(variable),
        _ => script.Get<AssetId>(variable),
    };

    private static void Hold(GraphScript script, string variable, object value)
    {
        switch (value)
        {
            case Vector2 vector: script.Set(variable, vector); break;
            case Vector3 vector: script.Set(variable, vector); break;
            case Quaternion turn: script.Set(variable, turn); break;
            case Color shade: script.Set(variable, shade); break;
            case Gait gait: script.Set(variable, gait); break;
            case Frame frame: script.Set(variable, frame); break;
            case Route route: script.Set(variable, route); break;
            case float number: script.Set(variable, number); break;
            case AssetId asset: script.Set(variable, asset); break;
        }
    }

    /// <summary>What a variable holds is not what was wanted; null where it is.</summary>
    private static string? Compared(GraphScript script, Form form)
    {
        var held = Held(script, form.Variable);
        // Somebody of the scene has another handle each time.
        if (held is Route { Guide.IsNone: false } route) held = $"{route.Goal} led by {script.World.EntityOf(route.Guide).Uuid}";
        return held.Equals(form.Now) ? null : $"{held}";
    }

    private static string? InAScene(Game game, AssetId graph, Form form)
    {
        game.File("hall.scene", SceneOf(graph, $"\"{form.Variable}\": {form.Given}"));
        var room = game.State.LoadSceneRoot(Hall);
        game.Frames(1);
        var wrong = Compared(On(room), form);
        room.Despawn();
        game.Frames(1);
        return wrong;
    }

    private static string? OverAPrefab(Game game, AssetId graph, Form form)
    {
        game.File("hall.scene", SceneOf(graph, form.Variable is "Sound" ? "" : $"\"{form.Variable}\": {OneByOne(form.From)}"));
        game.File("house.scene", Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{Room}}", "name": "Room", "instance": "{{Hall}}",
              "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "{{form.Variable}}": {{form.Given}} } ] },
              { "uuid": "{{Guest}}", "name": "Guest", "parent": "{{Room}}" } ] }
            """));
        var room = game.State.LoadSceneRoot(House);
        game.Frames(1);
        var wrong = Compared(On(room), form);
        room.Despawn();
        game.Frames(1);
        return wrong;
    }

    private static string? AsItRuns(Game game, Form form)
    {
        var (thing, guest) = (game.World.Spawn(), game.World.Spawn());
        (guest.Name, guest.Uuid) = ("Guest", Fluxion.Id.Uuid.Parse(Guest));
        var script = thing.AddGraph(game.Graphs.Graphs.Find("res://walking.fxgraph")!);
        game.Frames(1);
        Hold(script, form.Variable, form.From);
        SceneParts.Give(script, $$"""{ "{{form.Variable}}": {{form.Given}} }""", game.World, new SceneLoadOptions { Files = game.Application.Files });
        var wrong = Compared(script, form);
        thing.Despawn();
        guest.Despawn();
        game.Frames(1);
        return wrong;
    }

    /// <summary>A value in the form of the nodes' records, which was always read.</summary>
    private static string OneByOne(object value) => value switch
    {
        Vector2 vector => $$"""{ "X": {{vector.X}}, "Y": {{vector.Y}} }""",
        Vector3 vector => $$"""{ "X": {{vector.X}}, "Y": {{vector.Y}}, "Z": {{vector.Z}} }""",
        Quaternion => """{ "X": 0, "Y": 0, "Z": 0, "W": 1 }""",
        Color => """{ "R": 0, "G": 0, "B": 0, "A": 1 }""",
        Frame frame => $$"""{ "X": {{frame.X}}, "Y": {{frame.Y}}, "Width": {{frame.Width}}, "Height": {{frame.Height}} }""",
        Route route => $$"""{ "Goal": {{OneByOne(route.Goal)}}, "Steps": {{route.Steps}} }""",
        Gait gait => ((int)gait).ToString(),
        _ => value.ToString()!,
    };

    /// <summary>A thing with the graph and a C# script that hold the same is saved with the same twice over, and is so when it is read again.</summary>
    private static void WrittenAsAField(Game game, AssetId graph, AssetId sound, AssetId part, Action<bool, string> check)
    {
        game.File("hall.scene", SceneOf(graph, ""));
        var room = game.State.LoadSceneRoot(Hall);
        var fields = room.AddScript<Wanderer>();
        var script = On(room);
        game.Frames(1);
        var route = new Route { Goal = new(1.5f, 2), Light = Color.Red, Gait = Gait.VeryFast, Guide = BelowOf(room), Sound = sound, Steps = 3 };
        (fields.Place, fields.Point, fields.Turn, fields.Shade, fields.Gait) = (new(1, 2.5f), new(1, 2, 3), new(0, 1, 0, 0), new(1, 0.5f, 0.25f, 0.75f), Gait.VeryFast);
        (fields.Frame, fields.Route, fields.Speed, fields.Sound) = (new(5, 6, 7, 8.5f), route, 2.5f, part);
        string[] all = ["Place", "Point", "Turn", "Shade", "Gait", "Frame", "Route", "Speed", "Sound"];
        object[] values = [fields.Place, fields.Point, fields.Turn, fields.Shade, fields.Gait, fields.Frame, fields.Route, fields.Speed, fields.Sound];
        foreach (var (variable, value) in all.Zip(values)) Hold(script, variable, value);
        var places = script.Get<ScriptList<Vector2>>("places");
        places.Add(new(1, 2));
        places.Add(new(3, 4));

        game.State.SaveScene(Saved, room);
        var text = game.Application.Files.ReadText(Saved);
        var (ofGraph, ofScript) = (Script(text, nameof(GraphScript)), Script(text, nameof(Wanderer)));
        var other = all.Where(name => !JsonNode.DeepEquals(ofGraph[name], ofScript[name])).Select(name => $"{name} {ofGraph[name]?.ToJsonString()} and not {ofScript[name]?.ToJsonString()}").ToList();
        check(other.Count == 0, $"a graph's variables are written as the fields of a C# script: {string.Join("; ", other)}");
        check(ofGraph["places"]?.ToJsonString() == "[[1,2],[3,4]]", $"and what is in a list too: {ofGraph["places"]?.ToJsonString()}");

        room.Despawn();
        game.Frames(1);
        room = game.State.LoadSceneRoot(Saved);
        game.Frames(1);
        script = On(room);
        var now = Held(script, "Route") is Route again && again.Guide == BelowOf(room) ? again with { Guide = route.Guide } : default;
        check(now == route && all.Zip(values).All(each => each.First == "Route" || Held(script, each.First).Equals(each.Second)) && script.Get<ScriptList<Vector2>>("places").Items.SequenceEqual([new(1, 2), new(3, 4)]),
              $"what is saved is there when it is read again: {string.Join("; ", all.Select(name => $"{name} {Held(script, name)}"))}");
        game.State.SaveScene(Saved, room);
        check(JsonNode.DeepEquals(Script(game.Application.Files.ReadText(Saved), nameof(GraphScript)), ofGraph), "and is written the same once more");
        room.Despawn();
        game.Frames(1);

        static JsonObject Script(string text, string type) => JsonNode.Parse(text)!["entities"]!.AsArray().SelectMany(static entity => entity!["scripts"]?.AsArray() ?? []).Single(each => each!["type"]!.GetValue<string>().EndsWith(type))!.AsObject();
    }

    /// <summary>What a prefab and its instance give a graph with a mistake is kept, some fields from each, and saved: it is there once the graph is mended.</summary>
    private static void KeptUntilItRuns(Game game, Action<bool, string> check)
    {
        var graph = game.File("later.fxgraph", "{ half a graph"u8.ToArray());
        game.File("hall.scene", SceneOf(graph, $$""" "Route": { "Goal": { "x": 1, "y": 2 }, "Guide": "{{Guest}}", "Steps": 5 }, "Point": [ 1, 2, 3 ], "places": [ [ 1, 2 ] ] """));
        game.File("house.scene", Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{Room}}", "name": "Room", "instance": "{{Hall}}",
              "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "Route": { "Goal": { "y": 7 }, "Steps": 6 } } ] } ] }
            """));
        var room = game.State.LoadSceneRoot(House);
        game.Frames(1);
        game.State.SaveScene(Saved, room);
        room.Despawn();
        game.Frames(1);
        room = game.State.LoadSceneRoot(Saved);
        game.Frames(1);
        var script = On(room);
        check(game.Graphs.Graphs.Reload(script.Graph!, Written()), "it is mended");
        game.Frames(1);
        var (route, places) = (script.Get<Route>("Route"), script.Get<ScriptList<Vector2>>("places").Items.ToArray());
        check(route.Goal == new Vector2(1, 7) && route.Steps == 6 && route.Guide == BelowOf(room) && script.Get<Vector3>("Point") == new Vector3(1, 2, 3) && places is [{ X: 1, Y: 2 }],
              $"some of it from the prefab and some from what has it: {route}, {string.Join("; ", places)}, of {game.Application.Files.ReadText(Saved)}");
        room.Despawn();
        game.Frames(1);
    }

    /// <summary>A value with a mistake in it: what fits is there, the rest stays, and it is said what is wrong.</summary>
    private static void WhatFits(Game game, Action<bool, string> check)
    {
        var thing = game.World.Spawn();
        var script = thing.AddGraph(game.Graphs.Graphs.Find("res://walking.fxgraph")!);
        game.Frames(1);
        var said = OutsideTests.Heard(() => SceneParts.Give(script, """{ "Place": { "x": 1, "y": "far" }, "Point": [ 1, 2 ], "Gait": "swimming", "Speed": 8, "Shade": { "red": 1 } }""", game.World));
        check(script.Get<Vector2>("Place") == new Vector2(1, 4) && script.Get<Vector3>("Point") == new Vector3(5, 6, 7) && script.Get<Gait>("Gait") == Gait.Slow && script.Get<float>("Speed") == 8,
              $"what fits is taken and the rest stays: {script.Get<Vector2>("Place")}, {script.Get<Vector3>("Point")}, {script.Get<Gait>("Gait")}, {script.Get<float>("Speed")}");
        string[] mistakes = ["Place", "Point", "Gait", "Shade"];
        check(mistakes.All(name => said.Contains($"\"{name}\"")), $"and what does not is said: {said}");
        thing.Despawn();
        game.Frames(1);
    }
}
