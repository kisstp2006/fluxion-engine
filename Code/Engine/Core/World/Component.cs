// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>A handle to an entity's <typeparamref name="T"/>: kept in a field, it finds the component again each time
/// it is used, so it stays right while the entity moves between tables. <see cref="Value"/> is a reference to the data
/// itself; a module's operations on the component are extension members on this handle, in the module's namespace.
/// <code>
/// var health = player.Get&lt;Health&gt;();
/// health.Value.Points -= 10;
/// ref var body = ref player.Get&lt;Body&gt;().Value;   // several fields at once
/// </code>
/// Used after the entity died or lost the component, it throws, saying which. A system's query gives the columns
/// straight, without handles.</summary>
public readonly struct Component<T> : IEquatable<Component<T>>, IComponentHandle where T : unmanaged
{
    /// <summary>The entities the component is among, held straight rather than through the game world: one step
    /// fewer each time it is read.</summary>
    private readonly Ecs.World? _entities;
    private readonly EntityId _id;
    /// <summary><typeparamref name="T"/>'s id among the entities, which never changes: asked for once, when the
    /// handle is made, rather than at every read.</summary>
    private readonly ushort _component;

    internal Component(Entity entity)
    {
        _entities = entity.WorldOrNull?.Entities;
        _id = entity.Id;
        _component = _entities?.Id<T>() ?? 0;
    }

    /// <summary>The entity it is on.</summary>
    public Entity Entity => EntityOf(_entities, _id);

    private static Entity EntityOf(Ecs.World? entities, EntityId id) => entities?.Owner is GameWorld world ? new(world, id) : default;

    /// <summary>The component's data, in place: good until the world next changes shape.</summary>
    public ref T Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var entities = _entities;
            if (entities is not null)
            {
                ref var found = ref entities.Find<T>(_id, _component);
                if (!Unsafe.IsNullRef(ref found)) return ref found;
            }
            return ref ThrowMissing(_entities, _id);
        }
    }

    /// <summary>Whether the entity is alive and has it switched on.</summary>
    public bool Exists => _entities is not null && _entities.Has<T>(_id);

    /// <summary>Whether it is switched on. Off, it is as if it were not on the entity, and on again as it was.</summary>
    public bool Enabled
    {
        get => Exists;
        set
        {
            var entities = Entity.World.Entities;
            if (!entities.Has<T>(_id) && !entities.IsDisabled<T>(_id)) ThrowMissing(_entities, _id);
            entities.SetEnabled<T>(_id, value);
        }
    }

    /// <summary>Takes it off the entity; false when it was not there.</summary>
    public bool Remove()
    {
        var entity = Entity;
        return !entity.IsNone && entity.Remove<T>();
    }

    /// <summary>Why an entity's <typeparamref name="T"/> cannot be had.</summary>
    internal static string Missing(Entity entity)
    {
        if (entity.IsNone) return $"no entity has a {typeof(T).Name}";
        if (!entity.IsAlive) return $"{entity} is gone, and its {typeof(T).Name} with it";
        return entity.World.Entities.IsDisabled<T>(entity.Id)
            ? $"{entity}'s {typeof(T).Name} is switched off"
            : $"{entity} has no {typeof(T).Name}";
    }

    /// <summary>Takes the handle in pieces, so a read that finds its component never copies it. Left for the compiler
    /// to see that it only throws, so a read puts it out of the way rather than in its loop.</summary>
    [DoesNotReturn]
    private static ref T ThrowMissing(Ecs.World? entities, EntityId id) =>
        throw new InvalidOperationException(Missing(EntityOf(entities, id)));

    public bool Equals(Component<T> other) => _entities == other._entities && _id == other._id;
    public override bool Equals([NotNullWhen(true)] object? other) => other is Component<T> component && Equals(component);
    public override int GetHashCode() => Entity.GetHashCode();
    public static bool operator ==(Component<T> left, Component<T> right) => left.Equals(right);
    public static bool operator !=(Component<T> left, Component<T> right) => !left.Equals(right);
    public override string ToString() => $"{typeof(T).Name} of {Entity}";
}
