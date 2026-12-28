// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Animation.Tweens;
using Fluxion.Core.Application;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.Animation.Tests;

/// <summary>What moves by itself in a paused world: what hangs under something that says so, as a pause menu, and nothing else.</summary>
internal static class PauseTests
{
    private const string LibraryText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "slide", "length": 100, "tracks": [ { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 100, "value": 100 } ] } ] } ] }
        """;

    private const string ControllerText = """
        { "fluxion_animator": 1, "name": "Slides", "libraries": [ "slides.anim" ], "layers": [ { "name": "Base", "machine": { "default": "Slide", "states": [ { "name": "Slide", "motion": "slide" } ] } } ] }
        """;

    private const float Speed = 1, Seconds = 100;
    /// <summary>Less than two fixed steps: how many a frame takes hangs on rounding.</summary>
    private const float Close = 0.03f;

    public static void Run()
    {
        TurnsByItsMode("a timer of the frame", (_, _) => new Counter(entity => entity.Add(new Timer { WaitTime = Seconds, Autostart = true }), TimeOf));
        TurnsByItsMode("a timer of the fixed steps", (_, _) => new Counter(entity => entity.Add(new Timer { WaitTime = Seconds, Autostart = true, Clock = TimerClock.Fixed }), TimeOf));
        TurnsByItsMode("a tween", (_, world) => new Counter(
            entity => world.Tween(entity.Id).Property(entity.Id, "Transform2D.x", TrackValue.Of(Seconds * Speed), Seconds), entity => entity.Get<Transform2D>().Value.X));
        TurnsByItsMode("an animated sprite", (application, _) =>
        {
            var graphics = application.Plugins.Service<Graphics2D>();
            var sheet = graphics.Textures.FromPixels(16, 4, new byte[16 * 4 * 4]);
            var frames = graphics.SpriteFrames.AddGrid("four.frames", sheet, 4, 1, new GridAnimation("walk", [0, 1, 2, 3], Speed));
            return new Counter(entity =>
            {
                entity.Add(new Sprite2D());
                entity.Add(AnimatedSprite2D.Autoplaying(frames, 0));
            }, entity => entity.Get<AnimatedSprite2D>().Value is var sprite ? sprite.Frame + sprite.FrameProgress : 0);
        });
        TurnsByItsMode("an animation player", (application, _) =>
        {
            var library = application.Resources.Add("slides.anim", AnimationFile.Read(LibraryText, "slides.anim"));
            return new Counter(entity => { entity.Add(AnimationPlayer.Of(library)); entity.Get<AnimationPlayer>().Play("slide"); }, entity => entity.Get<Transform2D>().Value.X);
        });
        TurnsByItsMode("an animator", (application, _) =>
        {
            application.Resources.Add("slides.anim", AnimationFile.Read(LibraryText, "slides.anim"));
            var controller = application.Resources.Add("slides.animator", AnimatorFile.Read(ControllerText, "slides.animator"));
            return new Counter(entity => entity.Add(Animator.Of(controller)), entity => entity.Get<Transform2D>().Value.X);
        });
        ThePictureFollows();
    }

    /// <summary>A thing that counts the seconds it runs: how it is put on an entity, and how far it is.</summary>
    private sealed record Counter(Action<Entity> Put, Func<Entity, float> Counted);

    private static float TimeOf(Entity entity) => entity.Get<Timer>().Value is { Counted: true } timer ? Seconds - timer.TimeLeft : 0;

    private static void TurnsByItsMode(string what, Func<GameApplication, GameWorld, Counter> make)
    {
        const int Running = 4, Paused = 8;
        const float Second = Apps.QuarterSecond;
        var (application, world) = Apps.QuarterSecondApp();
        // Every fixed step a quarter of a second has room for, and one more for what rounding leaves over.
        world.Time.MaxFixedSteps = (int)(Second / world.Time.FixedDelta) + 1;
        var counter = make(application, world);
        Entity Under(ProcessingMode? mode)
        {
            var (above, entity) = (world.Spawn(Transform2D.At(0, 0)), world.Spawn(Transform2D.At(0, 0)));
            if (mode is { } said) above.Add(new Processing { Mode = said });
            entity.SetParent(above);
            counter.Put(entity);
            return entity;
        }
        Entity OnItsOwn()
        {
            var entity = world.Spawn(Transform2D.At(0, 0));
            counter.Put(entity);
            return entity;
        }
        float[] CountedOf(Entity[] all) => [.. all.Select(counter.Counted)];

        // Alone in its world first: no entity says a mode.
        var plain = Under(null);
        Apps.Steps(world, Running);
        Near(Running * Second, counter.Counted(plain), $"{what} runs", Close);
        world.Paused = true;
        Apps.Steps(world, Paused);
        Near(Running * Second, counter.Counted(plain), $"{what} stands still while its world is paused", Close);

        Entity[] all = [plain, Under(ProcessingMode.Always), Under(ProcessingMode.WhenPaused), Under(ProcessingMode.Disabled), Under(ProcessingMode.Pausable), Under(ProcessingMode.Inherit), OnItsOwn()];
        Apps.Steps(world, Paused);
        float[] paused = [Running * Second, Paused * Second, Paused * Second, 0, 0, 0, 0];
        Same(paused, CountedOf(all), $"{what} in a paused world runs where something above it says so");
        world.Paused = false;
        Apps.Steps(world, Running);
        float[] after = [2 * Running * Second, (Paused + Running) * Second, Paused * Second, 0, Running * Second, Running * Second, Running * Second];
        Same(after, CountedOf(all), $"{what} goes on where its mode says so once it is paused no more");
    }

    private static void Same(float[] wanted, float[] got, string what) =>
        Check(wanted.Zip(got).All(pair => MathF.Abs(pair.First - pair.Second) < Close), $"{what}: want {string.Join(' ', wanted)}, got {string.Join(' ', got)}");

    /// <summary>What runs is shown: a sprite's frame in a pause menu.</summary>
    private static void ThePictureFollows()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var graphics = application.Plugins.Service<Graphics2D>();
        var sheet = graphics.Textures.FromPixels(16, 4, new byte[16 * 4 * 4]);
        var frames = graphics.SpriteFrames.AddGrid("shown.frames", sheet, 4, 1, new GridAnimation("walk", [0, 1, 2, 3], 4));
        var sprite = world.Spawn(Transform2D.At(0, 0), new Sprite2D(), AnimatedSprite2D.Autoplaying(frames, 0), new Processing { Mode = ProcessingMode.WhenPaused });
        world.Paused = true;
        Apps.Steps(world, 3);
        Near(0.5f, sprite.Get<Sprite2D>().Value.Region.U0, "the third of four frames is shown in the pause menu");
    }
}
