namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Physics3D;

/// <summary>Throws the balls below it in the scene's tree, one after the other, from the camera to where one aims. The longer the button is
/// held, the harder.</summary>
public sealed class Thrower : Script
{
    /// <summary>From where they are thrown.</summary>
    public Entity Eye;
    /// <summary>Where they are thrown to.</summary>
    public Entity Mark;
    /// <summary>What is heard as one is thrown.</summary>
    public Component<AudioPlayer> Sound;
    /// <summary>Where a hand would be, seen from the eye.</summary>
    [Unit("m")] public Vector3 Hand = new(0.3f, -0.35f, -0.5f);
    /// <summary>How fast a ball goes that was hardly held, and one that was held as long as counts.</summary>
    [Range(1, 60), Unit("m/s")] public float Slowest = 9, Fastest = 26;
    /// <summary>How long it can be held for a harder throw.</summary>
    [Range(0.1, 5), Unit("s")] public float Longest = 0.9f;
    /// <summary>Who moves the mouse farther than this with the button down looks round, and does not throw.</summary>
    [Range(0, 200), Unit("px")] public float Steady = 14;

    private int _next;
    private Vector2 _from;
    private float _held;
    private bool _isAiming;

    protected override void OnUpdate(float delta)
    {
        var button = Input.Actions["throw"];
        if (button.JustPressed) (_from, _held, _isAiming) = (Input.Mouse.Position, 0, true);
        if (!_isAiming) return;
        _held = MathF.Min(_held + delta, Longest);
        var force = _held / Longest;
        var isSteady = Vector2.Distance(Input.Mouse.Position, _from) <= Steady;
        _isAiming = button.IsDown && isSteady;
        Mark.GetScript<Aim>()!.Force = _isAiming ? force : 0;
        if (!button.IsDown && isSteady) Throw(Mark.GetScript<Aim>()!.Point, float.Lerp(Slowest, Fastest, force));
    }

    private void Throw(Vector3 to, float speed)
    {
        if (Entity.GetScript<Experiment>() is { IsGoingBack: true }) return;
        var balls = Entity.Children;
        var ball = balls[_next++ % balls.Count];
        var from = Eye.ToWorld(Hand);
        ball.SetWorldPlace(from, Eye.WorldRotation);
        var way = to - from;
        var takes = way.Length() / speed;
        ref var body = ref ball.Get<RigidBody3D>().Value;
        body.Kind = BodyKind3D.Dynamic;
        // It falls on its way, so it is thrown as much higher.
        body.LinearVelocity = way / takes - World.Module<PhysicsWorld3D>().Gravity * takes / 2;
        body.AngularVelocity = Vector3.Transform(-Vector3.UnitX, Eye.WorldRotation) * speed;
        if (Sound.Exists) Sound.Value.Play();
    }
}
