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

    /// <summary>What <see cref="MiddleShown"/> asks.</summary>
    public Func<Vector2>? Shown { get; set; }

    public bool TryFind(out Vector2 middle)
    {
        middle = default;
        return Source is { } source && source(out middle);
    }

    /// <summary>The middle of what is shown of the world: where the camera is held by its limits, that and not what it looks at, and with no
    /// camera the middle of the picture. Null where nothing draws the world.</summary>
    public Vector2? MiddleShown => Shown?.Invoke();

    protected override void Initialize() { }
}
