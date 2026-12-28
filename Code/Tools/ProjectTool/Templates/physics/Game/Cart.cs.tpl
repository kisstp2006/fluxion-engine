namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Physics3D;

/// <summary>Drives a cart whose four wheels turn on hinges, each with a motor: the keys only say how fast the motors are to turn, and where
/// the hinges of the front wheels point. The rest is the grip of the wheels.</summary>
public sealed class Cart : Script
{
    /// <summary>Its wheels, each with a joint and a motor.</summary>
    public Component<Joint3D> FrontLeft, FrontRight, BackLeft, BackRight;
    /// <summary>What is heard of the motors.</summary>
    public Component<AudioPlayer> Hum;
    /// <summary>How fast the wheels turn at the most.</summary>
    [Range(1, 60), Unit("rad/s")] public float Fastest = 13;
    /// <summary>How far the front wheels turn to the side.</summary>
    [Range(0, 1), Unit("°")] public float Lock = 0.5f;
    /// <summary>How fast they do.</summary>
    [Range(0.1, 20), Unit("rad/s")] public float SteersIn = 2.5f;
    /// <summary>How much higher the motors sound at full speed.</summary>
    [Range(0, 3)] public float Higher = 0.9f;

    private Quaternion _straight;
    private float _steer, _quiet;

    protected override void OnStart()
    {
        _straight = FrontLeft.Value.ConnectedRotation;
        if (Hum.Exists) _quiet = Hum.Value.VolumeDb;
    }

    protected override void OnFixedUpdate(float delta)
    {
        // It listens only while one is at its stand.
        var actions = Input.Actions;
        var way = Entity.Parent.GetScript<Stand>() is { IsSeen: true }
            ? InputAction.Vector(actions["steer_left"], actions["steer_right"], actions["steer_forward"], actions["steer_back"]) : default;
        foreach (var wheel in (ReadOnlySpan<Component<Joint3D>>)[FrontLeft, FrontRight, BackLeft, BackRight])
            wheel.Entity.GetScript<Motor>()!.Speed = -way.Y * Fastest;

        var wanted = -way.X * Lock;
        if (wanted != _steer)
        {
            _steer += Math.Clamp(wanted - _steer, -SteersIn * delta, SteersIn * delta);
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _steer) * _straight;
            FrontLeft.Value.ConnectedRotation = FrontRight.Value.ConnectedRotation = turned;
        }

        if (!Hum.Exists) return;
        var share = MathF.Min(MathF.Abs(BackLeft.Spin) / Fastest, 1);
        Hum.Value.Pitch = 1 + Higher * share;
        Hum.Value.VolumeDb = share < 0.02f ? -80 : _quiet + 12 * (share - 1);
    }
}
