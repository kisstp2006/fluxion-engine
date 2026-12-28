using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Makes the picture below what moves hop and rock with each step, and turns it where that goes. The faster it goes, the quicker the steps.</summary>
public sealed class Walk : Script
{
    /// <summary>What shows the way it goes.</summary>
    [PointsAt(typeof(Facing))] public Entity Look;
    /// <summary>How long a step is.</summary>
    [Unit("px"), Range(1, 500)] public float Step = 40;
    /// <summary>How high it hops with each step.</summary>
    [Unit("px"), Range(0, 100)] public float Hop = 5;
    /// <summary>How far it rocks to the left and the right.</summary>
    [Unit("°"), Range(0, 60)] public float Rock = 5;
    /// <summary>How much it gives way when it is hit.</summary>
    [Range(0, 1)] public float Gives = 0.22f;

    /// <summary>Slower than this it stands, and looks at the machine.</summary>
    private const float Slowest = 25;
    private const float GiveTime = 0.09f, SettleTime = 0.1f;

    private Facing _look = null!;
    private Critter? _critter;
    private float _steps, _much, _given;

    protected override void OnStart()
    {
        _look = Look.GetScript<Facing>()!;
        // One that rests, as where its scene is played alone, just stands there.
        if (Entity.Parent.GetScript<Critter>() is { Enabled: true } critter) _critter = critter;
    }

    /// <summary>It is pressed together for a moment: what a hit calls, by a connection in its scene.</summary>
    [Connectable]
    public void Give() => _given = 1;

    protected override void OnUpdate(float delta)
    {
        var velocity = Entity.Parent.Get<RigidBody2D>().Value.LinearVelocity;
        var speed = velocity.Length();
        if (speed > Slowest && _critter is not { Rests: true }) _look.Look(velocity);
        else if (_critter is not null) _look.Look(_critter.ToMachine);
        _steps += speed * delta / Step;
        // It comes to rest on the ground, wherever in a step it was.
        _much += ((speed > Slowest ? 1 : 0) - _much) * MathF.Min(delta / SettleTime, 1);
        _given *= MathF.Exp(-delta / GiveTime);

        ref var place = ref Entity.Get<Transform2D>().Value;
        place.Y = -Hop * _much * MathF.Abs(MathF.Sin(MathF.PI * _steps));
        place.Rotation = float.DegreesToRadians(Rock) * _much * MathF.Sin(MathF.PI * _steps);
        var climbed = _critter?.Climbed ?? 1;
        (place.ScaleX, place.ScaleY) = (climbed * (1 + Gives * _given), climbed * (1 - Gives * _given));
    }
}
