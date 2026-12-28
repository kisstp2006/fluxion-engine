using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A single thing far behind the level, which so moves less than the level does. Give it the distance of the picture it stands on.</summary>
public sealed class FarThing : Script
{
    /// <summary>0 is as near as the level, and 1 is so far away that it never moves.</summary>
    [Range(0, 1)] public float Distance = 0.8f;
    /// <summary>Where the camera is when the thing is seen where it stands in the scene.</summary>
    [Unit("px")] public Vector2 SeenFrom = new(960, 1284);

    private Vector2 _place;

    protected override void OnStart() => _place = Entity.Get<Transform2D>().Value.Position;

    protected override void OnUpdate(float delta)
    {
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        var camera = new Vector2(left + right, top + bottom) / 2;
        Entity.Get<Transform2D>().Value.Position = _place + (camera - SeenFrom) * Distance;
    }
}
