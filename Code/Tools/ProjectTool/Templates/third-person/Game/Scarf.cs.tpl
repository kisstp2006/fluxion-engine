namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Hangs down from the neck, and flies behind while the figure runs or falls.</summary>
public sealed class Scarf : Script
{
    /// <summary>What it flies by.</summary>
    public Component<CharacterBody3D> Walker;
    /// <summary>As fast as this, it flies as far as it can.</summary>
    [Range(0.5, 15), Unit("m/s")] public float FullSpeed = 5.8f;
    /// <summary>How far from the back it hangs while the figure stands.</summary>
    [Range(0, 1.5), Unit("°")] public float Hangs = float.DegreesToRadians(10);
    /// <summary>How much farther it flies while the figure runs, and at the most.</summary>
    [Range(0, 3), Unit("°")] public float Flies = float.DegreesToRadians(60), FliesAtMost = float.DegreesToRadians(115);
    /// <summary>How far it flutters up and down, and to its sides.</summary>
    [Range(0, 0.5), Unit("°")] public float Flutter = float.DegreesToRadians(8), Swings = float.DegreesToRadians(7);
    /// <summary>How fast it flutters while the figure stands, and while it runs.</summary>
    [Range(0, 40)] public float Slow = 3, Fast = 17;

    // It flutters a little even in no wind, and swings slower than it flutters.
    private const float Softness = 12, LeastFlutter = 0.2f, SwingShare = 0.7f;

    private float _wind, _waves;

    protected override void OnUpdate(float delta)
    {
        if (!Walker.Exists) return;
        var velocity = Walker.Value.Velocity;
        var (run, fall) = ((velocity with { Y = 0 }).Length() / FullSpeed, MathF.Max(-velocity.Y, 0) / FullSpeed);
        _wind = float.Lerp(_wind, MathF.Min(run, 1) + fall, Smooth.Share(Softness, delta));
        var strength = MathF.Min(_wind, 1);
        _waves += delta * float.Lerp(Slow, Fast, strength);
        var up = MathF.Min(Hangs + Flies * _wind, FliesAtMost) + Flutter * MathF.Sin(_waves) * (LeastFlutter + strength);
        Entity.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromYawPitchRoll(Swings * MathF.Sin(SwingShare * _waves) * strength, -up, 0);
    }
}
