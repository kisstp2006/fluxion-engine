// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>A component with fields that have no way between two values.</summary>
[Component(Name = "Sign", SnakeCaseFields = true)]
public struct Sign
{
    public EntityId Points;
    public Handle<Timeline> Shown;
    public LampMode Mode;

    public Sign() { }
}

/// <summary>A script with a field of each kind that a timeline can move.</summary>
public sealed class Clock : Script
{
    public float Speed = 1;
    public double Exact = 0.1;
    public int Hour = 3;
    public byte Small = 9;
    public Vector2 Hand = new(1, 2);
    public Quaternion Turn = Quaternion.Identity;
    public Color Face = new(0.1f, 0.2f, 0.3f, 0.4f);
    public LampMode Mode;
    public bool Rings;
    public string Says = "tick";
    public Handle<Timeline> Show;

    [NonSerialized] public int TimesSet;
    /// <summary>What a game does as it is given a value, and one that it never takes whole.</summary>
    public float Volume
    {
        get;
        set
        {
            field = MathF.Min(value, 8);
            TimesSet++;
        }
    } = 5;
}

/// <summary>A script that points at another thing.</summary>
public sealed class Pointer : Script
{
    public EntityId At;
    public string Words = "";
}

/// <summary>Fields that go from one value to the next at once, and those of scripts.</summary>
internal static class StepTests
{
    public static void Run()
    {
        StepsThroughAssetsAndNames();
        MovesScripts();
        CallsSettersOnlyForWhatIsNew();
        LeavesWhatScriptsWrite();
        SharesAField();
        TellsWhatIsKept();
        SaysWhatIsWrong();
        LeavesAssetsThatStay();
        LetsGoOfAFileOfTwoKeys();
        FindsThePartsOfItsInstance();
    }

    private static Timeline Of(TimelineEnd end, params TimelineTrack[] tracks)
    {
        var made = new Timeline { Length = 2, AtEnd = end };
        for (var at = 0; at < tracks.Length; at++) tracks[at].Id = $"t{at}";
        made.Tracks.AddRange(tracks);
        return made;
    }

    private static PropertyTrack Field(string field, params (float Time, string Json)[] keys)
    {
        var made = new PropertyTrack(field);
        foreach (var (time, json) in keys) made.Keys.Add(new TimelineKey(time, json));
        return made;
    }

    private static ScriptTrack Of(string field, params (float Time, string Json)[] keys)
    {
        var made = new ScriptTrack(typeof(Clock).FullName!, field);
        foreach (var (time, json) in keys) made.Keys.Add(new TimelineKey(time, json));
        return made;
    }

    private static void StepsThroughAssetsAndNames()
    {
        using var game = new Game();
        string Empty(string name) => game.Write(name, """{ "fluxion_timeline": 1, "length": 1, "tracks": {} }""");
        var (first, second) = (Empty("first.timeline"), Empty("second.timeline"));
        var other = game.Spawn("Other", new Transform2D());
        var timeline = Of(TimelineEnd.PutBack,
            Field("Sign.shown", (0.5f, $"\"{first}\""), (1, $"\"{second}\""), (1.5f, "null")),
            Field("Sign.mode", (0, "\"slow_flicker\""), (1, "\"off\"")),
            Field("Sign.points", (0, $"\"{game.World.Tree.UuidOrNew(other.Id)}\"")));
        var player = game.Play(timeline);
        player.Add(new Sign { Mode = LampMode.Steady });
        Timeline? Shown() => game.Application.Resources.Get(player.Get<Sign>().Value.Shown);
        game.Begin(player);
        game.Frames(2);
        Check(Shown()?.Source.Contains("first") == true, "before the first key it has the first's asset: " + string.Join(", ", game.Timelines.ProblemsOf(player.Id)));
        Check(player.Get<Sign>().Value is { Mode: LampMode.SlowFlicker } sign && sign.Points == other.Id, "and a member by its name, and another entity");
        game.Frames(5);
        Check(Shown()?.Source.Contains("second") == true && player.Get<Sign>().Value.Mode == LampMode.Off, "each at its key");
        game.Frames(4);
        Check(player.Get<Sign>().Value.Shown.IsNone, "none is a value too");
        game.Frames(5);
        Check(player.Get<Sign>().Value is { Mode: LampMode.Steady, Points.IsNone: true, Shown.IsNone: true }, "and all is back");

        using var pose = new TimelinePose(game.Application, game.World);
        var before = PoseTests.StateOf(game.World);
        pose.Show(timeline, player.Id, 0.5f);
        Check(pose.ValueOf(player.Id, "Sign/shown") == $"\"{first}\"" && pose.ValueOf(player.Id, "Sign/mode") == "\"slow_flicker\"", "shown still, they are told as a scene has them");
        pose.PutBack();
        Check(PoseTests.StateOf(game.World) == before && pose.Problems.Count == 0, "and put back to the byte");
        player.Despawn();
        pose.Dispose();
        game.Frames(2);
        Check(!game.Application.Resources.Held<Timeline>().Any(static held => held.Source.Contains("second")), "nothing is held once nobody plays it");
    }

