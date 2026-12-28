namespace {{Namespace}};

/// <summary>Turns what it is on to one side and to the other, without an end.</summary>
public sealed class Sways : Script
{
    /// <summary>What it turns about, of its own axes.</summary>
    public Vector3 Axis = Vector3.UnitY;
    /// <summary>How far it turns to each side.</summary>
    [Range(0, 3.14159), Unit("°")] public float Angle = 0.5f;
    /// <summary>How long it takes to go to both sides once.</summary>
    [Range(0.1, 60), Unit("s")] public float Seconds = 6;

    private Quaternion _middle;
    private float _time;

    protected override void OnStart() => _middle = Entity.Get<Transform3D>().Value.Rotation;

    protected override void OnUpdate(float delta)
    {
        _time = (_time + delta) % Seconds;
        var angle = Angle * MathF.Sin(MathF.Tau * _time / Seconds);
        Entity.Get<Transform3D>().Value.Rotation = _middle * Quaternion.CreateFromAxisAngle(Vector3.Normalize(Axis), angle);
    }
}
