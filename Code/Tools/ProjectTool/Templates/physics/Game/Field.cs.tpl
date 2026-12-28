namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;

/// <summary>A piece of space with laws of its own: how much things weigh in the area it is on, and what wind blows there.</summary>
public sealed class Field : Script
{
    public bool IsOn = true;
    /// <summary>How much of their weight things keep in it: 1 is all, 0 is none, and below 0 they fall upwards.</summary>
    [Range(-1, 2)] public float Weight = 1;
    /// <summary>How much slower things get in it each second, as a share of their speed.</summary>
    [Range(0, 50)] public float Drag;
    /// <summary>How fast the air in it goes, and which way, as the area is turned.</summary>
    [Category("Wind"), Unit("m/s")] public Vector3 Wind;
    /// <summary>How hard the wind pushes for each metre a second it is faster than a thing: the lighter that is, the more it is moved.</summary>
    [Category("Wind"), Range(0, 50)] public float Push = 1;
    /// <summary>How far from the area's own place half of the wind is left; as much everywhere where this is 0.</summary>
    [Category("Wind"), Range(0, 20), Unit("m")] public float HalfAfter;

    /// <summary>It was switched on, or off.</summary>
    [Message] public readonly record struct Switched(bool IsOn);

    private const int MostBodies = 32;

    private EntityId[] _inside = new EntityId[MostBodies], _before = new EntityId[MostBodies];
    private int _count;

    [Connectable]
    public void Switch() => Turn(!IsOn);

    [Connectable]
    public void Turn(bool isOn)
    {
        if (isOn == IsOn) return;
        IsOn = isOn;
        Send(new Switched(isOn));
    }

    protected override void OnFixedUpdate(float delta)
    {
        var count = IsOn ? Entity.Get<Area3D>().Overlapping(_inside) : 0;
        var inside = _inside.AsSpan(0, count);
        foreach (var id in inside)
            if (Moving(id) is { } body) Act(body);
        // What left it weighs what it did.
        foreach (var id in _before.AsSpan(0, _count))
            if (!inside.Contains(id) && Moving(id) is { } body) body.Value.GravityScale = 1;
        (_inside, _before, _count) = (_before, _inside, count);
    }

    private void Act(Component<RigidBody3D> body)
    {
        body.Value.GravityScale = Weight;
        var physics = World.Module<PhysicsWorld3D>();
        var speed = body.Value.LinearVelocity;
        var force = -speed * Drag * physics.Physics.Get(physics.BodyOf(body.Entity.Id)).Mass;
        if (Wind != default)
        {
            var far = Vector3.Distance(body.Entity.WorldPosition, Entity.WorldPosition);
            var left = HalfAfter > 0 ? HalfAfter / (HalfAfter + far) : 1;
            force += (Vector3.Transform(Wind, Entity.WorldRotation) * left - speed) * Push;
        }
        body.ApplyForce(force);
    }

    private Component<RigidBody3D>? Moving(EntityId id) =>
        new Entity(World, id).TryGet<RigidBody3D>(out var body) && body.Value.Kind == BodyKind3D.Dynamic ? body : null;
}
