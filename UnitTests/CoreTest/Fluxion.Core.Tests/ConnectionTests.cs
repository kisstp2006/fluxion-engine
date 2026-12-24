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

        [Connectable] public void Break() => throw new InvalidOperationException("it is stuck");

        public void NotMarked() { }
    }
}

internal static partial class Program
{
    private static void MarkedMethods()
    {
        var door = ScriptTypes.Of<Portal>();
        Check(door.Answers.Select(static answer => answer.ToString()).SequenceEqual(
            ["Open(float speed)", "Count(int points, handle by, Side side, text words, Push push)", "Break()", "Clear()"]), "the marked methods, the base's last: " + string.Join("; ", door.Answers));
        Check(door.Answer("Clear")!.Doc == "Lets everyone through." && door.Answer("NotMarked") is null, "a method's doc, and one that is not marked");
        Check(door.Answer("Open")!.Parameters[0].Default is 1f, "a default");
        var given = door.Answer("Count")!.Parameters.Select(static parameter => parameter.Default).ToList();
        Check(given is [null, 0UL, 7, "none", null], "what may be left out: " + string.Join(", ", given));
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
            Check(said.Contains("/entities/0/scripts/0/Bell") && said.Contains("has no Timer"), "a part that is not there is said with its place: " + said);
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
