namespace {{Namespace}};

/// <summary>Shuts the eyes for a moment now and then.</summary>
public sealed class Blinks : Script
{
    /// <summary>How long it is from one time to the next.</summary>
    [Range(0.5, 20), Unit("s")] public float Every = 3.4f;
    /// <summary>How long they are shut.</summary>
    [Range(0.02, 1), Unit("s")] public float ShutFor = 0.13f;
    /// <summary>How high they are while they are shut, of how high they are open.</summary>
    [Range(0.01, 1)] public float Shut = 0.12f;

    protected override void OnUpdate(float delta) => Entity.Get<Transform3D>().Value.Scale.Y = (float)Time.Elapsed % Every < ShutFor ? Shut : 1;
}
