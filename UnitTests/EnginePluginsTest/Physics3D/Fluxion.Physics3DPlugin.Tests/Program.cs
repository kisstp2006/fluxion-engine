// SPDX-License-Identifier: MIT OR Apache-2.0
// The 3D physics through a whole application with no window: 3D transforms; a crate falling onto a floor and the
// contacts it sends; rays, ray casts and shape casts; an area a ball falls through; a character walking, stopped by a
// wall and walking up a kerb; a pendulum on a joint; hull and mesh colliders made from registered meshes; a joint's
// other body saved by its UUID; the scripting API; the debug views; and steps that take no memory.
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.DebugDraw;
using Fluxion.Plugins.Physics3D;

const float FixedStep = 1f / 60;
const float Near = 1e-4f;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-physics3d-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);

GameApplication Make() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Physics3D"], FixedFrameSeconds = FixedStep,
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

Entity Floor(GameWorld world) => world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(20, 0.5f, 20)));

// ---- Transforms ---------------------------------------------------------------------------------

{
    var parent = new Transform3D { Position = new Vector3(10, 0, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) };
    var placed = Transform3D.Compose(parent, Transform3D.At(0, 0, -2));
    // A quarter turn about +y takes -z to -x.
    Check(MathF.Abs(placed.Position.X - 8) < Near && MathF.Abs(placed.Position.Z) < Near && MathF.Abs(placed.Forward.X + 1) < Near,
          "a child is turned and moved through its parent");
    var back = Transform3D.Within(parent, Transform3D.At(0, 0, 0), placed.Position, placed.Rotation);
    Check(Vector3.Distance(back.Position, new Vector3(0, 0, -2)) < Near && MathF.Abs(Quaternion.Dot(back.Rotation, Quaternion.Identity)) > 1 - Near,
          "and put back into its parent's space");
    var turned = new Transform3D { RotationDegrees = new Vector3(20, -60, 10) };
    var degrees = turned.RotationDegrees;
    Check(MathF.Abs(degrees.X - 20) < 1e-3f && MathF.Abs(degrees.Y + 60) < 1e-3f && MathF.Abs(degrees.Z - 10) < 1e-3f, $"degrees go in and come back out: {degrees}");
    var looking = Transform3D.At(0, 0, 0);
    looking.LookAt(new Vector3(5, 0, 0), Vector3.UnitY);
    looking.TranslateLocal(new Vector3(0, 0, -2));
    Check(MathF.Abs(looking.Forward.X - 1) < Near && MathF.Abs(looking.Position.X - 2) < Near && MathF.Abs(looking.Up.Y - 1) < Near,
          "a transform looks at a point with -z, and steps forward towards it");
}

// ---- Bodies, contacts and rays ------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Check(physics.Gravity == new Vector3(0, -PhysicsWorld3D.DefaultGravity, 0), "things fall at 9.8 down");
    var floor = Floor(world);
    var crate = world.Spawn(Transform3D.At(0, 3, 0), new RigidBody3D(), Collider3D.Box(new Vector3(0.5f)));
    var began = new List<Collider3D.ContactBegan>();
    crate.Connect((Entity _, in Collider3D.ContactBegan touched) => began.Add(touched));
    Steps(world, 180);
    var resting = crate.Get<Transform3D>().Value.Position.Y;
    Check(MathF.Abs(resting - 0.5f) < 0.02f, $"a crate rests on the floor, half its height up: {resting}");
    Check(began.Count == 1 && began[0].Body == floor.Id && began[0].OwnCollider == crate.Id && !began[0].Sensor, "and was told once that it touched the floor");
    Check(physics.BodyCount == 2 && physics.AwakeCount == 0, $"two bodies, the crate asleep: {physics.AwakeCount} awake");

    Check(physics.CastRay(new Vector3(0, 5, 0), new Vector3(0, -5, 0)) is { } hit && hit.Body == crate.Id && MathF.Abs(hit.Point.Y - 1) < 0.03f
          && hit.Normal.Y > 0.99f, "a ray down stops at the crate's top");
    Check(physics.FirstCollider(new Vector3(5, 5, 0), new Vector3(5, -5, 0), 1) == floor, "and beside it at the floor");
    Check(physics.ColliderAt(new Vector3(0, 0.5f, 0)) == crate && physics.ColliderAt(new Vector3(0, 9, 0)).IsNone, "what is at a point");
    Check(physics.CastShape(Collider3D.Sphere(0.25f), new Vector3(0, 4, 0), Quaternion.Identity, new Vector3(0, -4, 0)) is { } swept
          && swept.Body == crate.Id && MathF.Abs(swept.Fraction - (3 - 0.25f) / 4) < 0.02f, "a ball swept down meets the crate");

    // A ray cast on the crate looks through it, at the floor below.
    var probe = world.Spawn(Transform3D.At(0, 0, 0), new RayCast3D { Target = new Vector3(0, -2, 0) });
    probe.SetParent(crate);
    world.Step();
    ref readonly var ray = ref probe.Get<RayCast3D>().Value;
    Check(ray.Colliding && ray.Body == floor.Id && MathF.Abs(ray.Point.Y) < 0.03f, "a ray cast looks through the body it is on");

    // A push wakes it, and a velocity written moves it.
    crate.Get<RigidBody3D>().ApplyImpulse(new Vector3(0, 6, 0));
    world.Step();
    Check(crate.Get<RigidBody3D>().Value.LinearVelocity.Y > 4 && physics.AwakeCount == 1, "a kick wakes it and sends it up");
    Steps(world, 120);
    crate.Get<RigidBody3D>().Value.LinearVelocity = new Vector3(3, 0, 0);
    world.Step();
    Check(crate.Get<Transform3D>().Value.Position.X > 0.03f, "a velocity written into it moves it");

    // Taken away, its body goes, and the floor is told it parted.
    var ended = 0;
    floor.Connect((Entity _, in Collider3D.ContactEnded parted) => ended += parted.Body == crate.Id ? 1 : 0);
    crate.Despawn();
    world.Step();
    Check(physics.BodyCount == 1 && ended == 1, $"a crate taken away is no body, and its contact ends: {physics.BodyCount} bodies, {ended} ended");
}

