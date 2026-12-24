// SPDX-License-Identifier: MIT OR Apache-2.0
// What keeping the physics in step with the entities costs, in 3D and in 2D: a level of still colliders in groups, and
// loose bodies come to rest. Then a mixed world changed at random for some hundred steps, and a number made of where
// everything went: two builds that say the same number moved everything the same, to the last bit.
// dotnet build -c Release, then run the exe; "states" for the numbers alone.
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics2D;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer2D;

const float StepSeconds = 1f / 60;
const int Groups = 160, WallsAGroup = 32, Loose = 1000;
const int SettlingSteps = 400, TimedSteps = 400;
const int MixedSteps = 600, Seed = 5, MixedGroups = 12, MixedThings = 150;

var folder = Path.Combine(Path.GetTempPath(), "fluxion-physics-bench");
Directory.CreateDirectory(folder);
using var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 64, ProjectRoot = folder,
    UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Physics2D", "Physics3D"], FixedFrameSeconds = StepSeconds, ShowConsole = false,
});

GameWorld Fresh()
{
    application.SetState(new Empty());
    return application.State!.World;
}

static Collider2D Box(float halfWidth, float halfHeight) => new() { Extents = new Vector2(halfWidth, halfHeight) };

static Entity Hung(Entity thing, Entity parent)
{
    thing.SetParent(parent);
    return thing;
}

void Time(string what, GameWorld world, Action sync)
{
    for (var step = 0; step < SettlingSteps; step++) world.Step();
    var (syncs, steps) = (new double[TimedSteps], new double[TimedSteps]);
    for (var step = 0; step < TimedSteps; step++)
    {
        var from = Stopwatch.GetTimestamp();
        sync();
        syncs[step] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        from = Stopwatch.GetTimestamp();
        world.Step();
        steps[step] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
    }
    Array.Sort(syncs);
    Array.Sort(steps);
    Console.WriteLine($"{what}: in step with the entities fastest {syncs[0]:F3} ms, median {syncs[TimedSteps / 2]:F3}; a whole step fastest {steps[0]:F3} ms, median {steps[TimedSteps / 2]:F3}");
}

if (args is not ["states"])
{
    var world = Fresh();
    var level = world.Spawn(Transform3D.At(0, 0, 0));
    for (var group = 0; group < Groups; group++)
    {
        var parent = Hung(world.Spawn(Transform3D.At(group % 16 * 10, 0, group / 16 * 10)), level);
        for (var wall = 0; wall < WallsAGroup; wall++) Hung(world.Spawn(Transform3D.At(wall % 8, 0, wall / 8), Collider3D.Box(new Vector3(0.4f))), parent);
    }
    Time($"3D, {Groups * WallsAGroup} still colliders in groups", world, world.Module<PhysicsWorld3D>().Sync);

    world = Fresh();
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(100, 0.5f, 100)));
    for (var at = 0; at < Loose; at++) world.Spawn(Transform3D.At(at % 32 * 2, 0.5f, at / 32 * 2), new RigidBody3D(), Collider3D.Box(new Vector3(0.5f)));
    Time($"3D, {Loose} bodies at rest", world, world.Module<PhysicsWorld3D>().Sync);
    Console.WriteLine($"  awake of them: {world.Module<PhysicsWorld3D>().AwakeCount}");

    world = Fresh();
    var plane = world.Spawn(Transform2D.At(0, 0));
    for (var group = 0; group < Groups; group++)
    {
        var parent = Hung(world.Spawn(Transform2D.At(group % 16 * 1000, group / 16 * 1000)), plane);
        for (var wall = 0; wall < WallsAGroup; wall++) Hung(world.Spawn(Transform2D.At(wall % 8 * 100, wall / 8 * 100), Box(40, 40)), parent);
    }
    Time($"2D, {Groups * WallsAGroup} still colliders in groups", world, world.Module<PhysicsWorld2D>().Sync);

    world = Fresh();
    world.Spawn(Transform2D.At(0, 50), Box(200_000, 50));
    for (var at = 0; at < Loose; at++) world.Spawn(Transform2D.At(at * 100, -20), new RigidBody2D(), Box(20, 20));
    Time($"2D, {Loose} bodies at rest", world, world.Module<PhysicsWorld2D>().Sync);
}
Mixed3D();
Mixed2D();
return 0;

