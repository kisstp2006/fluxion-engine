namespace {{Namespace}};

using Fluxion.Plugins.Audio;

/// <summary>Plays the sounds below it in turn, each time a little higher or lower, so that no two steps sound the same.</summary>
public sealed class Steps : Script
{
    /// <summary>How much higher or lower one may be.</summary>
    [Range(0, 0.5)] public float Variety = 0.08f;

    private int _next;

    [Connectable]
    public void Play()
    {
        if (Entity.Children.Count == 0) return;
        _next %= Entity.Children.Count;
        ref var sound = ref Entity.Children[_next++].Get<AudioPlayer>().Value;
        sound.Pitch = 1 + Variety * (2 * Random.Shared.NextSingle() - 1);
        sound.Play();
    }
}
