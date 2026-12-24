namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Physics3D;

/// <summary>Is heard when it hits something, the louder the faster it was. In the scene, the message that its collider touches
/// another is connected to <see cref="Knock"/>.</summary>
public sealed class Knocks : Script
{
    public Component<AudioPlayer> Sound;
    /// <summary>Slower than this it is not heard.</summary>
    [Range(0, 5), Unit("m/s")] public float Quietest = 0.6f;
    /// <summary>As fast as this it is as loud as its sound is.</summary>
    [Range(0.1, 20), Unit("m/s")] public float Loudest = 5;
    /// <summary>How much quieter the quietest knock is.</summary>
    [Range(0, 40), Unit("dB")] public float QuieterBy = 18;

    private float _speed, _volume;

    protected override void OnStart()
    {
        if (Sound.Exists) _volume = Sound.Value.VolumeDb;
    }

    // How fast it was before it was stopped.
    protected override void OnFixedUpdate(float delta) => _speed = MathF.Max(Entity.Get<RigidBody3D>().Value.LinearVelocity.Length(), _speed * 0.8f);

    [Connectable]
    public void Knock()
    {
        if (!Sound.Exists || _speed < Quietest) return;
        var force = MathF.Min((_speed - Quietest) / (Loudest - Quietest), 1);
        Sound.Value.VolumeDb = _volume - QuieterBy * (1 - force);
        Sound.Value.Play();
        _speed = 0;
    }
}
