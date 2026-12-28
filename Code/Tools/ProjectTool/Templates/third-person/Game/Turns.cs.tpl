namespace {{Namespace}};

/// <summary>Turns about an axis of its own for ever: a beam to walk on, the sails of a mill, the crown of the tower.</summary>
public sealed class Turns : Script
{
    /// <summary>What it turns about, as it sees it itself.</summary>
    public Vector3 Axis = Vector3.UnitY;
    /// <summary>How fast it turns: the other way below nought.</summary>
    [Range(-6.3, 6.3), Unit("°/s")] public float Speed = float.DegreesToRadians(20);
    /// <summary>Whether it stands still until <see cref="Begin"/> is called.</summary>
    public bool Waits;

    /// <summary>Has it turn from now on.</summary>
    [Connectable]
    public void Begin() => Waits = false;

    protected override void OnFixedUpdate(float delta)
    {
        if (Waits) return;
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.Normalize(place.Rotation * Quaternion.CreateFromAxisAngle(Vector3.Normalize(Axis), Speed * delta));
    }
}
