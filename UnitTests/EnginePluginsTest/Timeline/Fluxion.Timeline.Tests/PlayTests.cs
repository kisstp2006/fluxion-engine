// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>A player: started, held, sought, skipped and stopped, round again and backwards, what it leaves at its end, who has its roles, and what is said on
/// the way.</summary>
internal static class PlayTests
{
    public static void Run()
    {
        MovesFields();
        GoesRound();
        EndsAsItsFileSays();
        IsAsked();
        SaysMarks();
        SwitchesThings();
        FindsRoles();
        TellsWhoHasRoles();
        TwoOnOneThing();
        OthersWriteUnderIt();
    }

    /// <summary>A timeline of one track of the field from nought to eight in a second.</summary>
    private static Timeline Line(string field = "Transform2D.x", TimelineEnd end = TimelineEnd.Keep, float length = 1) => new()
    {
        Length = length, AtEnd = end, Tracks = { new PropertyTrack(field) { Id = "a", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(length, 8f) } } },
    };

    private static Id.Uuid IdOf(Entity entity) => entity.World.Tree.UuidOrNew(entity.Id);

    private static float XOf(Entity entity) => entity.Get<Transform2D>().Value.X;

    private static ref TimelinePlayer PlayerOf(Entity entity) => ref entity.Get<TimelinePlayer>().Value;

    private static void MovesFields()
    {
        using var game = new Game();
        var timeline = new Timeline
        {
            Length = 1,
            Tracks =
            {
                new PropertyTrack("Transform3D.position") { Id = "a", Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1, new Vector3(0, 8, 0)) } },
                new PropertyTrack("Transform3D.rotation") { Id = "b", Keys = { TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(1, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1)) } },
                new PropertyTrack("Lamp.strength") { Id = "c", Keys = { TimelineKey.Of(0, 2f), TimelineKey.Of(0.5f, 4f), TimelineKey.Of(1, 0f) } },
                new PropertyTrack("Lamp.tint") { Id = "d", Keys = { TimelineKey.Of(0, "#000000"), new TimelineKey(1, "[1, 0.5, 0]") } },
                new PropertyTrack("Lamp.is_lit") { Id = "e", Keys = { TimelineKey.Of(0, false), TimelineKey.Of(0.5f, true) } },
                new PropertyTrack("Lamp.nothing") { Id = "f", Keys = { TimelineKey.Of(0, 1f) } },
                new PropertyTrack("Lamp.strength") { Id = "g", IsOff = true, Keys = { TimelineKey.Of(0, 100f) } },
                new PropertyTrack("Lamp.strength") { Id = "h", Keys = { TimelineKey.Of(0, true) } },
            },
        };
        var entity = game.Play(timeline);
        entity.Add(new Transform3D());
        entity.Add(new Lamp());
        game.Frames(2);
        ref var lamp = ref entity.Get<Lamp>().Value;
        ref var place = ref entity.Get<Transform3D>().Value;
        Check(place.Position == new Vector3(0, 2, 0), "a place is moved along its keys");
        Near(place.RotationDegrees.Y, float.RadiansToDegrees(0.25f), "and a turn turned", 0.01f);
        Near(lamp.Strength, 3, "a number between two keys");
        Check(lamp.Tint.A == 1 && lamp.Tint is { G: 0.125f, B: 0 }, "a colour, as text or as numbers");
        Check(!lamp.IsLit, "a flag that waits for its key");
        game.Frames(2);
        Check(entity.Get<Lamp>().Value.IsLit, "and has it");
        var problems = game.Timelines.ProblemsOf(entity.Id).ToDictionary();
        Check(problems.Count == 2 && problems["f"].Contains("field does not exist") && problems["h"].Contains("Expected a number"), "a track that moves nothing says why");
    }

    private static void GoesRound()
    {
        using var game = new Game();
        var round = game.Play(Line(), static setup => setup.Player.Loop = LoopMode.Repeat);
        var back = game.Play(Line(), static setup => setup.Player.Loop = LoopMode.PingPong);
        var backwards = game.Play(Line(), static setup => setup.Player.Speed = -1);
        var slow = game.Play(Line(), static setup => setup.Player.Speed = 0.5f);
        foreach (var entity in (Entity[])[round, back, backwards, slow]) entity.Add(Transform2D.At(100, 0));
        game.Frames(1);
        Check(XOf(round) == 1 && XOf(back) == 1 && XOf(backwards) == 7 && XOf(slow) == 0.5f, "each begins from its own end, at its own speed");
        game.Frames(9);
        Check(XOf(round) == 2 && XOf(back) == 6 && XOf(slow) == 5, "round again from the start, or back from the end");
        Check(XOf(backwards) == 0 && !PlayerOf(backwards).Playing, "one that goes backwards is over at the start");
        Near(PlayerOf(back).Time, 0.75f, "and the time is where it is shown");
        game.Frames(8);
        Check(XOf(back) == 2, "and forth again");
    }

    private static void EndsAsItsFileSays()
    {
        using var game = new Game();
        var (keep, putBack, hold) = (game.Play(Line()), game.Play(Line(end: TimelineEnd.PutBack)), game.Play(Line(end: TimelineEnd.Hold)));
        foreach (var entity in (Entity[])[keep, putBack, hold]) entity.Add(Transform2D.At(100, 0));
        game.Frames(7);
        Check(XOf(keep) == 7 && XOf(putBack) == 7 && XOf(hold) == 7, "all move alike");
        game.Frames(1);
        Check(XOf(keep) == 8 && XOf(putBack) == 100 && XOf(hold) == 8, "at the end one stays, one is where it was, one is held");
        foreach (var entity in (Entity[])[keep, putBack, hold]) entity.Get<Transform2D>().Value.X = 50;
        game.Frames(1);
        Check(XOf(keep) == 50 && XOf(putBack) == 50 && XOf(hold) == 8, "and only the held one is held");
        PlayerOf(hold).Stop();
        game.Frames(1);
        Check(XOf(hold) == 50 && PlayerOf(hold).Time == 0, "until it is stopped: it has what was written meanwhile");

        PlayerOf(keep).Play();
        PlayerOf(putBack).Play();
        PlayerOf(hold).Play();
        game.Frames(4);
        Check(XOf(keep) == 4 && XOf(putBack) == 4 && XOf(hold) == 4, "they play again");
        PlayerOf(keep).Stop();
        PlayerOf(putBack).Stop();
        hold.Remove<TimelinePlayer>();
        game.Frames(1);
        Check(XOf(keep) == 4 && XOf(putBack) == 50 && XOf(hold) == 50, "stopped on its way, only what is to be kept stays; one whose player goes gives all back too");
    }

    private static void IsAsked()
    {
        using var game = new Game();
        var entity = game.Play(Line(length: 2), static setup => setup.Player.Autoplay = false);
        entity.Add(Transform2D.At(100, 0));
        game.Frames(2);
        Check(XOf(entity) == 100 && !PlayerOf(entity).Playing, "it waits to be asked");
        PlayerOf(entity).Seek(1);
        game.Frames(3);
        Check(XOf(entity) == 4 && PlayerOf(entity) is { Playing: true, Paused: true, Time: 1 }, "sought, it is held there");
        PlayerOf(entity).Play();
        game.Frames(1);
        Check(XOf(entity) == 4.5f, "and goes on from there");
        PlayerOf(entity).Pause();
        game.Frames(3);
        Check(XOf(entity) == 4.5f, "held where it is");
        PlayerOf(entity).Seek(0.5f);
        PlayerOf(entity).Play();
        game.Frames(1);
        Check(XOf(entity) == 2.5f, "sought and played on at once");
        PlayerOf(entity).Skip();
        game.Frames(1);
        Check(XOf(entity) == 8 && PlayerOf(entity) is { Playing: false, Time: 2 }, "skipped to its end");

        game.World.Time.Scale = 0.5f;
        var real = game.Play(Line(length: 2), static setup => setup.Player.IgnoresTimeScale = true);
        var slowed = game.Play(Line(length: 2));
        real.Add(new Transform2D());
        slowed.Add(new Transform2D());
        game.Frames(4);
        Check(XOf(real) == 2 && XOf(slowed) == 1, "slowed with the game, unless it goes by the clock");
        game.World.Paused = true;
        game.Frames(4);
        Check(XOf(slowed) == 1, "held in a world that is paused");
        game.World.Paused = false;
        slowed.Enabled = false;
        game.Frames(4);
        slowed.Enabled = true;
        Check(XOf(slowed) == 1 && PlayerOf(slowed).Playing, "and while its entity is off");
    }

    private static void SaysMarks()
    {
        using var game = new Game();
        Timeline Marks() => new()
        {
            Length = 1,
            Tracks =
            {
                new EventTrack
                {
                    Id = "a", Marks = { new TimelineMark(0, "start"), new(0.25f, "step") { Number = 2, Text = "left" }, new(0.5f, "open") { Always = true }, new(1, "end") },
                },
            },
        };
        Door Hears(Entity entity)
        {
            var door = new Door();
            entity.AddScript(door);
            return door;
        }

        var once = Hears(game.Play(Marks()));
        var round = Hears(game.Play(Marks(), static setup => setup.Player.Loop = LoopMode.Repeat));
        var there = Hears(game.Play(Marks(), static setup => setup.Player.Loop = LoopMode.PingPong));
        var backwards = Hears(game.Play(Marks(), static setup => setup.Player.Speed = -1));
        var fast = Hears(game.Play(Marks(), static setup => (setup.Player.Loop, setup.Player.Speed) = (LoopMode.Repeat, 20)));
        game.Frames(1);
        Check(once.Heard is ["start"], "what is at the start is said with the first frame: " + string.Join(", ", once.Heard));
        Check(fast.Heard.Count(static heard => heard == "start") == 3 && fast.Heard.Count(static heard => heard == "end") == 2, "a long frame goes round as often as it does");
        game.Frames(7);
        Check(string.Join(", ", once.Heard) == "start, step 2 left, open, end, finished", "each mark once, and the end: " + string.Join(", ", once.Heard));
        Check(string.Join(", ", backwards.Heard) == "end, open, step 2 left, start, finished", "backwards the other way: " + string.Join(", ", backwards.Heard));
        round.Heard.Clear();
        there.Heard.Clear();
        game.Frames(8);
        Check(string.Join(", ", round.Heard) == "start, step 2 left, open, end", "round again, the start is said again though a frame ended just there: " + string.Join(", ", round.Heard));
        Check(string.Join(", ", there.Heard) == "open, step 2 left, start", "back, only what it passes: " + string.Join(", ", there.Heard));

        var sought = game.Play(Marks(), static setup => setup.Player.Autoplay = false);
        var hears = Hears(sought);
        PlayerOf(sought).Seek(0.75f);
        game.Frames(2);
        PlayerOf(sought).Seek(0.25f);
        game.Frames(2);
        Check(hears.Heard.Count == 0, "a leap says nothing");
        PlayerOf(sought).Play();
        game.Frames(1);
        Check(hears.Heard is ["step 2 left"], "play begins with what is there");
        PlayerOf(sought).Skip();
        game.Frames(1);
        Check(string.Join(", ", hears.Heard) == "step 2 left, open, finished", "skipped, only what is always said is: " + string.Join(", ", hears.Heard));
    }

    private static void SwitchesThings()
    {
        using var game = new Game();
        var lamp = game.Spawn("Lamp", new Lamp());
        var bulb = game.Spawn("Bulb", new Lamp());
        bulb.SetParent(lamp);
        var timeline = new Timeline
        {
            Length = 1, AtEnd = TimelineEnd.PutBack, Roles = { new TimelineRole("lamp") { Entity = IdOf(lamp) } },
            Tracks =
            {
                new PropertyTrack("Lamp.strength") { Id = "b", Role = "lamp", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 8f) } },
                new SwitchTrack { Id = "a", Role = "lamp", Keys = { TimelineKey.Of(0.25f, false), TimelineKey.Of(0.5f, true), TimelineKey.Of(0.75f, false) } },
                new SwitchTrack { Id = "self", Keys = { TimelineKey.Of(0, false) } },
            },
        };
        var player = game.Play(timeline);
        game.Frames(1);
        Check(lamp.IsActive, "before its first key a thing is as it was");
        game.Frames(1);
        Check(!lamp.IsActive && !bulb.IsActive, "off, with all under it");
        game.Frames(2);
        Check(lamp.IsActive && bulb.IsActive && lamp.Get<Lamp>().Value.Strength == 4, "on again, and as far along its other tracks as if it had been on");
        game.Frames(2);
        Check(!lamp.Enabled, "and off");
        PlayerOf(player).Seek(0);
        game.Frames(1);
        Check(lamp.Enabled, "sought back before the first, it is as it was");
        game.Frames(8);
        Check(lamp.Enabled && lamp.Get<Lamp>().Value.Strength == 0, "and put back at the end");
        Check(game.Timelines.ProblemsOf(player.Id).ToDictionary()["self"].Contains("would disable the entity"), "it does not switch off itself");
        var above = game.World.Spawn();
        player.SetParent(above);
        game.Timelines.Put(player.Id, "lamp", above.Id);
        PlayerOf(player).Play();
        game.Frames(3);
        Check(above.Enabled && game.Timelines.ProblemsOf(player.Id).ToDictionary()["a"].Contains("would disable a parent"), "nor what it hangs from");
    }

    private static void FindsRoles()
    {
        using var game = new Game();
        var hero = game.Spawn("Hero", new Transform2D());
        var hand = game.Spawn("Hand", new Transform2D());
        hand.SetParent(hero);
        var other = game.Spawn("Other", new Transform2D());
        var third = game.Spawn("Third", new Transform2D());
        PropertyTrack Of(string role) => new("Transform2D.x") { Id = role, Role = role, Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, 8f) } };
        var timeline = new Timeline
        {
            Roles =
            {
                new TimelineRole("hero") { Entity = IdOf(hero) }, new("hand") { Under = "hero", Path = "Hand" }, new("own") { Path = "" }, new("guest"),
                new("lost") { Entity = Id.Uuid.Parse("8f0c7a4e-1b2d-4c3e-9f50-a1b2c3d4e5f6"), KnownAs = "Somebody" }, new("one") { Under = "two", Path = "x" }, new("two") { Under = "one", Path = "y" },
            },
            Tracks = { Of("hero"), Of("hand"), Of("own"), Of("guest"), Of("lost"), Of("one"), Of("nobody") },
        };
        var player = game.Play(timeline);
        player.Add(new Transform2D());
        game.Frames(1);
        Check(XOf(hero) == 1 && XOf(hand) == 1 && XOf(player) == 1, "found by its id, by its path under another role, and the player's own");
        var why = game.Timelines.ProblemsOf(player.Id).ToDictionary();
        Check(why.Count == 4 && why["guest"].Contains("no entity is assigned") && why["lost"].Contains("Somebody") && why["nobody"].Contains("'nobody' does not exist") && why.ContainsKey("one"),
            "who is not found is told of: " + string.Join("; ", why));
        PlayerOf(player).Roles[0] = new RoleGiven { Role = "hero", Entity = other.Id };
        game.Timelines.Put(player.Id, "guest", third.Id);
        game.Frames(1);
        Check(XOf(other) == 2 && XOf(third) == 2 && XOf(hero) == 0 && XOf(hand) == 0, "a role given to another: it moves, and who had it is let go");
        other.Despawn();
        game.Frames(1);
        Check(XOf(hero) == 3 && XOf(hand) == 3, "one that is gone has it no more");
    }

    /// <summary>A tool that only asks is told the same as whoever plays it.</summary>
    private static void TellsWhoHasRoles()
    {
        using var game = new Game();
        var (hero, lamp, other) = (game.Spawn("Hero", new Lamp()), game.Spawn("Lamp", new Lamp()), game.Spawn("Other", new Lamp()));
        lamp.SetParent(hero);
        var timeline = new Timeline
        {
            Roles = { new TimelineRole("hero") { Entity = IdOf(hero) }, new("lamp") { Under = "hero", Path = "Lamp" }, new("round") { Under = "about", Path = "A" }, new("about") { Under = "round", Path = "B" }, new("nobody") },
        };
        var inner = new Timeline { Roles = { new TimelineRole("actor"), new("lamp") { Entity = IdOf(other) }, new("own") { Entity = IdOf(other) } } };
        var player = game.Play(timeline);
        var roles = new TimelineRoles(game.World, player.Id, timeline);
        Check(roles.Of("hero") == hero.Id && roles.Of("lamp") == lamp.Id && roles.Of("") == player.Id, "by its id, by its path and the player itself");
        Check(roles.Of("round").IsNone && roles.Of("nobody").IsNone && roles.Of("stranger").IsNone, "nobody has those");
        var inside = roles.Inside(inner, new Dictionary<string, string> { ["actor"] = "hero" });
        Check(inside.Of("actor") == hero.Id && inside.Of("lamp") == lamp.Id && inside.Of("own") == other.Id, "one inside it goes by the outer one first");
        PlayerOf(player).Roles[0] = new RoleGiven { Role = "hero", Entity = other.Id };
        roles = new TimelineRoles(game.World, player.Id, timeline);
        Check(roles.Of("hero") == other.Id && roles.Of("lamp").IsNone, "whom the player gives it to, and what hangs from that one");
    }

    private static void TwoOnOneThing()
    {
        using var game = new Game();
        var thing = game.Spawn("Thing", Transform2D.At(100, 7));
        Timeline Of(float to) => new()
        {
            Length = 1, AtEnd = TimelineEnd.PutBack, Roles = { new TimelineRole("thing") { Entity = IdOf(thing) } },
            Tracks = { new PropertyTrack("Transform2D.x") { Id = "a", Role = "thing", Keys = { TimelineKey.Of(0, 0f), TimelineKey.Of(1, to) } } },
        };
        var first = game.Play(Of(8));
        game.Frames(2);
        game.Play(Of(80));
        game.Frames(2);
        Check(XOf(thing) == 20, "of two, the one that began last has the last word");
        game.Frames(4);
        Check(XOf(thing) == 60 && !PlayerOf(first).Playing, "though the first is over");
        game.Frames(2);
        Check(XOf(thing) == 100, "and after both it is where it was before the first");
        var parts = new Timeline
        {
            Length = 1, AtEnd = TimelineEnd.PutBack,
            Tracks =
            {
                new PropertyTrack("Transform2D.x,y") { Id = "a", Keys = { TimelineKey.Of(0, Vector2.Zero), TimelineKey.Of(1, new Vector2(8, 16)) } },
                new PropertyTrack("Transform2D.y") { Id = "b", Keys = { TimelineKey.Of(0, 5f) } },
            },
        };
        var both = game.Play(parts);
        both.Add(Transform2D.At(100, 7));
        game.Frames(4);
        ref var place = ref both.Get<Transform2D>().Value;
        Check(place is { X: 4, Y: 5 }, "of two tracks that share a part, the later has it");
        game.Frames(4);
        Check(both.Get<Transform2D>().Value is { X: 100, Y: 7 }, "and all is as it was, whichever came first");
    }

    private static void OthersWriteUnderIt()
    {
        using var game = new Game();
        var entity = game.Play(Line(end: TimelineEnd.PutBack));
        entity.Add(Transform2D.At(100, 0));
        game.Frames(2);
        entity.Get<Transform2D>().Value.X = 33;
        game.Frames(1);
        Check(XOf(entity) == 3, "what is written over a timeline holds until its next frame");
        game.Frames(8);
        Check(XOf(entity) == 33, "and is what it has when the timeline lets go");
    }
}
