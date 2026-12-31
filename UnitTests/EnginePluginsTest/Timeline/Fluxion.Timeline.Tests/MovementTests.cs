// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Plugins.Timeline;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>What a played game writes down of its things for the editor.</summary>
internal static class MovementTests
{
    private const float FrameSeconds = 0.125f;
    private static readonly List<JsonElement> Said = [];

    public static void Run()
    {
        Live.SendBy(static (name, write) =>
        {
            if (name != MovementLive.Channel) return;
            using var bytes = new MemoryStream();
            using (var json = new Utf8JsonWriter(bytes))
            {
                json.WriteStartObject();
                write?.Invoke(json);
                json.WriteEndObject();
            }
            Said.Add(JsonDocument.Parse(bytes.ToArray()).RootElement);
        });
        try
        {
            WritesWhatMoves();
            WritesWhatTheStepsMove();
            WritesBones();
            WritesWhatHangsBelow();
            SaysWhatIsWrong();
        }
        finally { Live.SendBy(null); }
    }

    private static void Ask(string message)
    {
        Said.Clear();
        Check(Live.Tell(MovementLive.Channel, JsonDocument.Parse(message).RootElement), "the plugin hears the editor");
    }

    private static float[] Numbers(JsonElement message, string name) => MemoryMarshal.Cast<byte, float>(message.GetProperty(name).GetBytesFromBase64()).ToArray();

    private static float[]? Line(int thing, string what, string? bone = null) => Said.Where(each => each.TryGetProperty("values", out _) && each.GetProperty("thing").GetInt32() == thing
        && each.GetProperty("what").GetString() == what && (each.TryGetProperty("bone", out var its) ? its.GetString() : null) == bone).Select(static each => Numbers(each, "values")).SingleOrDefault();

    private static void WritesWhatMoves()
    {
        using var game = new Game();
        var (crate, coin, still) = (game.World.Spawn(new Transform3D { Position = new(0, 4, 0) }), game.World.Spawn(new Transform2D { X = 10 }), game.World.Spawn(new Transform3D()));
        crate.Name = "Crate";
        var id = Uuid.Random();
        crate.Uuid = id;
        game.Frames(1);
        Ask($$"""{ "world": {{game.World.Number}}, "begin": [{ "uuid": "{{id}}" }, { "id": {{coin.Id.Value}} }, { "id": {{still.Id.Value}} }, { "id": {{coin.Id.Value}} }] }""");
        for (var frame = 0; frame < 5; frame++)
        {
            crate.Get<Transform3D>().Value.Position.Y -= 0.5f;
            if (frame == 2) coin.Get<Transform2D>().Value.Rotation = 90;
            game.Frames(1);
        }
        Check(Said.Count(static each => each.TryGetProperty("seconds", out _)) is >= 2 and <= 4, "it is told at once and now and then how long it goes on");
        Ask("""{ "end": true }""");
        var things = Said.Where(static each => each.TryGetProperty("name", out _)).ToArray();
        Check(things.Length == 3 && things[0].GetProperty("name").GetString() == "Crate" && things[0].GetProperty("uuid").GetString() == id.ToString() && !things[0].GetProperty("flat").GetBoolean()
            && things[1].GetProperty("flat").GetBoolean(), $"each thing is told of once: {things.Length}");
        var times = Numbers(Said[^1], "times");
        Check(Said[^1].GetProperty("over").GetBoolean() && times.Length == 5 && times[0] == 0 && times[4] == 4 * FrameSeconds, "at last the frames' times: " + string.Join(' ', times));
        Check(Line(0, "place") is { Length: 15 } fall && fall[1] == 3.5f && fall[13] == 1.5f && Line(0, "turn") is null && Line(0, "size") is null, "what of it moved is there, and nothing else");
        Check(Line(1, "turn") is [0, 0, 90, 90, 90] && Line(1, "place") is null, "a flat thing's turn is one number");
        Check(!Said.Any(static each => each.TryGetProperty("values", out _) && each.GetProperty("thing").GetInt32() == 2), "what stood still has none");
        Ask("""{ "end": true }""");
        game.Frames(3);
        Check(Said.Count == 0, "after its end nothing is said");
    }

    /// <summary>Falls by one in each fixed step.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class Falls(EntityId thing) : GameSystem
    {
        protected override void Update() => World.EntityOf(thing).Get<Transform3D>().Value.Position.Y--;
    }

