using System.ComponentModel;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A wind-up critter. It climbs out of a hatch, goes the shortest way to the machine round all walls, keeps apart from the others, and hurts the
/// machine when it touches it. What it is like stands in its scene.</summary>
public sealed class Critter : Script
{
    /// <summary>How many points it brings.</summary>
    [Range(0, 1000)] public int Points = 10;
    /// <summary>What color its tin has, for the bits that it falls into.</summary>
    public Color Tin = Color.White;

    /// <summary>How fast it goes.</summary>
    [Category("Going"), Unit("tiles/s"), Range(0.1, 20)] public float Speed = 4;
    /// <summary>How long it takes from standing to its full speed, and to turn.</summary>
    [Category("Going"), Unit("s"), Range(0.01, 3)] public float SpeedUpTime = 0.25f;
    /// <summary>How far it swings to the left and the right of its way.</summary>
    [Category("Going"), Unit("°"), Range(0, 80)] public float Weave;
    /// <summary>How long it takes to climb out of the hatch.</summary>
    [Category("Going"), Unit("s"), Range(0, 3)] public float ClimbTime = 0.45f;

    /// <summary>How near it wants to get to the machine once it sees it. With 0 it goes right up to it.</summary>
    [Category("Distances"), Unit("tiles"), Range(0, 20)] public float StayAway;
    /// <summary>How far it keeps from the other critters.</summary>
    [Category("Distances"), Unit("tiles"), Range(0, 5)] public float Apart = 1;
    /// <summary>How near the machine is when it is touched, from middle to middle.</summary>
    [Category("Distances"), Unit("tiles"), Range(0, 5)] public float Touch = 0.62f;

    /// <summary>How hard a shot knocks it back.</summary>
    [Category("Blows"), Unit("px/s"), Range(0, 2000)] public float KnockedBack = 150;
    /// <summary>How hard it pushes the machine away when it hurts it.</summary>
    [Category("Blows"), Unit("px/s"), Range(0, 2000)] public float Pushes = 520;

    /// <summary>How often a second it swings to one side and back.</summary>
    private const float WeavesASecond = 0.9f;
    /// <summary>Within how many tiles it leaves the way from tile to tile and goes straight at the machine, if it sees it.</summary>
    private const float Near = 3;

    private Component<RigidBody2D> _body;
    private Machine _machine = null!;
    private Arena _arena = null!;
    private WayField _ways = null!;
    private float _age, _weaveStart;

    /// <summary>From 0 deep in the hatch to 1 on the ground.</summary>
    public float Climbed => ClimbTime == 0 ? 1 : Math.Min(_age / ClimbTime, 1);
    /// <summary>It stands still while something else of it has to be done, such as to spit.</summary>
    public bool Rests { get; set; }
    public Vector2 Place => Entity.Get<Transform2D>().Value.Position;
    /// <summary>From it to the machine, in tiles.</summary>
    public Vector2 ToMachine => (_machine.Place - Place) / _arena.TileSize;
    public bool SeesMachine => _arena.CanSee(Place, _machine.Place);

    protected override void OnStart()
    {
        (_machine, _arena, _ways) = (this.Need<Machine>(), this.Need<Arena>(), this.Need<WayField>());
        _body = Entity.Get<RigidBody2D>();
        _weaveStart = Randomness.Range(0, MathF.Tau);
    }

    /// <summary>What a hit calls, by a connection in its scene.</summary>
    [Connectable]
    public void KnockBack(Vector2 way) => _body.Value.LinearVelocity += way * KnockedBack;

    protected override void OnFixedUpdate(float delta)
    {
        _age += delta;
        var way = Climbed < 1 || Rests ? Vector2.Zero : WayToGo() + AwayFromOthers();
        if (way.Length() > 1) way = Vector2.Normalize(way);
        ref var velocity = ref _body.Value.LinearVelocity;
        velocity += (way * Speed * _arena.TileSize - velocity) * MathF.Min(delta / SpeedUpTime, 1);
        if (Climbed == 1 && ToMachine.Length() < Touch) HurtMachine();
    }

    private Vector2 WayToGo()
    {
        var to = ToMachine;
        var sees = to.Length() < MathF.Max(Near, StayAway) && SeesMachine;
        if (!sees) return Turned(_ways.WayFrom(Place), Weave * MathF.Sin(MathF.Tau * WeavesASecond * _age + _weaveStart));
        // One that keeps its distance goes back when the machine comes nearer.
        return Vector2.Normalize(to) * Math.Clamp(to.Length() - StayAway, -1, 1);
    }

    private Vector2 AwayFromOthers()
    {
        var push = Vector2.Zero;
        foreach (var other in World.AllScripts<Critter>())
        {
            var from = (Place - other.Place) / _arena.TileSize;
            if (from.Length() is > 0 and var far && far < Apart) push += from / far * (1 - far / Apart);
        }
        return push;
    }

    private void HurtMachine()
    {
        var way = ToMachine == Vector2.Zero ? Vector2.UnitX : Vector2.Normalize(ToMachine);
        if (!_machine.Entity.GetScript<Life>()!.Lose(1, way)) return;
        _machine.Push(way, Pushes);
        _body.Value.LinearVelocity = -way * Pushes;
    }

    private static Vector2 Turned(Vector2 way, float degrees) => Vector2.Transform(way, Matrix3x2.CreateRotation(float.DegreesToRadians(degrees)));
}
