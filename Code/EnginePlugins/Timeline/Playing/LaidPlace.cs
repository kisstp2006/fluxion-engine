// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A transform that a timeline writes once a frame. One that is drawn between where two fixed steps had it would be drawn behind where it was put:
/// this has it drawn where it is.</summary>
internal sealed class LaidPlace
{
    private readonly EntityId _entity;
    private readonly Transforms2D? _in2D;
    private readonly Transforms3D? _in3D;

    private LaidPlace(EntityId entity, Transforms2D? in2D, Transforms3D? in3D) => (_entity, _in2D, _in3D) = (entity, in2D, in3D);

    /// <summary>For a slot that is part of a transform; null for any other.</summary>
    public static LaidPlace? Of(GameWorld world, AnimationRig rig, int slot)
    {
        ref readonly var target = ref rig.SlotAt(slot);
        if (target.Field?.Component.Type == typeof(Transform2D)) return new LaidPlace(target.Entity, world.ModuleOrAdd<Transforms2D>(), null);
        return target.Field?.Component.Type == typeof(Transform3D) ? new LaidPlace(target.Entity, null, world.ModuleOrAdd<Transforms3D>()) : null;
    }

    public void IsMoved()
    {
        _in2D?.Jumped(_entity);
        _in3D?.Jumped(_entity);
    }
}