    private static void WritesWhatTheStepsMove()
    {
        using var game = new Game();
        var (body, lamp) = (game.World.Spawn(new Transform3D()), game.World.Spawn(new Transform3D()));
        // Two steps for five frames.
        game.World.Time.FixedDelta = FrameSeconds * 2.5f;
        game.World.AddSystem(new Falls(body.Id));
        Ask($$"""{ "begin": [{ "id": {{body.Id.Value}} }, { "id": {{lamp.Id.Value}} }] }""");
        for (var frame = 0; frame < 11; frame++)
        {
            lamp.Get<Transform3D>().Value.Position.X++;
            game.Frames(1);
        }
        Ask("""{ "end": true }""");
        bool IsOfSteps(int thing) => Said.Any(each => each.TryGetProperty("values", out _) && each.GetProperty("thing").GetInt32() == thing && each.TryGetProperty("steps", out _));
        Check(IsOfSteps(0) && !IsOfSteps(1), "what the steps alone move is told from what the frames move");
        var (steps, places) = (Numbers(Said[^1], "steps"), Line(0, "place")!);
        Check(steps.Length == 11 && steps[0] == 0, "there is a step for each frame");
        // By the steps' seconds it falls evenly, whatever the frames are.
        for (var frame = 1; frame < steps.Length; frame++) Near(places[1] - places[frame * 3 + 1], steps[frame] / game.World.Time.FixedDelta, $"frame {frame} is where the step left it", 0.001f);
    }

    private static void WritesBones()
    {
        using var game = new Game();
        var figure = game.World.Spawn(new Transform3D());
        figure.Add(new Skeleton3D());
        var skeleton = new Skeleton([new("hips"), new("head", 0) { Rest = BoneTransform.Identity with { Translation = new(0, 1, 0) } }]);
        var pose = game.World.ModuleOrAdd<SkeletonPoses>().Adopt(figure.Id, skeleton);
        Ask($$"""{ "begin": [{ "id": {{figure.Id.Value}} }] }""");
        for (var frame = 0; frame < 4; frame++)
        {
            pose.Locals[1].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame * 0.1f);
            pose.Moved();
            game.Frames(1);
            // It is gone for the last ones.
            if (frame == 2) figure.Despawn();
        }
        Ask("""{ "end": true }""");
        Check(Line(0, "turn", "head") is { Length: 16 } turns && IsNear(turns[9], MathF.Sin(0.1f)) && turns[13] == turns[9], "a bone's turn is written down, and stays as it was once its figure is gone");
        Check(Line(0, "turn", "hips") is null && Line(0, "place", "head") is null, "bones that stand still are left out");

        static bool IsNear(float value, float expected) => MathF.Abs(value - expected) < 0.0001f;
    }

    private static void WritesWhatHangsBelow()
    {
        using var game = new Game();
        var (car, body, wheel) = (game.World.Spawn(new Transform3D()), game.World.Spawn(new Transform3D()), game.World.Spawn(new Transform3D()));
        (car.Name, body.Name, wheel.Name) = ("Car", "Body", "Wheel");
        body.SetParent(car);
        wheel.SetParent(body);
        Ask($$"""{ "begin": [{ "id": {{wheel.Id.Value}} }, { "id": {{car.Id.Value}} }] }""");
        for (var frame = 0; frame < 3; frame++)
        {
            wheel.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, frame);
            game.Frames(1);
        }
        Ask("""{ "end": true }""");
        var things = Said.Where(static each => each.TryGetProperty("name", out _)).ToArray();
        Check(things.Length == 3 && things[0].GetProperty("name").GetString() == "Car" && !things[0].TryGetProperty("under", out _), "what hangs from another that is picked is written down with that");
        Check(things[2].GetProperty("under").GetInt32() == 0 && things[2].GetProperty("path").GetString() == "Body/Wheel" && Line(2, "turn") is { Length: 12 }, "by the names on the way down to it");
    }

    private static void SaysWhatIsWrong()
    {
        using var game = new Game();
        var nowhere = game.World.Spawn();
        Ask($$"""{ "begin": [{ "id": {{nowhere.Id.Value}} }] }""");
        Check(Said is [var wrong] && wrong.GetProperty("wrong").GetString() == "nowhere", "something that is nowhere cannot move");
        Ask($$"""{ "world": {{game.World.Number + 1}}, "begin": [{ "id": {{nowhere.Id.Value}} }] }""");
        Check(Said is [var other] && other.GetProperty("wrong").GetString() == "scene", "nor what is of another scene");
    }
}
