// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.MaterialGraphs;

/// <summary>What an input of a surface comes to where no shader is needed for it: a number or a colour, linear, times a picture where it has one.</summary>
public sealed record PlainValue
{
    /// <summary>A number has it in each of its parts.</summary>
    public Vector4 Value { get; init; } = Vector4.One;
    /// <summary>The picture, as whoever asked for the material calls it; none for a plain value.</summary>
    public string? Picture { get; init; }
    /// <summary>Which channel of the picture a number is read from, nought for red; none where nobody says.</summary>
    public int? Channel { get; init; }
    /// <summary>How many times the picture repeats across the surface, where it says.</summary>
    public Vector2? Tiling { get; init; }
    /// <summary>How far the picture is moved after it is tiled, as a renderer adds it, where it says.</summary>
    public Vector2? Offset { get; init; }
    /// <summary>How deep a normal map looks.</summary>
    public float NormalScale { get; init; } = 1;
    /// <summary>Whether somebody said it, or it is as it always is.</summary>
    public bool IsSaid { get; init; }
}
