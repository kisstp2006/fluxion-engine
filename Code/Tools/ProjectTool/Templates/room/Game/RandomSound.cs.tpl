namespace {{Namespace}};

using Fluxion.Plugins.Audio;

/// <summary>Plays one of the sounds below it, never the same one twice in a row, so that steps do not sound like a machine.</summary>
public sealed class RandomSound : Script
{
    /// <summary>How much higher or lower a sound may be each time.</summary>
    [Range(0, 0.5)] public float PitchChange = 0.06f;
    /// <summary>How much louder it is where it is asked to be loud.</summary>
    [Range(0, 24), Unit("dB")] public float LouderBy = 5;

    private readonly List<(Component<AudioPlayer> Player, float Volume)> _sounds = [];
    private int _last = -1;

    protected override void OnStart()
    {
        foreach (var child in Entity.Children)
            if (child.TryGet<AudioPlayer>(out var player)) _sounds.Add((player, player.Value.VolumeDb));
    }

    [Connectable]
    public void Play(bool isLoud = false)
    {
        if (_sounds.Count == 0) return;
        // Any but the last one: it is stepped over.
        var next = Random.Shared.Next(_last < 0 ? _sounds.Count : Math.Max(_sounds.Count - 1, 1));
        if (_last >= 0 && next >= _last && _sounds.Count > 1) next++;
        _last = next;
        var (player, volume) = _sounds[next];
        player.Value.VolumeDb = isLoud ? volume + LouderBy : volume;
        player.Value.Pitch = 1 + PitchChange * (Random.Shared.NextSingle() * 2 - 1);
        player.Value.Play();
    }
}
