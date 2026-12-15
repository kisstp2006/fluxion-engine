// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A separate 2D world rooted at an entity, with its own rendered picture.</summary>
[Component(Name = "World2D", SnakeCaseFields = true)]
public struct World2D
{
    public uint Width = 640, Height = 400;
    public Color ClearColor = Color.Black;
    public TextureFilter Filter = TextureFilter.Linear;
    public float Energy = 1;
    public bool Interactive = true, Active = true;

    public World2D() { }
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
            if (current.Has<World2D>()) return current;
        return Entity.None;
    }
}
