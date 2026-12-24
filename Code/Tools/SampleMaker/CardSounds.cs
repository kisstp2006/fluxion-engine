// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker;

/// <summary>What is heard in the memory game.</summary>
internal static class CardSounds
{
    private const int Rate = 22050;
    private const double C = 523.25, E = 659.25, G = 783.99, HighC = 1046.5, LowE = 329.63, LowC = 261.63;

    public static IEnumerable<(string Name, Sound Sound)> All() =>
    [
        ("Turn", Lasting(0.12).Breath(0, 0.11, 0.9, 0.6).EndSoftly()),
        ("Pair", Lasting(0.6).Tone(0, E, 0.3, 9).Tone(0.09, HighC, 0.3, 7).EndSoftly()),
        ("Miss", Lasting(0.45).Tone(0, LowE, 0.3, 10).Tone(0.12, LowC, 0.32, 10).EndSoftly()),
        ("Won", Lasting(1.5).Tone(0, C, 0.25, 5).Tone(0.13, E, 0.25, 5).Tone(0.26, G, 0.25, 5).Tone(0.39, HighC, 0.3, 3.5).EndSoftly()),
    ];

    private static Sound Lasting(double seconds) => new(seconds, seed: 1, Rate);
}
