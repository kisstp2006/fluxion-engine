// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Playground;

/// <summary>What is heard in the yard of the starter "physics": blows on wood, iron and rubber, a bell, a spring, a motor and a fan.</summary>
internal static class PlaygroundSounds
{
    private const double Low = 523.25, Third = 5 / 4.0, Fifth = 3 / 2.0, Octave = 2;

    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        yield return ("Click", new Sound(0.12f, seed: 60).Knock(0, 1, 1500, 0.012f, ring: 7).Knock(0, 0.8f, 2350, 0.008f, ring: 6).Thump(0, 0.35f, 420, 260, 0.012f).Finish(0.55f));
        yield return ("Wood", new Sound(0.25f, seed: 61).Knock(0, 1, 620, 0.032f, ring: 7).Knock(0, 0.7f, 1080, 0.02f, ring: 6).Thump(0, 0.7f, 260, 130, 0.03f).Finish(0.7f));
        yield return ("Heavy", new Sound(0.5f, seed: 62).Knock(0, 0.8f, 240, 0.06f, ring: 4).Knock(0, 0.5f, 700, 0.025f, ring: 5).Thump(0, 1, 130, 52, 0.09f).Finish(0.85f));
        yield return ("Bounce", new Sound(0.22f, seed: 63).Thump(0, 1, 330, 170, 0.04f).Breath(0, 0.03, 1.6, 0.6).Finish(0.6f));
        yield return ("Iron", new Sound(0.5f, seed: 64).Knock(0, 1, 1240, 0.09f, ring: 40).Knock(0, 0.8f, 2110, 0.07f, ring: 40).Knock(0, 0.5f, 3370, 0.04f, ring: 40).Thump(0, 0.7f, 190, 90, 0.04f).Finish(0.6f));
        yield return ("Bell", new Sound(2.6f, seed: 65).Tone(0, 2 * Low, 1, 1.7).Tone(0, 2 * Low * 2.76, 0.4, 3.4).Tone(0, 2 * Low * 5.4, 0.16, 7).Knock(0, 0.5f, 3200, 0.012f, ring: 3).Finish(0.6f, fadeOut: 0.2f));
        yield return ("Throw", new Sound(0.24f, seed: 66).Breath(0, 0.2, 2.4, 0.72).Thump(0, 0.35f, 230, 430, 0.06f).Finish(0.42f));
        yield return ("Cannon", new Sound(0.6f, seed: 67).Thump(0, 1, 230, 46, 0.075f).Breath(0, 0.28, 4, 0.7).Knock(0, 0.8f, 330, 0.03f, ring: 2).Finish(0.85f));
        yield return ("Spring", new Sound(0.8f, seed: 68).Knock(0, 1.1f, 470, 0.16f, ring: 30).Knock(0, 0.8f, 910, 0.1f, ring: 28).Thump(0, 0.8f, 95, 250, 0.09f).Thump(0.02f, 0.5f, 170, 80, 0.05f).Finish(0.7f));
        yield return ("Latch", new Sound(0.35f, seed: 69).Knock(0, 1, 880, 0.018f, ring: 10).Knock(0.09f, 0.8f, 560, 0.03f, ring: 8).Thump(0.09f, 0.6f, 240, 110, 0.03f).Finish(0.6f));
        yield return ("Chains", new Sound(0.7f, seed: 70).Knock(0, 1, 2600, 0.03f, ring: 26).Knock(0.05f, 0.8f, 3100, 0.03f, ring: 26).Knock(0.11f, 0.9f, 2300, 0.035f, ring: 26).Knock(0.2f, 0.6f, 2850, 0.03f, ring: 26).Knock(0.3f, 0.4f, 2500, 0.03f, ring: 26).Finish(0.4f));
        yield return ("Lamp", new Sound(0.8f, seed: 71).Tone(0, Low, 0.8, 5).Tone(0.05, Low * Fifth, 0.7, 5).Finish(0.45f, fadeOut: 0.1f));
        yield return ("All done", new Sound(1.6f, seed: 72).Tone(0, Low, 0.7, 4).Tone(0.09, Low * Third, 0.7, 4).Tone(0.18, Low * Fifth, 0.7, 4).Tone(0.27, Low * Octave, 0.9, 3).Finish(0.55f, fadeOut: 0.2f));
        yield return ("Set up", new Sound(0.8f, seed: 73).Breath(0, 0.65, 2, 0.6).Thump(0, 0.3f, 640, 220, 0.25f).Tone(0.55, 2 * Low, 0.22, 11).Finish(0.36f, fadeOut: 0.05f));
        yield return ("Motor", Motor());
        yield return ("Fan", new Sound(3, seed: 75).Wind(1, 260).Wind(0.5f, 720).Finish(0.4f, fadeOut: 0));
        yield return ("Yard", new Sound(7, seed: 76).Wind(1, 240).Wind(0.3f, 900).Finish(0.22f, fadeOut: 0));
    }

    /// <summary>The hum of a small motor, which can go round: whole turns of each tone fit in it.</summary>
    private static Sound Motor()
    {
        const float seconds = 0.5f;
        var sound = new Sound(seconds, seed: 74);
        foreach (var (pitch, loudness) in (ReadOnlySpan<(float, float)>)[(96, 1), (192, 0.55f), (288, 0.4f), (384, 0.16f), (576, 0.1f), (86, 0.35f)])
            sound.Thump(0, loudness, pitch, pitch, 1e9f);
        return sound.Finish(0.4f, fadeOut: 0);
    }
}
