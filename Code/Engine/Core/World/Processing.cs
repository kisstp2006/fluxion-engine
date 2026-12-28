// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>Whether an entity runs while the world is paused: as the one it hangs from does, only while the world is
/// not paused, only while it is, always, or never.</summary>
public enum ProcessingMode : byte { Inherit, Pausable, WhenPaused, Always, Disabled }

/// <summary>Has an entity, and what hangs from it, run while the world is paused or not: its controls and its sounds,
/// a pause menu's, its timers, tweens and animations. A script says it for itself, by its <c>Pause</c>.</summary>
[Component(Name = "Processing", SnakeCaseFields = true)]
public struct Processing
{
    public ProcessingMode Mode;

    /// <summary>Whether <paramref name="entity"/> runs now: as its own mode says, or the nearest one's above it that
    /// says; with none, while the world is not paused.</summary>
    public static bool Runs(Entity entity)
    {
        for (var above = entity; !above.IsNone; above = above.Parent)
            if (above.TryGet<Processing>(out var processing) && processing.Value.Mode != ProcessingMode.Inherit)
                return processing.Value.Mode switch
                {
                    ProcessingMode.Always => true,
                    ProcessingMode.Pausable => !entity.World.Paused,
                    ProcessingMode.WhenPaused => entity.World.Paused,
                    _ => false,
                };
        return !entity.World.Paused;
    }
}

/// <summary>Which of a world's entities run in this pass of a system that goes over many of them, as <see cref="Processing.Runs"/> says of
/// one. It costs next to nothing where no entity says a mode, and asks what several hang from once where they stand one after the other.
/// <code>
/// var running = new RunningEntities(World);
/// foreach (var entity in chunk.Entities)
///     if (running.Has(entity)) Move(entity, Time.Delta);
/// </code></summary>
public struct RunningEntities
{
    private readonly GameWorld _world;
    private readonly bool _anySaysMode;
    private EntityId _lastParent;
    private bool _lastParentRuns;

    public RunningEntities(GameWorld world)
    {
        (_world, _lastParentRuns) = (world, !world.Paused);
        foreach (var chunk in world.Entities.Query<Processing>()) _anySaysMode |= chunk.Entities.Length > 0;
    }

    public bool Has(EntityId entity)
    {
        if (!_anySaysMode) return !_world.Paused;
        if (_world.Entities.Has<Processing>(entity)) return Processing.Runs(_world.EntityOf(entity));
        var parent = _world.Tree.ParentOf(entity);
        if (parent != _lastParent) (_lastParent, _lastParentRuns) = (parent, parent.IsNone ? !_world.Paused : Processing.Runs(_world.EntityOf(parent)));
        return _lastParentRuns;
    }
}
