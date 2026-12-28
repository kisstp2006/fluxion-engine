using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Follows the machine softly and looks ahead to where the player aims. It never looks past the edges of the garden.</summary>
public sealed class FollowCamera : Script
{
    /// <summary>Whom it follows.</summary>
    [PointsAt(typeof(Machine))] public Entity Machine;
    /// <summary>How far it looks ahead when the player aims at the edge of the picture.</summary>
    [Unit("px"), Range(0, 1000)] public float Ahead = 170;
    /// <summary>About how long it takes to get to where it wants to look.</summary>
    [Unit("s"), Range(0.02, 2)] public float Slowness = 0.32f;
    /// <summary>How long a push or a shake is felt.</summary>
    [Unit("s"), Range(0.01, 2)] public float ShakeTime = 0.16f;
    /// <summary>How often a shake goes to and fro.</summary>
    [Unit("1/s"), Range(1, 60)] public float ShakesASecond = 15;

    private Component<Transform2D> _transform;
    private Component<Camera2D> _camera;
    private Machine _machine = null!;
    private Aim _aim = null!;
    private Vector2 _speed, _pushed;
    private float _shake;

    protected override void OnStart()
    {
        (_transform, _camera) = (Entity.Get<Transform2D>(), Entity.Get<Camera2D>());
        (_machine, _aim) = (Machine.GetScript<Machine>()!, Machine.GetScript<Aim>()!);
        var arena = this.Need<Arena>();
        ref var camera = ref _camera.Value;
        (camera.LimitLeft, camera.LimitTop) = (arena.Cells.X * arena.TileSize, arena.Cells.Y * arena.TileSize);
        (camera.LimitRight, camera.LimitBottom) = (camera.LimitLeft + arena.Cells.Width * arena.TileSize, camera.LimitTop + arena.Cells.Height * arena.TileSize);
        _transform.Value.Position = Wanted();
    }

    /// <summary>Pushes it that way for a moment, so many pixels at most.</summary>
    [Connectable]
    public void Push(Vector2 way, float strength) => _pushed = way * strength;

    /// <summary>So many pixels to and fro, and soon less.</summary>
    [Connectable]
    public void Shake(float strength) => _shake = MathF.Max(_shake, strength);

    protected override void OnUpdate(float delta)
    {
        // A spring that comes to rest without swinging, however long the frame was.
        var firmness = 2 / Slowness;
        var (wanted, left) = (Wanted(), MathF.Exp(-firmness * delta));
        var away = _transform.Value.Position - wanted;
        var pull = (_speed + away * firmness) * delta;
        _speed = (_speed - pull * firmness) * left;
        _transform.Value.Position = wanted + (away + pull) * left;

        var lasts = MathF.Exp(-delta / ShakeTime);
        (_pushed, _shake) = (_pushed * lasts, _shake * lasts);
        var turn = MathF.Tau * ShakesASecond * (float)Time.Elapsed;
        // Not the same to the side as up and down, or it would go along a line.
        _camera.Value.Offset = _pushed + _shake * new Vector2(MathF.Sin(turn), MathF.Sin(turn * 1.3f));
    }

    private Vector2 Wanted()
    {
        var place = World.Module<Transforms2D>().Stepped(Machine.Id, Machine.Get<Transform2D>().Value, Time.Alpha).Position;
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        // The camera stops at its limits by itself. It must not want to go past them either, or it would be late in coming back.
        return _camera.Value.Limited(place + _aim.Way * _aim.Far * Ahead, (right - left) / 2, (bottom - top) / 2);
    }
}
