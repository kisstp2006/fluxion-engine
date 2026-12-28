namespace {{Namespace}};

/// <summary>A hop with a turn, for joy. It only moves how the figure looks: where it runs to stays the player's.</summary>
public sealed class Cheer : Script
{
    /// <summary>What hops: a thing between the body and all that is seen of it.</summary>
    public Component<Transform3D> Looks;
    /// <summary>How long one hop takes.</summary>
    [Range(0.1, 3), Unit("s")] public float Takes = 0.55f;
    /// <summary>How high it is.</summary>
    [Range(0, 2), Unit("m")] public float Height = 0.32f;

    private float _left;

    /// <summary>In the scene, this is connected to the lights that are found, and to the tower.</summary>
    /// <param name="times">How many hops it is.</param>
    [Connectable]
    public void Hop(int times = 1) => _left = times;

    protected override void OnUpdate(float delta)
    {
        if (_left <= 0 || !Looks.Exists) return;
        _left = MathF.Max(_left - delta / Takes, 0);
        // How much of this hop is still to come.
        var share = _left % 1;
        ref var looks = ref Looks.Value;
        looks.Position = new Vector3(0, Height * 4 * share * (1 - share), 0);
        looks.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * Smooth.Step(share));
    }
}
