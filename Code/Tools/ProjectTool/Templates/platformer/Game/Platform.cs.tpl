namespace {{Namespace}};

/// <summary>Goes to and fro between two places and takes along whoever stands on it.</summary>
public sealed class Platform : Script, IStartsAgain
{
    /// <summary>Where it goes to, from where it stands in the scene.</summary>
    [Unit("tiles")] public Vector2 Way = new(5, 0);
    /// <summary>How long it is on its way there.</summary>
    [Unit("s"), Range(0.2, 20)] public float TravelTime = 2.6f;
    /// <summary>How long it waits at each end.</summary>
    [Unit("s"), Range(0, 10)] public float RestTime = 0.6f;
    /// <summary>How wide it is.</summary>
    [Unit("tiles"), Range(0.5, 20)] public float Width = 3;

    private Ground _ground = null!;
    private Vector2 _start, _place;
    private float _time;

    public Vector2 Velocity { get; private set; }
    public float Top => _place.Y;
    public float Left => _place.X - Width / 2;
    public float Right => _place.X + Width / 2;

    protected override void OnStart()
    {
        _ground = this.Need<Ground>();
        if (Enabled) _start = _place = _ground.PlaceOf(Entity);
    }

    public void StartAgain() => _time = 0;

    protected override void OnFixedUpdate(float delta)
    {
        _time += delta;
        var step = PlaceAt(_time) - _place;
        _place += step;
        Velocity = step / delta;
        _ground.Put(Entity, _place);
        foreach (var body in World.AllScripts<Body>())
            if (body.StandsOn == this) body.Carry(step);
    }

    private Vector2 PlaceAt(float time)
    {
        var leg = RestTime + TravelTime;
        var along = Math.Clamp((time % leg - RestTime) / TravelTime, 0, 1);
        // It speeds up and slows down softly.
        along = along * along * (3 - 2 * along);
        var isOnWayBack = (int)(time / leg) % 2 == 1;
        return _start + Way * (isOnWayBack ? 1 - along : along);
    }
}
