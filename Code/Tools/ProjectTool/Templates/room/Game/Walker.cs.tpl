namespace {{Namespace}};

using System.ComponentModel;
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;

/// <summary>The player in the first person: walks and runs the body it is on, and looks round with its eyes. The keys are the
/// project's actions, so another key or a controller is a change of its settings and not of this code.</summary>
public sealed class Walker : Script
{
    /// <summary>A foot comes down. In the scene, this is connected to the sounds of the steps.</summary>
    [Message] public readonly record struct Stepped(bool IsRunning);

    /// <summary>What is looked with: a thing below this one with the camera on it.</summary>
    [Category("Looking")] public Component<Transform3D> Eyes;
    /// <summary>How far one dot of the mouse turns the eyes.</summary>
    [Category("Looking"), Range(0, MathF.PI / 180), Unit("°")] public float MouseSpeed = float.DegreesToRadians(0.12f);
    /// <summary>How fast the stick of a controller turns the eyes.</summary>
    [Category("Looking"), Range(0, 3 * MathF.PI), Unit("°/s")] public float StickSpeed = float.DegreesToRadians(150);
    /// <summary>How far up and down the eyes turn.</summary>
    [Category("Looking"), Range(0, MathF.PI / 2), Unit("°")] public float Highest = float.DegreesToRadians(85);

    [Category("Walking"), Range(0, 10), Unit("m/s")] public float WalkSpeed = 2.4f;
    [Category("Walking"), Range(0, 15), Unit("m/s")] public float RunSpeed = 4.4f;
    /// <summary>How quickly it is as fast as it is to be. Less is like ice.</summary>
    [Category("Walking"), Range(0.5, 40)] public float Grip = 12;
    /// <summary>How far it is from one step to the next. A running step is as much longer as it is faster, but for a part.</summary>
    [Category("Walking"), Range(0.2, 2), Unit("m")] public float StepLength = 0.8f;
    /// <summary>How far the eyes rise and sink with each step.</summary>
    [Category("Walking"), Range(0, 0.2), Unit("m")] public float Bob = 0.022f;

    /// <summary>How fast what stands in the way and can be moved is pushed along, as a share of its own speed.</summary>
    [Category("Walking"), Range(0, 1)] public float Push = 0.7f;

    private const float LongerRunningStep = 1.45f;

    private float _yaw, _pitch, _eyeHeight, _stepped, _bobbing;

    protected override void OnStart()
    {
        // The scene says which way it looks first, on the body or on the eyes.
        var forward = Eyes.Value.Forward;
        (_yaw, _pitch) = (MathF.Atan2(-forward.X, -forward.Z), MathF.Asin(Math.Clamp(forward.Y, -1, 1)));
        _eyeHeight = Eyes.Value.Position.Y;
        Input.Mouse.Locked = true;
    }

    protected override void OnStop() => Input.Mouse.Locked = false;

    protected override void OnUpdate(float delta)
    {
        var turned = Input.Mouse.Delta * MouseSpeed + Direction("look_left", "look_right", "look_up", "look_down") * StickSpeed * delta;
        _yaw -= turned.X;
        _pitch = Math.Clamp(_pitch - turned.Y, -Highest, Highest);

        ref var eyes = ref Eyes.Value;
        eyes.Rotation = Quaternion.CreateFromYawPitchRoll(_yaw, _pitch, 0);
        eyes.Position.Y = _eyeHeight + _bobbing * Bob * MathF.Sin(MathF.PI * _stepped);
    }

    protected override void OnFixedUpdate(float delta)
    {
        ref var body = ref Entity.Get<CharacterBody3D>().Value;
        var isRunning = Input.Actions["run"].IsDown;
        var asked = Direction("walk_left", "walk_right", "walk_forward", "walk_back");
        var facing = Entity.Get<Transform3D>().Value.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, _yaw);
        var wanted = Vector3.Transform(new Vector3(asked.X, 0, asked.Y), facing) * (isRunning ? RunSpeed : WalkSpeed);

        var level = Vector3.Lerp(body.Velocity with { Y = 0 }, wanted, 1 - MathF.Exp(-Grip * delta));
        var fall = body.OnFloor ? 0 : body.Velocity.Y + World.Module<PhysicsWorld3D>().Gravity.Y * delta;
        body.Velocity = level with { Y = fall };
        Entity.MoveAndSlide();
        PushAside(level);

        // What it was stopped by has taken its speed: against a wall there are no steps.
        var speed = (body.Velocity with { Y = 0 }).Length();
        _bobbing = MathF.Min(speed / WalkSpeed, 1);
        if (!body.OnFloor) return;
        _stepped += speed * delta / (isRunning ? StepLength * LongerRunningStep : StepLength);
        if (_stepped < 1) return;
        _stepped -= 1;
        Send(new Stepped(isRunning));
    }

    /// <summary>A walking body moves nothing by itself, so what it ran into is given a speed here.</summary>
    private void PushAside(Vector3 speed)
    {
        foreach (var hit in Entity.Get<CharacterBody3D>().SlideCollisions)
        {
            if (!new Entity(World, hit.Body).TryGet<RigidBody3D>(out var other) || other.Value.Kind != BodyKind3D.Dynamic) continue;
            var way = -hit.Normal with { Y = 0 };
            var missing = Vector3.Dot(speed * Push - other.Value.LinearVelocity, way);
            if (missing > 0) other.Value.LinearVelocity += way * missing;
        }
    }

    /// <summary>Where four actions point together, one long at the most.</summary>
    private Vector2 Direction(string left, string right, string up, string down)
    {
        var actions = Input.Actions;
        return InputAction.Vector(actions[left], actions[right], actions[up], actions[down]);
    }
}
