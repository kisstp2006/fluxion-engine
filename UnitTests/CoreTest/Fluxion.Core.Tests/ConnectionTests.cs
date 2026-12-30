// SPDX-License-Identifier: MIT OR Apache-2.0
// What a scene has called when a message is sent: the marks a script gives its
// methods, and the table the generator writes of them; a script's field that
// points at a part of another entity.
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Tests.Connected;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Core.Resources;
using GameEntity = Fluxion.Core.World.Entity;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.Core.Tests.Connected
{
    public enum Side { Left, FarRight = 7 }

    public struct Push
    {
        public float X;
        public int Times;
    }

    [Message] public readonly record struct Scored(int Points, EntityId By, Side Side);

    public sealed class Tally : Script
    {
        [NonSerialized] public long Sum;

        [Connectable] public void Take(int points, int times, string word, Entity by) => Sum += word.Length == 4 && !by.IsNone ? points * times : 0;
    }

    public class Passage : Script
    {
        /// <summary>Lets everyone through.</summary>
        [Connectable] public void Clear() => Cleared++;

        [NonSerialized] public int Cleared;
    }

    [Sends(typeof(Scored))]
    public sealed class Portal : Passage
    {
        [Message] public readonly record struct Opened(float Speed);

        [NonSerialized] public readonly List<string> Seen = [];
        [NonSerialized] public bool HasBegun;
        public Component<Timer> Bell;
        [PointsAt(typeof(Passage))] public Entity Next;

        protected override void OnStart() => HasBegun = true;

        [Connectable] public void Open(float speed = 1)
        {
            Seen.Add($"open {speed} {HasBegun}");
            Entity.Send(new Opened(speed));
        }

        [Connectable] public int Count(int points, Entity by = default, Side side = Side.FarRight, string words = "none", Push push = default)
        {
            Seen.Add($"count {points} {by.Name ?? "nobody"} {side} {words} {push.X}x{push.Times}");
            return points;
        }

        /// <summary>Puts a new one in its place, which has not started yet.</summary>
        [Connectable] public void Renew()
        {
            var entity = Entity;
            Remove();
            entity.AddScript<Portal>();
        }

        [Connectable] public void Break() => throw new InvalidOperationException("it is stuck");

        public void NotMarked() { }
    }

    /// <summary>Counts itself when it is taken.</summary>
    public sealed class Coin : Script, IHears<Scored>
    {
        public static int Counted;
        public bool GoesItself;

        public void OnMessage(in Scored message)
        {
            Counted++;
            if (GoesItself) Entity.Despawn();
        }
    }
}

internal static partial class Program
{
    private static void MarkedMethods()
    {
        var door = ScriptTypes.Of<Portal>();
        Check(door.Answers.Select(static answer => answer.ToString()).SequenceEqual(
            ["Open(float speed)", "Count(int points, handle by, Side side, text words, Push push)", "Renew()", "Break()", "Clear()"]), "the marked methods, the base's last: " + string.Join("; ", door.Answers));
        Check(door.Answer("Clear")!.Doc == "Lets everyone through." && door.Answer("NotMarked") is null, "a method's doc, and one that is not marked");
        Check(door.Answer("Open")!.Parameters[0].Default is 1f, "a default");
        var given = door.Answer("Count")!.Parameters.Select(static parameter => parameter.Default).ToList();
        Check(given is [null, 0UL, 7, "none", 0UL], "what may be left out: " + string.Join(", ", given));
        Check(ScriptApiParts.Of("Fluxion.Core.Tests")!.Types.Any(static type => type.Name == "Push"), "what a method takes is described");
        Check(door.Field("Next")!.Hints.Get<PointsAtAttribute>()?.Part == typeof(Passage), "what a field may point at");
    }

    private const string Bell = "10000000-0000-4000-8000-000000000002";