// Groups in groups, turned and scaled, with still colliders, bodies of several shapes, areas and characters in them; and
// every step a few of them moved, scaled, hung elsewhere, kicked, switched, changed or taken away.
void Mixed3D()
{
    var world = Fresh();
    var random = new Random(Seed);
    var states = new States();
    Vector3 Somewhere(float height) => new((random.NextSingle() - 0.5f) * 16, random.NextSingle() * height, (random.NextSingle() - 0.5f) * 16);
    Quaternion Turned() => Quaternion.CreateFromYawPitchRoll(random.NextSingle() * 6, random.NextSingle() * 0.3f, 0);
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(20, 0.5f, 20)));
    var groups = new List<Entity>();
    for (var at = 0; at < MixedGroups; at++)
    {
        var group = world.Spawn(Transform3D.At(Somewhere(0.5f)) with { Rotation = Turned(), Scale = new Vector3(0.7f + random.NextSingle() * 0.6f) });
        if (at > 2) group.SetParent(groups[random.Next(at)]);
        groups.Add(group);
    }
    Entity Thing()
    {
        var place = Transform3D.At(Somewhere(6)) with { Rotation = Turned(), Scale = new Vector3(0.6f + random.NextSingle(), 1, 0.6f + random.NextSingle()) };
        var shape = random.Next(3) switch { 0 => Collider3D.Box(new Vector3(0.3f)), 1 => Collider3D.Sphere(0.3f), _ => Collider3D.Capsule(0.2f, 0.9f) };
        var thing = random.Next(8) switch
        {
            0 or 1 or 2 => world.Spawn(place, shape),
            3 => world.Spawn(place, shape, new Area3D()),
            4 => world.Spawn(place, shape, new RigidBody3D { Kind = BodyKind3D.Kinematic, LinearVelocity = Somewhere(0) * 0.05f }),
            _ => world.Spawn(place, shape, new RigidBody3D()),
        };
        if (random.Next(4) != 0) thing.SetParent(groups[random.Next(MixedGroups)]);
        // A shape beside the thing's own, two links below it.
        if (random.Next(4) == 0) Hung(world.Spawn(Transform3D.At(0.4f, 0, 0), Collider3D.Box(new Vector3(0.2f))), Hung(world.Spawn(Transform3D.At(0, 0.3f, 0)), thing));
        return thing;
    }
    var things = new List<Entity>();
    for (var at = 0; at < MixedThings; at++) things.Add(Thing());
    for (var step = 1; step <= MixedSteps; step++)
    {
        // Every other hundred steps nothing is touched, and what is loose comes to rest.
        if (step / 100 % 2 == 0)
        {
            var at = random.Next(things.Count);
            var thing = things[at];
            var group = groups[random.Next(MixedGroups)];
            switch (random.Next(14))
            {
                case 0: group.Get<Transform3D>().Value.Position += Somewhere(0) * 0.02f; break;
                case 1: group.Get<Transform3D>().Value.Rotation = Turned(); break;
                case 2: group.Get<Transform3D>().Value.Scale *= 0.95f + random.NextSingle() * 0.1f; break;
                case 3: thing.Get<Transform3D>().Value.Position += new Vector3(0, 0.5f, 0); break;
                case 4: thing.Get<Transform3D>().Value.Rotation *= 1.5f; break;
                case 5: thing.Get<Transform3D>().Value.Scale *= 1.1f; break;
                case 6: thing.SetParent(random.Next(2) == 0 ? Entity.None : group); break;
                case 7 when thing.Has<RigidBody3D>(): thing.Get<RigidBody3D>().Value.LinearVelocity += Somewhere(3) * 0.3f; break;
                case 8: thing.Get<Collider3D>().Value.Radius *= 1.05f; break;
                case 9: thing.Enabled = !thing.Enabled; break;
                case 10: group.Enabled = !group.Enabled; break;
                case 11:
                    thing.Despawn();
                    things[at] = Thing();
                    break;
                case 12 when group.Has<RigidBody3D>(): group.Remove<RigidBody3D>(); break;
                case 12: group.Add(new RigidBody3D { Kind = BodyKind3D.Kinematic }); break;
                case 13 when thing.Has<Area3D>(): thing.Remove<Area3D>(); break;
                case 13: thing.Add(new Area3D()); break;
                default: break;
            }
        }
        world.Step();
        foreach (var chunk in world.Entities.Query<Transform3D>(true))
            foreach (ref var place in chunk.Column<Transform3D>(0)) states.Add([place.Position.X, place.Position.Y, place.Position.Z, place.Rotation.X, place.Rotation.Y, place.Rotation.Z, place.Rotation.W]);
        foreach (var chunk in world.Entities.Query<RigidBody3D>(true))
            foreach (ref var body in chunk.Column<RigidBody3D>(0)) states.Add([body.LinearVelocity.X, body.LinearVelocity.Y, body.LinearVelocity.Z, body.AngularVelocity.X, body.AngularVelocity.Y, body.AngularVelocity.Z]);
        states.Add([world.Module<PhysicsWorld3D>().StepContactsBegun.Length, world.Module<PhysicsWorld3D>().StepContactsEnded.Length, world.Module<PhysicsWorld3D>().BodyCount]);
        if (step % 100 == 0) Console.WriteLine($"3D states after {step} steps: {states.Sum:x16} ({world.Module<PhysicsWorld3D>().BodyCount} bodies, {world.Module<PhysicsWorld3D>().AwakeCount} awake)");
    }
}

