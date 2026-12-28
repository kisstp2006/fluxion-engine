namespace {{Namespace}};

/// <summary>Turns what it is on, with all that stands below it, and quicker once its stand is looked at.</summary>
public sealed class GoesRound : Script
{
    /// <summary>The stand it belongs to.</summary>
    public Entity Stand;
    /// <summary>How long it takes to go round once while nobody is there.</summary>
    [Range(1, 200), Unit("s")] public float Seconds = 60;
    /// <summary>How long it takes while its stand is looked at.</summary>
    [Range(1, 200), Unit("s")] public float SecondsSeen = 60;
    /// <summary>How soon it has its speed: how much is left after a second of what it lacks is e to the minus this.</summary>
    [Range(0.2, 10)] public float Quickness = 1;

    private float _speed;

    protected override void OnStart() => _speed = MathF.Tau / Seconds;

    protected override void OnUpdate(float delta)
    {
        var wanted = MathF.Tau / (Stand.GetScript<Stand>()!.IsSeen ? SecondsSeen : Seconds);
        _speed = float.Lerp(_speed, wanted, 1 - MathF.Exp(-Quickness * delta));
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.Normalize(place.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, _speed * delta));
    }
}
