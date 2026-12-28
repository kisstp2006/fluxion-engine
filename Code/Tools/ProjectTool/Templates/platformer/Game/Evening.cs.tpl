using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Lets it get evening on its picture: the farther the runner has come, the more it has its late colour.</summary>
public sealed class Evening : Script
{
    /// <summary>What it is tinted with at the end of the level. At the beginning it is as it stands in the scene.</summary>
    public Color Late = Color.White;
    /// <summary>How far it goes down until then, as the sun does.</summary>
    [Unit("px"), Range(0, 1000)] public float Sinks;

    private Level _level = null!;
    private Color _early;
    private float _height;

    protected override void OnStart()
    {
        _level = this.Need<Level>();
        (_early, _height) = (Entity.Get<Sprite2D>().Value.Tint, Entity.Get<Transform2D>().Value.Y);
    }

    protected override void OnUpdate(float delta)
    {
        Entity.Get<Sprite2D>().Value.Tint = Color.Mix(_early, Late, _level.WayDone);
        if (Sinks > 0) Entity.Get<Transform2D>().Value.Y = _height + Sinks * _level.WayDone;
    }
}