// ---- Areas ---------------------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Floor(world);
    var area = world.Spawn(Transform3D.At(0, 3, 0), new Area3D(), Collider3D.Box(new Vector3(2, 0.5f, 2)));
    var ball = world.Spawn(Transform3D.At(0, 6, 0), new RigidBody3D(), Collider3D.Sphere(0.25f));
    var heard = new List<string>();
    area.Connect((Entity _, in Area3D.BodyEntered entered) => heard.Add(entered.Body == ball.Id ? "entered" : "?"));
    area.Connect((Entity _, in Area3D.BodyColliderEntered entered) => heard.Add(entered.Collider == ball.Id && entered.OwnCollider == area.Id ? "shape entered" : "?"));
    area.Connect((Entity _, in Area3D.BodyColliderExited exited) => heard.Add("shape exited"));
    area.Connect((Entity _, in Area3D.BodyExited exited) => heard.Add(exited.Body == ball.Id ? "exited" : "?"));
    var inside = false;
    for (var step = 0; step < 150; step++)
    {
        world.Step();
        inside |= area.Overlaps(ball) && area.HasOverlappingBodies();
    }
    Check(string.Join(", ", heard) == "entered, shape entered, shape exited, exited", $"a ball falling through an area is told in and out: {string.Join(", ", heard)}");
    Check(inside && !area.Overlaps(ball) && !area.HasOverlappingBodies(), "and was in it on the way");
    Check(ball.Get<Transform3D>().Value.Position.Y is > 0.2f and < 0.3f, "an area stops nothing");
    Span<EntityId> found = stackalloc EntityId[4];
    Check(area.Get<Area3D>().Overlapping(found) == 0, "nothing is in it at the end");
}

