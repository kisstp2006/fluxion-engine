namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>A flame that grows when it is lit, and flickers. In the scene it is switched off: <see cref="Evening"/> lights each there is,
/// so a copy of a lantern shines too.</summary>
public sealed class Flame : Script
{
    /// <summary>How long it takes to grow.</summary>
    [Range(0.05, 10), Unit("s")] public float Grows = 1.4f;
    /// <summary>How much smaller it gets at times while it burns.</summary>
    [Range(0, 0.9)] public float Flicker = 0.14f;

    // Two waves that seldom meet look like chance.
    private const float Wave = 11, OtherWave = 4.3f;

    private Vector3 _size;
    private float _brightness, _burnt, _phase;

    protected override void OnStart()
    {
        (_size, _brightness) = (Entity.Get<Transform3D>().Value.Scale, Entity.Get<PointLight3D>().Value.Intensity);
        _phase = Random.Shared.NextSingle() * MathF.Tau;
    }

    protected override void OnUpdate(float delta)
    {
        _burnt += delta;
        var share = Smooth.Step(MathF.Min(_burnt / Grows, 1));
        var wave = MathF.Sin(Wave * _burnt + _phase) * MathF.Sin(OtherWave * _burnt + _phase);
        var size = _size * share;
        size.Y *= 1 - Flicker * (1 + wave) / 2;
        Entity.Get<Transform3D>().Value.Scale = size;
        // Its light stays calm: light that changes for ever would be worked out anew for ever.
        Entity.Get<PointLight3D>().Value.Intensity = _brightness * share;
    }
}
