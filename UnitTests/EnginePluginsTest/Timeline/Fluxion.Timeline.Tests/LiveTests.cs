// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>What a played game and the editor's panel of timelines say to each other.</summary>
internal static class LiveTests
{
    private static readonly List<JsonElement> Said = [];

    public static void Run()
    {
        Live.SendBy(static (name, write) =>
        {
            Check(name == TimelineLive.Channel, "it is said on its own channel");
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
            TellsHowAPlayerIs();
            ShowsATimeInAHeldGame();
            FindsWhoIsMeant();
        }
        finally
        {
            Live.SendBy(null);
        }
    }

    private static void Ask(string message)
    {
        Said.Clear();
        Check(Live.Tell(TimelineLive.Channel, JsonDocument.Parse(message).RootElement), "the plugin hears the editor");
    }

    private static float Number(string name) => Said[^1].GetProperty(name).GetSingle();

    private static bool Is(string name) => Said[^1].GetProperty(name).GetBoolean();

    private static Timeline Slide() => new() { Length = 2, AtEnd = TimelineEnd.PutBack, Tracks = { new PropertyTrack("Transform2D.x") { Id = "a", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 16f) } } } };

    private static void TellsHowAPlayerIs()
    {
        using var game = new Game();
        var player = game.Play(Slide());
        player.Add(new Transform2D());
        game.Frames(2);
        Check(Said.Count == 0, "nothing is said before anyone asks");
        var name = $$"""{ "world": {{game.World.Number}}, "id": {{player.Id.Value}} }""";
        Ask(name);
        Check(Said.Count == 1 && Number("time") == 0.25f && Number("length") == 2 && Number("speed") == 1 && Is("playing") && !Is("paused"), "how a player is is told at once: " + Said[^1]);
        game.Frames(2);
        Check(Said.Count == 3 && Number("time") == 0.5f, "and each frame that it goes on");
        Ask("""{ "do": "pause" }""");
        game.Frames(3);
        Check(Is("paused") && Number("speed") == 0 && Number("time") == 0.5f && Said.Count == 2, $"held, it is told once more and no more: {Said.Count}");
        Ask("""{ "do": "seek", "to": 1.5 }""");
        game.Frames(1);
        Check(Number("time") == 1.5f && player.Get<Transform2D>().Value.X == 12, "it is sought to where the editor says");
        Ask("""{ "do": "play" }""");
        game.Frames(1);
        Check(Number("time") == 1.625f && Is("playing"), "and let go on");
        game.Frames(4);
        Check(Number("time") == 2 && !Is("playing"), "to its end");
        Ask("""{ "do": "dance" }""");
        Check(Said[^1].GetProperty("wrong").GetString()!.Contains("dance"), "what it does not know it says");
        Ask("{}");
        player.Get<TimelinePlayer>().Value.Play();
        game.Frames(2);
        Check(Said.Count == 0, "nobody is named any more, and nothing is told");
        Ask(name);
        player.Despawn();
        game.Frames(2);
        Check(Is("gone") && Said.Count(static each => each.TryGetProperty("gone", out _)) == 1, "one that is gone is told of once");
        Ask(name);
        Check(Is("gone"), "and told so when asked for");
    }

    private static void ShowsATimeInAHeldGame()
    {
        using var game = new Game();
        var player = game.Play(Slide());
        player.Add(new Transform2D());
        game.Frames(2);
        game.Application.IsHeld = true;
        Ask($$"""{ "world": {{game.World.Number}}, "id": {{player.Id.Value}}, "do": "seek", "to": 1 }""");
        Check(Number("time") == 1 && player.Get<Transform2D>().Value.X == 8, "a game that is held shows the time that it is sought to");
        game.Frames(3);
        Check(Said.Count == 1, "and stays there");
        Ask("""{ "do": "stop" }""");
        Check(!Is("playing") && player.Get<Transform2D>().Value.X == 0, "or has all back");
        Ask("""{ "do": "seek", "to": 0.5 }""");
        Check(Is("paused") && player.Get<Transform2D>().Value.X == 4, "one that did not play is held there");
        game.Application.IsHeld = false;
        game.Frames(2);
        Check(player.Get<Transform2D>().Value.X == 4, "also when the game goes on");
    }

    private static void FindsWhoIsMeant()
    {
        using var game = new Game();
        var file = game.Write("live.timeline", """{ "fluxion_timeline": 1, "length": 2, "tracks": {} }""");
        var timeline = game.Application.Resources.Load<Timeline>(file);
        var first = game.World.Spawn(TimelinePlayer.Of(timeline));
        var second = game.World.Spawn(TimelinePlayer.Of(timeline, autoplay: true));
        game.Frames(2);
        Ask($$"""{ "timeline": "{{file}}" }""");
        Check(Said[^1].GetProperty("id").GetUInt64() == second.Id.Value, "by a file, the one that plays it is found");
        Ask($$"""{ "uuid": "{{game.World.Tree.UuidOrNew(first.Id)}}" }""");
        Check(Said[^1].GetProperty("id").GetUInt64() == first.Id.Value, "by the id of a scene");
        Ask("""{ "uuid": "11111111-2222-4333-8444-555555555555", "do": "play" }""");
        Check(Is("gone") && !first.Get<TimelinePlayer>().Value.Playing, "one that is not there is told so, and no other is played");
    }
}
