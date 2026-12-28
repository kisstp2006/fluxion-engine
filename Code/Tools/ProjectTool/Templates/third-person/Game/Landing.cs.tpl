namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Renderer3D;

/// <summary>Is heard and seen when the figure comes down: the harder it lands, the louder it is, and the more dust flies. It is on the
/// sound.</summary>
public sealed class Landing : Script
{
    /// <summary>The dust round its feet.</summary>
    public Component<Particles3D> Dust;
    /// <summary>Slower than this it comes down without a sound.</summary>
    [Range(0, 10), Unit("m/s")] public float Softest = 3;
    /// <summary>As fast as this it is as loud, and the dust is as large, as they are in the scene.</summary>
    [Range(1, 40), Unit("m/s")] public float Hardest = 17;
    /// <summary>How much quieter the softest landing is.</summary>
    [Range(0, 40), Unit("dB")] public float QuieterBy = 14;
    /// <summary>How large the dust of the softest landing is, of how large it is in the scene.</summary>
    [Range(0, 1)] public float LeastDust = 0.35f;

    private float _volume, _dust;

    protected override void OnStart()
    {
        _volume = Entity.Get<AudioPlayer>().Value.VolumeDb;
        if (Dust.Exists) _dust = Dust.Value.Size;
    }

    /// <summary>In the scene, this is connected to <see cref="Gait"/>.</summary>
    [Connectable]
    public void Land(float speed)
    {
        if (speed < Softest) return;
        var force = MathF.Min((speed - Softest) / (Hardest - Softest), 1);
        ref var sound = ref Entity.Get<AudioPlayer>().Value;
        sound.VolumeDb = _volume - QuieterBy * (1 - force);
        sound.Play();
        if (!Dust.Exists) return;
        Dust.Value.Size = _dust * float.Lerp(LeastDust, 1, force);
        Dust.Value.Emitting = true;
    }
}
