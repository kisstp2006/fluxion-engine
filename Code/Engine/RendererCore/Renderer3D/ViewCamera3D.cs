// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>A camera that stands in no world, for a world to be looked at from outside without anything being put into it
/// (<see cref="SceneRenderer3D.Through"/>). The picture is the game's own but for what a player's eye or lens adds: it has
/// no depth of field, no motion blur and no lens effects.</summary>
public sealed class ViewCamera3D
{
    /// <summary>How it sees; its frames are gathered, as those of a camera with <see cref="Camera3D.Jitter"/> are.</summary>
    public Camera3D Lens = Camera3D.Perspective() with { Jitter = true };

    /// <summary>Where it stands in the world.</summary>
    public Transform3D Placed = new();

    /// <summary>The camera of the world whose <see cref="Exposure3D"/> the picture has; none, as it starts, is the world's
    /// current one.</summary>
    public Entity LooksLike { get; set; }

    /// <summary>What it shows in place of the lit picture, whatever the world's own <see cref="Scene3D.DebugView"/>.</summary>
    public DebugView3D DebugView { get; set; }

    /// <summary>Whether a world with neither a light nor a sky is lit from where the camera stands, so that a scene just begun
    /// is not black. On, as it starts.</summary>
    public bool Headlamp { get; set; } = true;
}
