// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.AreaLobeFitter;

/// <summary>A cosine lobe seen through the inverse transform (a 0 b) (0 c 0) (d 0 1), kept as the table keeps it: a, b
/// and c times alpha, so that its numbers are near one at every roughness, and d.</summary>
internal readonly record struct TransformedCosine(double AlongScale, double Skew, double AcrossScale, double Lean)
{
    private const double RoundShare = 0.6;

    /// <summary>The first row's start: the round cosine narrowed to the lobe, as seen from straight above.</summary>
    public static TransformedCosine RoundStart { get; } = new(RoundShare, 0, RoundShare, 0);

    public static TransformedCosine From(ReadOnlySpan<double> numbers) => new(numbers[0], numbers[1], numbers[2], numbers[3]);

    public double[] Numbers() => [AlongScale, Skew, AcrossScale, Lean];

    /// <summary>The lobe's density toward <paramref name="light"/>, over solid angle, for a lobe of
    /// <paramref name="alpha"/>.</summary>
    public double Density(Vector3 light, double alpha)
    {
        double along = AlongScale / alpha, skew = Skew / alpha, across = AcrossScale / alpha;
        var x = along * light.X + skew * light.Z;
        var y = across * light.Y;
        var z = Lean * light.X + light.Z;
        var length = Math.Sqrt(x * x + y * y + z * z);
        var determinant = Math.Abs(along * across - skew * across * Lean);
        return Math.Max(z / length, 0) / Math.PI * determinant / (length * length * length);
    }
}
