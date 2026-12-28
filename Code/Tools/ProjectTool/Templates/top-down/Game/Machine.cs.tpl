using System.ComponentModel;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>What the player drives. It rolls and glides a little, and dashes through critters when it is told to.</summary>
public sealed class Machine : Script, IStartsAgain
{
    /// <summary>It dashed off.</summary>
    [Message] public readonly record struct Dashed(Vector2 Place);
    /// <summary>It took a heart that lay there.</summary>
    [Message] public readonly record struct TookHeart(Vector2 Place);
    /// <summary>It took what makes its shots stronger.</summary>
    [Message] public readonly record struct TookBolt(Vector2 Place);

    /// <summary>How fast it rolls.</summary>
    [Category("Rolling"), Unit("tiles/s"), Range(1, 20)] public float Speed = 5.4f;
    /// <summary>How long it takes from standing to its full speed.</summary>
    [Category("Rolling"), Unit("s"), Range(0.01, 2)] public float SpeedUpTime = 0.16f;
    /// <summary>How long it glides on when no key is held.</summary>
    [Category("Rolling"), Unit("s"), Range(0.01, 2)] public float GlideTime = 0.3f;

    /// <summary>How far a dash takes it.</summary>
    [Category("Dash"), Unit("tiles"), Range(0.5, 10)] public float DashLength = 3.4f;
    /// <summary>How long a dash takes. Nothing can hurt it for that long and a little longer.</summary>
    [Category("Dash"), Unit("s"), Range(0.05, 1)] public float DashTime = 0.2f;
    /// <summary>How long it rests before it can dash again.</summary>
    [Category("Dash"), Unit("s"), Range(0, 5)] public float RestTime = 0.8f;

    private const float SafeAfterDash = 0.12f;

    private Component<RigidBody2D> _body;
    private Life _life = null!;
    private Arena _arena = null!;
    private Vector2 _start, _dashWay = Vector2.UnitX;
    private float _dashing, _resting;

    public bool IsDashing => _dashing > 0;
    /// <summary>How far it has rested from its last dash: at 1 it can dash again.</summary>
    public float Rested => Math.Clamp(1 - _resting / RestTime, 0, 1);
    /// <summary>In pixels a second.</summary>
    public Vector2 Velocity => _body.Value.LinearVelocity;
    public Vector2 Place => Entity.Get<Transform2D>().Value.Position;

    protected override void OnStart()
    {
        (_body, _life, _start) = (Entity.Get<RigidBody2D>(), Entity.GetScript<Life>()!, Place);
        _arena = this.Need<Arena>();
    }

    public void StartAgain()
    {
        Entity.Get<Transform2D>().Value.Position = _start;
        (_body.Value.LinearVelocity, _dashing, _resting) = (Vector2.Zero, 0, 0);
    }

    /// <summary>Pushes it, as its own shots do and what hits it.</summary>
    [Connectable]
    public void Push(Vector2 way, float strength) => _body.Value.LinearVelocity += way * strength;

    /// <summary>Tells the others that it took something that lay there.</summary>
    public void Take(bool isHeart)
    {
        if (isHeart) Send(new TookHeart(Place));
        else Send(new TookBolt(Place));
    }

    protected override void OnFixedUpdate(float delta)
    {
        var wasDashing = IsDashing;
        _resting -= delta;
        _dashing -= delta;
        var wanted = _life.IsOver ? Vector2.Zero : InputAction.Vector(Input.Actions["left"], Input.Actions["right"], Input.Actions["up"], Input.Actions["down"]);
        if (wanted != Vector2.Zero && !IsDashing) _dashWay = Vector2.Normalize(wanted);
        if (Input.Actions["dash"].JustPressed && _resting <= 0 && !_life.IsOver) Dash();
        ref var velocity = ref _body.Value.LinearVelocity;
        if (IsDashing) velocity = _dashWay * DashLength / DashTime * _arena.TileSize;
        else
        {
            // A dash ends where it ends, and it rolls on from there.
            if (wasDashing) velocity = _dashWay * Speed * _arena.TileSize;
            Roll(ref velocity, wanted * Speed * _arena.TileSize, delta);
        }
    }

    private void Dash()
    {
        (_dashing, _resting) = (DashTime, DashTime + RestTime);
        _life.BeSafe(DashTime + SafeAfterDash);
        Send(new Dashed(Place));
    }

    private void Roll(ref Vector2 velocity, Vector2 wanted, float delta)
    {
        var time = wanted == Vector2.Zero ? GlideTime : SpeedUpTime;
        var most = Speed * _arena.TileSize / time * delta;
        var change = wanted - velocity;
        velocity = change.Length() <= most ? wanted : velocity + Vector2.Normalize(change) * most;
    }
}
