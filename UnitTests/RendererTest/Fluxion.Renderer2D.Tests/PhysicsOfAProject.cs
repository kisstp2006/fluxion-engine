// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.World;
using Fluxion.Physics;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

/// <summary>How a 2D world's physics steps, as its project says, as a running game changes it and as a collider's surface is.</summary>
static class PhysicsOfAProject
{
    private const float FixedStep = 1f / 60;
    private const int StepsInASecond = 60;

    public static void Run(string folder, Action<bool, string> check)
    {
        InWorldOf(folder, "says-nothing", """{ "gravity": [0, 0] }""", (world, physics) =>
        {
            var bullet = Bullet(world);
            Second(world);
            check(physics.Settings.Equals(Settings.Default with { FilterRule = FilterRule.Either, FrictionMix = Mix.Minimum, RestitutionMix = Mix.SumClamped }),
                  "a project that says nothing has the physics' own defaults, and the engine's rules for two that meet");
            check(MathF.Abs(XOf(bullet) - 400) < 1, $"in a project that says no units, no body goes faster than the 400 it always went: {XOf(bullet)}");
        });
        InWorldOf(folder, "in-pixels", """{ "gravity": [0, 0], "default_linear_damp": 0, "units_per_metre": 100 }""", (world, physics) =>
        {
            var bullet = Bullet(world);
            Second(world);
            check(MathF.Abs(XOf(bullet) - 1000) < 1, $"where a hundred units are a metre, a thousand a second is what it goes: {XOf(bullet)}");
            var gravity = physics.Gravity = new Vector2(0, 5);
            physics.Settings = physics.Settings with { MaxSpeed = 2, Substeps = 2 };
            Second(world);
            check(MathF.Abs(XOf(bullet) - 1200) < 1 && physics.Gravity == gravity, $"a running game changes how fast things go at the most, and the gravity stays: {XOf(bullet)}");
        });
        // A shot whose mask names the ghost, which itself meets nothing.
        InWorldOf(folder, "either-agrees", """{ "gravity": [0, 0] }""", (world, physics) => check(XOf(ShotAtAGhost(world)) < 100, "a shot that would meet a ghost is stopped by it"));
        InWorldOf(folder, "both-agree", """{ "gravity": [0, 0], "filter_rule": "both" }""",
            (world, physics) => check(XOf(ShotAtAGhost(world)) > 190, "and where both must agree, it goes through the ghost"));
        // The rougher of a crate and the floor, on a slope that the smoother would let it slide down.
        InWorldOf(folder, "smoother-counts", """{ "gravity": [50, 98] }""", (world, physics) => check(XOf(CrateOnIce(world)) > 5, "a rough crate slides on ice"));
        InWorldOf(folder, "rougher-counts", """{ "gravity": [50, 98], "friction_mix": "maximum" }""",
            (world, physics) => check(XOf(CrateOnIce(world)) < 1, "and stands on it where the rougher counts"));
        InWorldOf(folder, "surfaces", """{ "units_per_metre": 100 }""", (world, physics) =>
        {
            var belt = Ground(world, new Collider2D { SurfaceSpeed = 60 });
            var box = world.Spawn(Transform2D.At(0, -8), new RigidBody2D { LinearDamp = 0 }, new Collider2D { Extents = new Vector2(8) });
            Second(world);
            Second(world);
            check(XOf(box) > 60 && XOf(belt) == 0, $"a conveyor belt carries what lies on it: {XOf(box)}");
            belt.Get<Collider2D>().Value.SurfaceSpeed = 0;
            Second(world);
            var stood = XOf(box);
            Second(world);
            check(MathF.Abs(XOf(box) - stood) < 0.5f, "until it is switched off");
        });
        InWorldOf(folder, "rolling", """{ "gravity": [0, 981], "units_per_metre": 100 }""", (world, physics) =>
        {
            Ground(world, new Collider2D());
            Entity Ball(float resistance, float y) => world.Spawn(Transform2D.At(0, y), new RigidBody2D { LinearVelocity = new(100, 0), AngularVelocity = 10, LinearDamp = 0, AngularDamp = 0 },
                new Collider2D { Shape = ColliderShape2D.Circle, Radius = 10, RollingResistance = resistance, CollisionLayer = 2 });
            var (smooth, sticky) = (Ball(0, -10), Ball(0.5f, -10));
            Second(world);
            Second(world);
            check(XOf(smooth) > 1.5f * XOf(sticky), $"a ball that resists rolling stops, and another rolls on: {XOf(smooth)} and {XOf(sticky)}");
        });
    }

    private static Entity Bullet(GameWorld world) =>
        world.Spawn(Transform2D.At(0, 0), new RigidBody2D { LinearVelocity = new(1000, 0), LinearDamp = 0 }, new Collider2D { Shape = ColliderShape2D.Circle, Radius = 4 });

    private static Entity ShotAtAGhost(GameWorld world)
    {
        world.Spawn(Transform2D.At(100, 0), new Collider2D { Extents = new Vector2(10), CollisionLayer = 2, CollisionMask = 0 });
        var shot = world.Spawn(Transform2D.At(0, 0), new RigidBody2D { LinearVelocity = new(200, 0), LinearDamp = 0 },
            new Collider2D { Shape = ColliderShape2D.Circle, Radius = 4, CollisionMask = 2 });
        Second(world);
        return shot;
    }

    private static Entity CrateOnIce(GameWorld world)
    {
        Ground(world, new Collider2D { Friction = 0 });
        var crate = world.Spawn(Transform2D.At(0, -8), new RigidBody2D(), new Collider2D { Extents = new Vector2(8), Friction = 1 });
        Second(world);
        return crate;
    }

    private static Entity Ground(GameWorld world, Collider2D surface)
    {
        (surface.Extents, surface.CollisionMask) = (new Vector2(1000, 20), uint.MaxValue);
        return world.Spawn(Transform2D.At(0, 20), surface);
    }

    private static float XOf(Entity entity) => entity.Get<Transform2D>().Value.X;

    private static void Second(GameWorld world)
    {
        for (var step = 0; step < StepsInASecond; step++) world.Step();
    }

    private static void InWorldOf(string folder, string name, string physics, Action<GameWorld, PhysicsWorld2D> test)
    {
        var project = Path.Combine(folder, name);
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "project.fluxion"), $$"""{ "fluxion_project": 2, "physics_2d": {{physics}} }""");
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D"], FixedFrameSeconds = FixedStep,
        });
        application.SetState(new Empty());
        var world = application.State!.World;
        test(world, world.ModuleOrAdd<PhysicsWorld2D>());
    }

    private sealed class Empty : GameState;
}
