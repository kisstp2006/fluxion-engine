// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;
using SpriteFinished = Fluxion.Renderer2D.AnimatedSprite2D.Finished;

namespace Fluxion.Animation.Tests;

/// <summary>Animated sprites through a whole application, a quarter of a second a frame, and a 2D character whose
/// player switches its sprite's animation as it moves it.</summary>
internal static class SpriteTests
{
    private const short Walk = 0, Once = 1, Swing = 2, NoFrames = 3;
    private const int WalkFrames = 4, OnceFrames = 3;

    public static void Run()
    {
        ForwardsAndRound();
        OnceStopsOnItsLast();
        BackwardsFromTheLast();
        BackAndForth();
        PausePlayAndStop();
        PlaysByTheThing();
        NoFramesDoNotPlay();
        TheSpriteShowsItsFrame();
        AutoplayWaitsForTime();
        ACharacterPlaysItsFrames();
        AnAnimationSaysWhatItShowsAfterATime();
        StillAnimationsShowTheirFirst();
    }

    /// <summary>What a sprite said, a letter each: f finished, l looped, n another frame. A frame's messages come a kind
    /// at a time, finished, then looped, then frames.</summary>
    private sealed class Heard
    {
        private readonly StringBuilder _letters = new();

        public string Said()
        {
            var said = _letters.ToString();
            _letters.Clear();
            return said;
        }

        public void Listen(GameWorld world, Entity entity)
        {
            world.Messages.Connect(entity.Id, (Entity _, in SpriteFinished _) => _letters.Append('f'));
            world.Messages.Connect(entity.Id, (Entity _, in AnimatedSprite2D.Looped _) => _letters.Append('l'));
            world.Messages.Connect(entity.Id, (Entity _, in AnimatedSprite2D.FrameChanged _) => _letters.Append('n'));
        }
    }

    private sealed record Strip(GameApplication Application, GameWorld World, SpriteFramesId Frames, Entity Sprite, Heard Heard)
    {
        public ref AnimatedSprite2D Of => ref Sprite.Get<AnimatedSprite2D>().Value;
        public ref Sprite2D Drawn => ref Sprite.Get<Sprite2D>().Value;
    }

    /// <summary>A strip of four cells, each four texels square, in four animations at four frames a second.</summary>
    private static SpriteFramesId Rigged(GameApplication application)
    {
        var graphics = application.Plugins.Service<Graphics2D>();
        var sheet = graphics.Textures.FromPixels(16, 4, Enumerable.Repeat((byte)255, 16 * 4 * 4).ToArray());
        return graphics.SpriteFrames.AddGrid("strip.frames", sheet, 4, 1,
            new GridAnimation("walk", [0, 1, 2, 3], 4),
            new GridAnimation("once", [0, 1, 2], 4, AnimationLoop.None),
            new GridAnimation("swing", [0, 1, 2], 4, AnimationLoop.PingPong),
            new GridAnimation("none", [], 4));
    }

    private static Strip Spawned(Func<SpriteFramesId, AnimatedSprite2D> made)
    {
        var (application, world) = Apps.QuarterSecondApp();
        var frames = Rigged(application);
        var sprite = world.Spawn(Fluxion.Renderer2D.Transform2D.At(0, 0), new Sprite2D(), made(frames));
        var heard = new Heard();
        heard.Listen(world, sprite);
        return new Strip(application, world, frames, sprite, heard);
    }

    private static void ForwardsAndRound()
    {
        var it = Spawned(frames => AnimatedSprite2D.Autoplaying(frames, Walk));
        it.World.Step();
        Check(it.Of.Playing && it.Of.Frame == 0 && it.Of.FrameProgress == 1, "started by itself, a frame's progress on");
        Apps.Steps(it.World, 3);
        Check(it.Of.Frame == 3 && it.Heard.Said() == "nnn", "a frame a quarter of a second");
        it.World.Step();
        Check(it.Of.Frame == 0 && it.Heard.Said() == "ln", "round again");
        Check(it.Of.PlayingSpeed == 1, "at its own speed");
    }

