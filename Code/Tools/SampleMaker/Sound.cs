// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text;

namespace Fluxion.SampleMaker;

/// <summary>A sound that is being made: one channel, from minus one to one. The same calls always give the same sound.</summary>
internal sealed class Sound(double seconds, int seed, int rate = Sound.UsualRate)
{
    /// <summary>How many samples a second has.</summary>
    public const int UsualRate = 32000;

    private readonly float[] _samples = new float[(int)Math.Round(seconds * rate)];
    private readonly Random _random = new(seed);

    public float Seconds => _samples.Length / (float)rate;

    /// <summary>A blow on something: noise that fades, heard round one pitch.</summary>
    /// <param name="fade">After how many seconds it is a third as loud.</param>
    /// <param name="ring">How purely the pitch is heard: 1 is hardly at all, 30 is a bell.</param>
    public Sound Knock(float at, float loudness, float pitch, float fade, float ring = 1)
    {
        var filter = new Ringing(pitch, ring, rate);
        return Add(at, time => loudness * MathF.Exp(-time / fade) * filter.Next(Noise()));
    }

    /// <summary>A tone that falls from one pitch to another as it fades: the weight in a step or a slammed door.</summary>
    public Sound Thump(float at, float loudness, float from, float to, float fade)
    {
        var turn = 0f;
        return Add(at, time =>
        {
            turn += (to + (from - to) * MathF.Exp(-time / fade)) / rate;
            return loudness * MathF.Exp(-time / fade) * MathF.Sin(MathF.Tau * turn);
        });
    }

    /// <summary>Wood that sticks and slips again and again, each time a little blow on its boards.</summary>
    /// <param name="slips">How many times a second it slips, by how far through the sound it is, from nought to one.</param>
    public Sound Creak(float at, float length, float loudness, Func<float, float> slips, params float[] pitches)
    {
        const float Purity = 14, Unevenness = 0.35f;
        var boards = pitches.Select(pitch => new Ringing(pitch, Purity, rate)).ToArray();
        var next = 0f;
        return Add(at, time =>
        {
            var through = time / length;
            if (through >= 1) return 0;
            next -= 1f / rate;
            var blow = 0f;
            if (next <= 0)
            {
                next = (1 + Unevenness * Noise()) / slips(through);
                blow = 1 + Unevenness * Noise();
            }
            return loudness * MathF.Sin(MathF.PI * through) * boards.Sum(board => board.Next(blow));
        });
    }

    /// <summary>Air that moves: soft noise that swells and sinks, and ends as it begins, so that it can go round.</summary>
    public Sound Wind(float loudness, float pitch)
    {
        const float Swell = 0.5f, Overlap = 0.25f;
        // Twice through, or it would hiss.
        var (first, second) = (new Ringing(pitch, 1, rate), new Ringing(pitch, 1, rate));
        var overlap = (int)(Overlap * _samples.Length);
        var air = new float[_samples.Length + overlap];
        for (var index = 0; index < air.Length; index++) air[index] = second.Next(first.Next(Noise()));
        for (var index = 0; index < _samples.Length; index++)
        {
            // What is past the end is laid over the beginning.
            var mix = Math.Min(index / (float)overlap, 1);
            var past = index < overlap ? air[_samples.Length + index] * MathF.Sqrt(1 - mix) : 0;
            _samples[index] += loudness * (1 - Swell * MathF.Cos(MathF.Tau * index / _samples.Length)) * (air[index] * MathF.Sqrt(mix) + past);
        }
        return this;
    }

    /// <summary>A soft tone, as of a small bell, that dies away.</summary>
    /// <param name="fades">How many times fainter it is after each second, as a power of e.</param>
    public Sound Tone(double at, double pitch, double loudness, double fades)
    {
        const double Rises = 0.004;
        return AddFrom(at, time =>
        {
            var turn = Math.Tau * pitch * time;
            var wave = Math.Sin(turn) + 0.35 * Math.Sin(2 * turn) * Math.Exp(-4 * time) + 0.15 * Math.Sin(3 * turn) * Math.Exp(-9 * time);
            return wave * loudness * Math.Min(time / Rises, 1) * Math.Exp(-fades * time);
        });
    }

