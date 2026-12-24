// SPDX-License-Identifier: MIT OR Apache-2.0
// What the 3D world costs: frames of boxes falling into a pile, rays cast down onto it, a level of pillars baked into
// a navigation mesh, ways found across it, and frames of agents following their ways and keeping out of each other's.
// A frame is a step of the world, with nothing drawn; and how long the physics takes to go over colliders that hang from
// bodies at rest. Each case is the best of several runs.
// dotnet publish -c Release, then run the exe pinned to one core; "colliders" after it runs that case alone.
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Navigation;
using Fluxion.Plugins.Physics3D;

const float StepSeconds = 1f / 60;
const int Runs = 3;
const int BoxSide = 8, BoxCount = BoxSide * BoxSide * BoxSide;
const float BoxHalf = 0.25f, BoxSpacing = 0.6f;
const int FallingWarmUp = 60, FallingFrames = 240, SettlingFrames = 300;
const int RaySide = 100, RayCount = RaySide * RaySide;
const float LevelHalf = 20;
const int PillarSide = 8;
const float PillarSpacing = 4;
const int Bakes = 5, PathCount = 1000;
const int AgentSide = 8, AgentCount = AgentSide * AgentSide;
const float AgentSpeed = 3;
const int AgentWarmUp = 60, AgentFrames = 600;
const int Bodies = 1000, CollidersUnderEach = 8, Syncs = 1000;

var folder = Path.Combine(Path.GetTempPath(), "fluxion-world3d-bench");
Directory.CreateDirectory(folder);

GameApplication Headless() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 64, ProjectRoot = folder,
    UserRoot = Path.Combine(folder, "user"), Plugins = ["Physics3D", "Navigation"], FixedFrameSeconds = StepSeconds, ShowConsole = false,
});

GameWorld Fresh(GameApplication application)
{
    application.SetState(new Empty());
    return application.State!.World;
}

static float PillarAt(int index) => -14 + PillarSpacing * index;

// The ends of the way asked for the index'th time: across the level, from a different place along its sides each time.
static (Vector3 From, Vector3 To) WayEnds(int index)
{
    var along = index % 37 / 36f * 32 - 16;
    return (new Vector3(-18, 0, along), new Vector3(18, 0, -along * 0.5f));
}

// Bodies that nothing moves, each with colliders a link below it.
void HangingColliders()
{
    using var application = Headless();
    var world = Fresh(application);
    for (var body = 0; body < Bodies; body++)
    {
        var at = world.Spawn(Transform3D.At(body % 32 * 10, 0, body / 32 * 10), new RigidBody3D { GravityScale = 0 });
        for (var one = 0; one < CollidersUnderEach; one++) world.Spawn(Transform3D.At(one, 0, 0), Collider3D.Box(new Vector3(BoxHalf))).SetParent(at);
    }
    for (var frame = 0; frame < FallingWarmUp; frame++) world.Step();
    var physics = world.Module<PhysicsWorld3D>();
    var times = new double[Syncs];
    for (var sync = 0; sync < Syncs; sync++)
    {
        var began = Stopwatch.GetTimestamp();
        physics.Sync();
        times[sync] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
    }
    Array.Sort(times);
    Console.WriteLine($"{Bodies * CollidersUnderEach} colliders under bodies gone over:     {times[0],10:F1} us  ({times[Syncs / 2]:F1} in the middle)");
}

HangingColliders();
if (args is ["colliders"]) return 0;

// Boxes falling into a pile, and rays cast down onto it.
var bestFalling = double.MaxValue;
var bestRay = double.MaxValue;
var hits = 0;
for (var run = 0; run < Runs; run++)
{
    using var application = Headless();
    var world = Fresh(application);
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(LevelHalf, 0.5f, LevelHalf)));
    var start = -BoxSpacing * (BoxSide - 1) / 2;
    for (var y = 0; y < BoxSide; y++)
        for (var z = 0; z < BoxSide; z++)
            for (var x = 0; x < BoxSide; x++)
                world.Spawn(Transform3D.At(start + BoxSpacing * x, 1 + BoxSpacing * y, start + BoxSpacing * z), new RigidBody3D(), Collider3D.Box(new Vector3(BoxHalf)));
    for (var frame = 0; frame < FallingWarmUp; frame++) world.Step();
    var started = Stopwatch.GetTimestamp();
    for (var frame = 0; frame < FallingFrames; frame++) world.Step();
    bestFalling = Math.Min(bestFalling, Stopwatch.GetElapsedTime(started).TotalNanoseconds / FallingFrames);
    for (var frame = 0; frame < SettlingFrames; frame++) world.Step();
    var physics = world.Module<PhysicsWorld3D>();
    hits = 0;
    started = Stopwatch.GetTimestamp();
    for (var z = 0; z < RaySide; z++)
        for (var x = 0; x < RaySide; x++)
        {
            var rayX = (float)x / RaySide * 6 - 3;
            var rayZ = (float)z / RaySide * 6 - 3;
            if (physics.CastRay(new Vector3(rayX, 20, rayZ), new Vector3(rayX, -5, rayZ)) is not null) hits++;
        }
    bestRay = Math.Min(bestRay, Stopwatch.GetElapsedTime(started).TotalNanoseconds / RayCount);
}
Console.WriteLine($"a frame of {BoxCount} boxes falling into a pile:  {bestFalling,10:F1} ns");
Console.WriteLine($"a ray cast down onto the pile:             {bestRay,10:F1} ns  ({hits} hit)");