// ---- Characters ----------------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Floor(world);
    var wall = world.Spawn(Transform3D.At(4, 1, 0), Collider3D.Box(new Vector3(0.5f, 1, 4)));
    var kerb = world.Spawn(Transform3D.At(-6.5f, 0.1f, 0), Collider3D.Box(new Vector3(4, 0.1f, 4)));
    var walker = world.Spawn(Transform3D.At(0, 1, 0), new CharacterBody3D(), Collider3D.Capsule(0.3f, 1.8f));
    var character = walker.Get<CharacterBody3D>();
    // A step first, so the frame's delta is a fixed step's.
    world.Step();
    // Fall onto the floor.
    for (var step = 0; step < 90; step++)
    {
        character.Value.Velocity.Y -= 9.8f * FixedStep;
        character.MoveAndSlide();
        world.Step();
    }
    Check(character.Value.OnFloor && MathF.Abs(walker.Get<Transform3D>().Value.Position.Y - 0.9f) < 0.02f,
          $"a character falls onto the floor and stands on it: {walker.Get<Transform3D>().Value.Position.Y}");
    // Walk into the wall.
    for (var step = 0; step < 150; step++)
    {
        character.Value.Velocity = new Vector3(3, character.Value.Velocity.Y - 9.8f * FixedStep, 0);
        character.MoveAndSlide();
        world.Step();
    }
    var stopped = walker.Get<Transform3D>().Value.Position.X;
    Check(MathF.Abs(stopped - (3.5f - 0.3f)) < 0.02f && character.Value.OnWall && character.Value.WallNormal.X < -0.99f && character.Value.OnFloor,
          $"walking into a wall stops it a radius short, on the floor and at the wall: {stopped}");
    Check(character.SlideCollisions.Length > 0 && walker.SlideCollision(0).Body is var met && (met == wall.Id || met.Index != 0),
          "what its slide met is told");
    // Walk the other way, up the kerb.
    for (var step = 0; step < 150; step++)
    {
        character.Value.Velocity = new Vector3(-3, character.Value.Velocity.Y - 9.8f * FixedStep, 0);
        character.MoveAndSlide();
        world.Step();
    }
    var up = walker.Get<Transform3D>().Value.Position;
    Check(up.X < -3 && up.X > -10 && MathF.Abs(up.Y - 1.1f) < 0.03f && character.Value.OnFloor, $"a character walks up onto a kerb lower than its step: {up}");
    Check(physics.MoveAndCollide(walker.Id, new Vector3(0, -1, 0)) is { } below && below.Body == kerb.Id && below.Travel < 0.01f,
          "moved down, it is stopped by the kerb at once");
}

// A ball rolls away from under a foot: nobody steps up onto one, and none is climbed.
{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    const float Ball = 0.13f, Tall = 1.75f;
    // One lies free, one at a wall, and one is of stone and stays.
    world.Spawn(Transform3D.At(10.5f, 1, 4), Collider3D.Box(new Vector3(0.5f, 1, 1)));
    foreach (var (z, isStone) in ((float, bool)[])[(0, false), (4, false), (8, true)])
    {
        var ball = world.Spawn(Transform3D.At(z == 4 ? 10 - Ball : 2, Ball, z), Collider3D.Sphere(Ball) with { Density = 60 });
        if (!isStone) ball.Add(new RigidBody3D());
        var walker = world.Spawn(Transform3D.At(z == 4 ? 9 : 1, 0, z), new CharacterBody3D { MaxStepHeight = 0.2f }, Collider3D.Capsule(0.28f, Tall) with { Offset = new Vector3(0, Tall / 2, 0) });
        var character = walker.Get<CharacterBody3D>();
        world.Step();
        var highest = 0f;
        for (var step = 0; step < 120; step++)
        {
            character.Value.Velocity = new Vector3(2.4f, character.Value.OnFloor ? 0 : character.Value.Velocity.Y - 9.8f * FixedStep, 0);
            character.MoveAndSlide();
            world.Step();
            highest = MathF.Max(highest, walker.Get<Transform3D>().Value.Position.Y);
        }
        var at = walker.Get<Transform3D>().Value.Position;
        Check(isStone ? at.X > 3 : highest < 0.02f, $"a ball, a stone: {isStone}, at {z}, is walked against and not climbed: {highest}, then {at}");
    }
}

// ---- Characters on floors that move --------------------------------------------------------------

// Still walls that hang from the same group, from another one, and from none.
{
    using var application = Make();
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Entity WallAt(float x, Entity parent)
    {
        var wall = world.Spawn(Transform3D.At(x, 0, 0), Collider3D.Box(new Vector3(0.5f)));
        wall.SetParent(parent);
        return wall;
    }
    var (near, far) = (world.Spawn(Transform3D.At(0, 0, 0)), world.Spawn(Transform3D.At(0, 0, 20)));
    var (first, second, other, alone) = (WallAt(2, near), WallAt(6, near), WallAt(2, far), WallAt(12, Entity.None));
    bool Tops(Entity wall, float x, float z, float top) =>
        physics.CastRay(new Vector3(x, 9, z), new Vector3(x, -9, z)) is { } hit && hit.Body == wall.Id && MathF.Abs(hit.Point.Y - top) < Near;
    world.Step();
    Check(Tops(first, 2, 0, 0.5f) && Tops(second, 6, 0, 0.5f) && Tops(other, 2, 20, 0.5f) && Tops(alone, 12, 0, 0.5f), "walls under groups stand where their groups put them");
    near.Get<Transform3D>().Value.Scale = new Vector3(2);
    world.Step();
    Check(Tops(first, 4, 0, 1) && Tops(second, 12, 0, 1) && Tops(other, 2, 20, 0.5f), "made twice as big with their group, and no others");
    near.Get<Transform3D>().Value.Position.Z = 5;
    second.SetParent(far);
    world.Step();
    Check(Tops(first, 4, 5, 1) && Tops(second, 6, 20, 0.5f) && Tops(alone, 12, 0, 0.5f), "moved with it, and as big as the group one was hung from since");
    near.Add(new RigidBody3D { Kind = BodyKind3D.Kinematic });
    world.Step();
    Check(Tops(near, 4, 5, 1) && physics.BodyCount == 4, $"and part of the group's body once it has one ({physics.BodyCount} bodies)");
}

