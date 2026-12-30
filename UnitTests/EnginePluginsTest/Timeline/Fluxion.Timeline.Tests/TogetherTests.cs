// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Plugins.Timeline.Tracks;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Tracks that go together: many that follow one curve, some that are added to what is there or multiply it, and shakes that nobody keyed.</summary>
internal static class TogetherTests
{
    public static void Run()
    {
        FollowsOneCurve();
        FollowsWhatFollows();
        TellsWhyItCannotFollow();
        FollowsACurveThatChanged();
        TurnsByAngles();
        LiesOverWhatIsThere();
        LiesOverScripts();
        LiesOverPeople();
        Shakes();
        ShakesAsItsKeysSay();
        GoesToMarkers();
    }

    private static CurveTrack Curve(params TimelineKey[] keys)
    {
        var made = new CurveTrack { Id = "curve", Name = "flicker" };
        made.Keys.AddRange(keys);
        return made;
    }

    /// <summary>From one to nine in a second, and not by the shortest way.</summary>
    private static CurveTrack Usual => Curve(TimelineKey.Of(0, 1f) with { Out = TimelineHandle.Of(0.5f, 6) }, TimelineKey.Of(0.5f, 5f) with { In = TimelineHandle.Of(-0.1f, 0.5f) }, TimelineKey.Of(1, 9f, Ease.QuadOut));

    private static Timeline Of(params TimelineTrack[] tracks)
    {
        var made = new Timeline { Length = 1, AtEnd = TimelineEnd.PutBack };
        made.Tracks.AddRange(tracks);
        return made;
    }

    private static PropertyTrack Follower(string field, string times = "", string plus = "", string id = "a") => new(field) { Id = id, Follows = "curve", Change = new(times, plus) };

    private static ref Lamp LampOf(Entity entity) => ref entity.Get<Lamp>().Value;

    private static void FollowsOneCurve()
    {
        using var game = new Game(Game.Eighth / 2);
        var curve = Usual;
        var entity = game.Play(Of(curve, Follower("Lamp.strength"), Follower("Lamp.exact", "2", "-1", "b"), Follower("Lamp.tint", "0.1", id: "c"), Follower("Transform3D.position", "[1, 0, 2]", "[0, 3, 0]", "d")));
        entity.Add(new Lamp());
        entity.Add(new Transform3D());
        for (var frame = 1; frame < 16; frame++)
        {
            game.Frames(1);
            ref var lamp = ref LampOf(entity);
            var (is_, place) = (lamp.Strength, entity.Get<Transform3D>().Value.Position);
            Check(is_ is > 0.9f and < 9.1f, "a lamp has what the curve says");
            Near((float)lamp.Exact, 2 * is_ - 1, "another twice as much less one, on every part of the way", 1e-4f);
            Near(lamp.Tint.G, 0.1f * is_, "a number goes to every part of a colour", 1e-4f);
            Near(1, lamp.Tint.A, "and not to how solid it is", 1e-4f);
            Check(Vector3.Distance(place, new Vector3(is_, 3, 2 * is_)) < 1e-4f, "to each part of a place by its own share");
        }
        Check(!game.Timelines.ProblemsOf(entity.Id).Any(), "and the curve, which moves nothing, is no fault");
    }

    private static void FollowsWhatFollows()
    {
        using var game = new Game();
        var modes = new PropertyTrack("Lamp.mode") { Id = "modes", Keys = { TimelineKey.Of(0, "steady"), TimelineKey.Of(0.5f, "off") } };
        var entity = game.Play(Of(Curve(TimelineKey.Of(0, 0f), TimelineKey.Of(1, 8f)), Follower("Lamp.strength", "2", "1", "b"), new PropertyTrack("Lamp.charge") { Id = "c", Follows = "b", Change = new("10") },
            modes, new PropertyTrack("Lamp.mode") { Id = "d", Role = "other", Follows = "modes" }, new SwitchTrack { Id = "lit", Role = "other", Keys = { TimelineKey.Of(0, true), TimelineKey.Of(0.5f, false) } },
            new SwitchTrack { Id = "e", Role = "third", Follows = "lit" }));
        var (other, third) = (game.Spawn("Other", new Lamp()), game.Spawn("Third", new Lamp()));
        entity.Add(new Lamp());
        game.Timelines.Put(entity.Id, "other", other.Id);
        game.Timelines.Put(entity.Id, "third", third.Id);
        game.Frames(2);
        Check(LampOf(entity) is { Strength: 5, Charge: 50 }, "what follows a follower has what became of the curve there, and then its own share");
        Check(LampOf(other).Mode == LampMode.Steady && third.IsActive, "words and switches are followed too");
        game.Frames(3);
        Check(LampOf(entity).Mode == LampMode.Off && !third.IsActive, "at their keys");
    }

