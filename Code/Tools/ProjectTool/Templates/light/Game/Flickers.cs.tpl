namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Has a lamp burn as candles do: mostly still, with a small draught now and then.</summary>
public sealed class Flickers : Script
{
    /// <summary>The lamp that burns.</summary>
    public Component<PointLight3D> Lamp;
    /// <summary>How much of its light comes and goes.</summary>
    [Range(0, 1)] public float Strength = 0.25f;
    /// <summary>How often it does.</summary>
    [Range(0.1, 5), Unit("Hz")] public float Often = 1.3f;

    private float _usual, _time;

    protected override void OnStart()
    {
        _usual = Lamp.Value.Intensity;
        // Each lamp is at another place, and so each begins elsewhere.
        _time = Entity.WorldPosition.X * 7 + Entity.WorldPosition.Z * 3;
    }

    protected override void OnUpdate(float delta)
    {
        _time += delta;
        // Waves whose lengths never meet again look like chance.
        var wave = MathF.Sin(_time * Often * MathF.Tau) * MathF.Sin(_time * Often * 2.3f) + MathF.Sin(_time * Often * 11) * 0.3f;
        Lamp.Value.Intensity = _usual * (1 + wave * Strength / 2);
    }
}
