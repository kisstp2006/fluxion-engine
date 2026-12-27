// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Play;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>How the game stands, and the talk itself.</summary>
internal static class StateTests
{
    public static void Joins()
    {
        using var game = new Watched();
        Check(game.Live.Hello is { Version: 1 } hello && hello.Process == Environment.ProcessId && hello.Backend is null, "who it is");
        Check(game.Live.Can("tree") && game.Live.Can("fields") && !game.Live.Can("nothing"), "what it can");
        Check(game.Live.Joined is { IsCompletedSuccessfully: true, Result: true }, "that it joined");
        Check(game.Live.State is { Scenes: [], IsHeld: false, IsPaused: false, Speed: 1 } state && state.World == game.World.Number, "how it stands: " + game.Live.State);
        File.WriteAllText(Path.Combine(game.Folder, "hall.json"), """{ "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Hall", "Weight": { "grams": 4 } } ] }""");
        game.Application.State!.LoadScene("res://hall.json");
        game.Application.State.LoadScene("res://hall.json");
        game.Until(() => game.Live.State.Scenes is ["res://hall.json"], "the scenes it has loaded, each once");
        game.World.Paused = true;
        game.Until(() => game.Live.State.IsPaused, "that it paused itself");
    }

    public static void HeldAndPaced()
    {
        using var game = new Watched("--held");
        game.Until(() => game.Live.State.IsHeld, "a game that begins held says so");
        var frame = game.World.Time.Frame;
        game.Rest(0.1);
        Same(game.World.Time.Frame, frame, "it stands still");
        game.Application.Console.Execute("game.frame");
        game.Until(() => game.World.Time.Frame == frame + 1, "one frame of it");
        game.Rest(0.1);
        Same(game.World.Time.Frame, frame + 1, "and no more");
        game.Application.Console.Execute("game.pause off");
        game.Until(() => !game.Live.State.IsHeld && game.World.Time.Frame > frame + 3, "it goes on");
        game.Application.Console.Execute("game.speed 0.25");
        game.Until(() => game.Live.State.Speed == 0.25, "slower");
    }

    public static void HeldByFaults()
    {
        using var game = new Watched();
        Log.Error("before anybody asked for it");
        game.Rest(0.1);
        Check(!game.Application.IsHeld, "an error alone holds nothing");
        game.Live.HoldAtFaults(true);
        game.Live.HoldAtFaults(true);
        game.Rest(0.2);
        Log.Warning("nor does a warning");
        game.Rest(0.1);
        Check(!game.Application.IsHeld, "a warning holds nothing either");
        game.World.Named("Clock").AddScript(new Breaking());
        game.Until(() => game.Live.State.IsHeld, "a script's fault holds the game");
        var frame = game.World.Time.Frame;
        game.Rest(0.1);
        Same(game.World.Time.Frame, frame, "which stands still then");
        game.World.Roots[0].Despawn();
        game.Application.IsHeld = false;
        game.Rest(0.2);
        Check(!game.Application.IsHeld, "and goes on when it is let go");
        game.Live.HoldAtFaults(false);
        game.Rest(0.2);
        Log.Error("when nobody asks any more");
        game.Rest(0.1);
        Check(!game.Application.IsHeld, "until it is not to be held any more");
    }

    public static void Figures()
    {
        using var game = new Watched();
        var came = 0;
        game.Live.FiguresCame += _ => Interlocked.Increment(ref came);
        game.Rest(0.6);
        Same(came, 0, "nobody asked for figures");
        for (var each = 0; each < 5; each++) game.World.Spawn();
        game.Live.WatchFigures(true);
        game.Until(() => came >= 2, "figures come");
        Check(game.Live.Figures is { FramesPerSecond: > 5 and < 2000, WorkMilliseconds: >= 0 and < 200, Memory: > 1 << 20, Things: 5 } figures && figures.LongestMilliseconds >= 1000 / figures.FramesPerSecond * 0.5,
              "and are sound: " + game.Live.Figures);
        game.Live.WatchFigures(false);
        game.Rest(0.1);
        came = 0;
        game.Rest(0.6);
        Same(came, 0, "until nobody asks any more");
    }

