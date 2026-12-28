using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>How many hits a thing stands. The machine has one, and so has each critter.</summary>
public sealed class Life : Script, IStartsAgain
{
    /// <summary>It was hit. Way says from where to where, with a length of 1.</summary>
    [Message] public readonly record struct Hit(Vector2 Place, Vector2 Way);
    /// <summary>That was the last hit it could stand. Way is where that came from.</summary>
    [Message] public readonly record struct Ended(Vector2 Place, Vector2 Way);
    /// <summary>It has so many hits left now, more or fewer than before.</summary>
    [Message] public readonly record struct Changed(int Left);

    /// <summary>How many hits it stands.</summary>
    [Range(1, 100)] public int Most = 5;
    /// <summary>How long nothing can hurt it after a hit.</summary>
    [Unit("s"), Range(0, 5)] public float SafeTime = 1.3f;

    private float _safe;

    public int Left { get; private set; }
    public bool IsOver => Left <= 0;
    public bool IsSafe => _safe > 0;

    private Vector2 Place => Entity.Get<Transform2D>().Value.Position;

    protected override void OnStart() => StartAgain();

    protected override void OnFixedUpdate(float delta) => _safe -= delta;

    public void StartAgain()
    {
        (Left, _safe) = (Most, 0);
        Send(new Changed(Left));
    }

    /// <summary>Nothing can hurt it for so long.</summary>
    public void BeSafe(float seconds) => _safe = MathF.Max(_safe, seconds);

    /// <summary>Takes hits from it, unless it is safe.</summary>
    /// <returns>Whether it was hurt.</returns>
    public bool Lose(int hits, Vector2 way)
    {
        if (IsOver || IsSafe) return false;
        Left = Math.Max(Left - hits, 0);
        BeSafe(SafeTime);
        Send(new Changed(Left));
        Send(new Hit(Place, way));
        if (IsOver) Send(new Ended(Place, way));
        return true;
    }

    /// <summary>Gives hits back to it, up to the most it can have.</summary>
    public void Gain(int hits)
    {
        if (IsOver) return;
        Left = Math.Min(Left + hits, Most);
        Send(new Changed(Left));
    }
}
