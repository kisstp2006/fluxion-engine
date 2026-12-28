namespace {{Namespace}};

/// <summary>Says when the runner comes to its thing. Coins, flags, the door and all others that wait for the runner have one.</summary>
public sealed class Touch : Script
{
    /// <summary>The runner has come. It has to go away before this is said again.</summary>
    [Message] public readonly record struct Touched;

    /// <summary>How large the box is that the runner has to come into.</summary>
    [Unit("tiles")] public Vector2 Size = new(0.8f);
    /// <summary>Where the middle of that box is, from the thing's own place.</summary>
    [Unit("tiles")] public Vector2 Middle;

    private Ground _ground = null!;

    public Runner Runner { get; private set; } = null!;
    /// <summary>Whether the runner is there now.</summary>
    public bool IsTouched { get; private set; }

    protected override void OnStart()
    {
        _ground = this.Need<Ground>();
        Runner = this.Need<Runner>();
    }

    protected override void OnFixedUpdate(float delta)
    {
        var wasTouched = IsTouched;
        IsTouched = !Runner.Life.IsHurt && Runner.Body.Touches(_ground.PlaceOf(Entity) + Middle, Size);
        if (IsTouched && !wasTouched) Send(new Touched());
    }

    /// <summary>Whether the runner comes down on it, rather than running into it.</summary>
    public bool IsFromAbove => IsTouched && Runner.Body.Velocity.Y > 0 && Runner.Body.Place.Y < _ground.PlaceOf(Entity).Y + Middle.Y + Size.Y / 4;
}
