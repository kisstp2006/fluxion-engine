// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.TopDown;

/// <summary>What is heard in the garden: soft pops, tin and clockwork, and a waltz of a music box that goes round.</summary>
internal static class TopDownSounds
{
    private const double A4 = 440;
    private const int MusicRate = 16000;

    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        yield return ("Shot", new Sound(0.16, seed: 1).Thump(0, 1, 620, 170, 0.032f).Breath(0, 0.05, 0.5, 0.45).Knock(0, 0.35f, 1500, 0.006f, ring: 3).Finish(0.4f));
        yield return ("Hit", new Sound(0.16, seed: 2).Knock(0, 1, 2100, 0.014f, ring: 9).Knock(0.004f, 0.7f, 3400, 0.01f, ring: 12).Thump(0, 0.35f, 330, 170, 0.03f).Finish(0.4f));
        yield return ("Land", new Sound(0.12, seed: 3).Knock(0, 1, 760, 0.01f, ring: 2).Breath(0, 0.09, 0.9, 0.6).Finish(0.3f));
        yield return ("Pop", Pop());
        yield return ("Rattle", Rattle());
        yield return ("Hatch", new Sound(0.45, seed: 6).Thump(0, 1, 130, 60, 0.08f).Knock(0, 0.8f, 420, 0.03f, ring: 5).Creak(0.03f, 0.3f, 0.5f, through => 60 + 50 * through, 520, 910).Knock(0.3f, 0.5f, 300, 0.03f, ring: 3).Finish(0.55f));
        yield return ("Dash", new Sound(0.35, seed: 7).Breath(0, 0.3, 1.5, 0.62).Thump(0, 0.6f, 170, 480, 0.09f).Finish(0.45f));
        yield return ("Ready", new Sound(0.22, seed: 8).Tone(0, Pitch(19), 0.5, 22).Tone(0.05, Pitch(24), 0.4, 22).Finish(0.25f));
        yield return ("Hurt", new Sound(0.5, seed: 9).Thump(0, 1, 460, 90, 0.11f).Knock(0, 1.1f, 520, 0.03f, ring: 3).Knock(0.05f, 0.7f, 1700, 0.03f, ring: 12).Tone(0.01, Pitch(-6), 0.3, 9).Tone(0.01, Pitch(-5), 0.25, 9).Finish(0.7f));
        yield return ("Broken", Broken());
        yield return ("Heart", new Sound(0.8, seed: 11).Tone(0, Pitch(3), 0.6, 6).Tone(0.08, Pitch(7), 0.6, 6).Tone(0.16, Pitch(12), 0.7, 5).Finish(0.5f));
        yield return ("Bolt", new Sound(0.9, seed: 12).Thump(0, 0.6f, 180, 900, 0.16f).Tone(0, Pitch(0), 0.4, 8).Tone(0.05, Pitch(7), 0.4, 8).Tone(0.1, Pitch(12), 0.5, 7).Tone(0.15, Pitch(19), 0.5, 5).Finish(0.55f));
        yield return ("Raised", new Sound(0.35, seed: 13).Tone(0, Pitch(7), 0.6, 13).Tone(0, Pitch(19), 0.25, 18).Finish(0.35f));
        yield return ("Wave", new Sound(1.6, seed: 14).Tone(0, Pitch(-12), 0.8, 3).Tone(0.16, Pitch(-5), 0.7, 3).Tone(0.32, Pitch(3), 0.7, 2.6).Tone(0.32, Pitch(15), 0.2, 5).Finish(0.55f, fadeOut: 0.2f));
        yield return ("Swell", new Sound(0.6, seed: 15).Creak(0, 0.58f, 1, through => 38 + 70 * through, 300, 470).Thump(0, 0.25f, 90, 210, 0.4f).Finish(0.35f, fadeOut: 0.05f));
        yield return ("Spit", new Sound(0.25, seed: 16).Thump(0, 1, 420, 120, 0.05f).Breath(0, 0.14, 1.3, 0.7).Finish(0.45f));
        yield return ("Waltz", Waltz());
    }

    /// <summary>So many half tones above the A in the middle of a piano.</summary>
    private static double Pitch(int halfTones) => A4 * Math.Pow(2, halfTones / 12.0);

    /// <summary>A critter bursts, and its bits come down on the stones one after the other.</summary>
    private static Sound Pop()
    {
        var sound = new Sound(0.7, seed: 4).Thump(0, 1, 380, 75, 0.055f).Breath(0, 0.12, 1.4, 0.5).Knock(0, 0.9f, 900, 0.02f, ring: 3);
        (float At, float Pitch)[] bits = [(0.09f, 2300), (0.15f, 3100), (0.19f, 1700), (0.26f, 2700), (0.33f, 3600), (0.36f, 2100), (0.45f, 2900)];
        foreach (var (at, pitch) in bits) sound.Knock(at, 0.75f * (1 - at), pitch, 0.016f, ring: 14);
        return sound.Finish(0.6f, fadeOut: 0.1f);
    }

    /// <summary>A lid that rattles, quicker and quicker, over a clockwork that is wound up.</summary>
    private static Sound Rattle()
    {
        var sound = new Sound(1.3, seed: 5);
        var at = 0f;
        for (var knock = 0; at < 1.2f; knock++)
        {
            sound.Knock(at, 0.6f + 0.4f * at, knock % 2 == 0 ? 640 : 820, 0.014f, ring: 6);
            at += 0.115f - 0.055f * at;
        }
        return sound.Finish(0.5f, fadeOut: 0.03f);
    }

    /// <summary>The machine breaks, and what drove it runs down.</summary>
    private static Sound Broken()
    {
        var sound = new Sound(2, seed: 10).Thump(0, 1, 300, 45, 0.2f).Knock(0, 1.2f, 420, 0.05f, ring: 3).Breath(0, 0.5, 1.6, 0.6);
        foreach (var (at, tone) in ((double, int)[])[(0.12, 3), (0.34, 0), (0.6, -4), (0.92, -5), (1.3, -9)]) sound.Tone(at, Pitch(tone), 0.5, 5).Knock((float)at, 0.3f, 1500, 0.01f, ring: 8);
        return sound.Finish(0.7f, fadeOut: 0.3f);
    }

    /// <summary>Twenty-four bars in A minor. The last beats are left out, so that nothing is cut off where it goes round.</summary>
    private static Sound Waltz()
    {
        const double Beat = 0.43;
        const int BeatsInABar = 3, Rest = 99;
        int[] a = [-24, -12, -9, -5], d = [-19, -12, -7, -4], e = [-17, -13, -10, -5], f = [-16, -12, -9, -4], c = [-21, -14, -9, -5], g = [-14, -10, -7, -2];
        // For each bar its lowest tone and the three that are plucked after it.
        int[][] bars = [a, a, d, e, a, f, e, a, a, a, d, e, a, f, e, a, c, g, a, e, f, c, d, e];
        // One tone for each half beat, in half tones from A.
        int[] melody =
        [
            0, Rest, 3, Rest, 7, Rest, 12, Rest, 7, Rest, 3, Rest, 5, Rest, 8, Rest, 12, Rest, 11, Rest, 8, Rest, 7, Rest,
            12, Rest, 15, 14, 12, Rest, 8, Rest, 12, Rest, 15, Rest, 14, 12, 11, Rest, 7, Rest, 12, Rest, Rest, Rest, Rest, Rest,
            0, 3, 7, 12, 7, 3, 12, Rest, 15, Rest, 12, Rest, 17, Rest, 15, 14, 12, Rest, 14, Rest, 11, Rest, 7, Rest,
            12, 7, 3, 7, 12, 15, 17, Rest, 15, Rest, 12, Rest, 14, Rest, 11, 8, 7, Rest, 12, Rest, Rest, Rest, Rest, Rest,
            15, Rest, 19, Rest, 15, Rest, 14, Rest, 17, Rest, 14, Rest, 12, Rest, 15, Rest, 12, Rest, 11, Rest, 14, Rest, 11, Rest,
            12, Rest, 8, Rest, 12, Rest, 10, Rest, 7, Rest, 10, Rest, 8, Rest, 5, Rest, 8, Rest, 7, Rest, 11, Rest, Rest, Rest,
        ];
        var sound = new Sound(bars.Length * BeatsInABar * Beat, seed: 17, MusicRate);
        foreach (var (bar, chord) in bars.Index())
        {
            var start = bar * BeatsInABar * Beat;
            sound.Tone(start, Pitch(chord[0] + 12), 0.5, 2.6).Knock((float)start, 0.16f, 900, 0.008f, ring: 5);
            for (var beat = 1; beat < BeatsInABar; beat++)
            {
                if (bar == bars.Length - 1 && beat == BeatsInABar - 1) break;
                sound.Knock((float)(start + beat * Beat), 0.1f, 1300, 0.006f, ring: 5);
                foreach (var tone in chord[1..]) sound.Tone(start + beat * Beat, Pitch(tone + 12), 0.11, 6);
            }
        }
        foreach (var (at, tone) in melody.Index())
            if (tone != Rest) sound.Tone(at * Beat / 2, Pitch(tone + 12), 0.3, 4.5).Tone(at * Beat / 2, Pitch(tone + 24), 0.09, 8);
        return sound.Finish(0.6f, fadeOut: 0.05f);
    }
}
