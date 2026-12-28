using Fluxion.Plugins.Audio;

namespace {{Namespace}};

/// <summary>Plays the sound beside it a little higher each time it is asked to again soon: one critter after the other makes a tune.</summary>
public sealed class RisingSound : Script
{
    /// <summary>How soon it has to be asked again.</summary>
    [Unit("s"), Range(0, 5)] public float Soon = 0.8f;
    /// <summary>How many half tones higher each is than the one before.</summary>
    [Range(0, 12)] public int HalfTones = 2;
    /// <summary>After how many it gets no higher.</summary>
    [Range(0, 24)] public int Most = 6;
    /// <summary>How many half tones it is higher or lower by chance, so that it does not sound the same each time.</summary>
    [Range(0, 12)] public float Stray;

    private double _last = double.MinValue;
    private int _times;

    [Connectable]
    public void Play()
    {
        _times = Time.Elapsed - _last < Soon ? Math.Min(_times + 1, Most) : 0;
        _last = Time.Elapsed;
        var player = Entity.Get<AudioPlayer>();
        player.Value.Pitch = MathF.Pow(2, (_times * HalfTones + Randomness.Range(-Stray, Stray)) / 12);
        player.Value.Play();
    }
}
