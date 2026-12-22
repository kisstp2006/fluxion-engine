// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Physics3D;
using Fluxion.Plugins.Physics3D;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>What is in the player's way: every collider of the world but those of the things in their hands, which move
/// with them.</summary>
internal readonly ref struct PlayerSpace3D(PhysicsWorld3D physics, uint mask)
{
    private const int MostHits = 16;

    /// <summary>The first thing from one point to another.</summary>
    public RayHit3D? CastRay(Vector3 from, Vector3 to)
    {
        var filter = QueryFilter.Default with { Mask = mask };
        if (physics.CastRay(from, to, filter) is not { } first) return null;
        if (!IsHeld(first.Collider)) return first;
        Span<RayHit> hits = stackalloc RayHit[MostHits];
        RayHit3D? nearest = null;
        foreach (var hit in physics.Physics.CastRayAll(from, to - from, hits, filter))
        {
            var collider = physics.EntityOf(hit.Shape);
            if (IsHeld(collider) || hit.Fraction >= (nearest?.Fraction ?? float.MaxValue)) continue;
            nearest = new RayHit3D(physics.ObjectOf(collider), collider, hit.Point, hit.Normal, hit.Fraction);
        }
        return nearest;
    }

    /// <summary>The first thing the player's body meets on its way.</summary>
    public RayHit3D? CastBody(in Collider3D body, Vector3 middle, Vector3 motion)
    {
        var wall = physics.CastShape(body, middle, Quaternion.Identity, motion, QueryFilter.Default with { Mask = mask });
        if (wall is not { } first || !IsHeld(first.Collider)) return wall;
        wall = physics.CastShape(body, middle, Quaternion.Identity, motion, QueryFilter.Default with { Mask = mask, Ignore = physics.BodyOf(first.Collider) });
        // A second held thing hides what is past it, so the place the body goes to is asked instead.
        return wall is { } second && IsHeld(second.Collider) && HasRoom(body, middle + motion) ? null : wall;
    }

    /// <summary>Whether nothing is where the player's body would be.</summary>
    public bool HasRoom(in Collider3D body, Vector3 middle)
    {
        Span<EntityId> found = stackalloc EntityId[MostHits];
        var count = physics.OverlapShape(body, middle, Quaternion.Identity, found, QueryFilter.Default with { Mask = mask });
        foreach (var collider in found[..count])
            if (!IsHeld(collider)) return false;
        return true;
    }

    private bool IsHeld(EntityId collider) => physics.World.Entities.Has<XrHeld3D>(physics.ObjectOf(collider));
}
