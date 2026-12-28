using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The lights of the machine tell how it is: they go out with a dash and come back until it can dash again, and they have another color while its shots
/// are stronger.</summary>
public sealed class MachineLights : Script
{
    /// <summary>It can dash again.</summary>
    [Message] public readonly record struct Ready();

    /// <summary>Whose lights they are.</summary>
    [PointsAt(typeof(Machine))] public Entity Machine;
    /// <summary>What color they have.</summary>
    public Color Usual = new(0.6f, 0.97f, 1);
    /// <summary>What color they have while the shots are stronger.</summary>
    public Color Stronger = new(1, 0.85f, 0.1f);
    /// <summary>For how long they blink before that is over.</summary>
    [Unit("s"), Range(0, 10)] public float BlinkTime = 2;
    /// <summary>How often a second they blink then.</summary>
    [Unit("1/s"), Range(0, 30)] public float BlinksASecond = 5;

    private Machine _machine = null!;
    private Gun _gun = null!;
    private Life _life = null!;
    private bool _wasReady = true;

    protected override void OnStart() => (_machine, _gun, _life) = (Machine.GetScript<Machine>()!, Machine.GetScript<Gun>()!, Machine.GetScript<Life>()!);

    protected override void OnUpdate(float delta)
    {
        var isReady = _machine.Rested == 1;
        if (isReady && !_wasReady) Send(new Ready());
        _wasReady = isReady;

        var isBlinkedAway = _gun.StrongLeft < BlinkTime && MathF.Sin(MathF.Tau * BlinksASecond * _gun.StrongLeft) < 0;
        var color = _gun.StrongLeft > 0 && !isBlinkedAway ? Stronger : Usual;
        // Darker and darker, and at once quite bright when it is ready.
        color.A = _life.IsOver ? 0 : isReady ? 1 : 0.6f * _machine.Rested;
        Entity.Get<Sprite2D>().Value.Tint = color;
    }
}
