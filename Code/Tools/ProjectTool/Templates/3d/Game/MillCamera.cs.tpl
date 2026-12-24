namespace {{Namespace}};

using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Renderer3D;

/// <summary>Turns the camera it is on round the valley with Left and Right, and zooms with Up and Down.</summary>
public sealed class MillCamera : Script
{
    /// <summary>What it turns round.</summary>
    public Component<Transform3D> Around;
    /// <summary>How fast it turns.</summary>
    [Range(0, 2 * MathF.PI), Unit("°/s")] public float Speed = float.DegreesToRadians(60);
    /// <summary>How fast it zooms.</summary>
    [Range(0, 20), Unit("m/s")] public float ZoomSpeed = 4;
    /// <summary>How much of the valley it shows from top to bottom when it is nearest.</summary>
    [Range(1, 20), Unit("m")] public float Nearest = 3;
    /// <summary>How much of the valley it shows from top to bottom when it is farthest.</summary>
    [Range(1, 20), Unit("m")] public float Farthest = 12;

    protected override void OnUpdate(float delta)
    {
        var keys = Input.Keyboard;
        ref var lens = ref Entity.Get<Camera3D>().Value;
        lens.Size = Math.Clamp(lens.Size + keys.Axis(Key.Up, Key.Down) * ZoomSpeed * delta, Nearest, Farthest);
        if (!Around.Exists) return;

        // Round the middle, from where the scene has it.
        var turn = keys.Axis(Key.Left, Key.Right) * Speed * delta;
        var middle = Around.Value.Position;
        ref var camera = ref Entity.Get<Transform3D>().Value;
        camera.Position = middle + Vector3.Transform(camera.Position - middle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
        camera.RotateY(turn);
    }
}
