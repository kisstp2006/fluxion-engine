// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>Where the 2D world is seen from, for what needs to know it and not what draws it: the renderer says. A world nothing draws
/// in 2D has none.</summary>
public sealed class Viewpoint2D : WorldModule
{
    /// <summary>Finds what the current camera looks at; false for no camera.</summary>
    public delegate bool Finder(out Vector2 middle);

    /// <summary>What <see cref="TryFind"/> asks.</summary>
    public Finder? Source { get; set; }

    /// <summary>Tells what the current camera shows, held by its limits, and with no camera what is shown then.</summary>
    public Func<ToolView2D>? Shown { get; set; }

    /// <summary>Tells how wide a part of the world that is, in units of the world.</summary>
    public Func<float>? Width { get; set; }

    /// <summary>Tells what is seen where in the main picture; null where nothing draws the world.</summary>
    public IPictureThings? Things { get; set; }

    /// <summary>Where a tool looks instead, as one that moves about a game while it runs; null for none. Only the main picture shows it: the
    /// world's cameras, sounds and scripts notice nothing.</summary>
    public ToolView2D? Tool { get; set; }

    public bool TryFind(out Vector2 middle)
    {
        middle = default;
        return Source is { } source && source(out middle);
    }

    /// <summary>The middle of what is shown of the world: where the camera is held by its limits, that and not what it looks at, and with no
    /// camera the middle of the picture. Null where nothing draws the world.</summary>
    public Vector2? MiddleShown => Shown?.Invoke().Middle;

    /// <summary>How wide a part of the world is shown, in its units. Null where nothing draws the world.</summary>
    public float? WidthShown => Width?.Invoke();

    protected override void Initialize() { }
}

/// <summary>A look at the 2D world, a camera's or a tool's: the middle of what it sees, how many pixels a unit is, and how far it is turned, in radians.</summary>
public readonly record struct ToolView2D(Vector2 Middle, float Zoom = 1, float Rotation = 0);
