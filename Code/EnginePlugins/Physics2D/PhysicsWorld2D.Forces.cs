// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Ecs;
using Fluxion.Physics;

namespace Fluxion.Plugins.Physics2D;

// Pushes and kicks.
public sealed partial class PhysicsWorld2D
{
    /// <summary>A rigid body's body in the physics, made now if the physics has not seen it yet, and woken to move.</summary>
    private ref BodyData AwakeBody(EntityId entity)
    {
        if (!Owns(entity)) throw new InvalidOperationException($"{entity} has no RigidBody2D to push");
        if (!HasRigidBody(entity))
        {
            Sync();
            if (!HasRigidBody(entity)) throw new InvalidOperationException($"{entity} has no body: no Transform2D, or a chain above it that cannot be placed");
        }
        ref var body = ref Physics.Get(_bodies[entity.Index].Body);
        body.Wake();
        return ref body;
    }

    private bool HasRigidBody(EntityId entity)
    {
        if (entity.Index >= (uint)_bodies.Length) return false;
        ref readonly var link = ref _bodies[entity.Index];
        return link.Entity == entity && link.HasRigid && !Unsafe.IsNullRef(ref Physics.Get(link.Body));
    }

    /// <summary>A kick: the velocity changed at once by <paramref name="impulse"/> over the mass. At
    /// <paramref name="offset"/> from its centre of mass, in the world's directions, it turns too.</summary>
    public void ApplyImpulse(EntityId entity, Vector2 impulse, Vector2 offset)
    {
        ref var body = ref AwakeBody(entity);
        body.ApplyImpulse(impulse, body.Center + offset);
    }

    /// <summary>A push for the next physics step, at <paramref name="offset"/> from its centre of mass.</summary>
    public void ApplyForce(EntityId entity, Vector2 force, Vector2 offset)
    {
        ref var body = ref AwakeBody(entity);
        body.ApplyForceAt(force, body.Center + offset);
    }

    /// <summary>A turning push for the next physics step, clockwise on screen.</summary>
    public void ApplyTorque(EntityId entity, float torque) => AwakeBody(entity).ApplyTorque(torque);

    /// <summary>A turning kick, clockwise on screen: the spin changed at once.</summary>
    public void ApplyTorqueImpulse(EntityId entity, float impulse) => AwakeBody(entity).ApplyAngularImpulse(impulse);
}
