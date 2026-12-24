// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What one reading of a scene's file calls its entities. A UUID in a file means what the file sees when it is opened
/// alone: a part of an instance in it goes by the instance's UUID in that file, whatever the world calls it.</summary>
internal sealed class SceneScope(Uuid? instance, Dictionary<string, AssetId>? assetsByPath = null)
{
    /// <summary>The instance the file is read as; null for a scene opened itself.</summary>
    public Uuid? Instance { get; } = instance;

    public Dictionary<Uuid, EntityId> Entities { get; } = [];

    /// <summary>The instances in the file whose parts are not in <see cref="Entities"/> yet: most scenes never ask.</summary>
    public List<(Uuid Uuid, List<InstancePart> Parts)> Instances { get; } = [];

    /// <summary>The assets an old scene names by their paths, kept by whoever opened it where it gave the list.</summary>
    public Dictionary<string, AssetId> AssetsByPath { get; } = assetsByPath ?? new(StringComparer.Ordinal);

    /// <summary>The file, for what is said of it later.</summary>
    public string Source { get; init; } = "";

    /// <summary>The root of the instance the file is read as; none for a scene opened itself.</summary>
    public EntityId Root { get; set; }

    /// <summary>What hangs in the file's layers, or may: it is made again each time they come.</summary>
    public List<HungEntities> Hung { get; } = [];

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

/// <summary>An entity of a scene that hangs in a layer, and all that hangs from it, as the scene has them.</summary>
/// <param name="Parent">What the first hangs from, which is the layer or a part inside it.</param>
internal sealed record HungEntities(Uuid Parent, Uuid[] Entities, string Text)
{
    public Uuid Top => Entities[0];
}

