// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;

namespace Fluxion.SampleMaker.Showcase;

/// <summary>What is heard in the shader showcase: a note for each stand, and the things on five of them.</summary>
internal static class ShowcaseSounds
{
    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        yield return ("Note", new Sound(1.6, seed: 50).Tone(0, 392, 1, 4.5).Tone(0.05, 588, 0.4, 5).Finish(0.5f, fadeOut: 0.2f));
        yield return ("Fire", Fire());
        yield return ("Wind", new Sound(6, seed: 52).Wind(1, 420).Wind(0.5f, 900).Finish(0.35f, fadeOut: 0));
        yield return ("Sea", new Sound(5, seed: 53).Wind(1, 320).Wind(0.35f, 1300).Finish(0.35f, fadeOut: 0));
        yield return ("Stream", new Sound(4, seed: 54).Wind(0.5f, 900).Wind(1, 1900).Finish(0.3f, fadeOut: 0));
        yield return ("Hum", Hum());
    }

    /// <summary>A soft roar, and wood that snaps in it at any time.</summary>
    private static Sound Fire()
    {
        const int snaps = 34, seed = 51;
        const float seconds = 5, rest = 0.1f;
        var fire = new Sound(seconds, seed).Wind(0.9f, 170);
        for (var snap = 0; snap < snaps; snap++)
        {
            float Any(int which) => Uneven.At(snap, which, 0, seed);
            fire.Knock(rest + (seconds - 2 * rest) * Any(0), 0.5f + 1.6f * Any(1) * Any(1), 1400 + 2600 * Any(2), 0.004f + 0.008f * Any(3), ring: 2);
        }
        return fire.Finish(0.5f, fadeOut: 0);
    }

    /// <summary>What an old television hums: whole turns of it, so that it can go round.</summary>
    private static Sound Hum()
    {
        const double seconds = 2, mains = 100;
        var hum = new Sound(seconds, seed: 55);
        foreach (var (times, loudness) in (ReadOnlySpan<(int, double)>)[(1, 1), (2, 0.5), (3, 0.35), (6, 0.12)]) hum.Tone(0, mains * times, loudness, 0);
        return hum.Wind(0.12f, 5200).Finish(0.3f, fadeOut: 0);
    }
}
