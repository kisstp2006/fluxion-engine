// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The entities of a world that timelines switch on and off, and how each was before the first of them: all that switch one share it, as they stay switched from
/// frame to frame, and the last to let go of it gives it back.</summary>
internal sealed class SwitchedEntities : WorldModule
{
    private struct Switched
    {
        public bool WasOn, IsAskedOn;
        public int Users;
    }

    private readonly Dictionary<EntityId, Switched> _all = [];

    protected override void Initialize() { }

    /// <summary>One more that switches an entity: <see cref="LetGo"/> of it.</summary>
    public void Take(EntityId entity)
    {
        ref var switched = ref CollectionsMarshal.GetValueRefOrAddDefault(_all, entity, out var isKnown);
        if (!isKnown) switched.WasOn = World.Tree.IsEnabled(entity);
        switched.Users++;
    }

    /// <summary>Wants a taken entity on or off: the last to ask gets it (<see cref="Settle"/>). To switch one puts all under it somewhere else, which is not to be done for each that asks.</summary>
    public void Ask(EntityId entity, bool on) => CollectionsMarshal.GetValueRefOrNullRef(_all, entity).IsAskedOn = on;

    /// <summary>Switches each as it was asked for last.</summary>
    public void Settle()
    {
        foreach (var (entity, switched) in _all) Switch(entity, switched.IsAskedOn);
    }

    private void Switch(EntityId entity, bool on)
    {
        if (World.Entities.IsAlive(entity) && World.Tree.IsEnabled(entity) != on) World.Tree.SetEnabled(entity, on);
    }

    /// <summary>One less: the last leaves the entity as it was.</summary>
    /// <param name="kept">How it is to be from now on, once nobody switches it; null for how it was.</param>
    public void LetGo(EntityId entity, bool? kept)
    {
        ref var switched = ref CollectionsMarshal.GetValueRefOrNullRef(_all, entity);
        if (kept is { } on) switched.WasOn = on;
        if (--switched.Users > 0) return;
        _all.Remove(entity, out var last);
        Switch(entity, last.WasOn);
    }
}
