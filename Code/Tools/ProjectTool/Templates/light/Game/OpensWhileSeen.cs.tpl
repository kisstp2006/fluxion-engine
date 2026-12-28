namespace {{Namespace}};

/// <summary>Opens the two halves of a door a while after its stand is gone to, and shuts them when it is left.</summary>
public sealed class OpensWhileSeen : Script
{
    /// <summary>The half that turns about its left side.</summary>
    public Component<Transform3D> Left;
    /// <summary>The half that turns about its right side.</summary>
    public Component<Transform3D> Right;
    /// <summary>How far they open.</summary>
    [Range(0, 3), Unit("°")] public float Angle = float.DegreesToRadians(105);
    /// <summary>How long they stay shut.</summary>
    [Range(0, 5), Unit("s")] public float SecondsShut = 1;
    /// <summary>How long they take to open.</summary>
    [Range(0.1, 10), Unit("s")] public float Seconds = 2.5f;

    /// <summary>How far they are open, from 0 to 1.</summary>
    public float Open { get; private set; }

    private float _waited;

    protected override void OnUpdate(float delta)
    {
        var isSeen = Entity.GetScript<Stand>()!.IsSeen;
        _waited = isSeen ? _waited + delta : 0;
        Open = Math.Clamp(Open + (_waited > SecondsShut ? delta : isSeen ? 0 : -delta) / Seconds, 0, 1);
        // It begins slowly and comes to rest softly.
        var turned = Open * Open * (3 - 2 * Open) * Angle;
        Left.Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turned);
        Right.Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turned);
    }
}
