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

/// <summary>A tool's look at the 3D world: from where, facing its own -z, and how high it sees, in radians; null as the camera of the world does.</summary>
public readonly record struct ToolView3D(Transform3D Placed, float? FieldOfView = null);
