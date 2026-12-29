// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The resources of the values that timelines left in the fields of a world, which nobody else holds once the player is gone: each until another is left in its
/// place, until its entity is gone, or until the world is.</summary>
internal sealed class LeftResources : WorldModule
{
    private readonly Dictionary<(EntityId Entity, string Field), HeldResources> _held = [];

    protected override void Initialize() { }

    /// <summary>Takes over what the value that is left in a field holds.</summary>
    /// <param name="field">Its name with its component's or its script's, <c>MeshInstance3D.mesh</c>.</param>
    public void Leave(EntityId entity, string field, HeldResources value)
    {
        foreach (var (place, held) in _held)
            if (place == (entity, field) || !World.Entities.IsAlive(place.Entity))
            {
                _held.Remove(place);
                held.LetGo();
            }
        if (!value.IsEmpty) _held.Add((entity, field), value);
    }

    public override void Dispose()
    {
        foreach (var held in _held.Values) held.LetGo();
        _held.Clear();
        base.Dispose();
    }
}
