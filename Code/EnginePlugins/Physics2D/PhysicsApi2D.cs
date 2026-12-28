// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics2D;

/// <summary>What a script does to a 2D body through its entity: what graphs reach. A C# script has the same as
/// operations on the component's handle.</summary>
[ScriptApi(Name = "Physics2D")]
public static class PhysicsEntities2D
{
    private static PhysicsWorld2D PhysicsOf(Entity entity) => entity.World.ModuleOrAdd<PhysicsWorld2D>();

    /// <summary>A kick through the centre of mass: the velocity changed at once by the impulse over the mass.</summary>
    public static void ApplyImpulse(this Entity body, Vector2 impulse) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, Vector2.Zero);

    /// <summary>A kick at <paramref name="offset"/> from the centre of mass, in the world's directions: it turns too.</summary>
    public static void ApplyImpulseAt(this Entity body, Vector2 impulse, Vector2 offset) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, offset);

    /// <summary>A push through the centre of mass for the next physics step.</summary>
    public static void ApplyForce(this Entity body, Vector2 force) => PhysicsOf(body).ApplyForce(body.Id, force, Vector2.Zero);

    public static void ApplyForceAt(this Entity body, Vector2 force, Vector2 offset) => PhysicsOf(body).ApplyForce(body.Id, force, offset);

    /// <summary>A turning push for the next physics step, clockwise on screen.</summary>
    public static void ApplyTorque(this Entity body, float torque) => PhysicsOf(body).ApplyTorque(body.Id, torque);

    /// <summary>A turning kick, clockwise on screen: the spin changed at once.</summary>
    public static void ApplyTorqueImpulse(this Entity body, float impulse) => PhysicsOf(body).ApplyTorqueImpulse(body.Id, impulse);
}

/// <summary>The physics' operations on the 2D components' handles, for C# scripts and systems.
/// <code>
/// var crate = world.Spawn(Transform2D.At(0, 0), new RigidBody2D(), new Collider2D { Extents = new(8, 8) }).Get&lt;RigidBody2D&gt;();
/// crate.ApplyImpulse(new Vector2(0, -5000));
/// </code></summary>
public static class PhysicsComponents2D
{
    private static PhysicsWorld2D PhysicsOf(Entity entity) => entity.World.ModuleOrAdd<PhysicsWorld2D>();

    extension(Component<RigidBody2D> body)
    {
        /// <summary>A kick: at <paramref name="offset"/> from the centre of mass, in the world's directions, it turns too.</summary>
        public void ApplyImpulse(Vector2 impulse, Vector2 offset = default) => PhysicsOf(body.Entity).ApplyImpulse(body.Entity.Id, impulse, offset);

        /// <summary>A push for the next physics step, at <paramref name="offset"/> from the centre of mass.</summary>
        public void ApplyForce(Vector2 force, Vector2 offset = default) => PhysicsOf(body.Entity).ApplyForce(body.Entity.Id, force, offset);

        public void ApplyTorque(float torque) => PhysicsOf(body.Entity).ApplyTorque(body.Entity.Id, torque);

        public void ApplyTorqueImpulse(float impulse) => PhysicsOf(body.Entity).ApplyTorqueImpulse(body.Entity.Id, impulse);
    }
}