{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    Entity Standing(Vector3 at)
    {
        var made = world.Spawn(Transform3D.At(at.X, at.Y + 0.91f, at.Z), new CharacterBody3D(), Collider3D.Capsule(0.3f, 1.8f));
        return made;
    }
    // A lift moved by its transform's parent, a cart by its velocity, and a turning table.
    var shaft = world.Spawn(Transform3D.At(-5, 0, 0));
    var lift = world.Spawn(Transform3D.At(0, 0.25f, 0), Collider3D.Box(new Vector3(1, 0.25f, 1)));
    lift.SetParent(shaft);
    var cart = world.Spawn(Transform3D.At(0, 0.25f, 6), new RigidBody3D { Kind = BodyKind3D.Kinematic }, Collider3D.Box(new Vector3(1, 0.25f, 1)));
    var table = world.Spawn(Transform3D.At(0, 0.25f, -6), Collider3D.Cylinder(3, 0.5f));
    var (rider, passenger, dancer) = (Standing(new Vector3(-5, 0.5f, 0)), Standing(new Vector3(0, 0.5f, 6)), Standing(new Vector3(2, 0.5f, -6)));
    Entity[] everyone = [rider, passenger, dancer];
    void Move(int steps, Action? each = null, Action? after = null)
    {
        for (var step = 0; step < steps; step++)
        {
            each?.Invoke();
            foreach (var one in everyone)
            {
                var body = one.Get<CharacterBody3D>();
                body.Value.Velocity.Y -= 9.8f * FixedStep;
                body.MoveAndSlide();
            }
            after?.Invoke();
            world.Step();
        }
    }
    Vector3 At(Entity one) => one.Get<Transform3D>().Value.Position;
    Move(20);
    Check(rider.Get<CharacterBody3D>().Value is { OnFloor: true } stands && stands.Floor == lift.Id && stands.FloorVelocity == Vector3.Zero, "a character says what it stands on");

    // Up at three metres a second and down again, moved before the character and after it.
    var worst = 0f;
    void Above()
    {
        var body = rider.Get<CharacterBody3D>().Value;
        worst = MathF.Max(worst, MathF.Abs(At(rider).Y - 0.9f - (shaft.Get<Transform3D>().Value.Position.Y + 0.5f)));
        Check(body.OnFloor, "it stays on the lift");
    }
    void Lift(float speed) => shaft.Get<Transform3D>().Value.Position.Y += speed * FixedStep;
    foreach (var before in (bool[])[true, false])
        foreach (var speed in (float[])[3, -3])
            for (var step = 0; step < 60; step++)
            {
                Move(1, before ? () => Lift(speed) : null, before ? null : () => Lift(speed));
                Above();
            }
    Check(worst < 0.01f, $"a lift carries it up and down with no gap and no sinking in, whichever moves first: {worst}");
    Check(MathF.Abs(rider.Get<CharacterBody3D>().Value.FloorVelocity.Y + 3) < 0.1f, $"and it knows how fast: {rider.Get<CharacterBody3D>().Value.FloorVelocity}");

    cart.Get<RigidBody3D>().Value.LinearVelocity = new Vector3(2, 0, 0);
    worst = 0;
    for (var step = 0; step < 60; step++)
    {
        Move(1);
        worst = MathF.Max(worst, MathF.Abs(At(passenger).X - cart.Get<Transform3D>().Value.Position.X));
    }
    Check(worst < 0.01f && At(passenger).X > 1.9f, $"a kinematic body's velocity carries one: {worst}, {At(passenger).X}");

    // A quarter turn of the table, with one standing two metres from its middle, who looks where it did on the table.
    Move(60, () => table.Get<Transform3D>().Value.RotateY(MathF.PI / 2 / 60));
    var turned = At(dancer) - new Vector3(0, 0, -6);
    var facing = Vector3.Transform(-Vector3.UnitZ, dancer.Get<Transform3D>().Value.Rotation);
    Check(MathF.Abs(turned.X) < 0.02f && MathF.Abs(turned.Z + 2) < 0.02f && Vector3.Distance(facing, -Vector3.UnitX) < 0.02f,
          $"a turning table takes one round and turns it: {turned}, {facing}");

    // Off the cart with a jump: on with its speed, or not.
    passenger.Get<CharacterBody3D>().Value.Velocity.Y = 3;
    Move(10);
    Check(!passenger.Get<CharacterBody3D>().Value.OnFloor && MathF.Abs(passenger.Get<CharacterBody3D>().Value.Velocity.X - 2) < 0.05f, $"a jump keeps the floor's speed: {passenger.Get<CharacterBody3D>().Value.Velocity}");
    var stubborn = rider.Get<CharacterBody3D>();
    stubborn.Value.KeepFloorVelocity = false;
    Move(5, () => shaft.Get<Transform3D>().Value.Position.X += 2 * FixedStep);
    stubborn.Value.Velocity = new Vector3(0, 3, 0);
    Move(1, () => shaft.Get<Transform3D>().Value.Position.X += 2 * FixedStep);
    Check(!stubborn.Value.OnFloor && stubborn.Value.Velocity.X == 0 && stubborn.Value.Floor.IsNone, "unless it is not to");
    Move(60);
    stubborn.Value.FollowFloor = false;
    var left = At(rider).X;
    Move(20, () => shaft.Get<Transform3D>().Value.Position.X += FixedStep);
    Check(MathF.Abs(At(rider).X - left) < 0.001f, "and one that does not follow its floor has it slide away under it");
    // The floor gone from under them.
    lift.Despawn();
    cart.Despawn();
    Move(5);
    Check(!stubborn.Value.OnFloor, "a floor that is gone carries nobody");
}

