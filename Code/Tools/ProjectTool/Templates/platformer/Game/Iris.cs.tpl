using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A dark cover over all that is seen, with a round hole in it: the hole closes around the runner when it is hurt, and opens again
/// where it is put back. It belongs to the camera.</summary>
public sealed class Iris : Script
{
    /// <summary>Whom the hole is around.</summary>
    [PointsAt(typeof(Runner))] public Entity Runner;
    /// <summary>How long it takes to close. The runner should be held no shorter, by the Hurt Time of its Life.</summary>
    [Unit("s"), Range(0.05, 3)] public float CloseTime = 0.6f;
    /// <summary>How long it takes to open.</summary>
    [Unit("s"), Range(0.05, 3)] public float OpenTime = 0.6f;
    /// <summary>How far above the runner's feet the middle of the hole is.</summary>
    [Unit("px"), Range(-200, 200)] public float Above = 60;

    /// <summary>How large the hole is in the picture, from its middle to its edge: as a share of the picture's width.</summary>
    private const float HoleShare = 0.4f;
    /// <summary>How far the cover goes on past what is seen, for when the camera shakes.</summary>
    private const float Past = 64;

    private float _open;
    private int _way = 1;

    [Connectable]
    public void Close() => _way = -1;

    /// <summary>It is closed at once, and opens.</summary>
    [Connectable]
    public void Open() => (_open, _way) = (0, 1);

    protected override void OnUpdate(float delta)
    {
        _open = Math.Clamp(_open + _way * delta / (_way > 0 ? OpenTime : CloseTime), 0, 1);
        ref var sprite = ref Entity.Get<Sprite2D>().Value;
        sprite.Visible = _open < 1;
        if (!sprite.Visible) return;
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        var seen = new Vector2(right - left, bottom - top);
        var hole = Runner.GetScript<Body>()!.Seen - new Vector2(0, Above) - Entity.Parent.Get<Transform2D>().Value.Position;
        // It is slow while it is small. A hole as large as from corner to corner lets everything be seen.
        var pictureWidth = MathF.Max(seen.Length() * _open * _open / HoleShare, 1);
        // The cover stays where it is, and the picture on it is made larger or smaller: past the picture's edge its edge goes on.
        (sprite.Width, sprite.Height) = (seen.X + 2 * Past, seen.Y + 2 * Past);
        var (from, to) = ((-seen / 2 - new Vector2(Past) - hole) / pictureWidth, (seen / 2 + new Vector2(Past) - hole) / pictureWidth);
        sprite.Region = new(0.5f + from.X, 0.5f + from.Y, 0.5f + to.X, 0.5f + to.Y);
    }
}
