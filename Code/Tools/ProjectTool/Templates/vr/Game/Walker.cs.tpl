namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.XR;

/// <summary>Walks and looks round with the keys and the mouse, or with a gamepad, for who has no headset. With one on, this rests: the
/// player's own head moves the camera then, and <c>XrLocomotion3D</c> on the same thing moves the player by the sticks.</summary>
public sealed class Walker : Script
{
    /// <summary>What is looked with: the thing with the camera on it.</summary>
    public Component<Transform3D> Head;

    /// <summary>How far one dot of the mouse turns the head.</summary>
    [Category("Looking"), Range(0, MathF.PI / 180), Unit("°")] public float MouseSpeed = float.DegreesToRadians(0.12f);
    /// <summary>How fast the stick of a gamepad turns the head.</summary>
    [Category("Looking"), Range(0, 3 * MathF.PI), Unit("°/s")] public float StickSpeed = float.DegreesToRadians(150);
    /// <summary>How far up and down the head turns.</summary>
    [Category("Looking"), Range(0, MathF.PI / 2), Unit("°")] public float Highest = float.DegreesToRadians(80);

    /// <summary>How fast one walks.</summary>
    [Category("Walking"), Range(0, 10), Unit("m/s")] public float WalkSpeed = 2.5f;
    /// <summary>How quickly it is as fast as it is to be. Less is like ice.</summary>
    [Category("Walking"), Range(0.5, 40)] public float Quickness = 12;

    private float _yaw, _pitch;

    private bool HasHeadset => World.ModuleOrAdd<XrTracking3D>().HeadsetOpen;

    protected override void OnStop() => Input.Mouse.Locked = false;

    protected override void OnUpdate(float delta)
    {
        Input.Mouse.Locked = !HasHeadset;
        if (HasHeadset) return;
        var turned = Input.Mouse.Delta * MouseSpeed + Direction("look_left", "look_right", "look_up", "look_down") * StickSpeed * delta;
        _yaw -= turned.X;
        _pitch = Math.Clamp(_pitch - turned.Y, -Highest, Highest);
        Head.Value.Rotation = Quaternion.CreateFromYawPitchRoll(_yaw, _pitch, 0);
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (HasHeadset) return;
        ref var body = ref Entity.Get<CharacterBody3D>().Value;
        var asked = Direction("walk_left", "walk_right", "walk_forward", "walk_back");
        var facing = Entity.Get<Transform3D>().Value.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, _yaw);
        var wanted = Vector3.Transform(new Vector3(asked.X, 0, asked.Y), facing) * WalkSpeed;

        var level = Vector3.Lerp(body.Velocity with { Y = 0 }, wanted, 1 - MathF.Exp(-Quickness * delta));
        var fall = body.OnFloor ? 0 : body.Velocity.Y + World.Module<PhysicsWorld3D>().Gravity.Y * delta;
        body.Velocity = level with { Y = fall };
        Entity.MoveAndSlide();
    }

    /// <summary>Where four actions of the project's settings point together, one long at the most.</summary>
    private Vector2 Direction(string left, string right, string up, string down)
    {
        var actions = Input.Actions;
        return InputAction.Vector(actions[left], actions[right], actions[up], actions[down]);
    }
}
