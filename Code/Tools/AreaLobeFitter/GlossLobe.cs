// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.AreaLobeFitter;

/// <summary>What GGX with height-correlated Smith masking reflects toward a view, its Fresnel left out, times n.l: in
/// the frame whose z is the normal and whose x is the view along the surface.</summary>
internal readonly struct GlossLobe
{
    public GlossLobe(double alpha, double viewCosine)
    {
        Alpha = alpha;
        ViewCosine = viewCosine;
        View = new Vector3((float)Math.Sqrt(1 - viewCosine * viewCosine), 0, (float)viewCosine);
    }

    public double Alpha { get; }
    public double ViewCosine { get; }
    public Vector3 View { get; }

    /// <summary>The lobe toward the view of light from <paramref name="light"/>.</summary>
    public double Reflected(Vector3 light)
    {
        if (light.Z <= 0) return 0;
        var half = Vector3.Normalize(View + light);
        var alphaSquared = Alpha * Alpha;
        var lightCosine = (double)light.Z;
        var towardView = lightCosine * Math.Sqrt(ViewCosine * ViewCosine * (1 - alphaSquared) + alphaSquared);
        var towardLight = ViewCosine * Math.Sqrt(lightCosine * lightCosine * (1 - alphaSquared) + alphaSquared);
        return Distribution(half.Z) * 0.5 / (towardView + towardLight) * lightCosine;
    }

    /// <summary>The way light comes from when GGX chooses the half vector by <paramref name="first"/> and
    /// <paramref name="second"/> in [0, 1).</summary>
    public Vector3 Sampled(double first, double second)
    {
        var tangentSquared = Alpha * Alpha * second / (1 - second);
        var halfCosine = 1 / Math.Sqrt(1 + tangentSquared);
        var halfSine = Math.Sqrt(1 - halfCosine * halfCosine);
        var turn = 2 * Math.PI * first;
        var half = new Vector3((float)(halfSine * Math.Cos(turn)), (float)(halfSine * Math.Sin(turn)), (float)halfCosine);
        return 2 * Vector3.Dot(View, half) * half - View;
    }

    /// <summary>How likely <see cref="Sampled"/> chooses <paramref name="light"/>, over solid angle.</summary>
    public double Likelihood(Vector3 light)
    {
        var half = Vector3.Normalize(View + light);
        var viewHalf = (double)Vector3.Dot(View, half);
        return viewHalf <= 0 ? 0 : Distribution(half.Z) * half.Z / (4 * viewHalf);
    }

    private double Distribution(double halfCosine)
    {
        var alphaSquared = Alpha * Alpha;
        var spread = halfCosine * halfCosine * (alphaSquared - 1) + 1;
        return alphaSquared / (Math.PI * spread * spread);
    }
}