    private static void TellsWhyItCannotFollow()
    {
        using var game = new Game();
        var entity = game.Play(Of(Curve(TimelineKey.Of(0, 1f)), new EventTrack { Id = "said" },
            new PropertyTrack("Lamp.strength") { Id = "gone", Follows = "nobody" }, new PropertyTrack("Lamp.strength") { Id = "mark", Follows = "said" },
            new PropertyTrack("Lamp.strength") { Id = "round", Follows = "about" }, new PropertyTrack("Lamp.strength") { Id = "about", Follows = "round" },
            new PropertyTrack("Lamp.strength") { Id = "self", Follows = "self" },
            new PropertyTrack("Transform3D.rotation") { Id = "turned", Keys = { TimelineKey.Of(0, Quaternion.Identity) } }, new PropertyTrack("Transform3D.rotation") { Id = "turn", Follows = "turned", Change = new("2") },
            new PropertyTrack("Lamp.mode") { Id = "word", Keys = { TimelineKey.Of(0, "off") }, Over = TrackOver.Add }, Follower("Lamp.strength", "[1, 2]", id: "pair"),
            new PropertyTrack("Transform3D.rotation") { Id = "times", Keys = { TimelineKey.Of(0, Quaternion.Identity) }, Over = TrackOver.Times }));
        entity.Add(new Lamp());
        entity.Add(new Transform3D());
        game.Frames(2);
        var problems = game.Timelines.ProblemsOf(entity.Id).ToDictionary();
        void Says(string id, string word) => Check(problems.GetValueOrDefault(id, "").Contains(word), $"{id} says \"{word}\": {problems.GetValueOrDefault(id)}");
        Says("gone", "'nobody', which it follows, does not exist");
        Says("mark", "has no keys");
        Says("round", "follows it in turn");
        Says("about", "follows it in turn");
        Says("self", "follows it in turn");
        Says("turn", "only as angles");
        Says("word", "only numbers");
        Says("pair", "Expected a number");
        Says("times", "not multiplied");
        Check(problems.Count == 9 && LampOf(entity).Strength == new Lamp().Strength, "and nothing is moved by them");
    }

    private static void FollowsACurveThatChanged()
    {
        using var game = new Game();
        var (follower, other) = (Follower("Lamp.strength"), new PropertyTrack("Lamp.exact") { Id = "o", Keys = { TimelineKey.Of(0, 3f) } });
        var entity = game.Play(Of(Curve(TimelineKey.Of(0, 1f)), follower, other));
        entity.Add(new Lamp());
        game.Frames(1);
        Check(LampOf(entity) is { Strength: 1, Exact: 3 }, "as the curve was");
        // A tool gives the same tracks again but for the one that a person changed.
        entity.Get<TimelinePlayer>().Value.Timeline = game.Add(Of(Curve(TimelineKey.Of(0, 7f)), follower, other));
        game.Frames(1);
        Check(LampOf(entity) is { Strength: 7, Exact: 3 }, "and as it is now, though the follower is the same");
    }

