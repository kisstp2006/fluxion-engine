// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>Where the 3D world is seen from, for what needs to know it and not what draws it: the renderer says, by
/// its current camera. A world nothing draws in 3D has none.</summary>
public sealed class Viewpoint3D : WorldModule
{
    /// <summary>Finds where the viewer is this frame, facing its own -z; false for nowhere.</summary>
    public delegate bool Finder(out Transform3D placed);

    /// <summary>What <see cref="TryFind"/> asks.</summary>
    public Finder? Source { get; set; }

    /// <summary>Tells how the current camera sees; null for no camera.</summary>
    public Func<Sight3D?>? Sight { get; set; }

    /// <summary>Tells what is seen where in the main picture; null where nothing draws the world.</summary>
    public IPictureThings? Things { get; set; }

    /// <summary>Where a tool looks from instead, as one that flies about a game while it runs; null for none. Only the main picture shows it: the
    /// world's cameras, sounds and scripts notice nothing.</summary>
    public ToolView3D? Tool { get; set; }

    public bool TryFind(out Transform3D placed)
    {
        placed = default;
        return Source is { } source && source(out placed);
    }

    protected override void Initialize() { }
}

/// <summary>How a camera sees.</summary>
/// <param name="FieldOfView">How high, in radians.</param>
/// <param name="Height">How much of the world one that sees without depth shows from the bottom to the top; nought for one with depth.</param>
public readonly record struct Sight3D(float FieldOfView, float Height = 0);

/// <summary>A tool's look at the 3D world: from where, facing its own -z, and how high it sees, in radians; null as the camera of the world does.</summary>
public readonly record struct ToolView3D(Transform3D Placed, float? FieldOfView = null);
