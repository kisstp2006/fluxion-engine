using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The long shadow that the last sun gives a thing. It falls as those of the walls do, fades with the sun, and at night it is gone.</summary>
public sealed class SunShadow : Script
{
    /// <summary>For how long shadows of walls its picture is as long as it should be, in tiles.</summary>
    private const float UsualLength = 2.17f;

    private Dusk _dusk = null!;
    private float _alpha;

    protected override void OnStart()
    {
        (_dusk, _alpha) = (this.Need<Dusk>(), Entity.Get<Sprite2D>().Value.Tint.A);
        if (!Enabled) return;
        ref var place = ref Entity.Get<Transform2D>().Value;
        (place.Rotation, place.ScaleX) = (MathF.Atan2(_dusk.Shadows.Y, _dusk.Shadows.X), place.ScaleX * _dusk.Shadows.Length() / UsualLength);
    }

    protected override void OnUpdate(float delta) => Entity.Get<Sprite2D>().Value.Tint.A = _alpha * (1 - _dusk.Night);
}
