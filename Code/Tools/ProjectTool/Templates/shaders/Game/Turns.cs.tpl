namespace {{Namespace}};

/// <summary>Turns what it is on, always as fast. What stands below it in the scene's tree goes round with it.</summary>
public sealed class Turns : Script
{
    /// <summary>What it turns about, of its own axes.</summary>
    public Vector3 Axis = Vector3.UnitY;
    /// <summary>How long it takes to go round once; below 0 it goes the other way round, and at 0 it stands still.</summary>
    [Range(-120, 120), Unit("s")] public float Seconds = 20;

    protected override void OnUpdate(float delta)
    {
        if (Seconds == 0 || Axis == Vector3.Zero) return;
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.Normalize(place.Rotation * Quaternion.CreateFromAxisAngle(Vector3.Normalize(Axis), MathF.Tau * delta / Seconds));
    }
}
