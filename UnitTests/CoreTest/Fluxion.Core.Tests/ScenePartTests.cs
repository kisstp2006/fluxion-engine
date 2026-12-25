// SPDX-License-Identifier: MIT OR Apache-2.0
// One component of an entity read, written and described by its name, as a
// tool does: what a component's text gives back changes nothing, one field
// given changes that field alone, and the defaults name every field. The
// names a type, a field and an enum's member had before are read and never
// written, and an enum with gaps is written by its members' own names.
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Renamed;

namespace Fluxion.Core.Tests.Renamed
{
    public enum Weather
    {
        Clear,
        [FormerName("Drizzle", "rainy")] Rain,
        Snow,
    }

    [Flags]
    public enum Doors { None = 0, North = 1, East = 2, South = 4, Secret = 1 << 12 }

    public struct Hinge
    {
        [FormerName("Angle")] public float Turn;
        public bool Rusty;
    }

    /// <summary>What opens and shuts.</summary>
    [Component(Name = "Gateway", SnakeCaseFields = true)]
    [FormerName("Doorway", "Game.OldDoorway")]
    [System.ComponentModel.Category("Building")]
    public struct Gateway
    {
        [FormerName("OpenAmount"), Unit("%"), Range(0, 100)] public float Opening = 10;
        public Weather Weather;
        public Hinge Hinge;
        public float Farthest = float.PositiveInfinity;

        public Gateway() { }
    }

    /// <summary>Has a field under the word that a scene switches every component by.</summary>
    [Component(Name = "Lantern", SnakeCaseFields = true)]
    public struct Lantern
    {
        public bool Enabled = true;
        public float Oil = 1;

        public Lantern() { }
    }

    /// <summary>Says what weather it is.</summary>
    [FormerName("Game.WeatherMan")]
    public sealed class Forecaster : Script
    {
        public Doors Open = Doors.South;
        [FormerName("Mood")] public Weather Expected = Weather.Snow;
        public Hinge Hinge;
        public float Nearest = float.PositiveInfinity;
        [FormerName("Names")] public List<string> Towns = ["Home"];
    }

    [FormerName("Game.Shelf")]
    public sealed class Cupboard<TItem> : Script
    {
        public TItem? Item;
    }
}

internal static partial class Program
{
    private const string GatewayName = "Gateway";

    private static void EveryComponentByName()
    {
        using var world = TestWorld();
        foreach (var component in SceneComponents.All)
        {
            using var defaults = JsonDocument.Parse(SceneParts.Defaults(component.Name));
            var keys = component.Fields.SelectMany(field => field.Name.Split(", ")).ToList();
            Check(defaults.RootElement.EnumerateObject().Select(field => field.Name).SequenceEqual(keys),
                  $"{component.Name}'s defaults name each of its fields, in order: {defaults.RootElement}");
            var entity = world.Spawn();
            Check(SceneParts.Get(entity, component.Name) is null && !SceneParts.Remove(entity, component.Name), component.Name + " is not there before it is given");
            SceneParts.Set(entity, component.Name, "{}");
            Check(SceneParts.On(entity).Contains(component.Name), component.Name + " is among what the entity has");
            var given = SceneParts.Get(entity, component.Name);
            Check(given == "{}", $"{component.Name} at its defaults gives no field: {given}");
            SceneParts.Set(entity, component.Name, given!);
            Check(SceneParts.Get(entity, component.Name) == given, component.Name + " given back what it gave is as it was");
            Check(SceneParts.Remove(entity, component.Name) && SceneParts.Get(entity, component.Name) is null, component.Name + " is taken off");
        }
    }

    private static void WhatAWorldHas()
    {
        using var world = TestWorld();
        string On() => string.Join(' ', SceneComponents.OnIn(world.Entities).Select(component => component.Name).Where(name => name is GatewayName or "Lantern").Order());
        var first = world.Spawn();
        Check(On() == "", "nothing of what no entity has: " + On());
        first.Add(new Gateway());
        world.Spawn().Add(new Lantern());
        Check(On() == "Gateway Lantern", "what two entities have: " + On());
        world.Entities.SetEnabled<Gateway>(first.Id, false);
        Check(On() == "Lantern", "one that is switched off is not on: " + On());
        world.Spawn().Add(new Gateway());
        Check(On() == "Gateway Lantern", "until another entity has it switched on: " + On());
    }

