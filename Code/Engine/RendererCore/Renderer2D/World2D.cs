// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A separate 2D world rooted at an entity, with its own rendered picture.</summary>
[Component(Name = "World2D", SnakeCaseFields = true)]
public struct RenderView2D
{
    public uint Width = 640, Height = 400;
    public Color ClearColor = Color.Black;
    public TextureFilter Filter = TextureFilter.Linear;
    [SavedAs("energy")] public float Intensity = 1;
    public bool Interactive = true;
    [SavedAs("active")] public bool Enabled = true;

    public RenderView2D() { }
}

/// <summary>Shows the picture drawn by a view or separate 2D world.</summary>
[Component(Name = "ViewTexture", SnakeCaseFields = true)]
public struct ViewTexture
{
    public EntityId View;
}

/// <summary>Finds which separate 2D world owns an entity.</summary>
public static class World2DOwnership
{
    public static Entity Of(Entity entity)
    {
        for (var current = entity; !current.IsNone; current = current.Parent)
            if (current.Has<RenderView2D>()) return current;
        return Entity.None;
    }
}

/// <summary>Where the pointer is on a 2D world's picture, as what shows the picture in the 3D world finds it: the
/// nearest of the meshes the ray through the pointer meets, by their UVs, in the picture's pixels from its top left.
/// One world has the pointer, the nearest; written each frame the 3D world is drawn.</summary>
public sealed class World2DPointers : WorldModule
{
    private EntityId _world;
    private Vector2 _at;
    private float _distance = float.PositiveInfinity;

    /// <summary>The ray a player's hand points along in the 3D world, by where it starts and its way, which is then the
    /// pointer instead of the mouse; null where no hand points.</summary>
    public (Vector3 From, Vector3 Way)? HandRay { get; set; }

    protected override void Initialize() { }

    /// <summary>Forgets the last frame's: before the meshes are asked again.</summary>
    public void Clear() => (_world, _distance) = (EntityId.None, float.PositiveInfinity);

    /// <summary>The pointer meets <paramref name="world"/>'s picture at <paramref name="at"/>, this far from the eye:
    /// kept if it is the nearest yet.</summary>
    public void Offer(EntityId world, Vector2 at, float distance)
    {
        if (distance >= _distance) return;
        (_world, _at, _distance) = (world, at, distance);
    }

    public bool TryGet(EntityId world, out Vector2 at)
    {
        at = _at;
        return !world.IsNone && world == _world;
    }
}
