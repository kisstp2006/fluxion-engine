// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>What is in the player's way: every collider of the world but those of the things in their hands and of the
/// character body that carries them, which move with them.</summary>
internal readonly ref struct PlayerSpace3D(PhysicsWorld3D physics, uint mask, EntityId carrier = default)
{
    private const int MostHits = 16;

    /// <summary>The first thing from one point to another.</summary>
    public RayHit3D? CastRay(Vector3 from, Vector3 to)
    {
        var filter = QueryFilter.Default with { Mask = mask };
        if (physics.CastRay(from, to, filter) is not { } first) return null;
        if (!IsTheirs(first.Body)) return first;
        Span<RayHit> hits = stackalloc RayHit[MostHits];
        RayHit3D? nearest = null;
        foreach (var hit in physics.Physics.CastRayAll(from, to - from, hits, filter))
        {
            var collider = physics.EntityOf(hit.Shape);
            if (IsTheirs(collider) || hit.Fraction >= (nearest?.Fraction ?? float.MaxValue)) continue;
            nearest = new RayHit3D(physics.ObjectOf(collider), collider, hit.Point, hit.Normal, hit.Fraction);
        }
        return nearest;
    }

    /// <summary>The first thing the player's body meets on its way.</summary>
    public RayHit3D? CastBody(in Collider3D body, Vector3 middle, Vector3 motion)
    {
        var wall = physics.CastShape(body, middle, Quaternion.Identity, motion, QueryFilter.Default with { Mask = mask });
        if (wall is not { } first || !IsTheirs(first.Body)) return wall;
        wall = physics.CastShape(body, middle, Quaternion.Identity, motion, QueryFilter.Default with { Mask = mask, Ignore = physics.BodyOf(first.Body) });
        // A second held thing hides what is past it, so the place the body goes to is asked instead.
        return wall is { } second && IsTheirs(second.Body) && HasRoom(body, middle + motion) ? null : wall;
    }

    /// <summary>Whether nothing is where the player's body would be.</summary>
    public bool HasRoom(in Collider3D body, Vector3 middle)
    {
        Span<EntityId> found = stackalloc EntityId[MostHits];
        var count = physics.OverlapShape(body, middle, Quaternion.Identity, found, QueryFilter.Default with { Mask = mask });
        foreach (var collider in found[..count])
            if (!IsTheirs(collider)) return false;
        return true;
    }

    private bool IsTheirs(EntityId collider) => physics.ObjectOf(collider) is var owner && (owner == carrier && !owner.IsNone || physics.World.Entities.Has<XrHeld3D>(owner));
}
