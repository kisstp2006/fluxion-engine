// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.ThirdPerson;

/// <summary>What is heard on the island: feet in the grass, a jump and a landing, a spring, bells for the lights, and the wind.</summary>
internal static class IslandSounds
{
    private const int Steps = 4;
    /// <summary>The bells are of one scale, whose lowest tone this is; the game plays the bell of a light higher for each that was found.</summary>
    private const double Lowest = 523.25;
    private const double Third = 5 / 4.0, Fifth = 3 / 2.0, Octave = 2;

    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        for (var number = 1; number <= Steps; number++)
            yield return ($"Step{number}", new Sound(0.2f, seed: 40 + number)
                .Breath(0, 0.11, 2.6, 0.72).Thump(0, 0.5f, 128 + 9 * number, 66, 0.03f).Breath(0.045, 0.1, 1.5, 0.55).Finish(0.5f));
        yield return ("Jump", new Sound(0.3f, seed: 50).Thump(0, 0.6f, 250, 560, 0.075f).Breath(0, 0.2, 1.4, 0.8).Finish(0.5f));
        yield return ("Land", new Sound(0.3f, seed: 51).Thump(0, 1, 165, 58, 0.055f).Breath(0, 0.16, 3, 0.78).Finish(0.7f));
        yield return ("Spring", new Sound(0.75f, seed: 52)
            .Thump(0, 0.9f, 120, 540, 0.2f).Thump(0.01f, 0.4f, 240, 1080, 0.13f).Knock(0, 1.1f, 880, 0.12f, ring: 24).Knock(0, 0.8f, 1560, 0.08f, ring: 24).Thump(0, 0.8f, 150, 70, 0.05f).Finish(0.7f));
        yield return ("Found", new Sound(1.3f, seed: 53).Tone(0, Lowest, 1, 4).Tone(0.07, Lowest * Fifth, 0.6, 4.5).Tone(0.14, Lowest * Octave, 0.5, 4).Finish(0.6f, fadeOut: 0.1f));
        yield return ("Brought", new Sound(1.6f, seed: 54)
            .Tone(0, Lowest * Octave, 0.8, 4).Tone(0.05, Lowest * Octave * Third, 0.6, 4).Tone(0.1, Lowest * Octave * Fifth, 0.6, 3.6).Breath(0, 0.5, 1.2, 0.4).Finish(0.5f, fadeOut: 0.1f));
        yield return ("TowerLit", Lit());
        yield return ("Fall", new Sound(1, seed: 56).Breath(0, 1, 3, 0.9).Thump(0, 0.35f, 620, 190, 0.35f).Finish(0.45f, fadeOut: 0.1f));
        yield return ("Wind", new Sound(5, seed: 57).Wind(1, 210).Wind(0.35f, 560).Finish(0.3f, fadeOut: 0));
    }

    /// <summary>All the bells after each other, up the scale and into one chord.</summary>
    private static Sound Lit()
    {
        var sound = new Sound(4.5f, seed: 55);
        double[] rising = [1, Third, Fifth, Octave, Octave * Third, Octave * Fifth, 2 * Octave];
        for (var at = 0; at < rising.Length; at++) sound.Tone(0.11 * at, Lowest / 2 * rising[at], 0.7, 1.6);
        foreach (var tone in rising) sound.Tone(0.95, Lowest / 2 * tone, 0.75, 1.1);
        return sound.Thump(0.95f, 0.8f, 131, 128, 0.7f).Finish(0.8f, fadeOut: 0.4f);
    }
}
