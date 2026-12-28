namespace {{Namespace}};

/// <summary>Throws the figure into the air when it comes down on it, and swings until it is still again.</summary>
public sealed class SpringPad : Script
{
    /// <summary>It threw somebody. In the scene, this is connected to its sound.</summary>
    [Message] public readonly record struct Sprung;

    /// <summary>What is pressed and pulled: its foot stands still, and the cushion lies on its top.</summary>
    public Component<Transform3D> Coil, Cushion;
    /// <summary>How high it throws.</summary>
    [Range(0, 20), Unit("m")] public float Height = 5;

    // How stiff it is, and how soon it is still again.
    private const float Stiffness = 330, Damping = 9;
    // Somebody presses it so far, and it comes up so fast. It never gets shorter or longer than this, of how long it is.
    private const float Pressed = -0.42f, ComesUp = 9, Shortest = -0.6f, Longest = 0.9f;

    private float _coil, _cushion, _stretch, _speed;

    protected override void OnStart() => (_coil, _cushion) = (Coil.Value.Scale.Y, Cushion.Value.Position.Y);

    /// <summary>In the scene, this is connected to the space over the cushion.</summary>
    [Connectable]
    public void Push(Entity body)
    {
        if (body.GetScript<Hero>() is not { } hero) return;
        hero.Throw(Height);
        (_stretch, _speed) = (Pressed, ComesUp);
        Send(new Sprung());
    }

    protected override void OnUpdate(float delta)
    {
        _speed += (-_stretch * Stiffness - _speed * Damping) * delta;
        _stretch = Math.Clamp(_stretch + _speed * delta, Shortest, Longest);
        Coil.Value.Scale.Y = _coil * (1 + _stretch);
        Cushion.Value.Position.Y = _cushion + _coil * _stretch;
    }
}
