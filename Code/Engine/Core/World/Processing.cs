// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>Whether an entity runs while the world is paused: as the one it hangs from does, only while the world is
/// not paused, only while it is, always, or never.</summary>
public enum ProcessingMode : byte { Inherit, Pausable, WhenPaused, Always, Disabled }

/// <summary>Has an entity, and what hangs from it, run while the world is paused or not: its controls and its sounds,
/// a pause menu's. A script says it for itself, by its <c>Pause</c>.</summary>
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
