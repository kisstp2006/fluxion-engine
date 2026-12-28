using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The key on a critter's back. It turns all the while, and stays on the back wherever the critter looks.</summary>
public sealed class WindUpKey : Script
{
    /// <summary>What shows where the critter looks.</summary>
    [PointsAt(typeof(Facing))] public Entity Look;
    /// <summary>How far behind the middle it is.</summary>
    [Unit("px"), Range(-100, 100)] public float Behind = 6;
    /// <summary>How far up the picture it is seen, as it is on top.</summary>
    [Unit("px"), Range(0, 100)] public float Up = 16;
    /// <summary>How quickly it turns.</summary>
    [Unit("1/min"), Range(-600, 600)] public float TurnsAMinute = 70;

    private Facing _look = null!;

    protected override void OnStart() => _look = Look.GetScript<Facing>()!;

    protected override void OnUpdate(float delta)
    {
        ref var place = ref Entity.Get<Transform2D>().Value;
        place.Position = -_look.Now * Behind - new Vector2(0, Up);
        place.Rotation += MathF.Tau * TurnsAMinute / 60 * delta;
    }
}
