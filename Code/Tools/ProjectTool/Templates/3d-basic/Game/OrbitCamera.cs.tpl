namespace {{Namespace}};

using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;

/// <summary>Turns the camera it is on round a thing with the arrow keys, always as far from it.</summary>
public sealed class OrbitCamera : Script
{
    /// <summary>What it turns round. The camera looks at it in the scene.</summary>
    public Component<Transform3D> Around;
    /// <summary>How fast it turns and climbs.</summary>
    [Range(0, 6), Unit("°/s")] public float Speed = 1;
    /// <summary>How low it goes over the floor.</summary>
    [Range(0, 1.5), Unit("°")] public float Lowest = 0.15f;
    /// <summary>How high it climbs: a quarter turn is straight above.</summary>
    [Range(0, 1.5), Unit("°")] public float Highest = 1.4f;

    protected override void OnUpdate(float delta)
    {
        var keys = Input.Keyboard;
        var turn = keys.Axis(Key.Left, Key.Right) * Speed * delta;
        var climb = keys.Axis(Key.Down, Key.Up) * Speed * delta;
        if (turn == 0 && climb == 0 || !Around.Exists) return;

        // From where the scene has it, and as far from the thing.
        var middle = Around.Value.Position;
        ref var camera = ref Entity.Get<Transform3D>().Value;
        var distance = Vector3.Distance(camera.Position, middle);
        var elevation = MathF.Asin(Math.Clamp(camera.Back.Y, -1, 1));
        camera.RotateY(turn);
        camera.RotateLocal(Vector3.UnitX, elevation - Math.Clamp(elevation + climb, Lowest, Highest));
        camera.Position = middle + camera.Back * distance;
    }
}
