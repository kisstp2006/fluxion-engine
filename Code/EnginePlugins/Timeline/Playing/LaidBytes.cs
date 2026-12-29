// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What lies over a field of a component, and what is under it, bit for bit: a number goes back as it was, though a track counts in shorter ones.</summary>
internal sealed class LaidBytes(GameWorld world, EntityId entity, PropertyField field)
{
    private readonly byte[] _under = new byte[field.Size], _laid = new byte[field.Size], _now = new byte[field.Size];

    public bool IsLaid { get; private set; }

    /// <summary>Notes what is there before something is laid over it: false where nothing can be, as the entity has no such component now.</summary>
    public bool Keep() => field.KeepBytes(world.Entities, entity, _under);

    /// <summary>Notes what is there now as laid by the timeline: whether there is anything.</summary>
    public bool Settle() => IsLaid = field.KeepBytes(world.Entities, entity, _laid);

    public void Lay(ReadOnlySpan<byte> value)
    {
        if (!Keep()) return;
        field.GiveBytes(world.Entities, entity, value);
        Settle();
    }

    /// <summary>Gives back what was under it, unless another has written there since: whether it did.</summary>
    public bool Lift()
    {
        if (!IsLaid) return false;
        IsLaid = false;
        return field.KeepBytes(world.Entities, entity, _now) && _now.AsSpan().SequenceEqual(_laid) && field.GiveBytes(world.Entities, entity, _under);
    }

    /// <summary>Leaves what is there, no longer the timeline's.</summary>
    public void Leave() => IsLaid = false;
}