    public static void AnotherWorld()
    {
        using var game = new Watched();
        var first = game.World;
        var lamp = first.Named("Lamp");
        game.Live.Open(LiveGame.Top, 0, 50);
        game.Until(() => game.Rows.Last?.Rows is [{ Name: "Lamp" }], "the first world's things");
        game.Application.SetState(new Watched.Level());
        game.Until(() => game.Live.State.World == game.World.Number && game.World != first, "another world has another number");
        game.World.Named("Lamp");
        var before = game.Rows.Count;
        game.Rest();
        Same(game.Rows.Count, before, "nothing of it is told before it is asked for");
        var answer = game.Live.SetAsync(first.Number, lamp.Id.Value, "name", "\"Late\"");
        game.Until(() => answer.IsCompleted, "what was meant for the first world is answered");
        Check(answer.Result.IsGone && game.World.Roots[0].Name == "Lamp", "and not done to the second");
        game.Application.SetState(null);
        game.Until(() => game.Live.State.World == 0, "no world at all");
    }

    public static void Ends()
    {
        using (var game = new Watched("--held"))
        {
            game.Until(() => game.Live.State.IsHeld, "held");
            game.Application.Console.Execute("game.speed 4");
            game.Until(() => game.Live.State.Speed == 4, "and to be fast");
            game.Live.Dispose();
            game.Until(() => !game.Application.IsHeld && game.Application.ToolSpeed == 1, "a game whose editor is gone goes on as by itself");
        }
        using (var game = new Watched())
        {
            var lamp = game.World.Named("Lamp");
            var answer = game.Live.SetAsync(lamp.Id.Value, "name", "\"Other\"");
            var changes = 0;
            game.Live.Changed += () => changes++;
            game.Leave();
            Check(answer.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult().IsGone && game.Live.HasLeft, "a game that ends answers nothing any more, and says so");
            Check(SpinWait.SpinUntil(() => changes == 1, 5000), "once");
            Check(game.Live.SetAsync(lamp.Id.Value, "name", null).Result.IsGone, "nor later");
        }
        using var alone = new LiveGame();
        alone.Open(LiveGame.Top, 0, 5);
        alone.Dispose();
        Check(alone.Joined.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult() == false, "one that never came did not join");
    }

    public static void PluginsWords()
    {
        using var game = new Watched();
        var (strength, thread, height) = (0f, 0, 0.0);
        Core.Diagnostics.Live.On("my-studio.waves", message => (strength, thread) = (message.GetProperty("strength").GetSingle(), Environment.CurrentManagedThreadId));
        Core.Diagnostics.Live.On("my-studio.broken", _ => throw new InvalidOperationException("its own fault"));
        game.Live.On("my-studio.waves", message => height = message.GetProperty("height").GetDouble());
        Check(Core.Diagnostics.Live.IsWatched, "a plugin knows that it is watched");
        game.Live.Send("my-studio.broken");
        game.Live.Send("my-studio.unknown", json => json.WriteBoolean("on", true));
        game.Live.Send("my-studio.waves", json => json.WriteNumber("strength", 2.5));
        game.Until(() => strength == 2.5f, "a plugin of the game hears its panel");
        Same(thread, Environment.CurrentManagedThreadId, "on the game's thread");
        Core.Diagnostics.Live.Send("my-studio.waves", json => json.WriteNumber("height", 1.75));
        game.Until(() => height == 1.75, "and the panel hears it");
        Check(Throws<ArgumentException>(() => game.Live.Send("waves"), "a name without a dot is refused").Message.Contains("my-studio.waves"), "and how one is written is said");
        game.Live.Dispose();
        game.Until(() => !Core.Diagnostics.Live.IsWatched, "until nobody looks any more");
        Core.Diagnostics.Live.Off("my-studio.waves");
        Core.Diagnostics.Live.Off("my-studio.broken");
    }
}
