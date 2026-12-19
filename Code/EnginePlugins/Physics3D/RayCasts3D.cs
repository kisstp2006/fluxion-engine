// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Physics3D;

namespace Fluxion.Plugins.Physics3D;

/// <summary>Rays cast into the 3D physics: each <see cref="RayCast3D"/>'s, after every step and when asked.</summary>
public sealed partial class PhysicsWorld3D
{
    private void UpdateRayCasts()
    {
        foreach (var chunk in _entities.Query<RayCast3D>())
        {
            var rays = chunk.Column<RayCast3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < rays.Length; row++) Cast(entities[row], ref rays[row]);
        }
    }

    /// <summary>Asks one <see cref="RayCast3D"/> now rather than at the next physics step.</summary>
    public void UpdateRayCast(EntityId entity)
    {
        ref var ray = ref _entities.Find<RayCast3D>(entity, _rayId);
        if (!Unsafe.IsNullRef(ref ray)) Cast(entity, ref ray);
    }

    private void Cast(EntityId entity, ref RayCast3D ray)
    {
        ray.Colliding = false;
        ray.Collider = ray.Shape = EntityId.None;
        if (!_transforms.TryWorldTransform(entity, out var placed)) return;
        var from = placed.Position;
        var to = placed.Apply(ray.Target);
        // The body it is on: its own, or the nearest one above it.
        var own = default(Body);
        if (ray.ExcludeParent)
        {
            var at = entity;
            for (var depth = 0; !at.IsNone && depth < Transform3D.MaxDepth; depth++, at = _tree.ParentOf(at))
            {
                own = BodyOf(at);
                if (!own.IsNone) break;
            }
        }
        var filter = QueryFilter.Default with { Mask = ray.CollisionMask, Sensors = ray.HitAreas, Ignore = own };
        if (CastRay(from, to, filter) is not { } hit) return;
        ray.Colliding = true;
        ray.Collider = hit.Collider;
        ray.Shape = hit.Shape;
        ray.Point = hit.Point;
        ray.Normal = hit.Normal;
    }
}