    private static void PartsPointedAt()
    {
        static string SceneOf(string timer, string bell = Bell) => $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "10000000-0000-4000-8000-000000000001", "name": "Portal", "scripts": [ { "type": "Fluxion.Core.Tests.Connected.Portal", "Bell": "{{bell}}" } ] },
              { "uuid": "{{Bell}}", "name": "Bell"{{timer}} } ] }
            """;
        using (var world = TestWorld())
        {
            Scene.Load(world, Encoding.UTF8.GetBytes(SceneOf(", \"Timer\": { \"wait_time\": 3 }")));
            var door = world.FindByName("Portal").GetScript<Portal>()!;
            Check(door.Bell.Exists && door.Bell.Entity.Name == "Bell" && door.Bell.Value.WaitTime == 3, "a part further on in the scene is held by its handle");
            var saved = Scene.Save(world);
            Check(Encoding.UTF8.GetString(saved).Contains($"\"Bell\": \"{Bell}\""), "it is written as its entity's UUID");
            using var again = TestWorld();
            Scene.Load(again, saved);
            Check(Scene.Save(again).AsSpan().SequenceEqual(saved), "written, read and written gives the same bytes");
        }
        using (var world = TestWorld())
        {
            var said = Logged(() => Scene.Load(world, Encoding.UTF8.GetBytes(SceneOf(""))));
            Check(said.Contains("/entities/0/scripts/0/Bell") && said.Contains("has no Timer component"), "a part that is not there is said with its place: " + said);
            var door = world.FindByName("Portal").GetScript<Portal>()!;
            Check(!door.Bell.Exists && door.Bell.Entity.Name == "Bell" && Encoding.UTF8.GetString(Scene.Save(world)).Contains($"\"Bell\": \"{Bell}\""), "the link is kept, and written back");
        }
        using (var world = TestWorld())
        {
            var problems = new List<SceneProblem>();
            Scene.Load(world, Encoding.UTF8.GetBytes(SceneOf("")), new SceneLoadOptions { Problems = problems });
            Check(problems is [{ Kind: SceneProblemKind.MissingEntity, Place: "/entities/0/scripts/0/Bell" } only] && only.Entity == world.FindByName("Portal").Uuid, "a missing part among the problems");
            problems.Clear();
            Scene.Load(world, Encoding.UTF8.GetBytes(SceneOf("", bell: "10000000-0000-4000-8000-00000000dead")), new SceneLoadOptions { Problems = problems });
            Check(problems.Any(static problem => problem.Kind == SceneProblemKind.MissingEntity && problem.Place.EndsWith("/Bell")), "a missing entity among the problems");
        }
    }

    private sealed class Listening(StringBuilder said) : LogWriter
    {
        public override void Write(in LogEntry entry) => said.AppendLine(entry.Text);
    }

    private const string ButtonUuid = "20000000-0000-4000-8000-000000000001", PortalUuid = "20000000-0000-4000-8000-000000000002";

    /// <summary>A button with these connections and a portal it may call, in a world whose messages are delivered.</summary>
    private static GameWorld ConnectedWorld(string connections, string portal = "\"scripts\": [ { \"type\": \"Fluxion.Core.Tests.Connected.Portal\" } ]", SceneLoadOptions? options = null)
    {
        var world = TestWorld();
        world.AddSystem<FrameTimers>();
        Scene.Load(world, ConnectedScene(connections, portal), options, "level.json");
        return world;
    }

    private static byte[] ConnectedScene(string connections, string portal) => Encoding.UTF8.GetBytes($$"""
        {
          "fluxion_scene": 3,
          "entities": [
            { "uuid": "{{ButtonUuid}}", "name": "Button", "Timer": { "wait_time": 5 }, "connections": [ {{connections}} ] },
            { "uuid": "{{PortalUuid}}", "name": "Portal", {{portal}} }
          ]
        }
        """);

    private static Portal PortalIn(GameWorld world) => world.FindByName("Portal").GetScript<Portal>()!;

    private static string RowsIn(GameWorld world)
    {
        using var saved = System.Text.Json.JsonDocument.Parse(Scene.Save(world));
        foreach (var entity in saved.RootElement.GetProperty("entities").EnumerateArray())
            if (entity.GetProperty("name").GetString() == "Button") return entity.TryGetProperty("connections", out var rows) ? rows.GetRawText() : "";
        return "no button";
    }

    private static void ConnectionsCall()
    {
        const string Call = "Fluxion.Core.Tests.Connected.Portal";
        using (var world = ConnectedWorld($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "with": { "speed": 2.5 } }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Clear" }"""))
        {
            var button = world.FindByName("Button");
            button.Send(new Timer.Timeout());
            world.Step();
            var portal = PortalIn(world);
            Check(portal.Seen is ["open 2.5 True"] && portal.Cleared == 1, "a script that has not started is called once it has, and a base's method too: " + string.Join("; ", portal.Seen));
            button.Send(new Timer.Timeout());
            button.Send(new Timer.Timeout());
            world.Step();
            Check(portal.Seen.Count == 3 && portal.Cleared == 3, "called for each message");
        }
        using (var world = ConnectedWorld($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Renew", "once": true }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Renew", "once": true }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open" }"""))
        {
            world.FindByName("Button").Send(new Timer.Timeout());
            for (var frame = 0; frame < 3; frame++) world.Step();
            Check(PortalIn(world).Seen is ["open 1 True"], "a call that waited for a script another call has replaced waits for the new one: " + string.Join("; ", PortalIn(world).Seen));
        }
        using (var world = ConnectedWorld($$"""
            { "on": "Scored", "to": "{{PortalUuid}}", "call": "{{Call}}.Count", "with": { "points": { "from": "Points" }, "by": { "from": "By" }, "side": { "from": "Side" }, "words": "goal!", "push": { "x": 1.5, "Times": 3 } } },
            { "on": "Scored", "to": "{{PortalUuid}}", "call": "{{Call}}.Count", "with": { "points": 7, "by": { "sender": true }, "side": "left", "push": [2, 4] } },
            { "on": "Scored", "to": "{{PortalUuid}}", "call": "{{Call}}.Count", "with": { "points": 8, "by": "{{PortalUuid}}" }, "later": true },
            { "on": "Scored", "call": "Timer.Start", "with": { "seconds": 30 } }
            """))
        {
            world.Step();
            var (button, portal) = (world.FindByName("Button"), PortalIn(world));
            button.Send(new Scored(5, portal.Entity.Id, Side.Left));
            world.Step();
            Check(portal.Seen is ["count 5 Portal Left goal! 1.5x3", "count 7 Button Left none 2x4", "count 8 Portal FarRight none 0x0"],
                "values, a message's fields, the sender, an entity and defaults, and later comes last: " + string.Join("; ", portal.Seen));
            Check(button.Get<Timer>().Value is { WaitTime: 30, IsStopped: false }, "a component's method on the thing itself");
        }
        using (var world = ConnectedWorld($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "once": true }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "with": { "speed": 9 }, "once": true, "later": true }"""))
        {
            world.Step();
            var (button, portal) = (world.FindByName("Button"), PortalIn(world));
            button.Send(new Timer.Timeout());
            button.Send(new Timer.Timeout());
            world.Step();
            world.Step();
            Check(portal.Seen is ["open 1 True", "open 9 True"], "once is once, of two messages in one frame too: " + string.Join("; ", portal.Seen));
            Check(RowsIn(world) == "", "and is not saved again");
        }
        using (var world = ConnectedWorld($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Break" }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "Entity.Despawn" }"""))
        {
            world.Step();
            world.FindByName("Button").Send(new Timer.Timeout());
            var said = Logged(world.Step);
            Check(said.Contains("Portal.Break") && said.Contains("it is stuck") && world.Module<Scripts>().Failures == 1, "what a call throws is said as a hook's: " + said);
            Check(world.FindByName("Portal").IsNone, "the next is called still, and an entity is let go by one");
        }
        using (var world = TestWorld())
        {
            world.AddSystem<FrameTimers>();
            var (button, portal) = (world.Spawn(), world.Spawn());
            portal.AddScript<Portal>();
            portal.Uuid = Uuid.Parse(PortalUuid);
            var connections = world.ModuleOrAdd<SceneConnections>();
            var open = new SceneConnection("Timer.Timeout", portal.Uuid, Call + ".Open") { With = "{\"speed\":3}" };
            connections.Add(button, open);
            connections.Add(button, new SceneConnection("Timer.Timeout", null, "Entity.Despawn", Later: true));
            Check(connections.Of(button) is [var first, { To: null, Later: true }] && first == open && connections.Of(portal).Count == 0, "added by code");
            world.Step();
            button.Send(new Timer.Timeout());
            world.Step();
            Check(portal.GetScript<Portal>()!.Seen is ["open 3 True"] && !button.IsAlive && connections.Of(button).Count == 0 && connections.RowsOf(button.Id).Count == 0, "called, and forgotten with the entity");
            var other = world.Spawn();
            connections.Add(other, open);
            Check(connections.Remove(other, open with { }) && !connections.Remove(other, open), "taken away by what it says");
            other.Send(new Timer.Timeout());
            world.Step();
            Check(portal.GetScript<Portal>()!.Seen.Count == 1, "and calls no more");
        }
    }

    /// <summary>What a thing's own code hears comes before its rows, though a scene has the rows before its scripts start.</summary>
    private static void ConnectionsComeAfterCode()
    {
        const string CoinType = "Fluxion.Core.Tests.Connected.Coin";
        foreach (var goesItself in new[] { false, true })
        {
            using var world = ConnectedWorld("");
            var coin = Scene.Load(world, Encoding.UTF8.GetBytes($$"""
                { "fluxion_scene": 3, "entities": [ { "scripts": [ { "type": "{{CoinType}}", "GoesItself": {{(goesItself ? "true" : "false")}} } ],
                  "connections": [ { "on": "Scored", "call": "Entity.Despawn" }, { "on": "Scored", "to": "{{PortalUuid}}", "call": "Fluxion.Core.Tests.Connected.Portal.Open" } ] } ] }
                """))[0];
            world.Step();
            Coin.Counted = 0;
            coin.Send(new Scored());
            world.Step();
            Check(Coin.Counted == 1 && !coin.IsAlive && PortalIn(world).Seen.Count == 1, $"a coin counts itself before a row lets it go, and every row is called: {Coin.Counted} counted, {PortalIn(world).Seen.Count} called");
        }
    }

    private static void ConnectionsKept()
    {
        const string Call = "Fluxion.Core.Tests.Connected.Portal";
        // Each does nothing, and is said with the place that is wrong in it.
        (string Row, string Place, string Said)[] wrong =
        [
            ($$"""{ "on": "No.Such",   "to": "{{PortalUuid}}", "call": "{{Call}}.Open" }""", "on", "Message 'No.Such' does not exist"),
            ($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.NotMarked" }""", "call", "marked [Connectable]"),
            ($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "Old.Thing.Open", "with": {"a":[1 ,2]} }""", "call", "Component or script 'Old.Thing' does not exist"),
            ($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "with": { "speed": "fast" } }""", "with/speed", "requires a number"),
            ($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "with": { "haste": 1 } }""", "with/haste", "has no parameter 'haste'. Its parameters: speed"),
            ($$"""{ "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "{{Call}}.Count" }""", "with/points", "requires a value for 'points'"),
            ($$"""{ "on": "Scored", "to": "{{PortalUuid}}", "call": "{{Call}}.Open", "with": { "speed": { "from": "Points" } } }""", "with/speed", "is of type int"),
            ("""{ "on": "Timer.Timeout", "to": "somewhere", "call": "Timer.Stop" }""", "to", "the UUID"),
            ("""{ "call": "Timer.Stop" }""", "", "'on' is missing"),
            ("""{ "on": "Timer.Timeout", "call": "Timer.Stop", "newer": 1 }""", "newer", "Unknown property 'newer'"),
            ("7", "", "Expected a connection object"),
        ];
        var rows = string.Join(", ", wrong.Select(static each => each.Row));
        GameWorld? world = null;
        var said = Logged(() => world = ConnectedWorld(rows));
        for (var at = 0; at < wrong.Length; at++)
            Check(said.Contains($"level.json: /entities/0/connections/{at}{(wrong[at].Place.Length > 0 ? "/" : "")}{wrong[at].Place}: ") && said.Contains(wrong[at].Said), $"said with its place: {wrong[at].Row} in {said}");
        using (world)
        {
            world!.Step();
            world.FindByName("Button").Send(new Timer.Timeout());
            world.Step();
            Check(PortalIn(world).Seen.Count == 0, "none is called");
            var saved = Encoding.UTF8.GetString(Scene.Save(world));
            Check(wrong.All(each => saved.Contains(each.Row)), "each comes back byte for byte: " + saved);
        }
        var problems = new List<SceneProblem>();
        using (ConnectedWorld(rows, options: new SceneLoadOptions { Problems = problems }))
            Check(problems.Count == wrong.Length && problems.All(static problem => problem.Entity == Uuid.Parse(ButtonUuid) && problem.Place.StartsWith("/entities/0/connections/"))
                  && problems[1].Kind == SceneProblemKind.UnknownCall, "each is a problem: " + string.Join("\n", problems));

        // Targets that are not there: sought at each message, said once.
        const string Missing = "20000000-0000-4000-8000-0000000000aa";
        var absent = $$"""{ "on": "Timer.Timeout", "to": "{{Missing}}", "call": "{{Call}}.Open", "once": true }, { "on": "Timer.Timeout", "to": null, "call": "{{Call}}.Open" }, { "on": "Timer.Timeout", "call": "{{Call}}.Open" }, { "on": "Timer.Timeout", "to": "{{PortalUuid}}", "call": "AudioLike.Play" }""";
        using (var seeking = ConnectedWorld(absent.Replace(""", { "on": "Timer.Timeout", "to": "20000000-0000-4000-8000-000000000002", "call": "AudioLike.Play" }""", "")))
        {
            seeking.Step();
            var button = seeking.FindByName("Button");
            button.Send(new Timer.Timeout());
            button.Send(new Timer.Timeout());
            said = Logged(seeking.Step);
            Check(said.Split("\n", StringSplitOptions.RemoveEmptyEntries).Length == 3 && said.Contains("connections/0/to: No entity") && said.Contains("connections/1/to: The target entity was deleted")
                  && said.Contains("connections/2/call") && said.Contains("has no component or script '" + Call), "each missing target once: " + said);
            var late = seeking.Spawn();
            late.Name = "Late";
            late.Uuid = Uuid.Parse(Missing);
            late.AddScript<Portal>();
            button.Send(new Timer.Timeout());
            seeking.Step();
            Check(late.GetScript<Portal>()!.Seen is ["open 1 True"] && !RowsIn(seeking).Contains(Missing), "one that comes later is found, and once was not used up by those before");
        }
        foreach (var withoutCode in (bool[])[false, true])
        {
            problems.Clear();
            using var still = ConnectedWorld(absent, options: new SceneLoadOptions { Problems = problems, WithoutCode = withoutCode });
            Check(problems.Count(static problem => problem.Kind == SceneProblemKind.MissingEntity) == 2 && problems[0].Place == "/entities/0/connections/0/to", "missing targets among the problems");
            Check(problems.Count(static problem => problem.Kind == SceneProblemKind.UnknownCall) == (withoutCode ? 0 : 1), "without the code its names are not asked for");
            Check(RowsIn(still).Contains("\"to\": null") && RowsIn(still).Contains(Missing), "and all is kept");
        }

        // A comment and a comma too many are no loss, and what is left out of a list of none.
        using (var loose = ConnectedWorld($$"""{ "on": "Timer.Timeout", /* here */ "to": "{{PortalUuid}}", "call": "{{Call}}.Open", }"""))
        {
            loose.Step();
            loose.FindByName("Button").Send(new Timer.Timeout());
            loose.Step();
            Check(PortalIn(loose).Seen.Count == 1 && RowsIn(loose).Contains(Call), "a row with a comment");
        }
    }

    private static void OldConnectionsKept()
    {
        const string Old = """{ "from": "20000000-0000-4000-8000-000000000001", "signal": "pressed", "to": "20000000-0000-4000-8000-000000000002", "method": "open", "flags": 2 }""";
        var scene = Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{ButtonUuid}}", "name": "Button" } ], "connections": [ {{Old}} ] }""");
        using var world = TestWorld();
        var said = Logged(() => Scene.Load(world, scene, source: "old.json"));
        Check(said.Split("\n", StringSplitOptions.RemoveEmptyEntries).Length == 1 && said.Contains("old.json: /connections"), "an older scene's list is said: " + said);
        var saved = Encoding.UTF8.GetString(Scene.Save(world));
        Check(saved.Contains(Old), "and is kept: " + saved);
        var problems = new List<SceneProblem>();
        using var listed = TestWorld();
        Scene.Load(listed, Encoding.UTF8.GetBytes(saved), new SceneLoadOptions { Problems = problems, WithoutCode = true });
        Check(problems is [{ Place: "/connections", Kind: SceneProblemKind.UnknownCall }] && Encoding.UTF8.GetString(Scene.Save(listed)) == saved, "a problem, and the same bytes again");
    }

    /// <summary>A gate that is a scene of its own: a bell in it calls its portal. Two are in a level.</summary>
    private static void ConnectionsInInstances()
    {
        const string Call = "Fluxion.Core.Tests.Connected.Portal", GateRoot = "30000000-0000-4000-8000-000000000001", GateBell = "30000000-0000-4000-8000-000000000002";
        const string First = "40000000-0000-4000-8000-000000000001", Second = "40000000-0000-4000-8000-000000000002";
        var project = NewFolder("connected-instances");
        File.WriteAllText(Path.Combine(project, "gate.json"), $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{GateRoot}}", "name": "Gate", "scripts": [ { "type": "{{Call}}" } ] },
              { "uuid": "{{GateBell}}", "parent": "{{GateRoot}}", "name": "Bell",
                "connections": [ { "on": "Timer.Timeout", "to": "{{GateRoot}}", "call": "{{Call}}.Open", "with": { "speed": 4 } }, { "on": "Scored", "to": "{{GateRoot}}", "call": "{{Call}}.Clear" } ] } ] }
            """);
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        var options = new SceneLoadOptions { Files = files, Resources = resources };
        var saving = new SceneSaveOptions { Resources = resources };
        GameWorld Opened(string scene)
        {
            var world = TestWorld();
            world.AddSystem<FrameTimers>();
            Scene.Load(world, Encoding.UTF8.GetBytes(scene), options, "level.json");
            world.Step();
            return world;
        }
        static List<string> SeenBy(GameWorld world, string gate) => world.FindUuid(Uuid.Parse(gate)).GetScript<Portal>()!.Seen;
        GameEntity BellOf(GameWorld world, string gate) => world.FindUuid(Uuid.Parse(InsideOf(gate, GateBell)));

        File.WriteAllText(Path.Combine(project, "told.json"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "{{GateRoot}}", "name": "Gate", "connections": [ { "on": "Scored", "call": "{{Call}}.Count", "with": { "points": 1, "by": "{{GateRoot}}" } } ] } ] }
            """);
        using (var world = Opened($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{First}}", "instance": "res://told.json" } ] }"""))
            Check(world.Module<SceneConnections>().Of(world.FindUuid(Uuid.Parse(First))) is [{ With: var with }] && with == $$"""{ "points": 1, "by": "{{First}}" }""", "what a method is given goes by what the world calls it too");

        string changed;
        using (var world = Opened($$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "{{First}}", "instance": "res://gate.json" }, { "uuid": "{{Second}}", "name": "Other", "instance": "res://gate.json" } ] }"""))
        {
            BellOf(world, First).Send(new Timer.Timeout());
            world.Step();
            Check(SeenBy(world, First) is ["open 4 True"] && SeenBy(world, Second).Count == 0, "each instance's bell calls its own gate");
            var saved = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(!saved.Contains("connections") && !saved.Contains("changes"), "and is no change of the scene: " + saved);

            var connections = world.Module<SceneConnections>();
            var bell = BellOf(world, First);
            Check(connections.Of(bell)[0].To == Uuid.Parse(First), "seen as the world has it");
            connections.Remove(bell, connections.Of(bell)[1]);
            connections.Add(bell, new SceneConnection("Scored", Uuid.Parse(Second), Call + ".Clear"));
            var other = BellOf(world, Second);
            foreach (var each in connections.Of(other)) connections.Remove(other, each);
            changed = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(changed.Contains("\"removed\"") && changed.Contains("\"connections\"") && !changed.Contains(GateRoot), "an instance says its whole list, by what this scene calls each, or that it has none: " + changed);
        }
        using (var world = Opened(changed))
        {
            BellOf(world, First).Send(new Timer.Timeout());
            BellOf(world, First).Send(new Scored());
            BellOf(world, Second).Send(new Timer.Timeout());
            world.Step();
            Check(SeenBy(world, First) is ["open 4 True"] && SeenBy(world, Second).Count == 0 && world.FindUuid(Uuid.Parse(Second)).GetScript<Portal>()!.Cleared == 1
                  && world.FindUuid(Uuid.Parse(First)).GetScript<Portal>()!.Cleared == 0, "read back, the list stands in place of its own scene's, and one taken off is off");
            Check(Encoding.UTF8.GetString(Scene.Save(world, saving)) == changed, "written again it is the same to the byte");

            // Put back as its own scene has it, the scene has nothing to say.
            var connections = world.Module<SceneConnections>();
            foreach (var (gate, bell) in new[] { (First, BellOf(world, First)), (Second, BellOf(world, Second)) })
            {
                foreach (var each in connections.Of(bell)) connections.Remove(bell, each);
                connections.Add(bell, new SceneConnection("Timer.Timeout", Uuid.Parse(gate), Call + ".Open") { With = """{"speed":4}""" });
                connections.Add(bell, new SceneConnection("Scored", Uuid.Parse(gate), Call + ".Clear"));
            }
            var back = Encoding.UTF8.GetString(Scene.Save(world, saving));
            Check(!back.Contains("connections") && !back.Contains("removed"), "put back, nothing is changed: " + back);
        }
    }

    /// <summary>What a layer brings is called while it is there, and its own connections come and go with it.</summary>
    private static void ConnectionsOfLayers()
    {
        const string Call = "Fluxion.Core.Tests.Connected.Portal", GateRoot = "30000000-0000-4000-8000-000000000001", GateBell = "30000000-0000-4000-8000-000000000002";
        const string Gate = "40000000-0000-4000-8000-000000000001";
        var project = NewFolder("connected-layers");
        File.WriteAllText(Path.Combine(project, "gate.json"), $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{GateRoot}}", "name": "Gate", "scripts": [ { "type": "{{Call}}" } ], "connections": [ { "on": "Timer.Timeout", "call": "{{Call}}.Clear" } ] },
              { "uuid": "{{GateBell}}", "parent": "{{GateRoot}}", "name": "Bell", "connections": [ { "on": "Timer.Timeout", "to": "{{GateRoot}}", "call": "{{Call}}.Open" } ] } ] }
            """);
        using var files = new GameFiles(project, TestUserFolder);
        using var resources = new ResourceManager(files);
        using var world = TestWorld();
        world.AddSystem<FrameTimers>();
        Scene.Load(world, Encoding.UTF8.GetBytes($$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{ButtonUuid}}", "name": "Button", "connections": [ { "on": "Timer.Timeout", "to": "{{InsideOf(Gate, GateBell)}}", "call": "Entity.SetEnabled", "with": { "value": true } },
                                                                              { "on": "Timer.Timeout", "to": "{{Gate}}", "call": "{{Call}}.Open", "with": { "speed": 2 } } ] },
              { "uuid": "{{Gate}}", "name": "Far gate", "instance": "res://gate.json", "SceneLayer": { "load": "by_code" } } ] }
            """), new SceneLoadOptions { Files = files, Resources = resources, LayersByDistance = true }, "level.json");
        var (button, gate) = (world.FindByName("Button"), world.FindUuid(Uuid.Parse(Gate)));
        var layer = world.Module<SceneLayers>().Of(gate)!;
        void Rings()
        {
            button.Send(new Timer.Timeout());
            gate.Send(new Timer.Timeout());
            if (world.FindUuid(Uuid.Parse(InsideOf(Gate, GateBell))) is { IsNone: false } bell) bell.Send(new Timer.Timeout());
            world.Step();
        }
        var said = Logged(() => { Rings(); Rings(); });
        Check(said.Split("\n", StringSplitOptions.RemoveEmptyEntries).Length == 2, "what is far is not called, and said once a row: " + said);
        for (var visit = 0; visit < 2; visit++)
        {
            layer.IsWanted = true;
            Check(RunsUntil(world, resources, () => layer.IsHere), "the gate is there");
            Rings();
            var portal = gate.GetScript<Portal>()!;
            Check(portal.Seen is ["open 2 True", "open 1 True"] && portal.Cleared == 1, $"what a layer brought is called, its own connections once each: {string.Join("; ", portal.Seen)}, {portal.Cleared}");
            layer.IsWanted = false;
            Check(RunsUntil(world, resources, () => layer.State == LayerState.Away), "the gate is gone");
            Check(world.Module<SceneConnections>().Of(gate).Count == 0, "and what its scene connected with it");
        }
    }

    /// <summary>A world that a tool shows follows a change of an entity's text.</summary>
    private static void ConnectionsFollow()
    {
        using var world = TestWorld();
        var options = new SceneLoadOptions { WithoutCode = true, Problems = [] };
        byte[] Text(string beside) => Encoding.UTF8.GetBytes($$"""{ "uuid": "{{ButtonUuid}}", "name": "Button"{{beside}} }""");
        const string One = """, "connections": [ { "on": "Timer.Timeout", "call": "Some.Game.Open" } ]""", Two = """, "connections": [ { "on": "Timer.Timeout", "call": "Some.Game.Close" }, { "on": "Timer.Timeout", "call": "Some.Game.Open", "once": true } ]""";
        var button = Scene.Load(world, Encoding.UTF8.GetBytes($$"""{ "fluxion_scene": 3, "entities": [ {{Encoding.UTF8.GetString(Text(""))}} ] }"""), options)[0];
        Check(!world.TryGetModule<SceneConnections>(out _), "a world without connections has nothing of them");
        IReadOnlyList<SceneConnection> Rows() => world.ModuleOrAdd<SceneConnections>().Of(button);
        Check(Scene.Follow(world, button.Id, default, Text(""), options) is { } readAgain && !readAgain.Contains("uuid"), "what it is called is not among what is read again");
        Check(Scene.Follow(world, button.Id, Text(""), Text(One), options) is not null && Rows() is [{ Call: "Some.Game.Open" }], "a connection written into the text is there");
        Check(Scene.Follow(world, button.Id, Text(One), Text(Two), options) is not null && Rows() is [{ Call: "Some.Game.Close" }, { Once: true }], "a change of the list");
        Check(Scene.Follow(world, button.Id, Text(Two), Text(""), options) is not null && Rows().Count == 0, "and a list taken out of the text is gone");
    }

    private static void ConnectionsAllocateNothing()
    {
        const string Call = "Fluxion.Core.Tests.Connected.Tally";
        using var world = ConnectedWorld($$"""{ "on": "Scored", "to": "{{PortalUuid}}", "call": "{{Call}}.Take", "with": { "points": { "from": "Points" }, "times": 2, "word": "same", "by": { "sender": true } } }""", portal: $"\"scripts\": [ {{ \"type\": \"{Call}\" }} ]");
        var button = world.FindByName("Button");
        var tally = world.FindByName("Portal").GetScript<Tally>()!;
        const int MessagesPerFrame = 10_000, WarmUpFrames = 120, MeasuredFrames = 60;
        (double Milliseconds, long Allocated) Measure()
        {
            for (var frame = 0; frame < WarmUpFrames; frame++) Frame();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var frame = 0; frame < MeasuredFrames; frame++) Frame();
            return (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds / MeasuredFrames, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        void Frame()
        {
            for (var message = 0; message < MessagesPerFrame; message++) button.Send(new Scored(1, default, Side.Left));
            world.Step();
        }
        var saved = Measure();
        Check(tally.Sum == 2L * MessagesPerFrame * (WarmUpFrames + MeasuredFrames), $"every message called it: {tally.Sum}");
        Check(saved.Allocated == 0, $"a message through a scene's connection allocates nothing: {saved.Allocated} bytes in {MeasuredFrames} frames");
        var connections = world.Module<SceneConnections>();
        var row = connections.Of(button)[0];
        connections.Remove(button, row);
        connections.Add(button, row with { Later = true });
        var later = Measure();
        Check(later.Allocated == 0, $"nor does one put off to the frame's end: {later.Allocated} bytes in {MeasuredFrames} frames");
        connections.Remove(button, connections.Of(button)[0]);
        button.Connect((Entity from, in Scored scored) => tally.Take(scored.Points, 2, "same", from));
        var made = Measure();
        Console.WriteLine($"{MessagesPerFrame} messages a frame: {saved.Milliseconds:0.000} ms through a scene's connection, {later.Milliseconds:0.000} ms put off to the frame's end, {made.Milliseconds:0.000} ms through one made in code");
    }

    /// <summary>What is logged while <paramref name="act"/> runs, a line each.</summary>
    private static string Logged(Action act)
    {
        var said = new StringBuilder();
        var listening = new Listening(said);
        Log.AddWriter(listening);
        try { act(); }
        finally { Log.RemoveWriter(listening); }
        return said.ToString();
    }
}
