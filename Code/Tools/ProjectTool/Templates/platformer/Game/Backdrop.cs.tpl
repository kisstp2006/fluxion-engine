using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A picture far behind the level, which goes on to both sides without an end. The farther away it is, the less it moves.</summary>
public sealed class Backdrop : Script
{
    /// <summary>0 is as near as the level, and 1 is so far away that it never moves.</summary>
    [Range(0, 1)] public float Distance = 0.8f;
    /// <summary>How fast it goes by itself, as clouds do.</summary>
    [Unit("px/s"), Range(-200, 200)] public float Drift;
    /// <summary>How wide the picture is before it begins again.</summary>
    [Unit("px"), Range(16, 16384)] public float PictureWidth = 2048;
    /// <summary>Where the camera is when the picture is seen where it stands in the scene.</summary>
    [Unit("px")] public Vector2 SeenFrom = new(960, 1284);

    private float _height;

    protected override void OnStart() => _height = Entity.Get<Transform2D>().Value.Y;

    protected override void OnUpdate(float delta)
    {
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        var camera = new Vector2(left + right, top + bottom) / 2;
        var moved = (camera - SeenFrom) * Distance + new Vector2(Drift * (float)Time.Elapsed, 0);
        // It is only as wide as what is seen, and shows the part of the picture that is there.
        ref var sprite = ref Entity.Get<Sprite2D>().Value;
        sprite.Width = right - left;
        sprite.Region.U0 = (left - moved.X) / PictureWidth;
        sprite.Region.U1 = (right - moved.X) / PictureWidth;
        Entity.Get<Transform2D>().Value.Position = new(camera.X, _height + moved.Y);
    }
}
