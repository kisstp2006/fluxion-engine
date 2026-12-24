// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>What a scene on its way has made so far, kept from the rest of the world until all of it is there: its entities are off for
/// every system and script, <see cref="EntityTree"/> does not find them, and its layers neither come nor go.</summary>
internal sealed class HiddenParts(GameWorld world)
{
    private readonly List<EntityId> _entities = [];
    private readonly Dictionary<EntityId, bool> _isOn = [];
    private readonly List<LoadedLayer> _layers = [];

    public void Add(EntityId entity)
    {
        _entities.Add(entity);
        world.Tree.Hide(entity);
    }

    public void Add(LoadedLayer layer)
    {
        layer.IsHeldBack = true;
        _layers.Add(layer);
    }

    /// <summary>Keeps whether the scene has an entity on, for when it is shown; false for one that is not hidden itself.</summary>
    public bool Switch(EntityId entity, bool on)
    {
        if (!world.Tree.IsHiddenItself(entity)) return false;
        _isOn[entity] = on;
        return true;
    }

    public void Show()
    {
        Forget();
        foreach (var entity in _entities)
            if (_isOn.GetValueOrDefault(entity, true) && world.Entities.IsAlive(entity)) world.Tree.SetEnabled(entity, true);
        foreach (var layer in _layers) layer.LetComeAndGo();
    }

    /// <summary>They are hidden no longer, or gone.</summary>
    public void Forget()
    {
        world.Tree.ForgetHidden(_entities);
        if (world.TryGetModule<Scripts>(out var scripts)) scripts.LetStart();
    }
}
