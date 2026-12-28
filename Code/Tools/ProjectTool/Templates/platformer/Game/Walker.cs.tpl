using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Walks to and fro, and turns at walls and where the ground ends. It hurts who runs into it, and is squashed by who jumps on it.</summary>
public sealed class Walker : Script, IStartsAgain
{
    /// <summary>The runner came down on it.</summary>
    [Message] public readonly record struct Squashed(Vector2 Place);

    /// <summary>How fast it walks.</summary>
    [Unit("tiles/s"), Range(0, 10)] public float Speed = 1.7f;
    /// <summary>How high the runner is sent up from its back.</summary>
    [Unit("tiles"), Range(0, 10)] public float BounceHeight = 2;
    /// <summary>How high it is sent up when the key for jumping is held.</summary>
    [Unit("tiles"), Range(0, 10)] public float HighBounceHeight = 3.8f;
    /// <summary>How long it lies there squashed.</summary>
    [Unit("s"), Range(0, 5)] public float LieTime = 0.6f;
    /// <summary>How much faster it falls with each second in the air.</summary>
    [Unit("tiles/s2"), Range(1, 100)] public float Pull = 40;
    /// <summary>What is seen of it, drawn looking to the right.</summary>
    public Component<AnimatedSprite2D> Picture;

    private Ground _ground = null!;
    private Body _body = null!;
    private Touch _touch = null!;
    private Vector2 _start;
    private int _way = -1;

    public bool IsSquashed { get; private set; }

    protected override void OnStart()
    {
        _ground = this.Need<Ground>();
        _body = Entity.GetScript<Body>()!;
        _touch = Entity.GetScript<Touch>()!;
        if (Enabled) _start = _body.Place;
    }

    public void StartAgain()
    {
        _body.Stop(_start);
        (IsSquashed, _way) = (false, -1);
        Picture.Entity.Get<Sprite2D>().Value.Visible = true;
        Picture.Play("walk");
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (IsSquashed) return;
        if (_body.HitsWall || _body.IsOnFloor && !HasGroundAhead()) _way = -_way;
        _body.Velocity = new(_way * Speed, _body.Velocity.Y + Pull * delta);
        _body.Move(delta);
        Picture.Value.FlipX = _way < 0;

        if (_touch.IsFromAbove) BeSquashed();
        else if (_touch.IsTouched) _touch.Runner.Life.BeHurt();
    }

    private bool HasGroundAhead()
    {
        var ahead = _body.Place.X + _way * _body.Size.X / 2;
        return _ground.Holds((int)MathF.Floor(ahead), (int)MathF.Round(_body.Place.Y));
    }

    private async void BeSquashed()
    {
        IsSquashed = true;
        _touch.Runner.Bounce(Input.Actions["jump"].IsDown ? HighBounceHeight : BounceHeight);
        Picture.Play("flat");
        Send(new Squashed(Entity.Get<Transform2D>().Value.Position));
        await Wait(LieTime);
        // The level may have begun again since.
        if (IsSquashed) Picture.Entity.Get<Sprite2D>().Value.Visible = false;
    }
}
