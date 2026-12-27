// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>A part of a world that works on it each frame: physics, the render world, sound, navigation. A module
/// adds its systems to the schedule when it joins a world and keeps its own state beside the entities, not in their
/// components.</summary>
public abstract class WorldModule : IDisposable
{
    /// <summary>The world it joined; set before <see cref="Initialize"/>.</summary>
    public GameWorld World { get; private set; } = null!;

    /// <summary>Adds the module's systems, handlers and state. Called once, when it joins.</summary>
    protected abstract void Initialize();

    /// <summary>Once a frame, at its very end, after the tree has let go of the dead.</summary>
    protected internal virtual void OnFrameEnd() { }

    internal void Join(GameWorld world)
    {
        World = world;
        Initialize();
    }

    /// <summary>Lets go of what the module holds, after the world's last frame. Modules go in the reverse order they
    /// joined, so one goes before what it was built on.</summary>
    public virtual void Dispose() => GC.SuppressFinalize(this);

    private HashSet<EntityId>? _warned;

    /// <summary>For a warning that would else be said in each frame: whether this module has none of a thing said yet. From then on it has.</summary>
    /// <param name="thing">To be named in the words, and handed to the log beside them.</param>
    protected bool WarnsFirst(EntityId id, out Entity thing)
    {
        thing = World.EntityOf(id);
        return (_warned ??= []).Add(id);
    }
}
