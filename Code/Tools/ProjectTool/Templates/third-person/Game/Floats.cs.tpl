namespace {{Namespace}};

/// <summary>Turns slowly, and goes a little up and down, as what waits to be taken does.</summary>
public sealed class Floats : Script
{
    /// <summary>How fast it turns.</summary>
    [Range(0, 10), Unit("°/s")] public float TurnSpeed = float.DegreesToRadians(95);
    /// <summary>How far it goes up and down.</summary>
    [Range(0, 1), Unit("m")] public float Height = 0.12f;
    /// <summary>How long it takes to be up again.</summary>
    [Range(0.1, 20), Unit("s")] public float Takes = 3;

    private Vector3 _middle;

    protected override void OnStart() => _middle = Entity.Get<Transform3D>().Value.Position;

    protected override void OnUpdate(float delta)
    {
        var time = (float)Time.Elapsed;
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, TurnSpeed * time);
        place.Position = _middle + Height * MathF.Sin(MathF.Tau * time / Takes) * Vector3.UnitY;
    }
}
