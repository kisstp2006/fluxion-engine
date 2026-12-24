// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What one reading of a scene's file calls its entities. A UUID in a file means what the file sees when it is opened
/// alone: a part of an instance in it goes by the instance's UUID in that file, whatever the world calls it.</summary>
internal sealed class SceneScope(Uuid? instance)
{
    /// <summary>The instance the file is read as; null for a scene opened itself.</summary>
    public Uuid? Instance { get; } = instance;

    public Dictionary<Uuid, EntityId> Entities { get; } = [];

    /// <summary>The instances in the file whose parts are not in <see cref="Entities"/> yet: most scenes never ask.</summary>
    public List<(Uuid Uuid, List<InstancePart> Parts)> Instances { get; } = [];

    /// <summary>The assets an old scene names by their paths.</summary>
    public Dictionary<string, AssetId> AssetsByPath { get; } = new(StringComparer.Ordinal);

    /// <summary>The living entity of that UUID: in the file first, then in the world; none when there is none.</summary>
    public EntityId Find(Uuid uuid, GameWorld world)
    {
        if (Entities.TryGetValue(uuid, out var entity) && world.Entities.IsAlive(entity)) return entity;
        if (Instances.Count > 0)
        {
            foreach (var (instance, parts) in Instances)
                foreach (var (part, steps) in parts)
                    if (steps is not null) Entities[steps.From(instance)] = part;
            Instances.Clear();
            if (Entities.TryGetValue(uuid, out entity) && world.Entities.IsAlive(entity)) return entity;
        }
        return world.Tree.FindUuid(uuid);
    }
}
