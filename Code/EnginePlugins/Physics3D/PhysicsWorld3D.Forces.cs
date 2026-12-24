// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;

namespace Fluxion.Plugins.Physics3D;

// Pushes and kicks, and the pairs that never collide.
public sealed partial class PhysicsWorld3D
{
    /// <summary>A rigid body's body in the physics, made now if the physics has not seen it yet, and woken to move.</summary>
    private Body AwakeBody(EntityId entity)
    {
        if (!_entities.Has<RigidBody3D>(entity)) throw new InvalidOperationException($"{entity} has no RigidBody3D to push");
        var body = BodyOfObject(entity);
        if (body.IsNone)
        {
            Sync();
            body = BodyOfObject(entity);
            if (body.IsNone) throw new InvalidOperationException($"{entity} has no body: no Transform3D, or a chain above it that cannot be placed");
        }
        Physics.Wake(body);
        return body;
    }

    /// <summary>A kick: the velocity changed at once by <paramref name="impulse"/> over the mass. At
    /// <paramref name="offset"/> from its centre of mass, in the world's directions, it turns too.</summary>
    public void ApplyImpulse(EntityId entity, Vector3 impulse, Vector3 offset)
    {
        var body = AwakeBody(entity);
        if (offset == Vector3.Zero) Physics.ApplyImpulse(body, impulse);
        else Physics.ApplyImpulse(body, impulse, Physics.Get(body).Center + offset);
    }

    /// <summary>A push for the next physics step, at <paramref name="offset"/> from its centre of mass.</summary>
    public void ApplyForce(EntityId entity, Vector3 force, Vector3 offset)
    {
        var body = AwakeBody(entity);
        if (offset == Vector3.Zero) Physics.ApplyForce(body, force);
        else Physics.ApplyForce(body, force, Physics.Get(body).Center + offset);
    }

    /// <summary>A turning push for the next physics step, about the axis it points along, as hard as it is long.</summary>
    public void ApplyTorque(EntityId entity, Vector3 torque) => Physics.ApplyTorque(AwakeBody(entity), torque);

    /// <summary>A turning kick: the spin changed at once.</summary>
    public void ApplyTorqueImpulse(EntityId entity, Vector3 impulse) => Physics.ApplyAngularImpulse(AwakeBody(entity), impulse);

    // ---- Collision exceptions -----------------------------------------------------------------------

    /// <summary>Two collision objects that never collide, whatever their layers, counted: as many removes as adds
    /// let them collide again.</summary>
    public void AddException(EntityId one, EntityId other)
    {
        if (!Owns(one) && !_entities.Has<Collider3D>(one)) throw new InvalidOperationException($"{one} is no body");
        if (!Owns(other) && !_entities.Has<Collider3D>(other)) throw new InvalidOperationException($"{other} is no body");
        var pair = EntityPair.Of(one, other);
        ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(_exceptions, pair, out var existed);
        count++;
        if (existed) return;
        var first = BodyOfObject(one);
        var second = BodyOfObject(other);
        if (!first.IsNone && !second.IsNone) Physics.AddException(first, second);
    }

    public void RemoveException(EntityId one, EntityId other)
    {
        var pair = EntityPair.Of(one, other);
        ref var count = ref CollectionsMarshal.GetValueRefOrNullRef(_exceptions, pair);
        if (Unsafe.IsNullRef(ref count) || --count > 0) return;
        _exceptions.Remove(pair);
        var first = BodyOfObject(one);
        var second = BodyOfObject(other);
        if (!first.IsNone && !second.IsNone) Physics.RemoveException(first, second);
    }
}