    private static void MovesScripts()
    {
        using var game = new Game();
        var show = game.Write("show.timeline", """{ "fluxion_timeline": 1, "length": 1, "tracks": {} }""");
        var player = game.Play(Of(TimelineEnd.PutBack,
            Of("Speed", (0, "0"), (2, "8")), Of("Exact", (0, "0"), (2, "4")), Of("Hour", (0, "0"), (2, "8")), Of("Small", (0, "0"), (2, "600")),
            Of("Hand", (0, "[0, 0]"), (2, "[4, 8]")), Of("Turn", (0, "[0, 0, 0, 1]"), (2, "[0, 1, 0, 0]")), Of("Face", (0, "[0, 0, 0, 0]"), (2, "[1, 1, 1, 1]")),
            Of("Mode", (0, "\"SlowFlicker\""), (1, "\"Off\"")), Of("Rings", (1, "true")), Of("Says", (0, "\"tock\""), (1, "\"ding\"")), Of("Show", (0, $"\"{show}\""))));
        var clock = player.AddScript(new Clock());
        game.Begin(player);
        game.Frames(3);
        Check(!game.Timelines.ProblemsOf(player.Id).Any(), "a timeline moves fields of scripts: " + string.Join(", ", game.Timelines.ProblemsOf(player.Id)));
        Check(clock is { Speed: 2, Exact: 1, Hour: 2, Small: 150, Mode: LampMode.SlowFlicker, Rings: true, Says: "tock" }, $"numbers on their way, the rest at once: {clock.Speed} {clock.Exact} {clock.Hour} {clock.Small} {clock.Mode} {clock.Says}");
        Check(clock.Hand == new Vector2(1, 2) && clock.Face.R == 0.25f && clock.Face.A == 0.25f && game.Application.Resources.Get(clock.Show) is not null, "vectors, colours and assets");
        Near(clock.Turn.Y, MathF.Sin(MathF.PI / 8), "and turns");
        game.Frames(4);
        Check(clock is { Mode: LampMode.Off, Says: "ding", Small: 255 }, "and a small number no further than it can hold");
        game.Frames(9);
        Check(clock is { Speed: 1, Exact: 0.1, Hour: 3, Small: 9, Mode: LampMode.Steady, Rings: false, Says: "tick", Show.IsNone: true } && clock.Hand == new Vector2(1, 2) && clock.Face == new Color(0.1f, 0.2f, 0.3f, 0.4f), "and all is as the script had it");
    }

