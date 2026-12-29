// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics2D;

/// <summary>What a script does to a 2D body through its entity: what graphs reach. A C# script has the same as
/// operations on the component's handle.</summary>
[ScriptApi(Name = "Physics2D"), GraphNode("", "Physics", Icon = "boxOpen")]
public static class PhysicsEntities2D
{
    private static PhysicsWorld2D PhysicsOf(Entity entity) => entity.World.ModuleOrAdd<PhysicsWorld2D>();

    /// <summary>Whether it stands on something: a collider under it within <paramref name="reach"/> of the world's units that is no steeper
    /// than <paramref name="steepest"/> degrees. Not while it goes up.</summary>
    [Pure, GraphNode("Is on the ground in 2D", Icon = "arrowDown", Words = "floor grounded standing jump land", IsCommon = true)]
    public static bool IsOnGround(this Entity body, float steepest = 50, float reach = 1) => PhysicsOf(body).IsOnGround(body.Id, steepest, reach);

    /// <summary>How fast it goes, in the world's units a second.</summary>
    [Pure, GraphNode("Speed of a body in 2D", Icon = "gauge", Words = "velocity fast")]
    public static Vector2 Velocity(this Entity body) => body.Get<RigidBody2D>().Value.LinearVelocity;

    /// <summary>Has it go so fast from now on, whatever it did.</summary>
    [GraphNode("Set the speed of a body in 2D", Icon = "gauge", Words = "velocity move jump walk fast", IsCommon = true)]
    public static void SetVelocity(this Entity body, Vector2 velocity) => body.Get<RigidBody2D>().Value.LinearVelocity = velocity;

    /// <summary>A kick through the centre of mass: the velocity changed at once by the impulse over the mass.</summary>
    [GraphNode("Kick a body in 2D", Words = "impulse push hit jump throw", IsCommon = true)]
    public static void ApplyImpulse(this Entity body, Vector2 impulse) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, Vector2.Zero);

    /// <summary>A kick at <paramref name="offset"/> from the centre of mass, in the world's directions: it turns too.</summary>
    [GraphNode("Kick a body in 2D at a place", Words = "impulse push hit")]
    public static void ApplyImpulseAt(this Entity body, Vector2 impulse, Vector2 offset) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, offset);

    /// <summary>A push through the centre of mass for the next physics step.</summary>
    [GraphNode("Push a body in 2D", Words = "force wind pull")]
    public static void ApplyForce(this Entity body, Vector2 force) => PhysicsOf(body).ApplyForce(body.Id, force, Vector2.Zero);

    [GraphNode("Push a body in 2D at a place", Words = "force wind pull")]
    public static void ApplyForceAt(this Entity body, Vector2 force, Vector2 offset) => PhysicsOf(body).ApplyForce(body.Id, force, offset);

    /// <summary>A turning push for the next physics step, clockwise on screen.</summary>
    [GraphNode("Push a body in 2D round", Icon = "refresh", Words = "torque turn spin force")]
    public static void ApplyTorque(this Entity body, float torque) => PhysicsOf(body).ApplyTorque(body.Id, torque);

    /// <summary>A turning kick, clockwise on screen: the spin changed at once.</summary>
    [GraphNode("Kick a body in 2D round", Icon = "refresh", Words = "torque turn spin impulse")]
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