    private static void OnceStopsOnItsLast()
    {
        var it = Spawned(frames => new AnimatedSprite2D { SpriteFrames = frames });
        it.World.Step();
        Check(it.Of.Animation == Walk && !it.Of.Playing, "with no autoplay, the first, not playing");
        it.Of.Play(Once, 1, false, OnceFrames);
        Apps.Steps(it.World, 3);
        Check(it.Of.Frame == 2 && it.Heard.Said() == "nn", "on its last frame");
        it.World.Step();
        Check(!it.Of.Playing && it.Of.Frame == 2 && it.Of.PlayingSpeed == 0, "stopped there, paused");
        Check(it.Heard.Said() == "f", "said it finished");
        Apps.Steps(it.World, 2);
        Check(it.Heard.Said() == "", "and nothing more");
        it.Of.Play(AnimatedSprite2D.NoAnimation, 1, false, OnceFrames);
        Check(it.Of.Frame == 0, "played again from its end: from its start");
        Apps.Steps(it.World, 2);
        Check(it.Of.Frame == 1, "and on");
    }

    private static void BackwardsFromTheLast()
    {
        var it = Spawned(frames => new AnimatedSprite2D { SpriteFrames = frames });
        it.World.Step();
        it.Of.Play(Once, -1, true, OnceFrames);
        Check(it.Of.Frame == 2 && it.Of.FrameProgress == 1, "from the end of the last frame");
        it.World.Step();
        Check(it.Of.Frame == 2 && it.Of.FrameProgress == 0 && it.Of.PlayingSpeed == -1, "back through it");
        Apps.Steps(it.World, 2);
        Check(it.Of.Frame == 0, "at the first");
        it.World.Step();
        Check(!it.Of.Playing && it.Of.Frame == 0 && it.Heard.Said() == "nnf", "a one-shot backwards finishes on the first");
        it.Of.Speed = -1;
        it.Of.Play(Walk, 1, false, WalkFrames);
        it.World.Step();
        Check(it.Of.Frame == 3 && it.Heard.Said() == "ln", "a negative scale plays backwards, round to the last");
        it.World.Step();
        Check(it.Of.Frame == 2, "and on back");
    }

    private static void BackAndForth()
    {
        var it = Spawned(frames => AnimatedSprite2D.Autoplaying(frames, Swing));
        Span<int> shown = stackalloc int[9];
        for (var at = 0; at < shown.Length; at++)
        {
            it.World.Step();
            shown[at] = it.Of.Frame;
        }
        Check(shown is [0, 1, 2, 1, 0, 1, 2, 1, 0], "turned round at either end, each end shown once");
        Check(it.Heard.Said() == "nnlnnlnnlnn", "a loop at each turn");
        Check(it.Of.PlayingSpeed < 0, "going back until the next pass");
    }

    private static void PausePlayAndStop()
    {
        var it = Spawned(frames => AnimatedSprite2D.Autoplaying(frames, Walk));
        Apps.Steps(it.World, 3);
        it.Of.Pause();
        Apps.Steps(it.World, 2);
        Check(it.Of.Frame == 2, "held where it was");
        it.Of.Play(AnimatedSprite2D.NoAnimation, 2, false, WalkFrames);
        Check(it.Of.Frame == 2 && it.Of.PlayingSpeed == 2, "on from there, twice as fast");
        it.Heard.Said();
        it.World.Step();
        Check(it.Of.Frame == 0 && it.Of.FrameProgress == 1, "two frames' progress in a pass: the last frame's and, round again, the first's");
        Check(it.Heard.Said() == "lnn", "a loop and two frames, each kind of message in its turn");
        it.Of.Stop();
        Check(!it.Of.Playing && it.Of.Frame == 0 && it.Of.FrameProgress == 0 && it.Of.CustomSpeed == 1, "stopped back at the start");
    }

    /// <summary>What graphs call, on the thing itself.</summary>
    private static void PlaysByTheThing()
    {
        var it = Spawned(frames => new AnimatedSprite2D { SpriteFrames = frames });
        it.Sprite.PlaySprite("swing", 2);
        it.World.Step();
        Check(it.Of.Animation == Swing && it.Of.PlayingSpeed == 2 && it.Sprite.SpriteAnimation() == "swing", "a thing plays its sprite's animation by its name");
        it.Sprite.StopSprite();
        Check(!it.Of.Playing, "and stops it");
    }

