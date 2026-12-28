namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XRInteraction;

/// <summary>A hand for who has no headset: it picks up what the eyes look at, carries it before them and throws it. It is on the head, beside
/// the ray that says what is in reach. A thing hears the same from it as from a hand in the headset, and need not know which it was.</summary>
public sealed class MouseHand : Script
{
    /// <summary>Where a thing is held, seen from the eyes: x to the right, y up, and z behind them.</summary>
    [Unit("m")] public Vector3 HoldAt = new(0.18f, -0.17f, -0.6f);
    /// <summary>How firmly it is held: how much of the way to its place it goes in a second.</summary>
    [Range(1, 50)] public float Firmness = 25;
    /// <summary>How fast it is moved at the most.</summary>
    [Range(1, 20), Unit("m/s")] public float MostSpeed = 8;
    /// <summary>How far from its place it slips out of the hand, as behind a corner. More than the ray is long.</summary>
    [Range(0.5, 5), Unit("m")] public float SlipsAt = 3;
    /// <summary>How fast it flies when it is thrown.</summary>
    [Range(0, 20), Unit("m/s")] public float ThrowSpeed = 6;

    private Entity _held;

    protected override void OnUpdate(float delta)
    {
        // In a headset, XrGrabber3D on each hand does this.
        if (World.ModuleOrAdd<XrTracking3D>().HeadsetOpen || !Input.Actions["grab"].JustPressed) return;
        if (_held.IsAlive) LetGo(Entity.WorldPlace.Forward * ThrowSpeed);
        else PickUp();
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (!_held.IsAlive) return;
        var (eyes, thing) = (Entity.WorldPlace, _held.WorldPlace);
        var way = eyes.Apply(HoldAt) - thing.Position;
        if (way.Length() > SlipsAt)
        {
            LetGo(Vector3.Zero);
            return;
        }
        // It is given the speed that brings it to its place, so that it still stops at what it meets.
        ref var body = ref _held.Get<RigidBody3D>().Value;
        var speed = way * Firmness;
        body.LinearVelocity = speed.Length() > MostSpeed ? Vector3.Normalize(speed) * MostSpeed : speed;
        // The same for its turn, the shorter way round. A quaternion holds half of the angle.
        var turn = eyes.Rotation * Quaternion.Conjugate(thing.Rotation);
        if (turn.W < 0) turn = -turn;
        body.AngularVelocity = new Vector3(turn.X, turn.Y, turn.Z) * (2 * Firmness);
    }

    private void PickUp()
    {
        ref var ray = ref Entity.Get<RayCast3D>().Value;
        var seen = ray.Colliding ? new Entity(World, ray.Body) : default;
        if (!seen.IsAlive || !seen.Has<XrGrabbable3D>()) return;
        _held = seen;
        _held.Send(new XrGrabbable3D.Grabbed(Entity.Id));
    }

    private void LetGo(Vector3 speed)
    {
        _held.Get<RigidBody3D>().Value.LinearVelocity = speed;
        _held.Send(new XrGrabbable3D.Released(Entity.Id, speed));
        _held = default;
    }
}
