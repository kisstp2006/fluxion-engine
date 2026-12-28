namespace {{Namespace}};

/// <summary>Goes to and fro between where it stands and another place, softly, and waits at both. Whoever stands on it is carried by the
/// physics: it only needs a kinematic body beside this.</summary>
public sealed class Shuttle : Script
{
    /// <summary>The other place, from where it stands in the scene.</summary>
    [Unit("m")] public Vector3 Way = new(0, 3, 0);
    /// <summary>How long it is under way.</summary>
    [Range(0.5, 30), Unit("s")] public float TravelTime = 4;
    /// <summary>How long it waits at each end.</summary>
    [Range(0, 10), Unit("s")] public float WaitTime = 1.6f;

    private Vector3 _start;
    private float _time;

    /// <summary>How much of its way it has gone, nought to one.</summary>
    public float Share { get; private set; }

    protected override void OnStart() => _start = Entity.Get<Transform3D>().Value.Position;

    // The physics runs in fixed steps, and so does what carries somebody.
    protected override void OnFixedUpdate(float delta)
    {
        var oneWay = TravelTime + WaitTime;
        _time = (_time + delta) % (2 * oneWay);
        var isBack = _time > oneWay;
        var gone = Smooth.Step(Math.Clamp((isBack ? _time - oneWay : _time) / TravelTime, 0, 1));
        Share = isBack ? 1 - gone : gone;
        Entity.Get<Transform3D>().Value.Position = _start + Way * Share;
    }
}
