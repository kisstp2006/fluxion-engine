using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Points from the edge of the picture to a hatch that gives a warning while it is out of sight.</summary>
public sealed class EdgeArrow : Script
{
    /// <summary>How far from the edge it is.</summary>
    [Unit("px"), Range(0, 500)] public float FromEdge = 58;
    /// <summary>How far it jumps towards the hatch.</summary>
    [Unit("px"), Range(0, 100)] public float Jumps = 10;

    private const float JumpsASecond = 3;

    private Hatch _hatch = null!;

    protected override void OnStart() => _hatch = Entity.Parent.GetScript<Hatch>()!;

    protected override void OnUpdate(float delta)
    {
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        var (from, to) = (new Vector2(left, top) + new Vector2(FromEdge), new Vector2(right, bottom) - new Vector2(FromEdge));
        var place = Vector2.Clamp(_hatch.Place, from, to);
        ref var sprite = ref Entity.Get<Sprite2D>().Value;
        sprite.Visible = _hatch.IsWarning && place != _hatch.Place;
        if (!sprite.Visible) return;
        var way = Vector2.Normalize(_hatch.Place - place);
        ref var transform = ref Entity.Get<Transform2D>().Value;
        transform.Rotation = MathF.Atan2(way.Y, way.X);
        transform.Position = place - _hatch.Place + way * Jumps * MathF.Sin(MathF.Tau * JumpsASecond * (float)Time.Elapsed);
    }
}
