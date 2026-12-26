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

    /// <summary>The camera of the world whose <see cref="Exposure3D"/> and <see cref="PicturePasses3D"/> the picture has; none, as it
    /// starts, is the world's current one.</summary>
    public Entity LooksLike { get; set; }

    /// <summary>Whether the picture has that camera's <see cref="PicturePasses3D"/>, and is not shown as it is without them. On, as it
    /// starts.</summary>
    public bool ShowsPasses { get; set; } = true;

    /// <summary>What stands behind all that is drawn, in place of the world's sky or background, which light the world as before; none, as it
    /// starts, shows those. A picture of a thing alone: once before black and once before white tells how much of it covers what is behind.</summary>
    public Core.Graphics.Color? Backdrop { get; set; }

    /// <summary>What it shows in place of the lit picture, whatever the world's own <see cref="Scene3D.DebugView"/>.</summary>
    public DebugView3D DebugView { get; set; }

    /// <summary>Whether a world with neither a light nor a sky is lit from where the camera stands, so that a scene just begun
    /// is not black. On, as it starts.</summary>
    public bool Headlamp { get; set; } = true;

    /// <summary>The ray into the world through <paramref name="pointer"/>, in pixels from the top left of a picture of this
    /// size, for <see cref="Picker3D"/>; none for a picture of no size.</summary>
    public (Vector3 From, Vector3 Along)? RayThrough(Vector2 pointer, uint width, uint height) =>
        CameraView3D.From(Lens, Placed, width, height, 0).RayThrough(pointer, new Vector2(width, height));

    /// <summary>Where <paramref name="point"/> of the world is on a picture of this size, in pixels from its top left; none for
    /// one behind the camera.</summary>
    public Vector2? PixelOf(Vector3 point, uint width, uint height)
    {
        var seen = Vector4.Transform(new Vector4(point, 1), CameraView3D.From(Lens, Placed, width, height, 0).PlainViewProjection);
        return seen.W <= 0 ? null : new Vector2((seen.X / seen.W + 1) / 2 * width, (1 - seen.Y / seen.W) / 2 * height);
    }
}
