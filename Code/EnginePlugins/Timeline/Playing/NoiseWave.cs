// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The values of a track's shake: waves that nobody can foresee and that are the same at the same time, one for each part of the value.</summary>
public sealed class NoiseWave
{
    /// <summary>Each is twice as quick as the one before, and by the roughness as strong.</summary>
    private const int Waves = 4;
    private const int MostParts = 4;

    private readonly TrackNoise _noise;
    private readonly ValueKind _kind;
    private readonly bool _multiplies;
    /// <summary>How far each part goes to either side.</summary>
    private readonly Vector4 _strength;
    /// <summary>Which of the waves each part follows: a colour with one strength for all keeps its hue.</summary>
    private readonly uint[] _seeds = new uint[MostParts];

    private NoiseWave(TrackNoise noise, ValueKind kind, bool multiplies)
    {
        (_noise, _kind, _multiplies) = (noise, kind, multiplies);
        _strength = KeyShape.PartsOf(noise.Strength, kind == ValueKind.Rotation ? ValueKind.Vector3 : kind, usual: 0);
        var isTogether = kind == ValueKind.Color && KeyValues.ValueOf(noise.Strength, ValueKind.Number) is not null;
        for (var part = 0; part < MostParts; part++) _seeds[part] = Mixed((uint)noise.Seed * Waves * MostParts + (isTogether ? 0 : (uint)part * Waves));
    }

    /// <summary>The shake of a track whose field holds <paramref name="kind"/>; null where that has nothing to shake, said in <paramref name="wrong"/>.</summary>
    public static NoiseWave? Of(TrackNoise noise, ValueKind kind, TrackOver over, out string wrong)
    {
        wrong = "";
        if (kind != ValueKind.Rotation && !KeyValues.HasNumbers(kind)) wrong = "noise needs a field of numbers";
        try
        {
            if (wrong.Length == 0) return new(noise, kind, over == TrackOver.Times);
        }
        catch (InvalidDataException fault)
        {
            wrong = $"the noise strength {fault.Message}";
        }
        return null;
    }

    /// <summary>What it says at a time, so many times as strong as it is by itself.</summary>
    public TrackValue At(float time, float amount)
    {
        var parts = Vector4.Zero;
        for (var part = 0; part < MostParts; part++)
            if (_strength[part] != 0) parts[part] = _strength[part] * amount * WaveAt((double)time * _noise.Speed, _seeds[part]);
        if (_kind == ValueKind.Rotation) return TrackValue.Of(RotationAngles.ToRotation(new(parts.X, parts.Y, parts.Z)));
        // A light that goes out does not come back as its opposite.
        return TrackValue.Raw(_kind, _multiplies ? Vector4.Max(Vector4.One + parts, Vector4.Zero) : parts);
    }

    /// <summary>All the waves together, between minus one and one.</summary>
    private float WaveAt(double time, uint seed)
    {
        float sum = 0, most = 0, strength = 1;
        for (var wave = 0u; wave < Waves && strength > 0; wave++, time *= 2, strength *= _noise.Roughness)
        {
            // None of them begins where another does, or all would be still at each whole number.
            var own = Mixed(seed + wave);
            sum += strength * Smooth(time + own * (1.0 / uint.MaxValue), own);
            most += strength;
        }
        return sum / most;
    }

    /// <summary>One wave: at each whole number it goes through nought as steep as chance has it, and smoothly between two.</summary>
    private static float Smooth(double time, uint seed)
    {
        var whole = Math.Floor(time);
        var inside = (float)(time - whole);
        float from = SlopeAt((long)whole, seed) * inside, to = SlopeAt((long)whole + 1, seed) * (inside - 1);
        var share = inside * inside * inside * (inside * (inside * 6 - 15) + 10);
        // Two slopes of one that meet in the middle are a half high there.
        return 2 * (from + (to - from) * share);
    }

    private static float SlopeAt(long whole, uint seed) => Mixed((uint)whole ^ Mixed(seed)) * (2f / uint.MaxValue) - 1;

    /// <summary>A number that has nothing to do with the one that it is made of, as each bit of that turns half of its bits.</summary>
    private static uint Mixed(uint number)
    {
        number = (number ^ (number >> 16)) * 0x7FEB352D;
        number = (number ^ (number >> 15)) * 0x846CA68B;
        return number ^ (number >> 16);
    }
}
