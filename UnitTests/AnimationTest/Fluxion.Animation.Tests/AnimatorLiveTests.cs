// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Animation.Animators;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>What the editor's page of a state machine and a game say to each other, and how a blend is weighed for a page that draws it.</summary>
internal static class AnimatorLiveTests
{
    private const string ControllerPath = "res://live.animator", OverridePath = "res://live-over.animator";
    /// <summary>Longer than the least time between two answers.</summary>
    private const int Pause = 12;
    private static readonly List<JsonElement> Said = [];

    public static void Run()
    {
        WeighsABlend();
        Live.SendBy(static (_, write) =>
        {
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
            TellsHowAFigureIs();
        }
        finally
        {
            Live.SendBy(null);
        }
    }

    private static void WeighsABlend()
    {
        Span<float> weights = stackalloc float[3];
        BlendTrees.Weigh(MotionKind.Blend1D, [new(0, 0), new(1, 0), new(3, 0)], new(2, 0), weights);
        Check(weights is [0, 0.5f, 0.5f], $"half way between the last two: {weights[0]} {weights[1]} {weights[2]}");
        BlendTrees.Weigh(MotionKind.Blend1D, [new(0, 0), new(1, 0), new(3, 0)], new(9, 0), weights);
        Check(weights is [0, 0, 1], "past the end the last alone");
        BlendTrees.Weigh(MotionKind.FreeformCartesian2D, [new(0, 0), new(1, 0), new(0, 1)], new(1, 0), weights);
        Near(1, weights[1], "right on one of them it is that one alone");
        BlendTrees.Weigh(MotionKind.FreeformCartesian2D, [new(0, 0), new(1, 0), new(0, 1)], new(0.3f, 0.3f), weights);
        Near(1, weights[0] + weights[1] + weights[2], "together they are one");
        Near(weights[1], weights[2], "as far from both, as much of both");
    }

    private static void Ask(string message)
    {
        Said.Clear();
        Check(Live.Tell(AnimatorLive.Channel, JsonDocument.Parse(message).RootElement), "the plugin hears the editor");
    }

    private static JsonElement Layer => Said[^1].GetProperty("layers")[0];

    private static void TellsHowAFigureIs()
    {
        var (application, world) = Apps.QuarterSecondApp();
        File.WriteAllText(Path.Combine(Apps.ProjectFolder, "live.animator"), """
            { "fluxion_animator": 1, "parameters": [ { "name": "speed", "type": "float", "default": 1 }, { "name": "jump", "type": "trigger" } ],
              "layers": [ { "name": "Base", "machine": { "states": [
                  { "name": "Idle", "transitions": [ { "to": "Idle", "exit_time": 9, "mute": true }, { "to": "Air", "conditions": [ { "parameter": "speed", "mode": "greater", "value": 2 } ], "duration": 1 } ] } ],
                "machines": [ { "name": "Air", "states": [ { "name": "Rise" }, { "name": "Hit" } ], "any": [ { "to": "Hit", "conditions": [ { "parameter": "jump" } ], "duration": 1 } ] } ] } } ] }
            """);
        File.WriteAllText(Path.Combine(Apps.ProjectFolder, "live-over.animator"), $$"""{ "fluxion_animator": 1, "base": "{{ControllerPath}}" }""");
        var (played, over) = (application.Resources.Load<AnimatorController>(ControllerPath), application.Resources.Load<AnimatorController>(OverridePath));
        var fox = world.Spawn(Transform2D.At(0, 0), Animator.Of(played));
        fox.Name = "Fox";
        var bear = world.Spawn(Transform2D.At(0, 0), Animator.Of(over));
        Apps.Steps(world, 2);
        Check(Said.Count == 0, "nothing is said before anyone asks");
        Ask($$"""{ "animator": "{{ControllerPath}}" }""");
        var figures = Said[0].GetProperty("figures");
        Check(figures.GetArrayLength() == 2 && figures[0].GetProperty("name").GetString() == "Fox", "who plays it is told, one that plays an override of it too: " + Said[0]);
        Check(Said[^1].GetProperty("id").GetUInt64() == fox.Id.Value && Layer.GetProperty("state").GetString() == "Idle" && !Layer.TryGetProperty("next", out _), "and how the first is");
        Ask("""{ "set": "speed", "to": 3 }""");
        Check(Said[^1].GetProperty("values").GetProperty("speed").GetSingle() == 3, "a parameter is set, and told at once");
        Thread.Sleep(Pause);
        Said.Clear();
        Apps.Steps(world, 1);
        Check(Said.Count == 1 && Layer.GetProperty("next").GetString() == "Air/Rise" && Layer.GetProperty("from").GetString() == "Idle" && Layer.GetProperty("way").GetInt32() == 1,
              "the transition by its place in the file, where one that is off is counted: " + string.Join(' ', Said));
        Apps.Steps(world, 6);
        Ask("""{ "set": "jump", "to": 1 }""");
        Thread.Sleep(Pause);
        Apps.Steps(world, 1);
        Check(Layer.GetProperty("state").GetString() == "Air/Rise" && Layer.GetProperty("from").GetString() == "Air" && Layer.GetProperty("fromAny").GetBoolean(), "one from any state by its machine: " + Said[^1]);
        Ask("""{ "play": "Idle", "layer": "Base" }""");
        Thread.Sleep(Pause);
        Apps.Steps(world, 1);
        Check(Layer.GetProperty("state").GetString() == "Idle", "a state is gone into when it is asked for: " + Said[^1]);
        Ask($$"""{ "animator": "{{ControllerPath}}", "id": {{bear.Id.Value}} }""");
        Check(Said[^1].GetProperty("id").GetUInt64() == bear.Id.Value && Said[^1].GetProperty("values").GetProperty("speed").GetSingle() == 1, "another one of them is looked at");
        bear.Despawn();
        Thread.Sleep(Pause);
        Said.Clear();
        Apps.Steps(world, 1);
        Check(Said[0].GetProperty("figures").GetArrayLength() == 1 && Said[^1].GetProperty("id").GetUInt64() == fox.Id.Value, "one that is gone is no longer named, and the next one is looked at");
        Ask("{}");
        Thread.Sleep(Pause);
        Apps.Steps(world, 2);
        Check(Said.Count == 0, "nobody is asked for any more, and nothing is told");
    }
}
