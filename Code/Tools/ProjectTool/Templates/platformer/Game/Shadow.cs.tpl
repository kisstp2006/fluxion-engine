using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The shadow of the body it belongs to. It lies on whatever is below, smaller and fainter the higher the body is above that: so one
/// sees where a jump will end.</summary>
public sealed class Shadow : Script
{
    /// <summary>From this high up nothing is seen of it.</summary>
    [Unit("tiles"), Range(0.5, 20)] public float Highest = 6;

    private Body _body = null!;
    private Ground _ground = null!;
    private Color _color;

    protected override void OnStart()
    {
        _body = Entity.Parent.GetScript<Body>()!;
        _ground = this.Need<Ground>();
        _color = Entity.Get<Sprite2D>().Value.Tint;
    }

    protected override void OnUpdate(float delta)
    {
        var below = _body.FloorBelow(Highest).Height * _ground.TileSize - _body.Seen.Y;
        var share = 1 - below / (Highest * _ground.TileSize);
        ref var sprite = ref Entity.Get<Sprite2D>().Value;
        sprite.Visible = share > 0;
        if (!sprite.Visible) return;
        sprite.Tint = _color.WithAlpha(_color.A * share);
        ref var transform = ref Entity.Get<Transform2D>().Value;
        (transform.Y, transform.ScaleX, transform.ScaleY) = (below, share, share);
    }
}
