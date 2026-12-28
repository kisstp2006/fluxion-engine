using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Turns its thing round and round, as the wind does with the sails of a mill.</summary>
public sealed class Turning : Script
{
    /// <summary>How many times it turns in a minute. Less than nought turns it the other way.</summary>
    [Unit("1/min"), Range(-120, 120)] public float TurnsAMinute = 5;

    protected override void OnUpdate(float delta) => Entity.Get<Transform2D>().Value.Rotation += MathF.Tau * TurnsAMinute / 60 * delta;
}