    /// <summary>A breath of noise, as of paper on a table.</summary>
    /// <param name="softness">From 0, which hisses, to nearly 1, which is dull.</param>
    public Sound Breath(double at, double length, double loudness, double softness)
    {
        var held = 0.0;
        return AddFrom(at, time =>
        {
            if (time >= length) return 0;
            held = held * softness + (_random.NextDouble() * 2 - 1) * (1 - softness);
            return held * loudness * Math.Sin(Math.PI * Math.Sqrt(time / length));
        });
    }

    private float Noise() => _random.NextSingle() * 2 - 1;

    private Sound Add(float at, Func<float, float> wave)
    {
        for (var index = (int)(at * rate); index < _samples.Length; index++) _samples[index] += wave(index / (float)rate - at);
        return this;
    }

    private Sound AddFrom(double at, Func<double, double> wave)
    {
        for (var index = (int)(at * rate); index < _samples.Length; index++) _samples[index] += (float)wave(index / (double)rate - at);
        return this;
    }

    /// <summary>As loud as asked at its loudest, without a click at its end.</summary>
    public Sound Finish(float peak, float fadeOut = 0.02f)
    {
        var loudest = _samples.Max(MathF.Abs);
        var last = (int)(fadeOut * rate);
        for (var index = 0; index < _samples.Length; index++)
            _samples[index] *= peak / loudest * Left(index, last);
        return this;
    }

    /// <summary>As loud as it is, without a click at its end: it fades in its last hundredth of a second.</summary>
    public Sound EndSoftly()
    {
        const int HundredthsInASecond = 100;
        for (var index = 0; index < _samples.Length; index++) _samples[index] *= Left(index, rate / HundredthsInASecond);
        return this;
    }

    /// <summary>How much of the loudness is left at a sample, when it fades over the last so many.</summary>
    private float Left(int index, int last) => last == 0 ? 1 : Math.Min((_samples.Length - 1 - index) / (float)last, 1);

    public byte[] ToWav()
    {
        const int HeaderBytes = 44, FormatBytes = 16, BytesASample = sizeof(short);
        const short Uncompressed = 1, Channels = 1, BitsASample = 16;
        var bytes = new byte[HeaderBytes + _samples.Length * BytesASample];
        using var writer = new BinaryWriter(new MemoryStream(bytes));
        void Name(string four) => writer.Write(Encoding.ASCII.GetBytes(four));
        Name("RIFF");
        writer.Write(bytes.Length - 8);
        Name("WAVE");
        Name("fmt ");
        writer.Write(FormatBytes);
        writer.Write(Uncompressed);
        writer.Write(Channels);
        writer.Write(rate);
        writer.Write(rate * BytesASample);
        writer.Write((short)BytesASample);
        writer.Write(BitsASample);
        Name("data");
        writer.Write(_samples.Length * BytesASample);
        foreach (var sample in _samples) writer.Write((short)(Math.Clamp(sample, -1, 1) * short.MaxValue));
        return bytes;
    }
}

/// <summary>Something that rings at one pitch when it is struck: a filter of the second order.</summary>
internal sealed class Ringing
{
    private readonly float _in, _once, _twice;
    private float _last, _lastButOne, _inLast, _inLastButOne;

    public Ringing(float pitch, float purity, int rate)
    {
        var turn = MathF.Tau * pitch / rate;
        var width = MathF.Sin(turn) / (2 * purity);
        (_in, _once, _twice) = (width / (1 + width), 2 * MathF.Cos(turn) / (1 + width), (1 - width) / (1 + width));
    }

    public float Next(float blow)
    {
        var now = _in * (blow - _inLastButOne) + _once * _last - _twice * _lastButOne;
        (_inLastButOne, _inLast) = (_inLast, blow);
        (_lastButOne, _last) = (_last, now);
        return now;
    }
}
