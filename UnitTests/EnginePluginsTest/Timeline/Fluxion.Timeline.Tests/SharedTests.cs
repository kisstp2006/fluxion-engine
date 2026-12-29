// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Two timelines on one thing, begun and ended in turn: the one that began last has the last word, and after both it is as it was, or as one that keeps left it.</summary>
internal static class SharedTests
{
    public static void Run()
    {
        SwitchesOneThing();
        KeepsWhatOneSwitched();
        ShowsTheOthersText();
        TheLastBegunHasTheLastWord();
        KeepsWhatOneLeftUnderAnother();
    }

    /// <summary>A player of a timeline of one track, whose role the thing has.</summary>
    private static Entity Play(Game game, Entity thing, TimelineTrack track, TimelineEnd end = TimelineEnd.PutBack, float length = 10)
    {
        (track.Id, track.Role) = ("a", "thing");
        return game.Play(new Timeline { Length = length, AtEnd = end, Roles = { new TimelineRole("thing") { Entity = game.World.Tree.UuidOrNew(thing.Id) } }, Tracks = { track } });
    }

    private static SwitchTrack Switch(bool on) => new() { Keys = { TimelineKey.Of(0, on) } };

    private static ScriptTrack Field(string field, params (float Time, string Json)[] keys)
    {
        var made = new ScriptTrack(typeof(Clock).FullName!, field);
        foreach (var (time, json) in keys) made.Keys.Add(new TimelineKey(time, json));
        return made;
    }

    private static void Stop(Game game, Entity player)
    {
        player.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
    }

    private static void SwitchesOneThing()
    {
        using var game = new Game();
        var lamp = game.Spawn("Lamp", new Lamp());
        var first = Play(game, lamp, Switch(false));
        game.Frames(2);
        var second = Play(game, lamp, Switch(false));
        game.Frames(2);
        Check(!lamp.Enabled, "two timelines switch one thing off");
        Stop(game, first);
        Check(!lamp.Enabled, "it is off while either plays");
        Stop(game, second);
        Check(lamp.Enabled, "and on again after both, as it was before the first");
        game.Frames(2);
        Check(lamp.Enabled, "and stays so");
    }

    private static void KeepsWhatOneSwitched()
    {
        using var game = new Game();
        var lamp = game.Spawn("Lamp", new Lamp());
        var first = Play(game, lamp, Switch(false), TimelineEnd.Keep);
        game.Frames(2);
        var second = Play(game, lamp, Switch(true));
        game.Frames(2);
        Check(lamp.Enabled, "of two the later has the last word");
        var before = game.World.Entities.Structure;
        game.Frames(10);
        Check(game.World.Entities.Structure == before, "and it is not switched to and fro for the two");
        Stop(game, first);
        Check(lamp.Enabled, "also when the first is over");
        Stop(game, second);
        Check(!lamp.Enabled, "and after it the thing is as the first left it");
    }

    private static void ShowsTheOthersText()
    {
        using var game = new Game();
        var thing = game.Spawn("Clock", new Lamp());
        var clock = thing.AddScript(new Clock());
        var first = Play(game, thing, Field("Says", (0, "\"tock\"")));
        game.Frames(2);
        var second = Play(game, thing, Field("Says", (0, "\"ding\"")));
        game.Frames(2);
        Check(clock.Says == "ding", "of two texts the later one's is there");
        Stop(game, second);
        Check(clock.Says == "tock", "and once it is over the other's, at once: " + clock.Says);
        Stop(game, first);
        Check(clock.Says == "tick", "and after both the script's own");
    }

    private static void TheLastBegunHasTheLastWord()
    {
        using var game = new Game();
        var thing = game.Spawn("Clock", new Lamp());
        var clock = thing.AddScript(new Clock());
        Play(game, thing, Field("Says", (0, "\"tock\""), (1, "\"tack\"")));
        Play(game, thing, Field("Volume", (0, "2"), (1, "3")));
        game.Frames(2);
        Play(game, thing, Field("Says", (0, "\"ding\"")));
        Play(game, thing, Field("Volume", (0, "4")));
        game.Frames(2);
        var asked = clock.TimesSet;
        game.Frames(10);
        Check(clock.Says == "ding" && clock.Volume == 4, "a key that the earlier one passes changes nothing under the later: " + clock.Says);
        Check(clock.TimesSet == asked, $"and the script's setter is not called again and again for the two: {clock.TimesSet - asked}");
    }

    private static void KeepsWhatOneLeftUnderAnother()
    {
        using var game = new Game();
        var thing = game.Spawn("Clock", new Lamp());
        var clock = thing.AddScript(new Clock());
        var (speed, says) = (Play(game, thing, Field("Speed", (0, "5")), TimelineEnd.Keep), Play(game, thing, Field("Says", (0, "\"tock\"")), TimelineEnd.Keep));
        game.Frames(1);
        var (overSpeed, overSays) = (Play(game, thing, Field("Speed", (0, "6"))), Play(game, thing, Field("Says", (0, "\"ding\""))));
        game.Frames(2);
        Stop(game, speed);
        Stop(game, says);
        Check(clock is { Speed: 6, Says: "ding" }, $"one that is to be kept ends under another: {clock.Speed} {clock.Says}");
        Stop(game, overSpeed);
        Stop(game, overSays);
        Check(clock is { Speed: 5, Says: "tock" }, $"and what it left is there after the other: {clock.Speed} {clock.Says}");
    }
}