    private static void TurnsByAngles()
    {
        using var game = new Game();
        var turns = new PropertyTrack("Transform3D.rotation") { Id = "a", Angles = true, Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1, new Vector3(0, 720, 0)) } };
        var entity = game.Play(Of(turns, new PropertyTrack("Transform3D.rotation") { Id = "b", Role = "half", Follows = "a", Change = new("0.5") }));
        var half = game.Spawn("Half", new Transform3D());
        entity.Add(new Transform3D());
        game.Timelines.Put(entity.Id, "half", half.Id);
        game.Frames(1);
        Near(entity.Get<Transform3D>().Value.RotationDegrees.Y, 90, "an eighth of two turns", 0.01f);
        Near(half.Get<Transform3D>().Value.RotationDegrees.Y, 45, "and half of it for one that follows", 0.01f);
        game.Frames(2);
        Near(MathF.Abs(half.Get<Transform3D>().Value.RotationDegrees.Y), 135, "and on past the half of a turn", 0.01f);
    }

    private static void LiesOverWhatIsThere()
    {
        using var game = new Game();
        var entity = game.Play(Of(
            new PropertyTrack("Transform3D.position") { Id = "a", Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1, new Vector3(8, 0, 0)) } },
            new PropertyTrack("Transform3D.position") { Id = "b", Over = TrackOver.Add, Keys = { TimelineKey.Of(0, new Vector3(0, 0.5f, 0)) } },
            new PropertyTrack("Transform3D.rotation") { Id = "c", Over = TrackOver.Add, Angles = true, Keys = { TimelineKey.Of(0, new Vector3(0, 0, 10)) } },
            new PropertyTrack("Lamp.strength") { Id = "d", Over = TrackOver.Times, Keys = { TimelineKey.Of(0, 0.5f) } },
            new PropertyTrack("Lamp.tint") { Id = "e", Over = TrackOver.Times, Keys = { TimelineKey.Of(0, "#ff0000") } }));
        var turned = RotationAngles.ToRotation(new Vector3(0, 90, 0));
        entity.Add(new Transform3D { Position = new Vector3(0, 1, 0), Rotation = turned });
        entity.Add(new Lamp { Strength = 6, Tint = new(0.5f, 0.5f, 0.5f, 0.25f) });
        game.Frames(1);
        Check(entity.Get<Transform3D>().Value.Position == new Vector3(1, 0.5f, 0), "it is added to what the track before it laid");
        var expected = turned * RotationAngles.ToRotation(new Vector3(0, 0, 10));
        Check(MathF.Abs(Quaternion.Dot(entity.Get<Transform3D>().Value.Rotation, expected)) > 0.999999f, "a turn goes on from the one that is there, about its own axes");
        Check(LampOf(entity) is { Strength: 3, Tint: { R: 0.5f, G: 0, B: 0, A: 0.25f } }, "a lamp has half of what it has, and a colour each part of its own");
        game.Frames(1);
        Check(LampOf(entity).Strength == 3, "and no more often than once");
        LampOf(entity).Strength = 10;
        game.Frames(1);
        Check(LampOf(entity).Strength == 5, "what the game wrote there since is what it lies over");
        game.Frames(8);
        Check(LampOf(entity) is { Strength: 10, Tint: { G: 0.5f, A: 0.25f } } && entity.Get<Transform3D>().Value is { Position: { X: 0, Y: 1 } } place && place.Rotation == turned, "and all is as it was once it is over");
    }

    private static void LiesOverScripts()
    {
        using var game = new Game();
        var name = typeof(Door).FullName!;
        var entity = game.Play(Of(
            new ScriptTrack(name, "Speed") { Id = "a", Over = TrackOver.Times, Keys = { TimelineKey.Of(0, 3f) } }, new ScriptTrack(name, "Speed") { Id = "b", Over = TrackOver.Add, Keys = { TimelineKey.Of(0, 1f) } },
            new ScriptTrack(name, "Way") { Id = "c", Over = TrackOver.Add, Noise = new("[0, 2, 0]") }));
        var door = new Door { Speed = 2, Way = new Vector3(5, 5, 5) };
        entity.AddScript(door);
        game.Frames(1);
        Check(door.Speed == 7, "a script's field is multiplied, and then added to");
        Check(door.Way is { X: 5, Z: 5 } && door.Way.Y != 5 && MathF.Abs(door.Way.Y - 5) <= 2, "and shaken");
        game.Frames(2);
        Check(door.Speed == 7, "and stays so from frame to frame");
        door.Speed = 4;
        game.Frames(1);
        Check(door.Speed == 13, "what the script wrote itself is what it lies over");
        game.Frames(8);
        Check(door is { Speed: 4, Way: { Y: 5 } }, "and all is given back");
    }

    /// <summary>A person's bone is turned further in the person's own space, whichever way the bone itself lies.</summary>
    private static void LiesOverPeople()
    {
        var facing = RotationAngles.ToRotation(new Vector3(0, 180, 0));
        var (rest, parentRest) = (RotationAngles.ToRotation(new Vector3(10, 20, 80)), RotationAngles.ToRotation(new Vector3(0, 5, 90)));
        var bone = Fluxion.Animation.Humanoid.HumanoidFit.Turn(rest, parentRest, facing);
        var (turn, further) = (RotationAngles.ToRotation(new Vector3(30, 0, 0)), RotationAngles.ToRotation(new Vector3(0, 40, 0)));
        var both = bone.OntoFurther(further) * bone.Onto(turn);
        Check(MathF.Abs(Quaternion.Dot(both, bone.Onto(further * turn))) > 0.999999f, "a person's turn and then another are both of them in the person's space");
        var hips = Fluxion.Animation.Humanoid.HumanoidFit.Place(new BoneTransform(new Vector3(1, 2, 3), rest, new Vector3(2)), new Vector3(0, 0.9f, 0), facing);
        var (place, by) = (new Vector3(0.1f, 1, 0.2f), new Vector3(0, -0.2f, 0.4f));
        Check(Vector3.Distance(hips.Onto(place) + hips.OntoFurther(by), hips.Onto(place + by)) < 1e-5f, "and hips are moved further");
    }

    private static void Shakes()
    {
        TrackSource SourceOf(TrackNoise noise, ValueKind kind, TrackOver over = TrackOver.Add) =>
            TrackSource.Of(new PropertyTrack("Lamp.strength") { Noise = noise, Over = over }, kind, out var wrong) ?? throw new Exception(wrong);

        var (first, again) = (SourceOf(new("2") { Seed = 7 }, ValueKind.Number), SourceOf(new("2") { Seed = 7 }, ValueKind.Number));
        var other = SourceOf(new("2") { Seed = 8 }, ValueKind.Number);
        const int Steps = 4000;
        const float Step = 1 / 200f;
        var (least, most, sum, apart, leap) = (0f, 0f, 0f, 0f, 0f);
        for (var at = 0; at < Steps; at++)
        {
            var value = first.At(at * Step).Number;
            (least, most, sum) = (MathF.Min(least, value), MathF.Max(most, value), sum + value);
            apart += MathF.Abs(value - other.At(at * Step).Number);
            if (at > 0) leap = MathF.Max(leap, MathF.Abs(value - first.At((at - 1) * Step).Number));
        }
        Check(least >= -2 && most <= 2 && least < -0.8f && most > 0.8f, $"a shake goes to both sides and never past its strength: {least} to {most}");
        Check(MathF.Abs(sum / Steps) < 0.1f, $"it stays about what is there: {sum / Steps}");
        Check(apart / Steps > 0.2f, "another number is another shake");
        Check(leap < 0.4f, $"and it does not leap: {leap}");
        for (var at = Steps - 1; at >= 0; at -= 37) Check(again.At(at * Step).Number == first.At(at * Step).Number, "at one time it is the same in whatever order it is asked");

        var place = SourceOf(new("[1, 0, 1]"), ValueKind.Vector3).At(0.7f).Vector3;
        Check(place.X != 0 && place.Y == 0 && place.X != place.Z, "each part goes its own way, and one without strength nowhere");
        var tint = SourceOf(new("0.5"), ValueKind.Color).At(0.7f).Data;
        Check(tint.X != 0 && tint.X == tint.Y && tint.Y == tint.Z && tint.W == 0, "but a colour with one strength keeps its hue, and how solid it is");
        for (var at = 0; at < 200; at++) Check(SourceOf(new("3"), ValueKind.Number, TrackOver.Times).At(at * 0.05f).Number >= 0, "what multiplies does not turn a light over");
        Check(SourceOf(new("5"), ValueKind.Rotation).At(0.3f).Kind == ValueKind.Rotation, "and a rotation is shaken in degrees");
        Check(TrackSource.Of(new PropertyTrack("a.b") { Noise = new("1"), Over = TrackOver.Add }, ValueKind.Name, out var why) is null && why.Contains("only numbers"), "a word is not shaken");
        Check(TrackSource.Of(new PropertyTrack("a.b") { Noise = new("\"much\""), Over = TrackOver.Add }, ValueKind.Number, out why) is null && why.Contains("noise strength \"much\" is invalid"), "what is no strength is told of: " + why);
    }

    private static void ShakesAsItsKeysSay()
    {
        using var game = new Game();
        PropertyTrack Shake(string id, string field) => new(field) { Id = id, Noise = new("4") { Speed = 9 }, Over = TrackOver.Add };
        var (swelling, following, twice) = (Shake("a", "Lamp.strength"), Shake("b", "Lamp.exact"), new PropertyTrack("Transform3D.position") { Id = "c", Follows = "a", Change = new("2") });
        swelling.Keys.AddRange([TimelineKey.Of(0.25f, 0f), TimelineKey.Of(0.5f, 1f)]);
        following.Follows = "a";
        var entity = game.Play(Of(swelling, following, twice));
        entity.Add(new Lamp { Strength = 1, Exact = 1 });
        entity.Add(new Transform3D());
        game.Frames(2);
        Check(LampOf(entity) is { Strength: 1, Exact: 1 }, "its keys say how strong it is: still at first");
        game.Frames(3);
        ref var lamp = ref LampOf(entity);
        Check(lamp.Strength != 1 && (float)lamp.Exact == lamp.Strength, "and then whole, for one that follows them too");
        Near(entity.Get<Transform3D>().Value.Position.X, 2 * (lamp.Strength - 1), "one without a shake of its own has that of the one it follows, by its own share", 1e-4f);
    }

    private static void GoesToMarkers()
    {
        using var game = new Game();
        var timeline = Of(Usual, Follower("Lamp.strength"));
        timeline.Markers.Add(new("m1", 0.5f) { Name = "the door opens" });
        var entity = game.Play(timeline);
        entity.Add(new Lamp());
        game.Frames(1);
        Check(game.Timelines.SeekTo(entity.Id, "the door opens"), "a marker is found by its name");
        entity.Get<TimelinePlayer>().Value.Pause();
        game.Frames(1);
        Near(LampOf(entity).Strength, 5, "and the timeline is where it stands");
        Check(!game.Timelines.SeekTo(entity.Id, "nowhere") && !game.Timelines.SeekTo(default, "the door opens"), "one that is not there is not gone to");
    }
}
