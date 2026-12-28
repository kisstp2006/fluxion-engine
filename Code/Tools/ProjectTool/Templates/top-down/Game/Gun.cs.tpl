using System.ComponentModel;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Shoots while the player holds the button, and more and wider for a while when it was made stronger.</summary>
public sealed class Gun : Script, IStartsAgain
{
    /// <summary>A shot left the barrel at this place.</summary>
    [Message] public readonly record struct Fired(Vector2 Place, Vector2 Way);

    /// <summary>What flies.</summary>
    [PointsAt(typeof(Shots))] public Entity Shots;
    /// <summary>How many shots it fires in a second.</summary>
    [Unit("1/s"), Range(0.5, 30)] public float ShotsASecond = 7;
    /// <summary>How far a shot may stray to each side.</summary>
    [Unit("°"), Range(0, 45)] public float Stray = 2.5f;
    /// <summary>How far before the middle of the machine the barrel ends.</summary>
    [Unit("px"), Range(0, 200)] public float Barrel = 44;
    /// <summary>How hard each shot pushes the machine back.</summary>
    [Unit("px/s"), Range(0, 500)] public float KickBack = 45;

    /// <summary>How many fly at once while it is stronger.</summary>
    [Category("Stronger"), Range(1, 9)] public int StrongShots = 3;
    /// <summary>How far they fly apart from each other.</summary>
    [Category("Stronger"), Unit("°"), Range(0, 45)] public float StrongSpread = 9;

    private Aim _aim = null!;
    private Machine _machine = null!;
    private Shots _shots = null!;
    private float _wait;

    /// <summary>For how many seconds it is still stronger.</summary>
    public float StrongLeft { get; private set; }

    protected override void OnStart() => (_aim, _machine, _shots) = (Entity.GetScript<Aim>()!, Entity.GetScript<Machine>()!, Shots.GetScript<Shots>()!);

    public void StartAgain() => (StrongLeft, _wait) = (0, 0);

    public void Strengthen(float seconds) => StrongLeft = MathF.Max(StrongLeft, seconds);

    protected override void OnFixedUpdate(float delta)
    {
        (StrongLeft, _wait) = (StrongLeft - delta, _wait - delta);
        if (!_aim.Shoots || _wait > 0) return;
        _wait = 1 / ShotsASecond;
        var count = StrongLeft > 0 ? StrongShots : 1;
        for (var shot = 0; shot < count; shot++)
            _shots.Fire(_aim.Eye, Turned(_aim.Way, (shot - (count - 1) / 2f) * StrongSpread + Randomness.Range(-Stray, Stray)), Barrel);
        _machine.Push(-_aim.Way, KickBack);
        Send(new Fired(_aim.Eye + _aim.Way * Barrel, _aim.Way));
    }

    private static Vector2 Turned(Vector2 way, float degrees) => Vector2.Transform(way, Matrix3x2.CreateRotation(float.DegreesToRadians(degrees)));
}
