// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Clips;

/// <summary>How a key is got to from the one before it: a curve that takes nought to one and one to one.</summary>
public enum Ease : byte
{
    Linear,
    QuadIn, QuadOut, QuadInOut,
    CubicIn, CubicOut, CubicInOut,
    QuartIn, QuartOut, QuartInOut,
    QuintIn, QuintOut, QuintInOut,
    SineIn, SineOut, SineInOut,
    ExpoIn, ExpoOut, ExpoInOut,
    CircIn, CircOut, CircInOut,
    BackIn, BackOut, BackInOut,
    ElasticIn, ElasticOut, ElasticInOut,
    BounceIn, BounceOut, BounceInOut,
    /// <summary>Not at all: the value of the key before stays until the time of this one.</summary>
    Hold,
}

/// <summary>The curves of <see cref="Ease"/>, each taking a part of the way held between nought and one, as the math
/// core shapes them, and their names in a file: <c>quad_in</c>.</summary>
public static class Easing
{
    /// <summary>How far <c>back</c> overshoots: ten per cent.</summary>
    private const float BackOvershoot = 1.70158f;
    private const float BackOvershootInOut = BackOvershoot * 1.525f;
    private const float ElasticPeriod = MathF.Tau / 3;
    private const float ElasticPeriodInOut = MathF.Tau / 4.5f;
    private const float ElasticShift = 10.75f, ElasticShiftOut = 0.75f, ElasticShiftInOut = 11.125f;
    private const float ExpoSteepness = 10;
    private const float BounceSteepness = 7.5625f, BounceSpan = 2.75f;

    private static readonly string[] Names =
    [
        "linear",
        "quad_in", "quad_out", "quad_in_out",
        "cubic_in", "cubic_out", "cubic_in_out",
        "quart_in", "quart_out", "quart_in_out",
        "quint_in", "quint_out", "quint_in_out",
        "sine_in", "sine_out", "sine_in_out",
        "expo_in", "expo_out", "expo_in_out",
        "circ_in", "circ_out", "circ_in_out",
        "back_in", "back_out", "back_in_out",
        "elastic_in", "elastic_out", "elastic_in_out",
        "bounce_in", "bounce_out", "bounce_in_out",
        "hold",
    ];

    /// <summary>Its name in a file.</summary>
    public static string NameOf(Ease ease) => (int)ease < Names.Length ? Names[(int)ease] : Names[0];

    /// <summary>The curve a file names; linear for one it does not know.</summary>
    public static Ease Parse(string? name)
    {
        var at = name == null ? -1 : Array.IndexOf(Names, name);
        return at < 0 ? Ease.Linear : (Ease)at;
    }