    private static void OneSwitch()
    {
        using var world = TestWorld();
        var entity = world.Spawn(new Lantern { Oil = 3 });
        void Is(string part, string all, string when)
        {
            Check(SceneParts.Get(entity, "Lantern") == part, $"{when}, a lantern: {SceneParts.Get(entity, "Lantern")}");
            Check(SceneParts.All(entity).Contains(all), $"and all of it {when}: {SceneParts.All(entity)}");
            Check(SceneParts.GetAll(entity, "Lantern")!.Split("enabled").Length == 2, "the switch is told once: " + SceneParts.GetAll(entity, "Lantern"));
        }
        Is("""{"oil":3}""", "\"Lantern\":" + """{"oil":3}""", "burning");
        entity.Get<Lantern>().Value.Enabled = false;
        Is("""{"enabled":false,"oil":3}""", "\"Lantern\":" + """{"enabled":false,"oil":3}""", "put out by its field");
        SceneParts.SetEnabled(entity, "Lantern", false);
        Is("""{"enabled":false,"oil":3}""", "\"Lantern\":" + """{"enabled":false,"oil":3}""", "put out both ways");
    }

    private static void OneFieldGiven()
    {
        using var world = TestWorld();
        var target = world.Spawn();
        var uuid = world.Tree.UuidOrNew(target.Id);
        var entity = world.Spawn(new Fluxion.Core.Tests.Scenes.Placed { Position = new(3, 4), Turn = 2 });
        SceneParts.Set(entity, "Placed", """{ "y": 9 }""");
        ref var placed = ref entity.Get<Fluxion.Core.Tests.Scenes.Placed>().Value;
        Check(placed is { Position: { X: 3, Y: 9 }, Turn: 2 } && placed.Scale == System.Numerics.Vector2.One, "one field given changes that field alone");
        SceneParts.Set(entity, "Follows", $$"""{ "target": "{{uuid}}", "_distance": 5 }""");
        Check(entity.Get<Fluxion.Core.Tests.Scenes.Follows>().Value is { Distance: 5 } follows && follows.Target == target.Id, "an entity by its UUID, one of the world's");
        var text = SceneParts.Get(entity, "Follows");
        Check(text == $$"""{"target":"{{uuid}}","_distance":5}""", "and written so, on one line: " + text);

        SceneParts.SetEnabled(entity, "Placed", false);
        Check(!entity.Has<Fluxion.Core.Tests.Scenes.Placed>() && SceneParts.Get(entity, "Placed")!.Contains("\"enabled\":false"), "switched off, it keeps its fields");
        SceneParts.Set(entity, "Placed", """{ "turn": 7 }""");
        Check(!entity.Has<Fluxion.Core.Tests.Scenes.Placed>(), "and a field given leaves it off");
        SceneParts.Set(entity, "Placed", """{ "enabled": true }""");
        Check(entity.Get<Fluxion.Core.Tests.Scenes.Placed>().Value is { Turn: 7, Position.Y: 9 }, "until it is said to be on");

        var wrong = Catch<SceneException>(() => SceneParts.Set(entity, "Placed", """{ "turn": 1, "x": "far" }"""));
        Check(wrong?.Message.Contains("/Placed/x: expected a number") == true && entity.Get<Fluxion.Core.Tests.Scenes.Placed>().Value.Turn == 7,
              "a wrong value is said, where, and nothing is changed: " + wrong?.Message);
        Check(Throws<SceneException>(() => SceneParts.Set(entity, "Placed", "{ \"turn\": ")) && Throws<SceneException>(() => SceneParts.Set(entity, "Placed", "{} {}")),
              "text that is no JSON, or more than one object");
        Check(Throws<ArgumentException>(() => SceneParts.Get(entity, "Nothing")), "a name no component has");
    }

