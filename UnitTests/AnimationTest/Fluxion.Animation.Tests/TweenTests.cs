// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Tweens;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Tweens through a whole application, a quarter of a second a frame.</summary>
internal static class TweenTests
{
    public static void Run()
    {
        StepsOneAfterAnother();
        StepsTogetherAlongACurve();
        LoopsAndWaitsWhilePaused();
    }

    private static void StepsOneAfterAnother()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var box = world.Spawn(Transform2D.At(0, 0));
        var finished = 0;
        var moving = world.Tween()
            .Property(box.Id, "Transform2D.x", TrackValue.Of(100f), 1)
            .Interval(0.5f)
            .Property(box.Id, "Transform2D.y", TrackValue.Of(-40f), 0.5f);
        world.Messages.Connect(moving.Entity.Id, (Entity _, in Tween.Finished _) => finished++);
        world.Step();
        Near(25, box.Get<Transform2D>().Value.X, "a quarter along the first step");
        Apps.Steps(world, 3);
        Check(box.Get<Transform2D>().Value.X == 100 && box.Get<Transform2D>().Value.Y == 0, "the first done, the last not begun");
        Apps.Steps(world, 3);
        Near(-20, box.Get<Transform2D>().Value.Y, "waited, then half the last");
        world.Step();
        Check(box.Get<Transform2D>().Value.Y == -40, "the last done");
        Check(finished == 1, "said it finished");
        world.Step();
        Check(!world.Entities.IsAlive(moving.Entity.Id), "gone the frame after");
    }

    private static void StepsTogetherAlongACurve()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var panel = world.Spawn(Transform2D.At(-200, 10), new Appearance());
        world.Tween(panel.Id)
            .Parallel()
            .Ease(Ease.QuadOut)
            .Property(panel.Id, "Appearance.modulate.a", TrackValue.Of(0f), 0.5f)
            .Property(panel.Id, "Transform2D.x,y", TrackValue.Of(Vector2.Zero), 1);
        var refused = false;
        try
        {
            world.ModuleOrAdd<TweenWorld>().SetEase(panel.Id, Ease.QuadIn);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Check(refused, "an entity that is no tween is refused");
        world.Step();
        Near(0.25f, panel.Get<Appearance>().Value.Modulate.A, "half of quad_out is three quarters of the way");
        Near(-200 + 200 * 0.4375f, panel.Get<Transform2D>().Value.X, "a quarter of quad_out is seven sixteenths", 0.01f);
        Apps.Steps(world, 3);
        Check(panel.Get<Appearance>().Value.Modulate.A == 0 && panel.Get<Transform2D>().Value.X == 0, "both done");
        var again = world.Tween(panel.Id).Property(panel.Id, "Transform2D.x", TrackValue.Of(50f), 1);
        panel.Despawn();
        Apps.Steps(world, 2);
        Check(!world.Entities.IsAlive(again.Entity.Id), "one that hangs from its entity goes with it");
    }

    private static void LoopsAndWaitsWhilePaused()
    {
        var (_, world) = Apps.QuarterSecondApp();
        var box = world.Spawn(Transform2D.At(0, 0));
        var beat = world.Tween();
        beat.Value.Loops = 0;
        beat.Property(box.Id, "Transform2D.rotation", TrackValue.Of(1f), 0.5f);
        var refused = 0;
        foreach (var path in (string[])["Transform2D.spin", "Wobble.x"])
        {
            try
            {
                beat.Property(box.Id, path, TrackValue.Of(1f), 1);
            }
            catch (ArgumentException)
            {
                refused++;
            }
        }
        Check(refused == 2, "a field or a component no one has is refused");
        world.Step();
        Near(0.5f, box.Get<Transform2D>().Value.Rotation, "half way");
        Apps.Steps(world, 3);
        Check(beat.Value.Passes == 2, "round again");
        world.Paused = true;
        var held = beat.Value.Elapsed;
        Apps.Steps(world, 3);
        Check(beat.Value.Elapsed == held, "held while the world is paused");
        Check(world.Entities.IsAlive(beat.Entity.Id), "and still there");
    }
}