// ---- A character moved beside its velocity, and through what it has an exception with ----------------

{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    var walker = world.Spawn(Transform3D.At(0, 0.91f, 0), new CharacterBody3D(), Collider3D.Capsule(0.3f, 1.8f));
    var step = world.Spawn(Transform3D.At(2, 0.1f, 0), Collider3D.Box(new Vector3(1, 0.1f, 5)));
    foreach (var x in new[] { -4, 4 }) world.Spawn(Transform3D.At(x, 2, 0), Collider3D.Box(new Vector3(0.1f, 2, 5)));
    Vector3 Place() => walker.Get<Transform3D>().Value.Position;
    ref CharacterBody3D Body() => ref walker.Get<CharacterBody3D>().Value;
    void Settle(int steps = 10)
    {
        for (var count = 0; count < steps; count++)
        {
            Body().Velocity = new Vector3(0, Body().Velocity.Y - 9.8f * FixedStep, 0);
            walker.MoveAndSlide();
            world.Step();
        }
    }
    Settle();
    Body().Velocity = new Vector3(0, 0, 5);
    Check(!walker.SlideBy(new Vector3(0.5f, 0, 0)) && MathF.Abs(Place().X - 0.5f) < 0.001f && Place().Z == 0, $"a motion of its own moves a character: {Place()}");
    Check(Body().Velocity == new Vector3(0, 0, 5) && Body().OnFloor, "and leaves its speed as it was");
    walker.SlideBy(new Vector3(1, 0, 0));
    Check(Body().OnFloor && Body().Floor == step.Id && MathF.Abs(Place().Y - 1.1f) < 0.01f, $"up a kerb as when it walks: {Place()}");
    Check(walker.SlideBy(new Vector3(5, 0, 1)) && MathF.Abs(Place().X - 3.6f) < 0.01f && Place().Z > 0.9f, $"and along a wall: {Place()}");
    Check(walker.SlideCollisionCount() > 0, "what it met is told");
    walker.SlideBy(new Vector3(-3.6f, 0, -Place().Z));
    Settle();

    // Two boxes close before it that it goes through, and the wall behind them, which it does not.
    var boxes = new[] { -0.7f, -1.1f }.Select(x => world.Spawn(Transform3D.At(x, 1, 0), Collider3D.Box(new Vector3(0.1f, 0.5f, 0.5f)))).ToArray();
    Settle(2);
    walker.SlideBy(new Vector3(-1, 0, 0));
    Check(MathF.Abs(Place().X + 0.3f) < 0.01f, $"a box stops it: {Place()}");
    foreach (var box in boxes) walker.AddCollisionExceptionWith(box);
    walker.SlideBy(new Vector3(-0.45f, 0, 0));
    Check(MathF.Abs(Place().X + 0.75f) < 0.01f, $"one it has an exception with does not: {Place()}");
    Settle(3);
    Check(MathF.Abs(Place().X + 0.75f) < 0.01f && MathF.Abs(Place().Y - 0.9f) < 0.01f && Body().OnFloor, $"nor pushes it out: {Place()}");
    walker.SlideBy(new Vector3(-9, 0, 0));
    Check(MathF.Abs(Place().X + 3.6f) < 0.01f, $"and does not hide the wall behind it: {Place()}");
}

