// SPDX-License-Identifier: MIT OR Apache-2.0
// The 2D physics through a whole application with no window: a crate falling onto a floor and the messages both get as
// they touch and part, those of a sensor and of a collider below its body, and one a scene connects; pushes and kicks;
// and what of it graphs reach.
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

const float FixedStep = 1f / 60;
const float Near = 1e-3f;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-physics2d-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Physics2D"], FixedFrameSeconds = FixedStep,
});

GameWorld Fresh(GameApplication application)
{
    application.SetState(new Empty());
    return application.State!.World;
}

void Steps(GameWorld world, int count)
{
    for (var step = 0; step < count; step++) world.Step();
}

// Down is +y: the floor's top is at nought.
Entity Floor(GameWorld world) => world.Spawn(Transform2D.At(0, 10), new Collider2D { Extents = new(200, 10) });

// ---- Messages -----------------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var floor = Floor(world);
    var crate = world.Spawn(Transform2D.At(0, -40), new RigidBody2D(), new Collider2D { Extents = new(8, 8) });
    List<Collider2D.ContactBegan> crateMet = [], floorMet = [];
    List<Collider2D.ContactEnded> floorLeft = [];
    crate.Connect((Entity _, in Collider2D.ContactBegan touched) => crateMet.Add(touched));
    floor.Connect((Entity _, in Collider2D.ContactBegan touched) => floorMet.Add(touched));
    floor.Connect((Entity _, in Collider2D.ContactEnded parted) => floorLeft.Add(parted));
    world.Step();
    Check(crateMet.Count == 0, "nothing touches yet");
    Steps(world, 180);
    Check(MathF.Abs(crate.Get<Transform2D>().Value.Y + 8) < 0.5f, $"a crate rests on the floor: {crate.Get<Transform2D>().Value.Y}");
    Check(crateMet.Count > 0 && crateMet[0] == new Collider2D.ContactBegan(floor.Id, crate.Id, floor.Id, false), $"and was told that it touched the floor: {crateMet.Count}");
    Check(floorMet.Count == crateMet.Count && floorMet[0] == new Collider2D.ContactBegan(crate.Id, floor.Id, crate.Id, false), "as the floor was told of it");
    Check(floorLeft.Count == floorMet.Count - 1, $"they touch now: {floorMet.Count} began, {floorLeft.Count} ended");

    // Kicked off, and then taken away while it touches.
    floorLeft.Clear();
    crate.Get<RigidBody2D>().ApplyImpulse(new Vector2(0, -100_000));
    Steps(world, 10);
    Check(floorLeft.Count == 1 && floorLeft[0] == new Collider2D.ContactEnded(crate.Id, floor.Id, crate.Id, false), $"a crate that is kicked up leaves the floor: {floorLeft.Count}");
    crate.Get<Transform2D>().Value.Y = -8;
    crate.Get<RigidBody2D>().Value.LinearVelocity = default;
    floorMet.Clear();
    floorLeft.Clear();
    Steps(world, 30);
    Check(floorMet.Count == floorLeft.Count + 1, "it is back on it");
    floorLeft.Clear();
    crate.Despawn();
    world.Step();
    Check(floorLeft.Count == 1 && floorLeft[0].Body == crate.Id && floorLeft[0].Collider == crate.Id, "and the floor is told that a crate is gone which was taken away");
}

// A sensor pushes nothing and is told; a collider below a body tells the body, and says which collider it was.
{
    using var application = Make();
    var world = Fresh(application);
    var gate = world.Spawn(Transform2D.At(0, 0), new Collider2D { Extents = new(20, 4), Sensor = true });
    var ball = world.Spawn(Transform2D.At(0, -40), new RigidBody2D());
    var round = world.Spawn(new Transform2D(), new Collider2D { Shape = ColliderShape2D.Circle, Radius = 6 });
    round.SetParent(ball);
    var told = new List<string>();
    gate.Connect((Entity _, in Collider2D.ContactBegan touched) => told.Add($"gate {touched.Body == ball.Id} {touched.OwnCollider == gate.Id} {touched.Collider == round.Id} {touched.Sensor}"));
    gate.Connect((Entity _, in Collider2D.ContactEnded parted) => told.Add($"gate left {parted.Body == ball.Id} {parted.Sensor}"));
    ball.Connect((Entity _, in Collider2D.ContactBegan touched) => told.Add($"ball {touched.Body == gate.Id} {touched.OwnCollider == round.Id} {touched.Collider == gate.Id} {touched.Sensor}"));
    Steps(world, 180);
    told.Sort(StringComparer.Ordinal);
    Check(ball.Get<Transform2D>().Value.Y > 40 && told.SequenceEqual(["ball True True True True", "gate True True True True", "gate left True True"]),
          $"a ball falls through a gate, and both are told: {string.Join(", ", told)}");
}

