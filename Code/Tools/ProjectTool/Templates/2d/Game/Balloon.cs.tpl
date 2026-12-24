namespace {{Namespace}};

using System.Numerics;
using Fluxion.Platform;
using Fluxion.Renderer2D;

/// <summary>The balloon the player flies: it eases into turns, drifts to a stop and sways in the wind.</summary>
public sealed class Balloon : Script
{
    private const float LeanPerSpeed = 0.00055f, RockAngle = 0.025f, SwaysPerSecond = 1.7f;
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right).WithPadX();
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down).WithPadY();

    /// <summary>How fast it flies.</summary>
    [Range(0, 1000), Unit("px/s")] public float Speed = 235;
    /// <summary>How quickly it takes up speed and lets go of it: with a small number it drifts for long.</summary>
    [Range(0.5, 30)] public float Grip = 8;
    /// <summary>How far it rises and sinks by itself.</summary>
    [Range(0, 50), Unit("px")] public float Sway = 4;
    /// <summary>The left and upper edge of where it may fly.</summary>
    [Unit("px")] public Vector2 TopLeft = new(44, 99);
    /// <summary>The right and lower edge of where it may fly.</summary>
    [Unit("px")] public Vector2 BottomRight = new(916, 442);

    // Fields that are not public are the script's own: neither the inspector nor the scene has them.
    private Vector2 _start, _position, _velocity;

    protected override void OnStart() => _start = _position = Entity.Get<Transform2D>().Value.Position;

    /// <summary>Puts it back to where the scene has it.</summary>
    [Connectable]
    public void Restart()
    {
        _position = _start;
        _velocity = Vector2.Zero;
    }

    protected override void OnUpdate(float delta)
    {
        // Keep diagonals at the same speed. Ease into turns and drift to a stop.
        var toward = new Vector2(Input.AxisOf(Horizontal), Input.AxisOf(Vertical));
        if (toward.LengthSquared() > 1) toward = Vector2.Normalize(toward);
        _velocity = Vector2.Lerp(_velocity, toward * Speed, 1 - MathF.Exp(-Grip * delta));
        _position = Vector2.Clamp(_position + _velocity * delta, TopLeft, BottomRight);

        var time = (float)Time.Elapsed;
        ref var balloon = ref Entity.Get<Transform2D>().Value;
        balloon.Position = _position + new Vector2(0, Sway * MathF.Sin(SwaysPerSecond * time));
        balloon.Rotation = _velocity.X * LeanPerSpeed + RockAngle * MathF.Sin(time);
    }
}