    private static void CallsSettersOnlyForWhatIsNew()
    {
        using var game = new Game();
        var player = game.Play(Of(TimelineEnd.PutBack, Of("Volume", (0, "7"), (1, "7"), (2, "15"))), static setup => setup.Player.Loop = Fluxion.Animation.Clips.LoopMode.Repeat);
        var clock = player.AddScript(new Clock());
        game.Frames(8);
        Check(clock is { Volume: 7, TimesSet: 1 }, $"a setter is not called for a value that is there: {clock.TimesSet}");
        game.Frames(7);
        var asked = clock.TimesSet;
        Check(clock.Volume == 8 && asked == 8, $"but for each new one, though it makes less of it: {asked}");
        player.Get<TimelinePlayer>().Value.Pause();
        game.Frames(5);
        Check(clock.TimesSet == asked, "nor again and again for one that it did not take whole");
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++) game.Timelines.Update(1f / 60, 1f / 60);
        player.Get<TimelinePlayer>().Value.Play();
        for (var frame = 0; frame < 100; frame++) game.Timelines.Update(1f / 60, 1f / 60);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, $"with no garbage: {GC.GetAllocatedBytesForCurrentThread() - before} bytes");
        player.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
        Check(clock.Volume == 5, "and it has its own again");
    }

    private static void LeavesWhatScriptsWrite()
    {
        using var game = new Game();
        var player = game.Play(Of(TimelineEnd.PutBack, Of("Speed", (0, "4"))));
        var clock = player.AddScript(new Clock());
        game.Frames(2);
        clock.Speed = 9;
        game.Frames(1);
        Check(clock.Speed == 4, "what a script writes meanwhile lies under");
        game.Frames(15);
        Check(clock.Speed == 9, "and is there after");

        player.Get<TimelinePlayer>().Value.Play();
        game.Frames(1);
        clock.Remove();
        game.Frames(1);
        Check(game.Timelines.ProblemsOf(player.Id).Any(), "a script that is taken off is moved no more, and that is told");
        var next = player.AddScript(new Clock());
        game.Frames(2);
        Check(next.Speed == 4, "and another is found");
    }

    private static void SharesAField()
    {
        using var game = new Game();
        var clock = game.Spawn("Clock", new Transform2D());
        var script = clock.AddScript(new Clock());
        Timeline Speed(float value)
        {
            var made = Of(TimelineEnd.PutBack, Of("Speed", (0, $"{value}")));
            made.Roles.Add(new TimelineRole("clock") { Entity = game.World.Tree.UuidOrNew(clock.Id) });
            made.Tracks[0].Role = "clock";
            return made;
        }
        var first = game.Play(Speed(5));
        game.Frames(1);
        var second = game.Play(Speed(6));
        game.Frames(2);
        Check(script.Speed == 6, "of two that move one field the later has the last word");
        first.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
        Check(script.Speed == 6, "also when the other is over");
        second.Get<TimelinePlayer>().Value.Stop();
        game.Frames(1);
        Check(script.Speed == 1, "and after both it is as it was");
    }

    private static void TellsWhatIsKept()
    {
        using var game = new Game();
        var name = typeof(Clock).FullName;
        Scene.Load(game.World, Bytes($$"""
            { "fluxion_scene": 3, "entities": [ { "name": "Clock", "Strange": { "glow": 1 }, "scripts": [ { "type": "{{name}}", "Speed": 3 }, { "type": "Not.Here", "Power": 1 } ] } ] }
            """), new SceneLoadOptions { WithoutCode = true, Files = game.Application.Files, Resources = game.Application.Resources, Problems = [] });
        var clock = game.World.FindByName("Clock");
        var timeline = Of(TimelineEnd.Keep, Of("Speed", (0, "0"), (2, "8")), Of("Hour", (0, "0"), (2, "3")), Of("Says", (0, "\"tock\""), (1, "\"ding\"")), Of("Hand", (0, "[0, 0]"), (2, "[4, 8]")),
            Field("Strange.glow", (0, "1"), (2, "3")), Field("Strange.place", (0, """{ "x": 0, "y": 0, "z": 0 }"""), (2, """{ "x": 2, "y": 4, "z": 6 }""")),
            new ScriptTrack("Not.Here", "Power") { Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(2, 6f) } }, new ScriptTrack("Nor.This", "Power") { Keys = { TimelineKey.Of(0, 0f) } });
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, clock.Id, 1);
        Check(clock.Scripts.Count == 0, "a still world runs no script");
        Check(pose.ValueOf(clock.Id, $"scripts/{name}/Speed") == "4" && pose.ValueOf(clock.Id, $"scripts/{name}/Hour") == "2" && pose.ValueOf(clock.Id, $"scripts/{name}/Says") == "\"ding\"",
            $"but what its fields would be is told: {pose.ValueOf(clock.Id, $"scripts/{name}/Speed")} {pose.ValueOf(clock.Id, $"scripts/{name}/Hour")}");
        Check(pose.ValueOf(clock.Id, $"scripts/{name}/Hand") == "[2, 4]" && pose.ValueOf(clock.Id, $"scripts/{name}/Mode") is null, "a vector's too, and none of what is not moved");
        Check(pose.ValueOf(clock.Id, "scripts/Not.Here/Power") == "3" && pose.ValueOf(clock.Id, "Strange/glow") == "2" && pose.ValueOf(clock.Id, "Strange/place") == """{"x": 1, "y": 2, "z": 3}""",
            "also of code that is not here: " + pose.ValueOf(clock.Id, "Strange/place"));
        Check(pose.Problems.Count == 1 && pose.Problems["t7"].Contains("no script 'Nor.This'"), "and a script that the entity has not is told of: " + string.Join(", ", pose.Problems));
        pose.PutBack();
        Check(pose.ValueOf(clock.Id, $"scripts/{name}/Speed") is null, "nothing is told once it is put back");
    }

    private static void SaysWhatIsWrong()
    {
        using var game = new Game();
        var player = game.Play(Of(TimelineEnd.Keep, Of("Nothing", (0, "1")), Of("Speed", (0, "\"fast\"")), Field("Sign.mode", (0, "\"sideways\"")), Field("Sign.shown", (0, "\"uid://11111111-2222-4333-8444-555555555555\""))));
        player.Add(new Sign());
        player.AddScript(new Clock());
        game.Begin(player);
        var said = game.Timelines.ProblemsOf(player.Id).ToDictionary();
        Check(said["t0"].Contains("no field 'Nothing'") && said["t1"].Contains("Expected a number") && said["t2"].Contains("Expected one of steady") && said["t3"].Contains("uid://1111") && said["t3"].Contains("does not exist"), "each track says what is wrong with it: " + string.Join("; ", said));
    }

    private static void LeavesAssetsThatStay()
    {
        using var game = new Game();
        string Empty(string name) => game.Write(name, """{ "fluxion_timeline": 1, "length": 1, "tracks": {} }""");
        var (first, second) = (Empty("left_first.timeline"), Empty("left_second.timeline"));
        var board = game.Spawn("Board", new Sign());
        var clock = board.AddScript(new Clock());
        Timeline Show(TimelineEnd end)
        {
            var made = Of(end, Field("Sign.shown", (0, $"\"{first}\""), (1, $"\"{second}\"")), Of("Show", (0, $"\"{first}\""), (1, $"\"{second}\"")));
            made.Roles.Add(new TimelineRole("board") { Entity = game.World.Tree.UuidOrNew(board.Id) });
            foreach (var track in made.Tracks) track.Role = "board";
            return made;
        }
        bool IsHeld(string name) => game.Application.Resources.Held<Timeline>().Any(held => held.Source.Contains(name));
        string? Shown() => game.Application.Resources.Get(board.Get<Sign>().Value.Shown)?.Source;
        for (var round = 0; round < 2; round++)
        {
            var player = game.Play(Show(TimelineEnd.Keep));
            game.Begin(player);
            game.Frames(17);
            player.Despawn();
            game.Frames(2);
            Check(Shown()?.Contains("left_second") == true && game.Application.Resources.Get(clock.Show)?.Source.Contains("left_second") == true, "an asset that a timeline leaves in a field is there though its player is gone");
            Check(!IsHeld("left_first"), "and the one that it only showed on the way is not");
        }
        var back = game.Play(Show(TimelineEnd.PutBack));
        game.Begin(back);
        game.Frames(3);
        Check(Shown()?.Contains("left_first") == true, "another shows its own");
        back.Despawn();
        game.Frames(2);
        Check(Shown()?.Contains("left_second") == true && !IsHeld("left_first"), "and puts back what the one before left");
        game.Application.SetState(new Empty());
        Check(!IsHeld("left_second"), "it goes with the world");
    }

    private static void LetsGoOfAFileOfTwoKeys()
    {
        using var game = new Game();
        string Empty(string name) => game.Write(name, """{ "fluxion_timeline": 1, "length": 1, "tracks": {} }""");
        var (first, second) = (Empty("twice.timeline"), Empty("once.timeline"));
        var player = game.Play(Of(TimelineEnd.PutBack, Field("Sign.shown", (0, $"\"{first}\""), (0.5f, $"\"{second}\""), (1, $"\"{first}\""))));
        player.Add(new Sign());
        game.Begin(player);
        player.Despawn();
        game.Frames(2);
        Check(!game.Application.Resources.Held<Timeline>().Any(static held => held.Source.Contains("twice") || held.Source.Contains("once")), "a file that two keys name is let go of with the player");
    }

    private static void FindsThePartsOfItsInstance()
    {
        using var game = new Game();
        const string Root = "20000000-0000-4000-8000-000000000001", Part = "20000000-0000-4000-8000-000000000002";
        var name = typeof(Pointer).FullName;
        var timeline = game.Write("points.timeline", $$"""
            { "fluxion_timeline": 1, "length": 1, "tracks": {
              "a": { "kind": "property", "field": "Sign.points", "keys": [ { "time": 0, "value": "{{Part}}" } ] },
              "b": { "kind": "script", "script": "{{name}}", "field": "At", "keys": [ { "time": 0, "value": "{{Part}}" } ] },
              "c": { "kind": "script", "script": "{{name}}", "field": "Words", "keys": [ { "time": 0, "value": "{{Part}}" } ] },
              "d": { "kind": "property", "field": "Sign.points", "off": true, "keys": [ { "time": 0, "value": "{{Root}}" } ] } } }
            """);
        var scene = game.Write("points.scene", $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{Root}}", "name": "Board", "Sign": {}, "TimelinePlayer": { "timeline": "{{timeline}}", "autoplay": true }, "scripts": [ { "type": "{{name}}" } ] },
              { "uuid": "{{Part}}", "parent": "{{Root}}", "name": "Part" } ] }
            """);
        Scene.Load(game.World, Bytes($$"""{ "fluxion_scene": 3, "entities": [ { "name": "Left", "instance": "{{scene}}" }, { "name": "Right", "instance": "{{scene}}" } ] }"""),
            new SceneLoadOptions { Files = game.Application.Files, Resources = game.Application.Resources });
        game.Application.Resources.FinishAll();
        game.Frames(3);
        foreach (var side in (string[])["Left", "Right"])
        {
            var board = game.World.FindByName(side);
            var part = game.World.Tree.FindPath(board.Id, "Part");
            var pointer = board.GetScript<Pointer>()!;
            Check(!part.IsNone && board.Get<Sign>().Value.Points == part, $"a key names a part of the prefab, and means that of the instance: {side}");
            Check(pointer.At == part && pointer.Words == Part, "in a script too, where a text that looks like a name of one stays as it is");
        }
        var lost = game.Play(Of(TimelineEnd.Keep, Field("Sign.points", (0, "\"20000000-0000-4000-8000-000000000009\""))));
        lost.Add(new Sign());
        game.Frames(2);
        Check(game.Timelines.ProblemsOf(lost.Id).Single().Value.Contains("20000000-0000-4000-8000-000000000009"), "one that is not here is told of");
    }
}
