namespace {{Namespace}};

using Fluxion.Plugins.Audio;

/// <summary>Plays a soft note as the camera sets out for a stand, for neighbours another one each, and a low one on the way back.</summary>
public sealed class ArrivalSound : Script
{
    public Component<AudioPlayer> Note;

    // In half tones over the first: whichever follows whichever, they sound well together.
    private static readonly int[] Tones = [0, 2, 4, 7, 9];
    private const float HalfTonesOfAnOctave = 12;

    private TourCamera? _tour;
    private List<Stand> _stands = [];
    private Stand? _seen;

    protected override void OnStart() => (_tour, _stands) = (World.FindScript<TourCamera>(), [.. World.AllScripts<Stand>()]);

    protected override void OnUpdate(float delta)
    {
        if (_tour is null || _tour.Seen == _seen) return;
        _seen = _tour.Seen;
        var tone = _seen is null ? -HalfTonesOfAnOctave : Tones[_stands.IndexOf(_seen) % Tones.Length];
        ref var note = ref Note.Value;
        note.Pitch = MathF.Pow(2, tone / HalfTonesOfAnOctave);
        note.Play();
    }
}