    private static void FormerNamesRead()
    {
        var component = SceneComponents.Find(GatewayName)!;
        Check(component.Doc == "What opens and shuts." && component.Hints.Get<System.ComponentModel.CategoryAttribute>()!.Category == "Building",
              "a component's own doc and category");
        Check(component.Fields[0].Hints.Get<UnitAttribute>()!.Unit == "%" && component.Fields[0].Hints.Get<FormerNameAttribute>()!.Names.Single() == "OpenAmount",
              "a field's unit and the name it had");
        Check(SceneComponents.Find("Doorway") == component && SceneComponents.Find("Game.OldDoorway") == component && !SceneComponents.All.ToArray().Any(known => known.Name == "Doorway"),
              "a component found by the names it had, and listed once");
        var script = ScriptTypes.Find("Game.WeatherMan")!;
        Check(script == ScriptTypes.Of<Forecaster>() && script.Hints.Doc == "Says what weather it is.", "a script by the name it had");
        _ = new Cupboard<int>();
        Check(ScriptTypes.Find("Game.Shelf<int>") == ScriptTypes.Of<Cupboard<int>>(), "a generic one by it too, with what closes it");

        using var world = TestWorld();
        var old = """
            { "fluxion_scene": 3, "entities": [ { "name": "gate",
                "Doorway": { "open_amount": 25, "weather": "drizzle", "hinge": { "Angle": 3, "rusty": true } },
                "scripts": [ { "type": "Game.WeatherMan", "Open": "secret", "Mood": "rainy", "Hinge": { "Angle": 4 }, "Names": [ "Away" ] }, { "type": "Game.WeatherMan" } ] } ] }
            """;
        Scene.Load(world, System.Text.Encoding.UTF8.GetBytes(old.Replace("\"Angle\": 3", "\"angle\": 3")));
        var gate = world.FindByName("gate");
        Check(gate.Get<Gateway>().Value is { Opening: 25, Weather: Weather.Rain, Hinge: { Turn: 3, Rusty: true } },
              "a component, its fields, a nested one's and an enum's member are read by the names they had");
        Check(gate.Scripts is [Forecaster { Open: Doors.Secret, Expected: Weather.Rain, Hinge.Turn: 4, Towns: ["Away"] }, Forecaster { Expected: Weather.Snow }],
              "and a script with its own");
        var saved = System.Text.Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0 }));
        Check(saved.Contains("\"Gateway\":{\"opening\":25,\"weather\":\"rain\",") && saved.Contains("Forecaster\",\"Open\":4096,\"Expected\":\"rain\",\"Hinge\":{\"Turn\":4,\"Rusty\":false},\"Towns\""),
              "and none of those names is written: " + saved);
    }

    private static void EnumsWithGaps()
    {
        using var world = TestWorld();
        string Written(Doors open)
        {
            var entity = world.Spawn();
            entity.AddScript(new Forecaster { Open = open });
            var saved = System.Text.Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Root = entity.Id, Indent = 0 }));
            return saved[(saved.IndexOf("\"Open\":", StringComparison.Ordinal) + "\"Open\":".Length)..].TrimEnd('}', ']');
        }
        Doors Read(string open) => Scene.Load(world, System.Text.Encoding.UTF8.GetBytes(
            $$"""{ "fluxion_scene": 3, "entities": [ { "scripts": [ { "type": "{{typeof(Forecaster).FullName}}", "Open": {{open}} } ] } ] }"""))[0].GetScript<Forecaster>()!.Open;
        Check(Written(Doors.East) == "\"east\"" && Written(Doors.North) == "\"north\"", "a member of an enum with gaps is written by its own name: " + Written(Doors.East));
        Check(Written(Doors.North | Doors.East) == "3" && Read("3") == (Doors.North | Doors.East), "what no member is, as a number");
        Check(Read("\"north\"") == Doors.North && Read("\"South\"") == Doors.South && Read("\"secret\"") == Doors.Secret, "each read by its name");
        var log = new Errors();
        Log.AddWriter(log);
        var none = Read("\"\"");
        Log.RemoveWriter(log);
        Check(none == new Forecaster().Open && log.Said is [var said] && said.Contains("one of none, north, east, south"), "and a name none has is said, and the default used: " + string.Join("\n", log.Said));
    }

    private static void EveryFieldOfAScript()
    {
        using var world = TestWorld();
        var guard = SceneParts.AllOf(new Fluxion.Core.Tests.Scripted.Guard { Health = 3 }, world);
        using var fields = JsonDocument.Parse(guard);
        Check(fields.RootElement.EnumerateObject().Select(field => field.Name).SequenceEqual(ScriptTypes.Of<Fluxion.Core.Tests.Scripted.Guard>().Fields.Select(field => field.Name)),
              "every field of a script, those at their defaults too: " + guard);
        Check(fields.RootElement.GetProperty("Health").GetInt32() == 3 && fields.RootElement.GetProperty("Motto").GetString() == "halt", "each with its value");
        Check(SceneParts.AllOf(new Forecaster(), world).Contains("\"Nearest\":null"), "and none for a number no JSON holds");
    }

    /// <summary>Two types that say they had one name: the first keeps it, and it is said.</summary>
    private static void FormerNamesClaimedTwice()
    {
        var log = new Errors();
        Log.AddWriter(log);
        try
        {
            var hints = new FieldHints(null, new FormerNameAttribute("Doorway"));
            SceneComponents.Add("Hatchway", new Position(), static (SceneReader _, ref Utf8JsonReader _, ref Position _) => false,
                                static (SceneWriter _, in Position _, in Position _) => { }, hints);
            Check(log.Said.Count(said => said.Contains("Hatchway") && said.Contains("Gateway") && said.Contains("Doorway")) == 1, "two that claim a former name are said: " + string.Join(" | ", log.Said));
            Check(SceneComponents.Find("Doorway")!.Name == GatewayName, "and the first keeps it");
        }
        finally
        {
            Log.RemoveWriter(log);
        }
    }

    private sealed class Errors : LogWriter
    {
        public readonly List<string> Said = [];

        public override void Write(in LogEntry entry)
        {
            if (entry.Level == LogLevel.Error) Said.Add(entry.Text);
        }
    }
}
