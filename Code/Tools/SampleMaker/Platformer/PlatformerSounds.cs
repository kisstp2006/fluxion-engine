// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Platformer;

/// <summary>What is heard in the platformer: short, soft and wooden, and a small tune of plucked tongues that goes round.</summary>
internal static class PlatformerSounds
{
    private const double A4 = 440;
    private const int MusicRate = 16000;

    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        yield return ("Jump", new Sound(0.24, seed: 1).Thump(0, 0.8f, 250, 640, 0.075f).Breath(0, 0.09, 0.35, 0.55).Finish(0.5f));
        yield return ("Land", new Sound(0.2, seed: 2).Thump(0, 1, 190, 70, 0.045f).Breath(0, 0.11, 0.7, 0.75).Finish(0.55f));
        yield return ("Step", new Sound(0.09, seed: 3).Thump(0, 0.6f, 240, 120, 0.018f).Knock(0, 0.8f, 900, 0.01f, ring: 1.5f).Finish(0.4f));
        yield return ("Coin", new Sound(0.5, seed: 4).Tone(0, Pitch(14), 0.5, 13).Tone(0.065, Pitch(21), 0.7, 8).Finish(0.5f));
        yield return ("Hurt", new Sound(0.45, seed: 5).Thump(0, 1, 520, 130, 0.13f).Knock(0, 1.2f, 480, 0.03f, ring: 2).Tone(0.02, Pitch(-5), 0.3, 9).Finish(0.65f));
        yield return ("Squash", new Sound(0.3, seed: 6).Thump(0, 1, 330, 85, 0.05f).Breath(0, 0.16, 0.9, 0.6).Thump(0.07f, 0.5f, 300, 720, 0.05f).Finish(0.65f));
        yield return ("Spring", Spring());
        yield return ("Flag", new Sound(0.9, seed: 8).Breath(0, 0.2, 0.5, 0.7).Tone(0.02, Pitch(5), 0.5, 7).Tone(0.12, Pitch(9), 0.5, 7).Tone(0.22, Pitch(12), 0.6, 5).Finish(0.5f));
        yield return ("Door", Won());
        yield return ("Tune", Tune());
    }

    /// <summary>So many half tones above the A in the middle of a piano.</summary>
    private static double Pitch(int halfTones) => A4 * Math.Pow(2, halfTones / 12.0);

    /// <summary>A steel spring let go: it wobbles up.</summary>
    private static Sound Spring()
    {
        var sound = new Sound(0.6, seed: 7).Thump(0, 1, 160, 420, 0.1f);
        for (var swing = 0; swing < 7; swing++) sound.Thump(0.03f + 0.052f * swing, 0.55f * MathF.Pow(0.72f, swing), 300 + 55 * swing, 520 + 60 * swing, 0.03f);
        return sound.Finish(0.6f);
    }

    private static Sound Won()
    {
        var sound = new Sound(2.4, seed: 9).Knock(0, 1, 300, 0.05f, ring: 2);
        foreach (var (at, tone) in ((double, int)[])[(0.1, -7), (0.22, -3), (0.34, 0), (0.46, 5), (0.7, 2), (0.82, 5), (1.0, 9)])
            sound.Tone(at, Pitch(tone), 0.6, 4).Tone(at, Pitch(tone + 12), 0.25, 6);
        foreach (var tone in (int[])[-7, 0, 5, 9]) sound.Tone(1.0, Pitch(tone), 0.45, 2.6);
        return sound.Finish(0.6f, fadeOut: 0.2f);
    }

    /// <summary>Sixteen bars in D: eight, and eight that go another way. The last beat is left out, so that nothing is cut off where it goes round.</summary>
    private static Sound Tune()
    {
        const double Beat = 0.56;
        const int BeatsInABar = 4, Rest = 99;
        // The lowest tone of each bar and the three that are plucked over it, in half tones from A.
        (int Bass, int[] Chord)[] bars =
        [
            (-31, [-19, -12, -3]), (-34, [-22, -10, -3]), (-26, [-14, -10, -7]), (-24, [-12, -8, -5]),
            (-31, [-19, -12, -3]), (-34, [-22, -10, -3]), (-26, [-14, -7, -2]), (-24, [-12, -8, -5]),
            (-26, [-14, -10, -7]), (-24, [-12, -8, -5]), (-27, [-15, -12, -8]), (-34, [-22, -10, -3]),
            (-29, [-17, -14, -10]), (-24, [-12, -8, -5]), (-31, [-19, -12, -3]), (-24, [-12, -8, -5]),
        ];
        // One tone for each half beat.
        int[] melody =
        [
            9, Rest, 5, 7, 9, Rest, 12, Rest, 9, 7, 5, Rest, 2, Rest, Rest, Rest,
            5, Rest, 2, 5, 7, Rest, 9, Rest, 7, Rest, 4, Rest, 0, Rest, Rest, Rest,
            9, Rest, 5, 7, 9, Rest, 14, Rest, 12, 9, 7, Rest, 9, Rest, Rest, Rest,
            10, Rest, 9, 7, 5, Rest, 7, Rest, 4, Rest, 5, Rest, Rest, Rest, 9, 12,
            14, Rest, 12, 10, 14, Rest, Rest, 12, 12, Rest, 9, 7, 9, Rest, Rest, Rest,
            9, Rest, 12, 9, 16, Rest, 14, Rest, 14, Rest, 12, 9, 5, Rest, Rest, Rest,
            10, Rest, 9, 7, 10, Rest, 14, Rest, 12, Rest, 10, 9, 7, Rest, Rest, Rest,
            9, 7, 5, Rest, 9, Rest, 12, Rest, 7, Rest, 4, Rest, Rest, Rest, Rest, Rest,
        ];
        var sound = new Sound(bars.Length * BeatsInABar * Beat, seed: 10, MusicRate);
        foreach (var (bar, (bass, chord)) in bars.Index())
        {
            var start = bar * BeatsInABar * Beat;
            var isLast = bar == bars.Length - 1;
            sound.Tone(start, Pitch(bass + 12), 0.55, 2.4).Tone(start + 2 * Beat, Pitch(bass + 12), 0.4, 3);
            for (var pluck = 0; pluck < (isLast ? 5 : 8); pluck++)
                sound.Tone(start + pluck * Beat / 2, Pitch(chord[pluck % 4 == 3 ? 1 : pluck % 4] + 12), pluck % 2 == 0 ? 0.2 : 0.14, 6);
        }
        foreach (var (at, tone) in melody.Index())
            if (tone != Rest) sound.Tone(at * Beat / 2, Pitch(tone), 0.34, 4.2).Tone(at * Beat / 2, Pitch(tone + 12), 0.07, 9);
        return sound.Finish(0.6f, fadeOut: 0.05f);
    }
}
