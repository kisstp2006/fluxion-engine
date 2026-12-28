using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Drifts about over the meadow where it was put and lights up now and then. It comes out only when it gets dark.</summary>
public sealed class Firefly : Script
{
    /// <summary>How far it gets from its place.</summary>
    [Unit("px"), Range(0, 1000)] public float Drifts = 110;
    /// <summary>How long it takes until it is back there.</summary>
    [Unit("s"), Range(1, 200)] public float RoundTime = 17;
    /// <summary>How long it is from one light to the next.</summary>
    [Unit("s"), Range(0.2, 60)] public float LightsEvery = 3.4f;
    /// <summary>How dark it has to be, from 0 in the evening to 1 at night.</summary>
    [Range(0, 1)] public float ComesAt = 0.3f;

    private Dusk _dusk = null!;
    private Glow _glow = null!;
    private Vector2 _home;
    private float _strength, _alpha, _start;

    protected override void OnStart()
    {
        (_dusk, _glow, _home) = (this.Need<Dusk>(), Entity.GetScript<Glow>()!, Entity.Get<Transform2D>().Value.Position);
        (_strength, _alpha) = (_glow.Strength, Entity.Get<Sprite2D>().Value.Tint.A);
        _start = Randomness.Range(0, 1000);
    }

    protected override void OnUpdate(float delta)
    {
        var time = MathF.Tau * (_start + (float)Time.Elapsed);
        // Two swings that do not take equally long make a way that never looks the same.
        Entity.Get<Transform2D>().Value.Position = _home + Drifts * new Vector2(MathF.Sin(time / RoundTime), MathF.Sin(time * 1.7f / RoundTime) * 0.6f);
        var dark = Math.Clamp((_dusk.Night - ComesAt) / (1 - ComesAt), 0, 1);
        var bright = dark * MathF.Pow(0.5f + 0.5f * MathF.Sin(time / LightsEvery), 3);
        _glow.Strength = _strength * bright;
        Entity.Get<Sprite2D>().Value.Tint.A = _alpha * bright;
    }
}
