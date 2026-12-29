// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Audio;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>What a scene's connections call when a timeline says something.</summary>
public sealed class Usher : Script
{
    [NonSerialized] public List<string> Called = [];

    [Connectable] public void Greet(float number) => Called.Add($"greet {number}");

    [Connectable] public void OpenTheHall() => Called.Add("open");
}

/// <summary>Whole scenes from files, as somebody makes them.</summary>
internal static class StoryTests
{
    private const string Intro = "a0000000-0000-4000-8000-000000000001", Hero = "a0000000-0000-4000-8000-000000000002", Title = "a0000000-0000-4000-8000-000000000003",
        House = "b0000000-0000-4000-8000-000000000001", Leaf = "b0000000-0000-4000-8000-000000000002", Bulb = "b0000000-0000-4000-8000-000000000003",
        Guard = "b0000000-0000-4000-8000-000000000004";
    private const int SampleRate = 48000;

    public static void Run()
    {
        AnIntroIn2D();
        ADoorIn3D();
        OverAnAnimator();
        AKindOfTrackOfItsOwn();
    }

    private static void AnIntroIn2D()
    {
        using var game = new Game();
        var sounds = game.MixSounds();
        var mixed = new float[2 * (int)(SampleRate * Game.Eighth)];
        var drum = game.Write("drum.wav", Wav.Write<float>(Enumerable.Repeat(0.5f, SampleRate).ToArray(), WavEncoding.F32, 1, SampleRate));
        var timeline = game.Write("intro.timeline", $$"""
            { "fluxion_timeline": 1, "length": 2,
              "roles": { "hero": { "entity": "{{Hero}}", "name": "Hero" }, "title": { "entity": "{{Title}}", "name": "Title" } },
              "tracks": {
                "come": { "kind": "property", "role": "hero", "field": "Transform2D.x", "keys": [
                  { "time": 0, "value": -200, "out": [0.5, 0] }, { "time": 1, "value": 100, "in": [-0.5, 0] } ] },
                "run": { "kind": "sprite", "role": "hero", "blocks": [ { "at": 0, "length": 1, "animation": "run" } ] },
                "show": { "kind": "switch", "role": "title", "keys": [ { "time": 0, "value": false }, { "time": 1.25, "value": true } ] },
                "drum": { "kind": "sound", "blocks": [ { "at": 1, "length": 0.5, "sound": "{{drum}}" } ] },
                "say": { "kind": "event", "marks": [ { "at": 1.5, "name": "welcome", "number": 3 } ] } } }
            """);
        game.Write("intro.scene", $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{Intro}}", "name": "Intro", "TimelinePlayer": { "timeline": "{{timeline}}", "autoplay": true },
                "scripts": [ { "type": "Fluxion.Timelines.Tests.Door" }, { "type": "Fluxion.Timelines.Tests.Usher" } ],
                "connections": [
                  { "on": "TimelinePlayer.MarkReached", "call": "Fluxion.Timelines.Tests.Usher.Greet", "with": { "number": { "from": "Number" } } },
                  { "on": "TimelinePlayer.Finished", "call": "Fluxion.Timelines.Tests.Usher.OpenTheHall" } ] },
              { "uuid": "{{Hero}}", "name": "Hero", "Transform2D": { "x": 7 }, "Sprite2D": {} },
              { "uuid": "{{Title}}", "name": "Title", "Transform2D": {}, "Text2D": {} } ] }
            """);
        game.Application.State!.LoadScene("res://intro.scene");
        var (intro, hero, title) = (game.World.FindByName("Intro"), game.World.FindByName("Hero"), game.World.FindByName("Title"));
        hero.Add(AnimatedSprite2D.Autoplaying(game.Application.Plugins.Service<Graphics2D>().SpriteFrames.Add(new SpriteFrames("hero")
        {
            Animations =
            {
                new SpriteAnimation("stand", 1) { Frames = { new SpriteFrame(default, 0, 0, 8, 8) } },
                new SpriteAnimation("run", 8) { Frames = { new SpriteFrame(default, 0, 0, 8, 8), new SpriteFrame(default, 8, 0, 8, 8), new SpriteFrame(default, 16, 0, 8, 8) } },
            },
        }), 0));

        game.Begin(intro);
        Near(Game.Eighth, intro.Get<TimelinePlayer>().Value.Time, "it begins by itself", 0);
        Check(!title.Enabled, "the title is not there yet");
        float X() => hero.Get<Transform2D>().Value.X;
        float Loudness()
        {
            sounds.Device.Mix(2, SampleRate, mixed);
            return mixed.Max(MathF.Abs);
        }
        var frames = new List<int> { hero.Get<AnimatedSprite2D>().Value.Frame };
        game.Frames(1);
        frames.Add(hero.Get<AnimatedSprite2D>().Value.Frame);
        Check(X() is > -200 and < -125, $"the hero comes in slowly at first: {X()}");
        game.Frames(1);
        frames.Add(hero.Get<AnimatedSprite2D>().Value.Frame);
        game.Frames(1);
        Near(-50, X(), "is half way at half the time", 0.01f);
        // Right when a frame ends, it is at the end of that one.
        Check(frames.SequenceEqual([0, 1, 2]) && hero.Get<AnimatedSprite2D>().Value.Animation == 1, "and runs meanwhile: " + string.Join(" ", frames));
        Check(Loudness() == 0, "nothing is heard yet");
        game.Frames(5);
        Check(X() == 100 && hero.Get<AnimatedSprite2D>().Value.Animation == 0, $"it is there, and stands: {X()}");
        Check(Loudness() > 0.1f, "the drum is heard");
        Check(!title.Enabled, "the title still waits");
        game.Frames(1);
        Check(title.Enabled, "and appears");
        var (heard, called) = (intro.GetScript<Door>()!.Heard, intro.GetScript<Usher>()!.Called);
        Check(heard.Count == 0 && called.Count == 0, "nobody was told of anything before its time");
        game.Frames(3);
        Check(heard is ["welcome 3"], "the event reaches a script: " + string.Join(", ", heard));
        Check(called is ["greet 3"], "and what the scene connects to it: " + string.Join(", ", called));
        Loudness();
        Check(Loudness() == 0, "the drum is over");
        game.Frames(3);
        Check(heard is ["welcome 3", "finished"] && called is ["greet 3", "open"], "and both hear of its end: " + string.Join(", ", called));
        Check(X() == 100 && title.Enabled, "what it did stays");
    }

    /// <summary>A house whose door opens, with a lamp that is lit and a guard who waves over what he does by himself.</summary>
    private static string WriteHouse(Game game)
    {
        var moves = game.Write("guard.anim", """
            { "fluxion_animation": 1, "animations": [
              { "name": "breathe", "length": 1, "loop": "repeat", "tracks": [
                { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 1, 0] } ] },
                { "target": "", "property": "Transform3D.scale", "keys": [ { "time": 0, "value": [2, 2, 2] } ] } ] },
              { "name": "wave", "length": 1, "tracks": [
                { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 3, 0] } ] } ] } ] }
            """);
        var opens = game.Write("door.timeline", $$"""
            { "fluxion_timeline": 1, "length": 2, "at_end": "put_back",
              "roles": { "leaf": { "entity": "{{Leaf}}", "name": "Leaf" }, "bulb": { "entity": "{{Bulb}}", "name": "Bulb" }, "guard": { "entity": "{{Guard}}", "name": "Guard" } },
              "tracks": {
                "turn": { "kind": "property", "role": "leaf", "field": "Transform3D.rotation", "keys": [
                  { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } }, { "time": 1, "value": { "x": 0, "y": 0.70710677, "z": 0, "w": 0.70710677 } } ] },
                "strength": { "kind": "property", "role": "bulb", "field": "PointLight3D.intensity", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1600 } ] },
                "color": { "kind": "property", "role": "bulb", "field": "PointLight3D.color", "keys": [ { "time": 0, "value": "#000000" }, { "time": 1, "value": "#ff0000" } ] },
                "wave": { "kind": "clip", "role": "guard", "blocks": [ { "at": 0, "length": 1.5, "library": "{{moves}}", "clip": "wave", "fade": 0.5 } ] } } }
            """);
        return game.Write("house.scene", $$"""
            { "fluxion_scene": 3, "entities": [
              { "uuid": "{{House}}", "name": "House", "Transform3D": {}, "TimelinePlayer": { "timeline": "{{opens}}" } },
              { "uuid": "{{Leaf}}", "parent": "{{House}}", "name": "Leaf", "Transform3D": {} },
              { "uuid": "{{Bulb}}", "parent": "{{House}}", "name": "Bulb", "Transform3D": {}, "PointLight3D": { "intensity": 100 } },
              { "uuid": "{{Guard}}", "parent": "{{House}}", "name": "Guard", "Transform3D": {}, "AnimationPlayer": { "library": "{{moves}}", "autoplay": 0 } } ] }
            """);
    }

    private static void ADoorIn3D()
    {
        using var game = new Game();
        var house = WriteHouse(game);
        game.Write("street.scene", $$"""{ "fluxion_scene": 3, "entities": [ { "name": "Left", "instance": "{{house}}" }, { "name": "Right", "instance": "{{house}}" } ] }""");
        game.Application.State!.LoadScene("res://street.scene");
        game.Application.Resources.FinishAll();
        var (left, right) = (game.World.FindByName("Left"), game.World.FindByName("Right"));
        Entity In(Entity one, string name) => game.World.EntityOf(game.World.Tree.FindPath(one.Id, name));
        float TurnOf(Entity one) => 2 * MathF.Asin(In(one, "Leaf").Get<Transform3D>().Value.Rotation.Y) * 180 / MathF.PI;
        ref PointLight3D LightOf(Entity one) => ref In(one, "Bulb").Get<PointLight3D>().Value;
        ref Transform3D GuardOf(Entity one) => ref In(one, "Guard").Get<Transform3D>().Value;

        game.Frames(1);
        Check(GuardOf(left).Position.Y == 1 && GuardOf(left).Scale.Y == 2, $"the guard breathes by himself: {GuardOf(left).Position}");
        left.Get<TimelinePlayer>().Value.Play();
        game.Begin(left);
        game.Frames(1);
        right.Get<TimelinePlayer>().Value.Play();
        game.Begin(right);
        game.Frames(1);
        Check(left.Get<TimelinePlayer>().Value.Time == 0.5f && right.Get<TimelinePlayer>().Value.Time == 0.25f, "two of one file play each at its own time");
        Near(45, TurnOf(left), "the left door is half open", 0.01f);
        Near(22.5f, TurnOf(right), "and the right one a quarter", 0.01f);
        Near(800, LightOf(left).Intensity, "a lamp's strength goes up", 0.01f);
        Near(400, LightOf(right).Intensity, "each by its own door", 0.01f);
        Check(LightOf(left).Color.R > LightOf(right).Color.R && LightOf(right).Color.R > 0 && LightOf(left).Color.G == 0, $"and its colour with it: {LightOf(left).Color.R} {LightOf(right).Color.R}");
        Check(GuardOf(left).Position.Y == 3 && GuardOf(right).Position.Y == 2, $"the guard waves over what he does by himself, coming into it: {GuardOf(left).Position.Y} {GuardOf(right).Position.Y}");
        Check(GuardOf(left).Scale.Y == 2, "and what the clip does not move breathes on");
        game.Frames(13);
        Check(!left.Get<TimelinePlayer>().Value.Playing && right.Get<TimelinePlayer>().Value.Playing, "the left is over first");
        game.Frames(3);
        foreach (var one in (Entity[])[left, right])
            Check(TurnOf(one) == 0 && LightOf(one).Intensity == 100 && LightOf(one).Color.Equals(Color.White) && GuardOf(one).Position.Y == 1, $"then all is as it was: {TurnOf(one)} {LightOf(one).Intensity}");
    }

    private static void OverAnAnimator()
    {
        using var game = new Game();
        var moves = game.Write("states.anim", """
            { "fluxion_animation": 1, "animations": [
              { "name": "low", "length": 1, "loop": "repeat", "tracks": [ { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 8 } ] } ] },
              { "name": "high", "length": 1, "loop": "repeat", "tracks": [ { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 16 } ] } ] },
              { "name": "wave", "length": 1, "tracks": [ { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 32 } ] } ] } ] }
            """);
        var controller = game.Application.Resources.Load<AnimatorController>(game.Write("states.animator", $$"""
            { "fluxion_animator": 1, "libraries": [ "{{moves}}" ], "parameters": [ { "name": "up", "type": "float" } ],
              "layers": [ { "name": "Base", "machine": { "default": "Low", "states": [
                { "name": "Low", "motion": "low", "transitions": [ { "to": "High", "conditions": [ { "parameter": "up", "mode": "greater", "value": 0.5 } ], "duration": 0 } ] },
                { "name": "High", "motion": "high" } ] } } ] }
            """));
        game.Application.Resources.FinishAll();
        var figure = game.Spawn("Figure", new Transform2D());
        figure.Add(Animator.Of(controller));
        game.Frames(2);
        float Y() => figure.Get<Transform2D>().Value.Y;
        Check(Y() == 8, $"its animator moves it: {Y()}");
        var track = new ClipTrack { Id = "a", Blocks = { new ClipBlock { At = 0, Length = 1, Library = moves, Clip = "wave", FadeOut = 0.5f } } };
        figure.Add(TimelinePlayer.Of(game.Add(new Timeline { Length = 1.5f, Tracks = { track } }), autoplay: true));
        game.Begin(figure);
        Check(Y() == 32, $"a timeline's clip has the last word over it: {Y()}");
        figure.Get<Animator>().SetFloat(new AnimatorFloat(0), 1);
        game.Frames(5);
        Check(figure.Get<TimelinePlayer>().Value.Time == 0.75f && Y() == 24, $"going out, it is half way to where the animator, in another state by now, has it: {Y()}");
        game.Frames(3);
        Check(Y() == 16, $"which goes on alone: {Y()}");
    }

    /// <summary>A track of a game's own: shakes the role's height, less and less.</summary>
    private sealed class QuakeTrack : TimelineTrack
    {
        public float Strength;

        public override string Kind => "quake";

        protected internal override void Read(TimelineObject json) => Strength = json.Number("strength", 1);

        protected internal override void Write(TimelineWriter json) => json.Number("strength", Strength, 1);

        protected internal override TrackPlaying? Bind(TrackBinder binder) => LaidSlot.Of(binder, "Transform2D.y") is { } height ? new Quake(this, height) : null;
    }

    private sealed class Quake(QuakeTrack track, LaidSlot height) : TrackPlaying
    {
        public override void Lay(in TimelineMoment moment) => height.Lay(TrackValue.Of(height.Now.Number + track.Strength * (1 - moment.Time)));

        public override void Lift() => height.Lift();

        public override void Leave() => height.Leave();
    }

    private static void AKindOfTrackOfItsOwn()
    {
        TimelineTrackKinds.Add("quake", static () => new QuakeTrack());
        using var game = new Game();
        var file = game.Write("quake.timeline", """{ "fluxion_timeline": 1, "length": 1, "at_end": "put_back", "tracks": { "a": { "kind": "quake", "strength": 8 } } }""");
        var house = game.Spawn("House", Transform2D.At(0, 100));
        house.Add(TimelinePlayer.Of(game.Application.Resources.Load<Timeline>(file), autoplay: true));
        game.Begin(house);
        Check(house.Get<Transform2D>().Value.Y == 107, $"a game's own kind of track lays what it likes over a field: {house.Get<Transform2D>().Value.Y}");
        house.Get<Transform2D>().Value.Y = 50;
        game.Frames(1);
        Check(house.Get<Transform2D>().Value.Y == 56, $"over what others write there: {house.Get<Transform2D>().Value.Y}");
        game.Frames(7);
        Check(house.Get<Transform2D>().Value.Y == 50, "and it goes back");
        var bare = game.Spawn("Bare", new Lamp());
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(new Timeline { Length = 1, Tracks = { new QuakeTrack { Id = "a" } } }, bare.Id, 0.5f);
        Check(pose.Problems.TryGetValue("a", out var why) && why.Contains("Transform2D.y"), $"and says what it cannot move as every other does: {why}");
    }
}