// ---- Joints and meshes ---------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    // A pendulum: a ball hung from the world at (0, 5, 0), two metres out.
    var bob = world.Spawn(Transform3D.At(2, 5, 0), new RigidBody3D(), Collider3D.Sphere(0.2f),
                          new Joint3D { Position = new Vector3(-2, 0, 0), ConnectedPosition = new Vector3(0, 5, 0) });
    var lowest = float.MaxValue;
    for (var step = 0; step < 120; step++)
    {
        world.Step();
        var at = bob.Get<Transform3D>().Value.Position;
        Check(MathF.Abs(Vector3.Distance(at, new Vector3(0, 5, 0)) - 2) < 0.05f, $"a pendulum keeps to its length: {at}");
        lowest = MathF.Min(lowest, at.Y);
    }
    Check(lowest < 3.2f && physics.Physics.JointCount == 1, $"and swings down: {lowest}");
    bob.Remove<Joint3D>();
    world.Step();
    Check(physics.Physics.JointCount == 0, "a joint taken away is no joint");

    // A hull from a mesh's corners falls onto a floor made of the mesh's triangles.
    var meshes = world.ModuleOrAdd<CollisionMeshes3D>();
    var cube = new AssetId(Fluxion.Id.Uuid.FromUInt128(1));
    var ground = new AssetId(Fluxion.Id.Uuid.FromUInt128(2));
    Vector3[] corners = [new(-1, -1, -1), new(1, -1, -1), new(1, 1, -1), new(-1, 1, -1), new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1)];
    meshes.Set(cube, corners, []);
    meshes.Set(ground, [new(-10, 0, -10), new(10, 0, -10), new(10, 0, 10), new(-10, 0, 10)], [0, 2, 1, 0, 3, 2]);
    world.Spawn(Transform3D.At(10, 0, 0), Collider3D.Triangles(ground));
    var rock = world.Spawn(new Transform3D { Position = new Vector3(10, 3, 0), Scale = new Vector3(0.5f) }, new RigidBody3D(), Collider3D.Convex(cube));
    Steps(world, 150);
    Check(MathF.Abs(rock.Get<Transform3D>().Value.Position.Y - 0.5f) < 0.03f, $"a hull of half-size corners rests half a metre up on a mesh: {rock.Get<Transform3D>().Value.Position.Y}");
    var unmade = world.Spawn(Transform3D.At(0, 3, 0), new RigidBody3D(), Collider3D.Triangles(ground));
    world.Step();
    Check(physics.ShapeOf(unmade.Id).IsNone, "a mesh on a body that moves makes no shape");

    // A mesh no one has put there is asked for once, of what reads models.
    var found = new AssetId(Fluxion.Id.Uuid.FromUInt128(3));
    var missing = new AssetId(Fluxion.Id.Uuid.FromUInt128(4));
    var asked = 0;
    world.ModuleOrAdd<MeshShapes>().Find = id =>
    {
        asked++;
        return id == found ? new MeshShape([new(-10, 0, -10), new(10, 0, -10), new(10, 0, 10), new(-10, 0, 10)], [0, 2, 1, 0, 3, 2]) : null;
    };
    world.Spawn(Transform3D.At(40, 0, 0), Collider3D.Triangles(found));
    world.Spawn(Transform3D.At(80, 0, 0), Collider3D.Triangles(missing));
    var ball = world.Spawn(Transform3D.At(40, 2, 0), new RigidBody3D(), Collider3D.Sphere(0.5f));
    Steps(world, 150);
    Check(MathF.Abs(ball.Get<Transform3D>().Value.Position.Y - 0.5f) < 0.03f, $"a ball rests on a model's mesh: {ball.Get<Transform3D>().Value.Position.Y}");
    Check(asked == 2, $"each mesh is looked for once, there or not: {asked}");

    // One that is made for a single collider goes before the mesh that the collider says, and is let go of with its entity.
    var dug = world.Spawn(Transform3D.At(120, 0, 0), Collider3D.Triangles(ground));
    world.Step();
    var named = physics.CastRay(new Vector3(121, 5, 2), new Vector3(121, -5, 2))!.Value.Point.Y;
    meshes.Set(dug.Id, [new(-10, -2, -10), new(10, -2, -10), new(10, -2, 10), new(-10, -2, 10)], [0, 2, 1, 0, 3, 2]);
    world.Step();
    var own = physics.CastRay(new Vector3(121, 5, 2), new Vector3(121, -5, 2))!.Value.Point.Y;
    Check(MathF.Abs(named) < 0.01f && MathF.Abs(own + 2) < 0.01f && dug.Get<Collider3D>().Value.Mesh == ground, $"a collider is made from its entity's own mesh, and says what it said: {named}, {own}");
    Check(meshes.Remove(dug.Id), "it is let go of when asked");
    world.Step();
    Check(MathF.Abs(physics.CastRay(new Vector3(121, 5, 2), new Vector3(121, -5, 2))!.Value.Point.Y) < 0.01f, "and the collider is as it says again");
    meshes.Set(dug.Id, corners, []);
    var held = meshes.Count;
    dug.Despawn();
    world.Step();
    Check(meshes.Count == held - 1, "and with its entity");
}

