using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Follows the runner softly. It looks ahead to where the runner runs, and does not go up and down with each jump: only when the runner
/// stands higher or lower than before, or gets far from there. It never looks past the sides or the bottom of the ground.</summary>
public sealed class FollowCamera : Script
{
    /// <summary>Whom it follows.</summary>
    [PointsAt(typeof(Runner))] public Entity Runner;
    /// <summary>How far ahead it looks: where the runner will be in that time.</summary>
    [Unit("s"), Range(0, 2)] public float Ahead = 0.4f;
    /// <summary>About how long it takes to get to where it wants to look.</summary>
    [Unit("s"), Range(0.02, 2)] public float Slowness = 0.5f;
    /// <summary>How far above the runner's feet it looks.</summary>
    [Unit("px"), Range(-500, 500)] public float Above = 230;
    /// <summary>How far up in the air the runner gets before it goes along.</summary>
    [Unit("px"), Range(0, 1000)] public float FreeUp = 340;
    /// <summary>How far the runner falls before it goes along.</summary>
    [Unit("px"), Range(0, 1000)] public float FreeDown = 170;
    /// <summary>How long a shake is felt.</summary>
    [Unit("s"), Range(0.01, 2)] public float ShakeTime = 0.18f;
    /// <summary>How often a shake goes up and down.</summary>
    [Unit("1/s"), Range(1, 60)] public float ShakesASecond = 17;

    private Component<Transform2D> _transform;
    private Component<Camera2D> _camera;
    private Ground _ground = null!;
    private Body _body = null!;
    private Vector2 _speed;
    private float _floor, _shake;

    protected override void OnStart()
    {
        (_transform, _camera) = (Entity.Get<Transform2D>(), Entity.Get<Camera2D>());
        _ground = this.Need<Ground>();
        if (!Enabled) return;
        _body = Runner.GetScript<Body>()!;
        ref var camera = ref _camera.Value;
        camera.LimitLeft = _ground.Cells.X * _ground.TileSize;
        camera.LimitRight = camera.LimitLeft + _ground.Cells.Width * _ground.TileSize;
        camera.LimitBottom = _ground.Bottom * _ground.TileSize;
        Cut();
    }

    /// <summary>Is at the runner at once: what a connection in the scene asks for when the runner is put back.</summary>
    [Connectable]
    public void Cut()
    {
        _floor = _body.Seen.Y;
        (_transform.Value.Position, _speed) = (Wanted(), Vector2.Zero);
    }

    /// <summary>So many pixels up and down, and soon less.</summary>
    [Connectable]
    public void Shake(float strength) => _shake = strength;

    protected override void OnUpdate(float delta)
    {
        // A spring that comes to rest without swinging, however long the frame was.
        var firmness = 2 / Slowness;
        var (wanted, left) = (Wanted(), MathF.Exp(-firmness * delta));
        var away = _transform.Value.Position - wanted;
        var pull = (_speed + away * firmness) * delta;
        _speed = (_speed - pull * firmness) * left;
        _transform.Value.Position = wanted + (away + pull) * left;

        _shake *= MathF.Exp(-delta / ShakeTime);
        _camera.Value.Offset = new Vector2(0, _shake * MathF.Sin(MathF.Tau * ShakesASecond * (float)Time.Elapsed));
    }

    private Vector2 Wanted()
    {
        var place = _body.Seen;
        _floor = _body.IsOnFloor ? place.Y : Math.Clamp(_floor, place.Y - FreeDown, place.Y + FreeUp);
        var ahead = _body.Velocity.X * _ground.TileSize * Ahead;
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        // The camera stops at its limits by itself. It must not want to go past them either, or it would be late in coming back.
        return _camera.Value.Limited(new(place.X + ahead, _floor - Above), (right - left) / 2, (bottom - top) / 2);
    }
}
