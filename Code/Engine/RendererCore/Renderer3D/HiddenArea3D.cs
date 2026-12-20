// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>
/// The part of an eye's picture its headset's lens hides, as triangles on the plane one unit in front of the eye, which
/// looks down −z: each point's x and y are the tangents of the angles to it, right and up, as OpenXR gives a visibility
/// mask. The renderer shades none of it that it need not and leaves all of it at the eye's clear colour. Set again in
/// place when the headset says it changed, which allocates only when it needs more room; empty, it hides nothing.
/// </summary>
public sealed class HiddenArea3D
{
    /// <summary>How many of <see cref="Corners"/> make a triangle.</summary>
    public const int TriangleCorners = 3;

    private Vector2[] _points = [];
    private uint[] _corners = [];
    private int _pointCount, _cornerCount;

    /// <summary>The triangles' corners.</summary>
    public ReadOnlySpan<Vector2> Points => _points.AsSpan(0, _pointCount);

    /// <summary>Three a triangle, each the place of a corner among <see cref="Points"/>.</summary>
    public ReadOnlySpan<uint> Corners => _corners.AsSpan(0, _cornerCount);

    /// <summary>Counts each change, for the renderer to see one.</summary>
    public int Revision { get; private set; }

    public bool IsEmpty => _cornerCount < TriangleCorners;

    /// <summary>The hidden part made <paramref name="points"/> joined by <paramref name="corners"/>, three a triangle; a
    /// last triangle without its three corners is left out.</summary>
    public void Set(ReadOnlySpan<Vector2> points, ReadOnlySpan<uint> corners)
    {
        if (_points.Length < points.Length) _points = new Vector2[points.Length];
        if (_corners.Length < corners.Length) _corners = new uint[corners.Length];
        points.CopyTo(_points);
        corners.CopyTo(_corners);
        (_pointCount, _cornerCount) = (points.Length, corners.Length - corners.Length % TriangleCorners);
        Revision++;
    }

    /// <summary>Nothing hidden.</summary>
    public void Clear()
    {
        (_pointCount, _cornerCount) = (0, 0);
        Revision++;
    }
}