    /// <summary>The curve at <paramref name="amount"/>, held between nought and one first.</summary>
    public static float Apply(Ease ease, float amount)
    {
        var x = Math.Clamp(amount, 0, 1);
        switch (ease)
        {
            case Ease.Linear: return x;
            case Ease.QuadIn: return x * x;
            case Ease.QuadOut: return 1 - (1 - x) * (1 - x);
            case Ease.QuadInOut: return x < 0.5f ? 2 * x * x : 1 - Power(-2 * x + 2, 2) / 2;
            case Ease.CubicIn: return x * x * x;
            case Ease.CubicOut: return 1 - Power(1 - x, 3);
            case Ease.CubicInOut: return x < 0.5f ? 4 * x * x * x : 1 - Power(-2 * x + 2, 3) / 2;
            case Ease.QuartIn: return Power(x, 4);
            case Ease.QuartOut: return 1 - Power(1 - x, 4);
            case Ease.QuartInOut: return x < 0.5f ? 8 * Power(x, 4) : 1 - Power(-2 * x + 2, 4) / 2;
            case Ease.QuintIn: return Power(x, 5);
            case Ease.QuintOut: return 1 - Power(1 - x, 5);
            case Ease.QuintInOut: return x < 0.5f ? 16 * Power(x, 5) : 1 - Power(-2 * x + 2, 5) / 2;
            case Ease.SineIn: return 1 - MathF.Cos(x * MathF.PI / 2);
            case Ease.SineOut: return MathF.Sin(x * MathF.PI / 2);
            case Ease.SineInOut: return -(MathF.Cos(MathF.PI * x) - 1) / 2;
            case Ease.ExpoIn: return x == 0 ? 0 : MathF.Pow(2, ExpoSteepness * x - ExpoSteepness);
            case Ease.ExpoOut: return x == 1 ? 1 : 1 - MathF.Pow(2, -ExpoSteepness * x);
            case Ease.ExpoInOut:
                if (x == 0 || x == 1) return x;
                return x < 0.5f ? MathF.Pow(2, 2 * ExpoSteepness * x - ExpoSteepness) / 2 : (2 - MathF.Pow(2, -2 * ExpoSteepness * x + ExpoSteepness)) / 2;
            case Ease.CircIn: return 1 - MathF.Sqrt(MathF.Max(0, 1 - x * x));
            case Ease.CircOut: return MathF.Sqrt(MathF.Max(0, 1 - (x - 1) * (x - 1)));
            case Ease.CircInOut:
                return x < 0.5f
                    ? (1 - MathF.Sqrt(MathF.Max(0, 1 - 4 * x * x))) / 2
                    : (MathF.Sqrt(MathF.Max(0, 1 - Power(-2 * x + 2, 2))) + 1) / 2;
            case Ease.BackIn: return (BackOvershoot + 1) * x * x * x - BackOvershoot * x * x;
            case Ease.BackOut: return 1 + (BackOvershoot + 1) * Power(x - 1, 3) + BackOvershoot * Power(x - 1, 2);
            case Ease.BackInOut:
                return x < 0.5f
                    ? Power(2 * x, 2) * ((BackOvershootInOut + 1) * 2 * x - BackOvershootInOut) / 2
                    : (Power(2 * x - 2, 2) * ((BackOvershootInOut + 1) * (2 * x - 2) + BackOvershootInOut) + 2) / 2;
            case Ease.ElasticIn:
                if (x == 0 || x == 1) return x;
                return -MathF.Pow(2, ExpoSteepness * x - ExpoSteepness) * MathF.Sin((ExpoSteepness * x - ElasticShift) * ElasticPeriod);
            case Ease.ElasticOut:
                if (x == 0 || x == 1) return x;
                return MathF.Pow(2, -ExpoSteepness * x) * MathF.Sin((ExpoSteepness * x - ElasticShiftOut) * ElasticPeriod) + 1;
            case Ease.ElasticInOut:
                if (x == 0 || x == 1) return x;
                var wave = MathF.Sin((2 * ExpoSteepness * x - ElasticShiftInOut) * ElasticPeriodInOut);
                return x < 0.5f
                    ? -(MathF.Pow(2, 2 * ExpoSteepness * x - ExpoSteepness) * wave) / 2
                    : MathF.Pow(2, -2 * ExpoSteepness * x + ExpoSteepness) * wave / 2 + 1;
            case Ease.BounceIn: return 1 - BounceOut(1 - x);
            case Ease.BounceOut: return BounceOut(x);
            case Ease.BounceInOut: return x < 0.5f ? (1 - BounceOut(1 - 2 * x)) / 2 : (1 + BounceOut(2 * x - 1)) / 2;
            case Ease.Hold: return x < 1 ? 0 : 1;
            default: return x;
        }
    }

    private static float Power(float value, int times)
    {
        var product = value;
        for (var made = 1; made < times; made++) product *= value;
        return product;
    }

    /// <summary>A ball dropped onto the end: four landings, each lower.</summary>
    private static float BounceOut(float x)
    {
        const float FirstLanding = 1 / BounceSpan, SecondLanding = 2 / BounceSpan, ThirdLanding = 2.5f / BounceSpan;
        if (x < FirstLanding) return BounceSteepness * x * x;
        if (x < SecondLanding) return Landing(x - 1.5f / BounceSpan, 0.75f);
        if (x < ThirdLanding) return Landing(x - 2.25f / BounceSpan, 0.9375f);
        return Landing(x - 2.625f / BounceSpan, 0.984375f);
    }

    private static float Landing(float from, float height) => BounceSteepness * from * from + height;
}
