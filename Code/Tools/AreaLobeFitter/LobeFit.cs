// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.AreaLobeFitter;

/// <summary>One cell's fit: ways over the hemisphere chosen by the lobe and evenly, weighted for both, each with the
/// lobe's density over its albedo and the region it falls in; and how far a transformed cosine is from the lobe, region
/// by region as a share of each region's light (or of a fiftieth of the brightest region's, where it is darker), plus
/// the shape weight times Heitz's cubic error over every way, as a share of the lobe's own.</summary>
internal sealed class LobeFit
{
    private const int GlossSamples = 4096, EvenSamples = 4096;
    /// <summary>The hemisphere's regions: bands of equal solid angle, by sectors round the normal from the view's side
    /// to the far side, the two halves mirrored.</summary>
    private const int Bands = 8, Sectors = 8, Regions = Bands * Sectors;
    private const double DarkestShare = 0.02;
    private const int Iterations = 600;
    private const double FirstStep = 0.05;
    private const double HoldWeight = 1e-3;
    private const float LowestLight = 1e-5f;

    private readonly GlossLobe _lobe;
    private readonly double _shapeWeight;
    private readonly List<Vector3> _ways = [];
    private readonly List<double> _weights = [];
    private readonly List<double> _densities = [];
    private readonly List<int> _regions = [];
    private readonly double[] _regionShares = new double[Regions];
    private readonly double _darkest;
    private readonly double _cubicNorm;

    public LobeFit(GlossLobe lobe, double shapeWeight)
    {
        _lobe = lobe;
        _shapeWeight = shapeWeight;
        var reflected = new List<double>();
        for (var sample = 0; sample < GlossSamples + EvenSamples; sample++)
        {
            var glossy = sample < GlossSamples;
            var (first, second) = glossy ? Hammersley(sample, GlossSamples) : Hammersley(sample - GlossSamples, EvenSamples);
            var light = glossy ? lobe.Sampled(first, second) : Even(first, second);
            if (light.Z <= LowestLight) continue;
            light = Vector3.Normalize(light);
            _ways.Add(light);
            _weights.Add(1 / (GlossSamples * lobe.Likelihood(light) + EvenSamples / (2 * Math.PI)));
            reflected.Add(lobe.Reflected(light));
            _regions.Add(RegionOf(light));
        }
        var albedo = 0.0;
        for (var at = 0; at < _ways.Count; at++) albedo += reflected[at] * _weights[at];
        var cubic = 0.0;
        for (var at = 0; at < _ways.Count; at++)
        {
            var density = reflected[at] / albedo;
            _densities.Add(density);
            _regionShares[_regions[at]] += density * _weights[at];
            cubic += density * density * density * _weights[at];
        }
        _cubicNorm = cubic;
        _darkest = DarkestShare * _regionShares.Max();
    }

    /// <summary>The cosine nearest the lobe, held loosely at <paramref name="start"/>: a lobe much narrower than the
    /// hemisphere looks the same with any lean, its scales grown with it, and unheld they run away without end.</summary>
    public TransformedCosine Minimised(TransformedCosine start)
    {
        var from = start.Numbers();
        return TransformedCosine.From(Simplex.Minimised(numbers => Error(numbers) + HoldWeight * Strayed(numbers, from), from, FirstStep, Iterations));
    }

    private static double Strayed(double[] numbers, double[] from)
    {
        var strayed = 0.0;
        for (var number = 0; number < numbers.Length; number++)
        {
            var share = (numbers[number] - from[number]) / (1 + Math.Abs(from[number]));
            strayed += share * share;
        }
        return strayed;
    }

    /// <summary>The region the cosine is furthest from the lobe in, as a share of its light.</summary>
    public double WorstRegion(TransformedCosine cosine)
    {
        var shares = RegionShares(cosine);
        var worst = 0.0;
        for (var region = 0; region < Regions; region++)
            worst = Math.Max(worst, Math.Abs(shares[region] - _regionShares[region]) / Math.Max(_regionShares[region], _darkest));
        return worst;
    }

    private double Error(double[] numbers)
    {
        var cosine = TransformedCosine.From(numbers);
        if (cosine.AlongScale <= 0 || cosine.AcrossScale <= 0) return double.MaxValue;
        var shares = RegionShares(cosine);
        var regionError = 0.0;
        for (var region = 0; region < Regions; region++)
        {
            var apart = (shares[region] - _regionShares[region]) / Math.Max(_regionShares[region], _darkest);
            regionError += apart * apart;
        }
        var cubic = 0.0;
        for (var at = 0; at < _ways.Count; at++)
        {
            var apart = Math.Abs(cosine.Density(_ways[at], _lobe.Alpha) - _densities[at]);
            cubic += apart * apart * apart * _weights[at];
        }
        return regionError + _shapeWeight * cubic / _cubicNorm;
    }

    private double[] RegionShares(TransformedCosine cosine)
    {
        var shares = new double[Regions];
        for (var at = 0; at < _ways.Count; at++) shares[_regions[at]] += cosine.Density(_ways[at], _lobe.Alpha) * _weights[at];
        return shares;
    }

    private static int RegionOf(Vector3 light)
    {
        var band = Math.Min((int)(light.Z * Bands), Bands - 1);
        var sector = Math.Min((int)(Math.Abs(Math.Atan2(light.Y, light.X)) / Math.PI * Sectors), Sectors - 1);
        return band * Sectors + sector;
    }

    private static Vector3 Even(double first, double second)
    {
        var sine = Math.Sqrt(1 - second * second);
        var turn = 2 * Math.PI * first;
        return new Vector3((float)(sine * Math.Cos(turn)), (float)(sine * Math.Sin(turn)), (float)second);
    }

    private static (double First, double Second) Hammersley(int index, int count)
    {
        var bits = (uint)index;
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return ((index + 0.5) / count, bits * 2.3283064365386963e-10);
    }
}
