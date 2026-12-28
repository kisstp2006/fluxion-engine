namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Lets the sun go down once the tower shines, so that its light is seen. The sky, the clouds and the shadows follow the sun by
/// themselves.</summary>
public sealed class Evening : Script
{
    /// <summary>Stands as the sun is to stand in the evening: it looks where the light goes.</summary>
    public Component<Transform3D> EveningSun;
    /// <summary>The eye of the camera, which opens as it gets dark.</summary>
    public Component<Exposure3D> Eye;
    /// <summary>What it is set to in the evening.</summary>
    [Range(0, 16), Unit("EV")] public float EveningExposure = 6.8f;
    /// <summary>How long the sun takes.</summary>
    [Range(0.5, 60), Unit("s")] public float Takes = 8;
    /// <summary>The beams of the tower, which grow out of its lamp then.</summary>
    public Component<Transform3D> Beams;
    /// <summary>How long it is from one flame that is lit to the next.</summary>
    [Range(0, 2), Unit("s")] public float BetweenFlames = 0.18f;

    // So much of the sun's way is gone when the flames are lit. The light goes with the very last of the sun, so the eye opens late.
    private const float FlamesAt = 0.8f, OpensLate = 4;

    private Quaternion _day;
    private float _dayExposure, _share;
    private bool _isFalling, _isLit;

    protected override void OnStart() => (_day, _dayExposure) = (Entity.Get<Transform3D>().Value.Rotation, Eye.Value.Ev100);

    /// <summary>In the scene, this is connected to the tower.</summary>
    [Connectable]
    public void Fall() => _isFalling = true;

    protected override void OnUpdate(float delta)
    {
        if (!_isFalling || _share >= 1) return;
        _share = MathF.Min(_share + delta / Takes, 1);
        var soft = Smooth.Step(_share);
        Entity.Get<Transform3D>().Value.Rotation = Quaternion.Slerp(_day, EveningSun.Value.Rotation, soft);
        Eye.Value.Ev100 = float.Lerp(_dayExposure, EveningExposure, MathF.Pow(soft, OpensLate));
        if (_share < FlamesAt) return;
        if (!_isLit) LightFlames();
        if (Beams.Exists) Beams.Value.Scale = new(MathF.Max((_share - FlamesAt) / (1 - FlamesAt), Beams.Value.Scale.X));
    }

    private async void LightFlames()
    {
        _isLit = true;
        foreach (var flame in World.AllScripts<Flame>())
        {
            var lit = flame.Entity;
            lit.Enabled = true;
            await Wait(BetweenFlames);
        }
    }
}
