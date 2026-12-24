// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker;

/// <summary>Sounds made of tones and noise, from -1 to 1, one after another in time.</summary>
internal static class Sound
{
    private const int Rate = 22050, BytesPerSample = 2;

    /// <summary>Silence of so many seconds, to be added to.</summary>
    public static float[] Silence(double seconds) => new float[(int)(seconds * Rate)];

    /// <summary>A soft tone, as of a small bell, that dies away.</summary>
    /// <param name="fades">How many times fainter it is after each second, as a power of e.</param>
    public static float[] Tone(this float[] onto, double at, double pitch, double loudness, double fades)
    {
        const double Rises = 0.004;
        for (var sample = (int)(at * Rate); sample < onto.Length; sample++)
        {
            var time = sample / (double)Rate - at;
            var turn = Math.Tau * pitch * time;
            var wave = Math.Sin(turn) + 0.35 * Math.Sin(2 * turn) * Math.Exp(-4 * time) + 0.15 * Math.Sin(3 * turn) * Math.Exp(-9 * time);
            onto[sample] += (float)(wave * loudness * Math.Min(time / Rises, 1) * Math.Exp(-fades * time));
        }
        return onto;
    }

    /// <summary>A breath of noise, as of paper on a table. The same each time it is made.</summary>
    /// <param name="softness">From 0, which hisses, to nearly 1, which is dull.</param>
    public static float[] Noise(this float[] onto, double at, double seconds, double loudness, double softness)
    {
        var (random, held) = (new Random(1), 0.0);
        for (var sample = (int)(at * Rate); sample < Math.Min(onto.Length, (int)((at + seconds) * Rate)); sample++)
        {
            held = held * softness + (random.NextDouble() * 2 - 1) * (1 - softness);
            var share = (sample / (double)Rate - at) / seconds;
            onto[sample] += (float)(held * loudness * Math.Sin(Math.PI * Math.Sqrt(share)));
        }
        return onto;
    }

    /// <summary>A .wav file of one channel. It ends in silence, so that it does not click.</summary>
    public static byte[] Wave(float[] sound)
    {
        const int EndsIn = Rate / 100;
        using var memory = new MemoryStream();
        using var file = new BinaryWriter(memory);
        var bytes = sound.Length * BytesPerSample;
        file.Write("RIFF"u8);
        file.Write(36 + bytes);
        file.Write("WAVEfmt "u8);
        file.Write(16);
        file.Write((short)1);
        file.Write((short)1);
        file.Write(Rate);
        file.Write(Rate * BytesPerSample);
        file.Write((short)BytesPerSample);
        file.Write((short)(BytesPerSample * 8));
        file.Write("data"u8);
        file.Write(bytes);
        for (var at = 0; at < sound.Length; at++) file.Write((short)(Math.Clamp(sound[at] * Math.Min((sound.Length - 1 - at) / (float)EndsIn, 1), -1, 1) * short.MaxValue));
        file.Flush();
        return memory.ToArray();
    }
}

/// <summary>What is heard in the memory game.</summary>
internal static class CardSounds
{
    private const double C = 523.25, E = 659.25, G = 783.99, HighC = 1046.5, LowE = 329.63, LowC = 261.63;

    public static IEnumerable<(string Name, float[] Sound)> All() =>
    [
        ("Turn", Sound.Silence(0.12).Noise(0, 0.11, 0.9, 0.6)),
        ("Pair", Sound.Silence(0.6).Tone(0, E, 0.3, 9).Tone(0.09, HighC, 0.3, 7)),
        ("Miss", Sound.Silence(0.45).Tone(0, LowE, 0.3, 10).Tone(0.12, LowC, 0.32, 10)),
        ("Won", Sound.Silence(1.5).Tone(0, C, 0.25, 5).Tone(0.13, E, 0.25, 5).Tone(0.26, G, 0.25, 5).Tone(0.39, HighC, 0.3, 3.5)),
    ];
}
