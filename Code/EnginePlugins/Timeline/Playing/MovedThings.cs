// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Things whose place is asked for, with all that they hang from: a track that moves one of these moves them.</summary>
public sealed class MovedThings
{
    private readonly GameWorld _world;
    private readonly HashSet<EntityId> _things = [];

    internal MovedThings(GameWorld world, BoneAt first)
    {
        _world = world;
        Add(first);
    }

    /// <summary>Whether the bones of those count too, as one of them is a bone or hangs from one.</summary>
    public bool HasBones { get; private set; }

    /// <summary>Grows with each that is added and was not there.</summary>
    internal int Size => _things.Count + (HasBones ? 1 : 0);

    /// <summary>Adds a thing with all that it hangs from.</summary>
    public void Add(BoneAt thing)
    {
        HasBones |= thing.IsBone;
        for (var entity = _world.EntityOf(thing.Entity); entity.IsAlive; entity = entity.Parent)
        {
            _things.Add(entity.Id);
            HasBones |= entity.Has<BoneAttachment3D>();
        }
    }

    public bool Contains(EntityId entity) => _things.Contains(entity);
}