// The level baked, ways across it, and agents walking them.
var bestBake = double.MaxValue;
var bestPath = double.MaxValue;
var bestAgents = double.MaxValue;
var corners = 0;
for (var run = 0; run < Runs; run++)
{
    using var application = Headless();
    var world = Fresh(application);
    var navigation = world.Module<NavigationWorld3D>();
    var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(LevelHalf, 0.5f, LevelHalf))).SetParent(region);
    for (var z = 0; z < PillarSide; z++)
        for (var x = 0; x < PillarSide; x++)
            world.Spawn(Transform3D.At(PillarAt(x), 1.5f, PillarAt(z)), Collider3D.Box(new Vector3(0.5f, 1.5f, 0.5f))).SetParent(region);
    world.Step();
    for (var bake = 0; bake < Bakes; bake++)
    {
        var started = Stopwatch.GetTimestamp();
        navigation.Bake(region.Id);
        bestBake = Math.Min(bestBake, Stopwatch.GetElapsedTime(started).TotalNanoseconds);
    }
    corners = 0;
    var asked = Stopwatch.GetTimestamp();
    for (var index = 0; index < PathCount; index++)
    {
        var (from, to) = WayEnds(index);
        corners += navigation.FindPath(from, to).Length;
    }
    bestPath = Math.Min(bestPath, Stopwatch.GetElapsedTime(asked).TotalNanoseconds / PathCount);

    var agents = new Entity[AgentCount];
    for (var index = 0; index < agents.Length; index++)
    {
        var x = PillarAt(index % AgentSide) + PillarSpacing / 2 - 0.5f;
        var z = PillarAt(index / AgentSide) + PillarSpacing / 2 - 0.5f;
        agents[index] = world.Spawn(Transform3D.At(x, 0, z), new NavigationAgent3D
        {
            TargetPosition = new Vector3(-x, 0, -z), AvoidanceEnabled = true, Radius = 0.4f, MaxSpeed = AgentSpeed,
        });
    }
    // Each agent heads for the next corner of its way at walking pace, turning back where it finished, and the world
    // is stepped.
    void Walk()
    {
        foreach (var agent in agents)
        {
            var placed = agent.Get<Transform3D>();
            if (navigation.IsFinished(agent.Id))
            {
                ref var wanted = ref agent.Get<NavigationAgent3D>().Value;
                wanted.TargetPosition = new Vector3(-wanted.TargetPosition.X, 0, -wanted.TargetPosition.Z);
            }
            var toward = navigation.NextPathPosition(agent.Id) - placed.Value.Position;
            toward.Y = 0;
            var length = toward.Length();
            var velocity = length > 1e-4f ? toward * (AgentSpeed / length) : Vector3.Zero;
            navigation.SetVelocity(agent.Id, velocity);
            placed.Value.Position += velocity * StepSeconds;
        }
        world.Step();
    }
    for (var frame = 0; frame < AgentWarmUp; frame++) Walk();
    var walked = Stopwatch.GetTimestamp();
    for (var frame = 0; frame < AgentFrames; frame++) Walk();
    bestAgents = Math.Min(bestAgents, Stopwatch.GetElapsedTime(walked).TotalNanoseconds / AgentFrames);
}
Console.WriteLine($"the level of {PillarSide * PillarSide} pillars baked:            {bestBake,10:F1} ns");
Console.WriteLine($"a way across it:                           {bestPath,10:F1} ns  ({corners} corners)");
Console.WriteLine($"a frame of {AgentCount} agents walking, avoiding:    {bestAgents,10:F1} ns");
return 0;

internal sealed class Empty : GameState;