// As a scene connects it.
{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    var egg = Scene.Load(world, Encoding.UTF8.GetBytes("""
        { "fluxion_scene": 3, "entities": [ { "name": "Egg", "Transform2D": { "y": -40 }, "RigidBody2D": {}, "Collider2D": { "shape": "Circle", "radius": 5 },
          "connections": [ { "on": "Collider2D.ContactBegan", "call": "Entity.Despawn" } ] } ] }
        """))[0];
    Steps(world, 10);
    Check(egg.IsAlive, "an egg falls");
    Steps(world, 180);
    Check(!egg.IsAlive, "and is gone as it touches the floor, as its scene says");
}

// ---- Pushes and kicks ---------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    // Two by two units of a density of one: a mass of four.
    Entity Block(float x) => world.Spawn(Transform2D.At(x, 0), new RigidBody2D { GravityScale = 0, LinearDamp = 0, AngularDamp = 0 }, new Collider2D { Extents = new(1, 1) });
    RigidBody2D Of(Entity block) => block.Get<RigidBody2D>().Value;

    // At once after it is spawned, before the physics has seen it.
    var kicked = Block(0);
    kicked.ApplyImpulse(new Vector2(8, 0));
    var pushed = Block(20);
    pushed.ApplyForce(new Vector2(0, 240));
    var spun = Block(40);
    spun.ApplyTorqueImpulse(4);
    var turned = Block(60);
    turned.ApplyTorque(240);
    var struck = Block(80);
    struck.ApplyImpulseAt(new Vector2(0, 8), new Vector2(1, 0));
    var leaned = Block(100);
    leaned.ApplyForceAt(new Vector2(0, 240), new Vector2(1, 0));
    world.Step();
    Check(Vector2.Distance(Of(kicked).LinearVelocity, new(2, 0)) < Near && Of(kicked).AngularVelocity == 0, $"a kick through the middle is the impulse over the mass: {Of(kicked).LinearVelocity}");
    Check(Vector2.Distance(Of(pushed).LinearVelocity, new(0, 1)) < Near, $"a push lasts a step: {Of(pushed).LinearVelocity}");
    Check(Of(spun).AngularVelocity > 0.1f && Of(spun).LinearVelocity == Vector2.Zero, $"a turning kick turns it clockwise: {Of(spun).AngularVelocity}");
    Check(MathF.Abs(Of(turned).AngularVelocity - Of(spun).AngularVelocity) < Near, $"as a turning push of a sixtieth of a second does: {Of(turned).AngularVelocity}");
    Check(Vector2.Distance(Of(struck).LinearVelocity, new(0, 2)) < Near && Of(struck).AngularVelocity > 0.1f, $"a kick beside the middle turns it too: {Of(struck)}");
    Check(Vector2.Distance(Of(leaned).LinearVelocity, new(0, 1)) < Near && Of(leaned).AngularVelocity > 0.1f, $"and a push: {Of(leaned)}");
    Steps(world, 10);
    Check(Vector2.Distance(Of(pushed).LinearVelocity, new(0, 1)) < Near, "and is over then");

    // A body that lies still is woken by it.
    var physics = world.ModuleOrAdd<PhysicsWorld2D>();
    foreach (var block in (Entity[])[kicked, pushed, spun, turned, struck, leaned]) block.Despawn();
    var asleep = Block(0);
    Steps(world, 120);
    Check(physics.AwakeCount == 0, "a block with nothing to do sleeps");
    asleep.Get<RigidBody2D>().ApplyForce(new Vector2(240, 0));
    world.Step();
    Check(MathF.Abs(Of(asleep).LinearVelocity.X - 1) < Near && physics.AwakeCount == 1, $"and wakes as it is pushed: {Of(asleep).LinearVelocity}");
    asleep.Get<RigidBody2D>().ApplyTorqueImpulse(4);
    asleep.Get<RigidBody2D>().ApplyTorque(240);
    world.Step();
    Check(Of(asleep).AngularVelocity > 0.1f, "its handle has them all");

    var wall = world.Spawn(Transform2D.At(300, 0), new Collider2D { Extents = new(1, 1) });
    var refused = false;
    try { wall.ApplyImpulse(Vector2.UnitX); }
    catch (InvalidOperationException) { refused = true; }
    Check(refused, "what is no body cannot be kicked");
}

// ---- What graphs reach --------------------------------------------------------------------------

{
    var api = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Physics2D");
    string[] functions = ["PhysicsWorld2D.CastRay", "Physics2D.ApplyImpulse", "Physics2D.ApplyImpulseAt", "Physics2D.ApplyForce", "Physics2D.ApplyForceAt", "Physics2D.ApplyTorque",
                          "Physics2D.ApplyTorqueImpulse"];
    Check(functions.All(name => api.Functions.Any(function => function.Name == name)), "the pushes and kicks are in the scripting API");
    string[] events = ["Collider2D.ContactBegan", "Collider2D.ContactEnded"];
    Check(events.All(name => api.Events.Any(heard => heard.Name == name)), "and the messages, as events a graph hears");
}

Console.WriteLine($"Fluxion.Physics2D: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;
