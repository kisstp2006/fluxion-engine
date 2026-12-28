using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Makes a critter spit at the machine from afar. It stops and swells first, so that one sees it coming.</summary>
public sealed class Spitter : Script
{
    /// <summary>It begins to swell.</summary>
    [Message] public readonly record struct Swelled();
    /// <summary>It spat from here.</summary>
    [Message] public readonly record struct Spat(Vector2 Place, Vector2 Way);

    /// <summary>What it spits: the name of the shots in the scene of the game.</summary>
    public string ShotsName = "Spit";
    /// <summary>The picture that swells, if one shall.</summary>
    [PointsAt(typeof(Transform2D))] public Entity Body;
    /// <summary>How long it waits from one to the next.</summary>
    [Unit("s"), Range(0.2, 20)] public float Every = 2.4f;
    /// <summary>How long it swells before it spits.</summary>
    [Unit("s"), Range(0.05, 5)] public float SwellTime = 0.6f;
    /// <summary>How far away the machine may be.</summary>
    [Unit("tiles"), Range(1, 30)] public float Reach = 8;
    /// <summary>How much larger it gets.</summary>
    [Range(0, 1)] public float Swelling = 0.2f;
    /// <summary>How far before its middle the spit leaves its mouth, and how far above the ground.</summary>
    public Vector2 Mouth = new(34, 14);

    private Critter _critter = null!;
    private Shots? _shots;
    private float _wait, _swelled;

    protected override void OnStart()
    {
        _critter = Entity.GetScript<Critter>()!;
        _shots = World.AllScripts<Shots>().FirstOrDefault(shots => shots.Entity.Name == ShotsName);
        // Not all at the same time.
        _wait = Every * Randomness.Range(0.4f, 1);
    }

    protected override void OnFixedUpdate(float delta)
    {
        _wait -= delta;
        if (_critter.Rests) Swell(delta);
        else if (_wait <= 0 && _critter.Climbed == 1 && _critter.ToMachine.Length() < Reach && _critter.SeesMachine)
        {
            (_critter.Rests, _swelled) = (true, 0);
            Send(new Swelled());
        }
        if (Body.IsNone) return;
        ref var body = ref Body.Get<Transform2D>().Value;
        body.ScaleX = body.ScaleY = 1 + Swelling * _swelled * _swelled;
    }

    private void Swell(float delta)
    {
        _swelled += delta / SwellTime;
        if (_swelled < 1) return;
        (_critter.Rests, _swelled, _wait) = (false, 0, Every);
        var way = Vector2.Normalize(_critter.ToMachine);
        var from = _critter.Place - new Vector2(0, Mouth.Y);
        _shots?.Fire(from, way, Mouth.X);
        Send(new Spat(from + way * Mouth.X, way));
    }
}
