namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Physics3D;

/// <summary>The figure the player moves: it runs where the stick points as the camera sees it, turns toward its way, and jumps. How it
/// looks while it does is <see cref="Gait"/>'s. The keys are the project's actions, so another key is a change of its settings.</summary>
public sealed class Hero : Script
{
    /// <summary>What it is seen through: forward is away from this.</summary>
    public Component<Transform3D> Camera;

    /// <summary>How fast it runs with the key held, or the stick pushed all the way.</summary>
    [Category("Running"), Range(0, 15), Unit("m/s")] public float RunSpeed = 5.8f;
    /// <summary>How quickly it is as fast as it is to be, and how quickly it stops.</summary>
    [Category("Running"), Range(1, 100), Unit("m/s²")] public float Quickness = 34;
    /// <summary>How much of that is left to it in the air.</summary>
    [Category("Running"), Range(0, 1)] public float AirControl = 0.5f;
    /// <summary>How fast it turns toward its way.</summary>
    [Category("Running"), Range(1, 30)] public float Turning = 12;

    /// <summary>How high its feet come while the key is held. Let go of early, it is a small jump.</summary>
    [Category("Jumping"), Range(0, 5), Unit("m")] public float JumpHeight = 1.7f;
    /// <summary>What pulls it down on its way up.</summary>
    [Category("Jumping"), Range(1, 60), Unit("m/s²")] public float Gravity = 23;
    /// <summary>How many times as hard it is pulled once it falls, or the key is let go of: more is less like the moon.</summary>
    [Category("Jumping"), Range(1, 4)] public float FallsHarder = 1.6f;
    /// <summary>How long after it ran over an edge it can still jump.</summary>
    [Category("Jumping"), Range(0, 0.5), Unit("s")] public float LateJump = 0.11f;
    /// <summary>How long before it lands the key may be pressed already.</summary>
    [Category("Jumping"), Range(0, 0.5), Unit("s")] public float EarlyJump = 0.14f;
    /// <summary>It never falls faster than this, however deep it falls.</summary>
    [Category("Jumping"), Range(1, 60), Unit("m/s")] public float FastestFall = 22;

    // Asked to fall farther than this in a step, and gone less than such a share of it, something holds it.
    private const float LeastFall = 0.05f, HeldShare = 0.1f;

    private float _sinceAsked = float.MaxValue, _sinceFloor;
    private bool _isRising, _isThrown, _rests;

    protected override void OnFixedUpdate(float delta)
    {
        ref var body = ref Entity.Get<CharacterBody3D>().Value;
        Run(ref body, delta);
        JumpOrFall(ref body, delta);

        var (height, fall) = (Entity.Get<Transform3D>().Value.Position.Y, -body.Velocity.Y * delta);
        Entity.MoveAndSlide();
        var fallen = height - Entity.Get<Transform3D>().Value.Position.Y;
        // Between two steep rocks it neither stands nor falls: out of there it can jump as from a floor.
        var isHeld = fall > LeastFall && fallen < fall * HeldShare;
        if (isHeld) (body.Velocity.Y, _sinceFloor) = (0, 0);
        if (isHeld || body.OnFloor) (_isRising, _isThrown) = (false, false);
    }

    /// <summary>Has it stand still, whatever is pressed, or listen again.</summary>
    [Connectable]
    public void Rest(bool rests) => _rests = rests;

    /// <summary>Throws it so many metres up, as a spring does.</summary>
    public void Throw(float height)
    {
        Entity.Get<CharacterBody3D>().Value.Velocity.Y = MathF.Sqrt(2 * Gravity * height);
        (_isThrown, _sinceFloor) = (true, LateJump);
    }

    private void Run(ref CharacterBody3D body, float delta)
    {
        var actions = Input.Actions;
        var asked = _rests ? Vector2.Zero : InputAction.Vector(actions["left"], actions["right"], actions["forward"], actions["back"]);
        var seenFrom = Camera.Value;
        var ahead = Vector3.Normalize(seenFrom.Forward with { Y = 0 });
        var wanted = (seenFrom.Right * asked.X - ahead * asked.Y) * RunSpeed;

        var level = body.Velocity with { Y = 0 };
        var missing = wanted - level;
        var change = Quickness * (body.OnFloor ? 1 : AirControl) * delta;
        level = missing.Length() <= change ? wanted : level + Vector3.Normalize(missing) * change;
        body.Velocity = level with { Y = body.Velocity.Y };

        if (Transform3D.Facing(wanted, Vector3.UnitY) is not { } way) return;
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.Slerp(place.Rotation, way, Smooth.Share(Turning, delta));
    }

    private void JumpOrFall(ref CharacterBody3D body, float delta)
    {
        var jump = Input.Actions["jump"];
        _sinceAsked = jump.JustPressed && !_rests ? 0 : _sinceAsked + delta;
        _sinceFloor = body.OnFloor ? 0 : _sinceFloor + delta;
        if (_sinceAsked <= EarlyJump && _sinceFloor <= LateJump && !_isRising && !_isThrown)
        {
            body.Velocity.Y = MathF.Sqrt(2 * Gravity * JumpHeight);
            (_isRising, _sinceAsked) = (true, float.MaxValue);
            return;
        }
        var isLight = body.Velocity.Y > 0 && (jump.IsDown || _isThrown);
        body.Velocity.Y = body.OnFloor && !_isThrown ? 0 : MathF.Max(body.Velocity.Y - Gravity * (isLight ? 1 : FallsHarder) * delta, -FastestFall);
    }
}
