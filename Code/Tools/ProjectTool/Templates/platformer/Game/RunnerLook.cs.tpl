using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Shows what the runner does: chooses its animation and the side it looks to.</summary>
public sealed class RunnerLook : Script
{
    /// <summary>A foot comes down.</summary>
    [Message] public readonly record struct Stepped(Vector2 Place);
    /// <summary>It turns round while it runs, and its feet slide.</summary>
    [Message] public readonly record struct Slid(Vector2 Place);

    /// <summary>Faster than this up or down it rises or falls. Between the two it is at the top of its jump.</summary>
    [Unit("tiles/s"), Range(0, 20)] public float TopSpeed = 4;
    /// <summary>Slower than this it stands.</summary>
    [Unit("tiles/s"), Range(0, 5)] public float StandSpeed = 0.5f;
    /// <summary>How long it is seen landing.</summary>
    [Unit("s"), Range(0, 1)] public float LandTime = 0.09f;
    /// <summary>However slowly it runs, its feet go no slower than this share of their full speed.</summary>
    [Range(0.05, 1)] public float SlowestFeet = 0.35f;
    /// <summary>How far before it the foot is that slides when it turns round.</summary>
    [Unit("px"), Range(0, 200)] public float SlideAhead = 34;

    // The frames of "run" in which a foot comes down.
    private const int NearFoot = 1, FarFoot = 5;

    private Runner _runner = null!;
    private Component<AnimatedSprite2D> _picture;
    private string _shown = "";
    private float _landing;

    private Vector2 Place => _runner.Entity.Get<Transform2D>().Value.Position;

    protected override void OnStart()
    {
        _runner = Entity.Parent.GetScript<Runner>()!;
        _picture = Entity.Get<AnimatedSprite2D>();
        _runner.Entity.Connect((Entity _, in Runner.Landed _) => _landing = LandTime);
        // The way home is to the right.
        _runner.Entity.Connect((Entity _, in Life.Returned _) => _picture.Value.FlipX = false);
        Entity.Connect((Entity _, in AnimatedSprite2D.FrameChanged _) => Step());
    }

    protected override void OnUpdate(float delta)
    {
        _landing -= delta;
        var speed = MathF.Abs(_runner.Body.Velocity.X);
        Show(Choose(speed));
        // The feet are as fast as the runner is.
        _picture.Value.Speed = _shown == "run" ? MathF.Max(speed / _runner.Speed, SlowestFeet) : 1;
        if (_runner.Wanted != 0) _picture.Value.FlipX = _runner.Wanted < 0;
    }

    private string Choose(float speed)
    {
        var body = _runner.Body;
        if (_runner.Life.IsHurt) return "hurt";
        if (!body.IsOnFloor) return body.Velocity.Y < -TopSpeed ? "up" : body.Velocity.Y < TopSpeed ? "top" : "fall";
        if (_runner.IsDone) return "cheer";
        if (_runner.Wanted * body.Velocity.X < 0) return "turn";
        if (speed > StandSpeed) return "run";
        return _landing > 0 ? "land" : "stand";
    }

    /// <summary>Begins an animation once. Asked for again, one that has come to its end would begin anew.</summary>
    private void Show(string animation)
    {
        if (animation == _shown) return;
        _shown = animation;
        _picture.Play(animation);
        if (animation == "turn") Send(new Slid(Place + new Vector2(MathF.CopySign(SlideAhead, _runner.Body.Velocity.X), 0)));
    }

    private void Step()
    {
        if (_shown == "run" && _picture.Value.Frame is NearFoot or FarFoot) Send(new Stepped(Place));
    }
}
