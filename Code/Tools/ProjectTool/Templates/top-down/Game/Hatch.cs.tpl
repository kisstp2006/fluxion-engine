using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A hole in the ground that critters climb out of. It gives a warning first: its lid rattles and glows.</summary>
public sealed class Hatch : Script, IStartsAgain
{
    /// <summary>It begins to rattle: something is coming.</summary>
    [Message] public readonly record struct Warned(Vector2 Place);
    /// <summary>Its lid slides open.</summary>
    [Message] public readonly record struct Opened(Vector2 Place);

    /// <summary>The lid, which slides aside.</summary>
    [PointsAt(typeof(Sprite2D))] public Entity Lid;
    /// <summary>What is there only during the warning, such as a red light.</summary>
    public Entity Warning;
    /// <summary>How long it warns before it opens.</summary>
    [Unit("s"), Range(0, 10)] public float WarnTime = 1.3f;
    /// <summary>How long the lid takes to slide.</summary>
    [Unit("s"), Range(0.05, 5)] public float SlideTime = 0.3f;
    /// <summary>How long it waits from one critter to the next.</summary>
    [Unit("s"), Range(0.05, 5)] public float Between = 0.5f;
    /// <summary>Where the lid is when it is open.</summary>
    public Vector2 Slides = new(58, 6);
    /// <summary>How far the lid jumps about while it rattles.</summary>
    [Unit("px"), Range(0, 20)] public float Rattle = 2;

    private readonly Queue<AssetId> _inside = [];
    private Waves _waves = null!;
    private float _wait, _open;

    /// <summary>It rattles, and is still shut.</summary>
    public bool IsWarning { get; private set; }
    public Vector2 Place => Entity.Get<Transform2D>().Value.Position;

    protected override void OnStart()
    {
        _waves = this.Need<Waves>();
        StartAgain();
    }

    public void StartAgain()
    {
        _inside.Clear();
        Warning.Enabled = IsWarning = false;
        // As if the last one had come out long ago: it is shut.
        _wait = -Between;
    }

    /// <summary>A critter of this scene shall come out as soon as it can.</summary>
    public void Expect(AssetId critter)
    {
        _inside.Enqueue(critter);
        if (_open > 0 || IsWarning) return;
        (IsWarning, Warning.Enabled, _wait) = (true, true, WarnTime);
        Send(new Warned(Place));
    }

    protected override void OnFixedUpdate(float delta)
    {
        _wait -= delta;
        if (IsWarning && _wait <= 0)
        {
            (IsWarning, Warning.Enabled, _wait) = (false, false, SlideTime);
            Send(new Opened(Place));
        }
        else if (!IsWarning && _wait <= 0 && _inside.TryDequeue(out var critter))
        {
            _wait = Between;
            _waves.LetOut(critter, Place);
        }
        var isShut = IsWarning || _inside.Count == 0 && _wait <= -Between;
        _open = Math.Clamp(_open + (isShut ? -delta : delta) / SlideTime, 0, 1);
    }

    protected override void OnUpdate(float delta)
    {
        var slid = _open * _open * (3 - 2 * _open);
        var jump = IsWarning ? new Vector2(Randomness.Range(-Rattle, Rattle), Randomness.Range(-Rattle, Rattle)) : Vector2.Zero;
        Lid.Get<Transform2D>().Value.Position = Slides * slid + jump;
    }
}
