using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Has its picture grow and shrink all the while, as a warning light does.</summary>
public sealed class Pulse : Script
{
    /// <summary>How much larger and smaller it gets.</summary>
    [Range(0, 1)] public float Much = 0.35f;
    /// <summary>How often it does so in a second.</summary>
    [Unit("1/s"), Range(0, 20)] public float PulsesASecond = 3;

    protected override void OnUpdate(float delta)
    {
        ref var place = ref Entity.Get<Transform2D>().Value;
        place.ScaleX = place.ScaleY = 1 + Much * MathF.Sin(MathF.Tau * PulsesASecond * (float)Time.Elapsed);
    }
}