// ---- Scenes and the scripting API ----------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    var post = world.Spawn(Transform3D.At(0, 5, 0), new RigidBody3D { Kind = BodyKind3D.Static }, Collider3D.Box(new Vector3(0.1f)));
    post.Name = "post";
    var lamp = world.Spawn(Transform3D.At(0, 4, 0), new RigidBody3D(), Collider3D.Sphere(0.3f),
                           new Joint3D { Connected = post.Id, Position = new Vector3(0, 1, 0), Kind = JointKind3D.Hinge, LimitTwist = true });
    lamp.Name = "lamp";
    var text = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
    Check(text.Contains(post.Uuid.ToString()) && text.Contains("\"connected\"") && text.Contains("\"hinge\""), "a joint's other body is saved by its UUID");
    var copy = Fresh(application);
    Scene.Load(copy, Encoding.UTF8.GetBytes(text), new SceneLoadOptions { Resources = application.Resources });
    var loaded = copy.FindByName("lamp");
    var held = loaded.Get<Joint3D>().Value;
    Check(held.Connected == copy.FindByName("post").Id && held.Kind == JointKind3D.Hinge && held.LimitTwist && held.Position == new Vector3(0, 1, 0),
          "and read back to the loaded body");
    copy.Step();
    Check(copy.Module<PhysicsWorld3D>().Physics.JointCount == 1, "where the joint is made between the two");

    var api = ScriptApiParts.All.Single(part => part.Assembly == "Fluxion.Physics3DPlugin");
    string[] functions = ["PhysicsWorld3D.CastRay", "PhysicsWorld3D.CastShape", "PhysicsWorld3D.ColliderAt", "Physics3D.ApplyImpulse", "Physics3D.MoveAndSlide",
                          "Physics3D.Overlaps", "Physics3D.ForceRaycastUpdate"];
    Check(functions.All(name => api.Functions.Any(function => function.Name == name)), "the physics' operations are in the scripting API");
    string[] components = ["RigidBody3D", "Collider3D", "Joint3D", "CharacterBody3D", "Area3D", "RayCast3D"];
    Check(components.All(name => api.Components.Any(component => component.Name == name)), "and its components");
    string[] events = ["Collider3D.ContactBegan", "Collider3D.ContactEnded", "Area3D.BodyEntered", "Area3D.AreaColliderExited"];
    Check(events.All(name => api.Events.Any(heard => heard.Name == name)), "and its messages, as events a graph hears");
    var castRay = api.Functions.Single(function => function.Name == "PhysicsWorld3D.CastRay");
    Check(castRay.Result == "RayHit3D" && api.Types.Single(type => type.Name == "RayHit3D").Fields.Take(2).All(field => field.Type == "handle"),
          "a ray's hit is a record whose entities are handles");
    var probe = copy.AddSystem(new RayProbe(castRay, new Vector3(0, 9, 0), new Vector3(0, 0, 0)));
    copy.Step();
    Check(probe.Hit.Body == copy.FindByName("post").Id, $"and a script's ray meets the post: {probe.Hit}");
}

// ---- Debug views --------------------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    world.Spawn(Transform3D.At(0, 3, 0), new RigidBody3D(), Collider3D.Box(new Vector3(0.5f)));
    var debug = world.ModuleOrAdd<DebugDrawing>();
    Steps(world, 2);
    Check(debug.Frame.Count(Fluxion.DebugDraw.Space.World).Lines == 0, "the views are off until a game turns them on");
    debug.Views.Colliders = debug.Views.Bodies = true;
    Steps(world, 2);
    // Two boxes of twelve edges each, and the falling crate's cross of three lines.
    var lines = debug.Frame.Count(Fluxion.DebugDraw.Space.World).Lines;
    Check(lines >= 2 * 12 + 3, $"and then each collider's edges and the moving body's cross are drawn: {lines} lines");
}

