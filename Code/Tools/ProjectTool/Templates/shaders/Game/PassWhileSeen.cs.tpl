namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Lays a pass over the whole picture while the camera is at the stand it is on. A pass of no strength is not drawn and costs
/// nothing, so all of them can wait on the camera.</summary>
public sealed class PassWhileSeen : Script
{
    /// <summary>The camera, which has the passes.</summary>
    public Component<PicturePasses3D> Passes;
    /// <summary>Which of them, counted from 0.</summary>
    [Range(0, 7)] public int Which;
    /// <summary>How long it takes to come and to go.</summary>
    [Range(0.05, 3), Unit("s")] public float Seconds = 0.5f;

    private Stand? _stand;
    // The strength it gave last, or 0 where it gives none.
    private float _given;

    protected override void OnStart() => _stand = Entity.GetScript<Stand>();

    protected override void OnUpdate(float delta)
    {
        ref var strength = ref Passes.Value.Passes[Which].Strength;
        if (_stand is { IsSeen: true }) strength = _given = MathF.Min(strength + delta / Seconds, 1);
        // Where the strength is no more what was given here, another stand has the pass now, and it is let go of.
        else if (_given > 0 && strength == _given) strength = _given = MathF.Max(_given - delta / Seconds, 0);
        else _given = 0;
    }

    protected override void OnStop()
    {
        if (_given > 0 && Passes.Exists) Passes.Value.Passes[Which].Strength = 0;
    }
}
