// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>The colour spaces that MaterialX documents name, made the engine's: linear light by Rec. 709's primaries.</summary>
public static class ColourSpaces
{
    /// <summary>What a document's colours are in where it does not say.</summary>
    public const string Usual = "lin_rec709";

    private const float GammaExponent = 2.2f;
    private static readonly string[] AsGiven = [Usual, "lin_rec709_scene", "none", "raw", ""];
    private static readonly string[] Srgb = ["srgb_texture", "srgb_rec709_scene"];
    private static readonly string[] Gamma = ["g22_rec709", "g22_rec709_scene", "gamma22"];
    private static readonly string[] Ap1 = ["acescg", "lin_ap1", "lin_ap1_scene"];
    /// <summary>ACEScg's primaries to Rec. 709's, a row for each of red, green and blue.</summary>
    private static readonly Vector3 Ap1ToRed = new(1.70505f, -0.62179f, -0.08326f);
    private static readonly Vector3 Ap1ToGreen = new(-0.13026f, 1.14080f, -0.01055f);
    private static readonly Vector3 Ap1ToBlue = new(-0.02400f, -0.12897f, 1.15297f);

    /// <summary>One name for each that there is, the most usual first.</summary>
    public static IReadOnlyList<string> All { get; } = [Srgb[0], Usual, Gamma[0], Ap1[0]];

    public static bool IsKnown(string space) => AsGiven.Contains(space) || IsEncoded(space) || Ap1.Contains(space);

    /// <summary>Whether its numbers are as an eye sees them, as a picture for a screen has them, and not as much light as there is.</summary>
    public static bool IsEncoded(string space) => Srgb.Contains(space) || Gamma.Contains(space);

    /// <summary>The space of the colours of an element: its own, or the nearest that says one above it.</summary>
    public static string Of(MarkupElement? element)
    {
        for (var at = element; at is not null; at = at.Parent)
            if (at[GraphWords.Space] is { } space) return space;
        return Usual;
    }

    /// <summary>The numbers of a value of a document as light: only those of a colour are changed.</summary>
    internal static float[] ToLinear(float[] numbers, GraphType type, MarkupElement? element)
    {
        if (!type.IsColour() || element is null) return numbers;
        var linear = ToLinear(new Vector3(numbers[0], numbers[1], numbers[2]), Of(element));
        (numbers[0], numbers[1], numbers[2]) = (linear.X, linear.Y, linear.Z);
        return numbers;
    }

    /// <summary>A colour of a space, linear; one of a space that is not known stays as it is.</summary>
    public static Vector3 ToLinear(Vector3 colour, string space)
    {
        if (Srgb.Contains(space)) return new Vector3(Color.Decode(colour.X), Color.Decode(colour.Y), Color.Decode(colour.Z));
        // MaterialX's own colour management takes these as a plain power of 2.2.
        if (Gamma.Contains(space)) return new Vector3(FromGamma(colour.X), FromGamma(colour.Y), FromGamma(colour.Z));
        if (Ap1.Contains(space)) return new Vector3(Vector3.Dot(Ap1ToRed, colour), Vector3.Dot(Ap1ToGreen, colour), Vector3.Dot(Ap1ToBlue, colour));
        return colour;

        static float FromGamma(float encoded) => MathF.Pow(MathF.Max(encoded, 0), GammaExponent);
    }
}
