using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Reddens the edges of the picture when the machine is hurt, and a little all the while it has only one heart left. It belongs to the camera, whose
/// second picture pass it makes stronger and weaker.</summary>
public sealed class RedEdges : Script
{
    /// <summary>Whose life it is.</summary>
    [PointsAt(typeof(Life))] public Entity Machine;
    /// <summary>How long they stay red after a hit.</summary>
    [Unit("s"), Range(0.05, 5)] public float FadeTime = 0.45f;
    /// <summary>How red they are with one heart left.</summary>
    [Range(0, 1)] public float WithOneLeft = 0.45f;
    /// <summary>How often a second they get redder and paler then, like a heart that beats.</summary>
    [Unit("1/s"), Range(0, 10)] public float BeatsASecond = 1.1f;

    private const int Pass = 1;

    private Life _life = null!;
    private float _red;

    protected override void OnStart() => _life = Machine.GetScript<Life>()!;

    [Connectable]
    public void Show() => _red = 1;

    protected override void OnUpdate(float delta)
    {
        _red *= MathF.Exp(-delta / FadeTime);
        var beat = _life.Left == 1 ? WithOneLeft * (0.6f + 0.4f * MathF.Sin(MathF.Tau * BeatsASecond * (float)Time.Elapsed)) : 0;
        Entity.Get<PicturePasses2D>().Value.Passes[Pass].Strength = MathF.Max(_red, beat);
    }
}