void Mixed2D()
{
    var world = Fresh();
    var random = new Random(Seed);
    var states = new States();
    Transform2D Somewhere(float height) => Transform2D.At((random.NextSingle() - 0.5f) * 1600, -random.NextSingle() * height) with { Rotation = random.NextSingle(), ScaleX = 0.7f + random.NextSingle() * 0.6f, ScaleY = 1 };
    world.Spawn(Transform2D.At(0, 50), Box(2000, 50));
    var groups = new List<Entity>();
    for (var at = 0; at < MixedGroups; at++)
    {
        var group = world.Spawn(Somewhere(50));
        if (at > 2) group.SetParent(groups[random.Next(at)]);
        groups.Add(group);
    }
    Entity Thing()
    {
        var shape = random.Next(2) == 0 ? Box(20, 20) : new Collider2D { Shape = ColliderShape2D.Circle, Radius = 20 };
        var thing = random.Next(5) < 2 ? world.Spawn(Somewhere(600), shape) : world.Spawn(Somewhere(600), shape, new RigidBody2D());
        if (random.Next(4) != 0) thing.SetParent(groups[random.Next(MixedGroups)]);
        if (random.Next(4) == 0) Hung(world.Spawn(Transform2D.At(30, 0), Box(10, 10)), Hung(world.Spawn(Transform2D.At(0, 20)), thing));
        return thing;
    }
    var things = new List<Entity>();
    for (var at = 0; at < MixedThings; at++) things.Add(Thing());
    for (var step = 1; step <= MixedSteps; step++)
    {
        if (step / 100 % 2 == 0)
        {
            var at = random.Next(things.Count);
            var thing = things[at];
            var group = groups[random.Next(MixedGroups)];
            switch (random.Next(10))
            {
                case 0: group.Get<Transform2D>().Value.X += random.NextSingle() * 10; break;
                case 1: group.Get<Transform2D>().Value.Rotation = random.NextSingle(); break;
                case 2: group.Get<Transform2D>().Value.ScaleX *= 0.95f + random.NextSingle() * 0.1f; break;
                case 3: thing.Get<Transform2D>().Value.Y -= 50; break;
                case 4: thing.Get<Transform2D>().Value.ScaleY *= 1.1f; break;
                case 5: thing.SetParent(random.Next(2) == 0 ? Entity.None : group); break;
                case 6 when thing.Has<RigidBody2D>(): thing.Get<RigidBody2D>().Value.LinearVelocity += new Vector2(random.NextSingle() * 200, -100); break;
                case 7: thing.Enabled = !thing.Enabled; break;
                case 8:
                    thing.Despawn();
                    things[at] = Thing();
                    break;
                case 9 when group.Has<RigidBody2D>(): group.Remove<RigidBody2D>(); break;
                case 9: group.Add(new RigidBody2D { Kind = BodyKind2D.Kinematic }); break;
                default: break;
            }
        }
        world.Step();
        foreach (var chunk in world.Entities.Query<Transform2D>(true))
            foreach (ref var place in chunk.Column<Transform2D>(0)) states.Add([place.X, place.Y, place.Rotation]);
        foreach (var chunk in world.Entities.Query<RigidBody2D>(true))
            foreach (ref var body in chunk.Column<RigidBody2D>(0)) states.Add([body.LinearVelocity.X, body.LinearVelocity.Y, body.AngularVelocity]);
        if (step % 100 == 0) Console.WriteLine($"2D states after {step} steps: {states.Sum:x16}");
    }
}

internal sealed class Empty : GameState;

/// <summary>One number out of many: it differs where any of them, or their order, does.</summary>
internal sealed class States
{
    private const ulong Prime = 1099511628211;

    public ulong Sum { get; private set; } = 14695981039346656037;

    public void Add(ReadOnlySpan<float> numbers)
    {
        // Nought from below is nought.
        foreach (var number in numbers) Sum = (Sum ^ BitConverter.SingleToUInt32Bits(number + 0f)) * Prime;
    }
}
