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

    public bool TryFind(out Transform3D placed)
    {
        placed = default;
        return Source is { } source && source(out placed);
    }

    protected override void Initialize() { }
}