{
    using var application = Make();
    CharacterOfManyShapes.Run(Fresh(application), Check);
    DeepTrees.Run(Fresh(application), Check);
}

// ---- No memory taken by a step --------------------------------------------------------------------

{
    using var application = Make();
    var world = Fresh(application);
    Floor(world);
    for (var index = 0; index < 64; index++)
        world.Spawn(Transform3D.At(index % 8 - 4, 1 + index / 8, index % 3), new RigidBody3D(), Collider3D.Box(new Vector3(0.3f)));
    var area = world.Spawn(Transform3D.At(0, 2, 0), new Area3D(), Collider3D.Box(new Vector3(3, 1, 3)));
    world.Spawn(Transform3D.At(0, 9, 0), new RayCast3D { Target = new Vector3(0, -20, 0) });
    area.Connect((Entity _, in Area3D.BodyEntered _) => { });
    Steps(world, 240);
    var before = GC.GetAllocatedBytesForCurrentThread();
    Steps(world, 60);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(allocated == 0, $"a second of steps of 64 bodies, an area and a ray takes no memory: {allocated} bytes");
}

// ---- What the project says

var project = Path.Combine(folder, "with-settings");
Directory.CreateDirectory(project);
File.WriteAllText(Path.Combine(project, "project.fluxion"), """{ "fluxion_project": 2, "physics_3d": { "gravity": [0, 1.6, 0], "default_linear_damp": 0 } }""");
using (var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Physics3D"], FixedFrameSeconds = FixedStep,
}))
{
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Check(physics.Gravity == new Vector3(0, 1.6f, 0) && physics.DefaultLinearDamp == 0 && physics.DefaultAngularDamp == PhysicsWorld3D.DefaultAngularDampValue, "a world's physics starts as the project says");
    var crate = world.Spawn(Transform3D.At(0, 0, 0), new RigidBody3D(), Collider3D.Box(new Vector3(0.5f)));
    Steps(world, 60);
    Check(crate.Get<Transform3D>().Value.Position.Y > 0.5f, "and things fall that way, up");
    Check(physics.Settings.Equals(Settings.Default with { Gravity = physics.Settings.Gravity, FilterRule = FilterRule.Either, FrictionMix = Mix.Minimum, RestitutionMix = Mix.SumClamped }),
          "what it does not say is the physics' own, with the engine's rules for two that meet");
}
File.WriteAllText(Path.Combine(project, "project.fluxion"), """
    { "fluxion_project": 2, "physics_3d": { "gravity": [0, 0, 0], "max_speed": 300, "substeps": 8, "filter_rule": "both", "friction_mix": "average", "enable_sleep": false } }
    """);
using (var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Physics3D"], FixedFrameSeconds = FixedStep,
}))
{
    var world = Fresh(application);
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    Check(physics.Settings is { MaxSpeed: 300, Substeps: 8, FilterRule: FilterRule.Both, FrictionMix: Mix.Average, RestitutionMix: Mix.SumClamped, EnableSleep: false }, "a project says how its physics steps");
    // A shot whose mask names the ghost, which itself meets nothing.
    world.Spawn(Transform3D.At(50, 0, 0), Collider3D.Box(new Vector3(1)) with { CollisionLayer = 2, CollisionMask = 0 });
    var shot = world.Spawn(Transform3D.At(0, 0, 0), new RigidBody3D { LinearVelocity = new(200, 0, 0), LinearDamp = 0 }, Collider3D.Sphere(0.5f) with { CollisionMask = 2 });
    Steps(world, 60);
    var gone = shot.Get<Transform3D>().Value.Position.X;
    Check(MathF.Abs(gone - 200) < 0.5f, $"faster than a hundred metres a second, and through a ghost where both must agree: {gone}");
    physics.Settings = physics.Settings with { MaxSpeed = 50 };
    Steps(world, 60);
    Check(MathF.Abs(shot.Get<Transform3D>().Value.Position.X - gone - 50) < 0.5f, "and a running game changes it");
}

Console.WriteLine($"Fluxion.Physics3DPlugin: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

internal sealed unsafe class RayProbe(ApiFunction castRay, Vector3 from, Vector3 to) : GameSystem
{
    public RayHit3D Hit;

    protected override void Update()
    {
        Vector3 start = from, end = to;
        var mask = uint.MaxValue;
        var sensors = false;
        RayHit3D hit;
        void** args = stackalloc void*[] { &start, &end, &mask, &sensors };
        castRay.Invoke(new ApiArgs(args), new ApiResult(&hit));
        Hit = hit;
    }
}
