// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Core.Spatial;

/// <summary>A look at the 2D world that a hand steers and that is no camera of the world, as the view of an editor is. Each act gives the look that
/// comes of it.</summary>
/// <param name="Middle">The middle of what it shows.</param>
/// <param name="Zoom">How many pixels a unit of the world is.</param>
/// <param name="Rotation">How far it is turned, in radians.</param>
public readonly record struct FreeView2D(Vector2 Middle, float Zoom = 1, float Rotation = 0)
{
    public const float LeastZoom = 0.02f, MostZoom = 64;
    private const float NearerStep = 1.18f;
    /// <summary>So near to a whole number, as a part of itself, the zoom becomes that.</summary>
    private const float NearWhole = 0.08f;

    private Vector2 InWorld(Vector2 way)
    {
        if (Rotation == 0) return way / Zoom;
        var (sine, cosine) = MathF.SinCos(Rotation);
        return new Vector2(way.X * cosine - way.Y * sine, way.X * sine + way.Y * cosine) / Zoom;
    }

    /// <summary>What of the world is at a pixel of a picture of this size.</summary>
    public Vector2 PlaceAt(Vector2 pixel, Vector2 size) => Middle + InWorld(pixel - size / 2);

    /// <summary>Goes with the pointer, as if it held the world.</summary>
    public FreeView2D Slid(Vector2 byPixels) => this with { Middle = Middle - InWorld(byPixels) };

    /// <summary>Shows the world larger, or smaller by less than nought steps: what is under the pointer stays there.</summary>
    public FreeView2D Nearer(float steps, Vector2 pointer, Vector2 size)
    {
        var under = PlaceAt(pointer, size);
        var zoom = Math.Clamp(Zoom * MathF.Pow(NearerStep, steps), LeastZoom, MostZoom);
        // Pixels are whole ones at once, twice, three times the size.
        var whole = MathF.Round(zoom);
        if (whole >= 1 && whole != Zoom && MathF.Abs(zoom - whole) < zoom * NearWhole) zoom = whole;
        var nearer = this with { Zoom = zoom };
        return nearer with { Middle = under - nearer.InWorld(pointer - size / 2) };
    }

    /// <summary>The same moved by less than half a pixel, so that pictures that are not turned lie on whole ones.</summary>
    public FreeView2D OnPixels(Vector2 size)
    {
        var zoom = Zoom;
        float Whole(float middle, float length) => (MathF.Round(middle * zoom - length / 2) + length / 2) / zoom;
        return Rotation == 0 ? this with { Middle = new(Whole(Middle.X, size.X), Whole(Middle.Y, size.Y)) } : this;
    }
}
