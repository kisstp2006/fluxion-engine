namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Renderer3D;

/// <summary>The blades of a fan, which take a while until they are as fast as they are to be, and are heard while they turn.</summary>
public sealed class Blades : Script
{
    /// <summary>What is heard of them.</summary>
    public Component<AudioPlayer> Sound;
    /// <summary>What is seen of the air they blow.</summary>
    public Component<Particles3D> Air;
    /// <summary>How fast they turn once they are on.</summary>
    [Range(0, 60), Unit("rad/s")] public float Speed = 24;
    /// <summary>How long it takes until they are that fast.</summary>
    [Range(0.1, 10), Unit("s")] public float Takes = 1.2f;

    private bool _isOn;
    private float _share, _volume;

    protected override void OnStart()
    {
        if (Sound.Exists) _volume = Sound.Value.VolumeDb;
    }

    [Connectable]
    public void Turn(bool isOn)
    {
        _isOn = isOn;
        if (Air.Exists) Air.Value.Emitting = isOn;
    }

    protected override void OnUpdate(float delta)
    {
        _share = Math.Clamp(_share + (_isOn ? delta : -delta) / Takes, 0, 1);
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Rotation = Quaternion.Normalize(place.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Speed * _share * delta));
        if (!Sound.Exists) return;
        Sound.Value.VolumeDb = _share == 0 ? -80 : _volume - 24 * (1 - _share);
        Sound.Value.Pitch = 0.7f + 0.3f * _share;
    }
}
