using System.ComponentModel;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>What the player runs and jumps with. How it feels is said in tiles and seconds: how strong it is pulled down and how fast it
/// leaves the ground come out of those.</summary>
public sealed class Runner : Script, IStartsAgain
{
    /// <summary>It left the ground by its key.</summary>
    [Message] public readonly record struct Jumped(Vector2 Place);
    /// <summary>It came down, softly with a strength of nearly 0 and from high up with 1.</summary>
    [Message] public readonly record struct Landed(Vector2 Place, float Strength);

    /// <summary>How fast it runs.</summary>
    [Category("Running"), Unit("tiles/s"), Range(1, 20)] public float Speed = 7.5f;
    /// <summary>How long it takes from standing to its full speed.</summary>
    [Category("Running"), Unit("s"), Range(0.01, 1)] public float SpeedUpTime = 0.24f;
    /// <summary>How long it takes from its full speed to standing, when no key is held.</summary>
    [Category("Running"), Unit("s"), Range(0.01, 1)] public float SlowDownTime = 0.14f;
    /// <summary>How long it takes to stop when the key for the other way is held.</summary>
    [Category("Running"), Unit("s"), Range(0.01, 1)] public float TurnTime = 0.1f;
    /// <summary>How much of all that it can do in the air.</summary>
    [Category("Running"), Range(0, 1)] public float AirControl = 0.7f;

    /// <summary>How high it gets when the key is held to the top.</summary>
    [Category("Jumping"), Unit("tiles"), Range(0.5, 10)] public float JumpHeight = 3.2f;
    /// <summary>How long it takes to the top.</summary>
    [Category("Jumping"), Unit("s"), Range(0.1, 1)] public float RiseTime = 0.38f;
    /// <summary>How many times harder it is pulled down once the key is let go. A short press gets it as many times less high.</summary>
    [Category("Jumping"), Range(1, 10)] public float LetGoPull = 3;
    /// <summary>How many times harder it is pulled down while it falls: less floating.</summary>
    [Category("Jumping"), Range(1, 5)] public float FallPull = 1.6f;
    /// <summary>It never falls faster, so that one can see where to.</summary>
    [Category("Jumping"), Unit("tiles/s"), Range(5, 40)] public float MostFallSpeed = 17;

    /// <summary>How long after it ran off an edge it can still jump.</summary>
    [Category("Kindness"), Unit("s"), Range(0, 0.5)] public float LatePress = 0.1f;
    /// <summary>How long before it lands the key can be pressed for the next jump.</summary>
    [Category("Kindness"), Unit("s"), Range(0, 0.5)] public float EarlyPress = 0.12f;

    private float _sinceFloor, _sinceKey = float.MaxValue;
    private bool _isKeyJump;

    public Body Body { get; private set; } = null!;
    public Life Life { get; private set; } = null!;
    /// <summary>It came to the end of the level.</summary>
    public bool IsDone { get; set; }
    /// <summary>Where the player wants it to go, from -1, left, to 1, right.</summary>
    public float Wanted => Life.IsHurt || IsDone ? 0 : InputAction.Axis(Input.Actions["left"], Input.Actions["right"]);

    private float Pull => 2 * JumpHeight / (RiseTime * RiseTime);

    protected override void OnStart()
    {
        (Body, Life) = (Entity.GetScript<Body>()!, Entity.GetScript<Life>()!);
        // A body without ground has nothing to run on.
        Enabled = Body.Enabled;
    }

    public void StartAgain() => IsDone = false;

    protected override void OnFixedUpdate(float delta)
    {
        if (Life.IsHurt) return;
        Run(delta);
        _sinceFloor = Body.IsOnFloor ? 0 : _sinceFloor + delta;
        _sinceKey = !IsDone && Input.Actions["jump"].JustPressed ? 0 : _sinceKey + delta;
        if (_sinceKey <= EarlyPress && _sinceFloor <= LatePress)
        {
            Bounce(JumpHeight);
            _isKeyJump = true;
            Send(new Jumped(Entity.Get<Transform2D>().Value.Position));
        }
        else if (Body.IsOnFloor && !IsDone && Input.Actions["down"].JustPressed) Body.DropThrough();
        Fly(delta);
    }

    /// <summary>Sends it up, as high as is said, from wherever it is.</summary>
    public void Bounce(float height)
    {
        Body.Velocity.Y = -MathF.Sqrt(2 * Pull * height);
        (_sinceKey, _sinceFloor, _isKeyJump) = (float.MaxValue, float.MaxValue, false);
    }

    private void Run(float delta)
    {
        var wanted = Wanted * Speed;
        var speed = Body.Velocity.X;
        var time = wanted * speed < 0 ? TurnTime : MathF.Abs(wanted) > MathF.Abs(speed) ? SpeedUpTime : SlowDownTime;
        var most = Speed / time * delta * (Body.IsOnFloor ? 1 : AirControl);
        Body.Velocity.X = speed + Math.Clamp(wanted - speed, -most, most);
    }

    private void Fly(float delta)
    {
        var isLetGo = _isKeyJump && !Input.Actions["jump"].IsDown;
        var pull = Pull * (Body.Velocity.Y >= 0 ? FallPull : isLetGo ? LetGoPull : 1);
        var wasOnFloor = Body.IsOnFloor;
        // Half of the pull before it moves and half after it: so it gets exactly as high as is said.
        Fall(pull * delta / 2);
        var speed = Body.Velocity.Y;
        Body.Move(delta);
        if (!Body.IsOnFloor) Fall(pull * delta / 2);
        else if (!wasOnFloor) Send(new Landed(Entity.Get<Transform2D>().Value.Position, speed / MostFallSpeed));
    }

    private void Fall(float speed) => Body.Velocity.Y = MathF.Min(Body.Velocity.Y + speed, MostFallSpeed);
}
