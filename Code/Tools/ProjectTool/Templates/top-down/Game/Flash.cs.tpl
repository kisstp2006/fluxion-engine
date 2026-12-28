using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Lights up for a moment when it is told to. It is a copy of the picture that is added to it.</summary>
public sealed class Flash : Script
{
    /// <summary>How long it is seen.</summary>
    [Unit("s"), Range(0.01, 3)] public float SeenTime = 0.12f;
    /// <summary>How often a second it blinks while the life it belongs to is safe. With 0 it does not.</summary>
    [Unit("1/s"), Range(0, 30)] public float BlinksASecond;
    /// <summary>Whose life that is. With none it does not blink.</summary>
    [PointsAt(typeof(Life))] public Entity Blinks;

    private float _left;

    [Connectable]
    public void Show() => _left = 1;

    protected override void OnUpdate(float delta)
    {
        _left = MathF.Max(_left - delta / SeenTime, 0);
        if (BlinksASecond > 0 && Blinks.GetScript<Life>() is { IsSafe: true, IsOver: false } && MathF.Sin(MathF.Tau * BlinksASecond * (float)Time.Elapsed) > 0)
            _left = MathF.Max(_left, 0.5f);
        ref var sprite = ref Entity.Get<Sprite2D>().Value;
        (sprite.Visible, sprite.Tint.A) = (_left > 0, _left);
    }
}
