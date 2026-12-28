namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;

/// <summary>Keeps a very fast ball from going through thin things. The physics goes on in steps, sixty a second, and at 40 metres a second a
/// ball is two thirds of a metre farther after each: it is on this side of a board, and then on the other. This asks before each step what is
/// on the way, and puts the ball right there: so the step finds the two touching.</summary>
public sealed class LooksAhead : Script
{
    /// <summary>What is slower than this does not need it.</summary>
    [Range(0, 100), Unit("m/s")] public float Least = 6;

    protected override void OnFixedUpdate(float delta)
    {
        var motion = Entity.Get<RigidBody3D>().Value.LinearVelocity * delta;
        if (motion.Length() < Least * delta) return;
        var physics = World.Module<PhysicsWorld3D>();
        var place = Entity.WorldPlace;
        var others = QueryFilter.Default with { Ignore = physics.BodyOf(Entity.Id) };
        if (physics.CastShape(Entity.Get<Collider3D>().Value, place.Position, place.Rotation, motion, others) is not { } hit) return;
        Entity.SetWorldPlace(place.Position + motion * hit.Fraction, place.Rotation);
    }
}