    private static void NoFramesDoNotPlay()
    {
        var it = Spawned(frames => AnimatedSprite2D.Autoplaying(frames, Walk));
        it.World.Step();
        it.Of.Play(NoFrames, 1, false, 0);
        it.World.Step();
        Check(!it.Of.Playing, "an animation with no frames does not play");
        Check(it.Drawn.Width == 0, "and shows nothing");
    }

    private static void TheSpriteShowsItsFrame()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var animated = new AnimatedSprite2D { SpriteFrames = Rigged(application), Frame = 1, Offset = new Vector2(1, -2), FlipX = true };
        var entity = world.Spawn(Fluxion.Renderer2D.Transform2D.At(0, 0), new Sprite2D { Tint = new Color(1, 0, 0, 1), SortLayer = 3 }, animated);
        world.Step();
        var drawn = entity.Get<Sprite2D>().Value;
        Check(drawn.Region.U0 == 0.25f && drawn.Region.U1 == 0.5f, "its frame's part of the sheet");
        Check(drawn.FlipX && !drawn.FlipY && drawn.ShownRegion.U0 == 0.5f, "flipped");
        Check(drawn.Width == 4 && drawn.Height == 4, "its frame's size");
        Check(drawn.PivotX == 0.25f && drawn.PivotY == 1, "its pivot moved by its offset");
        Check(drawn.SortLayer == 3 && drawn.Tint.G == 0, "what is the sprite's own stays its own");
        ref var sprite = ref entity.Get<AnimatedSprite2D>().Value;
        sprite.Centered = false;
        sprite.Offset = Vector2.Zero;
        sprite.FlipX = false;
        sprite.FlipY = true;
        world.Step();
        drawn = entity.Get<Sprite2D>().Value;
        Check(drawn.PivotX == 0 && !drawn.FlipX && drawn.FlipY, "from its corner, flipped the other way");
        Check(drawn.ShownRegion.V0 == 1 && drawn.ShownRegion.V1 == 0, "shown upside down");
        entity.Get<AnimatedSprite2D>().Value.SpriteFrames = SpriteFramesId.None;
        world.Step();
        drawn = entity.Get<Sprite2D>().Value;
        Check(drawn.Width == 0 && drawn.Region.U1 == 0, "with nothing to show, nothing, not a white texel");
    }

    private static void AutoplayWaitsForTime()
    {
        var it = Spawned(frames => AnimatedSprite2D.Autoplaying(frames, Walk));
        it.World.Time.Scale = 0;
        Apps.Steps(it.World, 3);
        Check(!it.Of.Playing, "an editor's frames have no time: no autoplay");
        it.Of.Frame = 2;
        it.World.Step();
        Check(it.Drawn.Region.U0 == 0.5f, "the frame shown all the same");
        it.World.Time.Scale = 1;
        it.World.Step();
        Check(it.Of.Playing, "started once time goes by");
    }

    /// <summary>What an animation says it shows after a time is what a sprite shows that has played it for as long, frame by frame: every loop, forwards and backwards, frames of
    /// one length and of many.</summary>
    private static void AnAnimationSaysWhatItShowsAfterATime()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var library = application.Plugins.Service<Graphics2D>().SpriteFrames;
        // Lengths a float holds exactly end where the frames of the game do; the others are near.
        float[][] exact = [[1], [1, 1], [1, 1, 1, 1], [0.5f, 2, 1, 0.25f, 4]], near = [[0.3f, 1.7f, 0.9f], [1.1f]];
        foreach (var loop in Enum.GetValues<AnimationLoop>())
            foreach (var speed in (ReadOnlySpan<float>)[1, 2, 4, 0.5f, -1, -2, 1.3f, -0.7f])
                foreach (var (lengths, isExact) in exact.Select(static lengths => (lengths, true)).Concat(near.Select(static lengths => (lengths, false))))
                    Follows(loop, speed, lengths, isExact && speed is not (1.3f or -0.7f));

        void Follows(AnimationLoop loop, float speed, float[] lengths, bool isExact)
        {
            var animation = new SpriteAnimation("it", speed, loop);
            foreach (var length in lengths) animation.Frames.Add(new SpriteFrame(default, 0, 0, 1, 1, length));
            var frames = new SpriteFrames("it.frames") { Animations = { animation } };
            var entity = world.Spawn(new Sprite2D(), AnimatedSprite2D.Autoplaying(library.Add(frames), 0));
            Near(lengths.Sum() / MathF.Abs(speed), animation.Seconds, "as long as its frames");
            Check(animation.At(0) == (0, 0) && animation.At(-1) == (0, 0), "from its start");
            for (var step = 1; step <= 60; step++)
            {
                world.Step();
                ref readonly var sprite = ref entity.Get<AnimatedSprite2D>().Value;
                var (frame, progress) = animation.At(step * Apps.QuarterSecond);
                var what = $"{loop} at {speed} of [{string.Join(", ", lengths)}], {step * Apps.QuarterSecond} s in: {frame} and {progress}, a sprite {sprite.Frame} and {sprite.FrameProgress}";
                if (lengths.Length == 1 && loop == AnimationLoop.PingPong) Check(frame == 0 && sprite.Frame == 0, what);
                else if (isExact) Check(frame == sprite.Frame && progress == sprite.FrameProgress, what);
                // The end of a frame and the start of the one beside it are the same place.
                else Check(MathF.Abs(frame + progress - sprite.Frame - sprite.FrameProgress) < 1e-3f || IsTurn(progress) && IsTurn(sprite.FrameProgress), what);
            }
            entity.Despawn();
        }

        static bool IsTurn(float progress) => progress is < 1e-3f or > 1 - 1e-3f;
    }

    private static void StillAnimationsShowTheirFirst()
    {
        var none = new SpriteAnimation("none", 4);
        Check(none.At(3) == (0, 0) && none.Seconds == 0, "one with no frames has none to show");
        var still = new SpriteAnimation("still", 0) { Frames = { default, default } };
        Check(still.At(3) == (0, 0) && still.Seconds == 0, "one with no speed stands on its first");
        still.Speed = float.NaN;
        Check(still.At(3) == (0, 0) && still.Seconds == 0, "nor one whose speed is no number");
        still.Speed = 4;
        Check(still.At(float.PositiveInfinity) == (0, 0) && still.At(float.NaN) == (0, 0), "a time that is none is its start");
        Check(still.At(100000.125f).Frame == 0 && still.At(100000.375f).Frame == 1, "and after a day it is still where it should be");
    }

    private const string JumpText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "jump", "length": 1, "tracks": [
            { "target": "", "property": "AnimatedSprite2D.animation", "update": "discrete", "keys": [ { "time": 0, "value": 2 }, { "time": 0.75, "value": 0 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": -10, "ease": "quad_out" }, { "time": 1, "value": 0 } ] } ] } ] }
        """;

    /// <summary>A walking sprite whose player jumps it: the sprite's animation switched by a track as it is moved.</summary>
    private static void ACharacterPlaysItsFrames()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var library = application.Resources.Add("hero.anim", AnimationFile.Read(JumpText, "hero.anim"));
        var hero = world.Spawn(Fluxion.Renderer2D.Transform2D.At(0, 0), new Sprite2D(), AnimatedSprite2D.Autoplaying(Rigged(application), Walk));
        hero.Add(AnimationPlayer.Of(library));
        Apps.Steps(world, 2);
        Check(hero.Get<AnimatedSprite2D>().Value.Frame == 1, "walking");
        hero.Get<AnimationPlayer>().Play("jump");
        world.Step();
        Check(hero.Get<AnimatedSprite2D>().Value.Animation == Swing, "the jump switched its frames");
        Near(-7.5f, hero.Get<Fluxion.Renderer2D.Transform2D>().Value.Y, "up a quarter of a second in, along quad_out");
        Check(hero.Get<Sprite2D>().Value.Width == 4, "and shows a frame of them");
        Apps.Steps(world, 3);
        Check(hero.Get<AnimatedSprite2D>().Value.Animation == Walk && hero.Get<Fluxion.Renderer2D.Transform2D>().Value.Y == 0, "landed, walking again");
        Check(hero.Get<AnimatedSprite2D>().Value.Playing, "its frames still playing");
    }
}
