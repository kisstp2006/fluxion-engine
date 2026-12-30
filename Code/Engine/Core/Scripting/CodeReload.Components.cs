// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Runtime.CompilerServices;
using Fluxion.Ecs;

namespace Fluxion.Core.Scripting;

/// <summary>The components of the older code that the newer lays out otherwise. A world keeps a component's bytes under its
/// name, as its fields were when it was first asked for: one whose fields are still the same goes on where it is, and one
/// whose fields changed is taken off its entities, made again field by field as a script is, and given back.</summary>
public sealed partial class CodeReload
{
    /// <summary>A component type of the older code beside what it is in the newer.</summary>
    /// <param name="Next">The newer type; null where the newer code has none.</param>
    /// <param name="Fingerprint">What the newer one's bytes are, as a world names them.</param>
    private sealed record ComponentPair(string Name, Type Previous, Type? Next, string NextName, ulong Fingerprint);

    private ComponentPair[]? _componentPairs;

    /// <summary>How many components of entities were made again, as their fields changed.</summary>
    public int RemadeComponents { get; private set; }

    /// <summary>Gives each entity of <paramref name="world"/> its components of the older code as the newer lays them out.
    /// Before anything else is swapped, so that all of the newer code finds them by their numbers.</summary>
    internal void SwapComponents(Ecs.World world)
    {
        foreach (var pair in _componentPairs ??= [.. PairComponents()])
            if (world.Find(pair.Name) is { } id && (pair.Next is null || pair.NextName != pair.Name || world.InfoOf(id).Fingerprint != pair.Fingerprint))
                Swap(world, pair, id);
    }

    private IEnumerable<ComponentPair> PairComponents()
    {
        // Each type is described by a world, and this one is only asked for that.
        using var described = new Ecs.World();
        foreach (var type in _previous.SelectMany(TypesOf))
        {
            if (!IsComponent(type)) continue;
            var next = Newer(type) is { } newer && IsComponent(newer) ? newer : null;
            var fingerprint = next is null ? 0 : described.InfoOf(RowsOf(next).IdIn(described)).Fingerprint;
            yield return new(SavedName(type), type, next, next is null ? "" : SavedName(next), fingerprint);
        }
    }

    private static bool IsComponent(Type type) => type.IsValueType && !type.ContainsGenericParameters && type.IsDefined(typeof(ComponentAttribute), inherit: false);

    /// <summary>What saves and scenes call a type by.</summary>
    private static string SavedName(Type type) => type.GetCustomAttribute<ComponentAttribute>()?.Name ?? type.FullName!.Replace('+', '.');

    private void Swap(Ecs.World world, ComponentPair pair, ushort id)
    {
        var older = RowsOf(pair.Previous);
        var held = HoldersOf(world, id);
        if (pair.Next is null) Lose($"Component {pair.Name} does not exist in the new code. It was removed from {held.Count} entities.");
        var newer = pair.Next is null ? null : RowsOf(pair.Next);
        if (newer is not null) MakeAgain(world, held, (older, pair.Previous), (newer, pair.Next!));
        // From the last row to the first: no table has to fill a hole, so everyone keeps their order.
        for (var row = held.Count - 1; row >= 0; row--) older.Remove(world, held[row].Entity);
        world.Retire(id);
        if (newer is null) return;
        for (var row = 0; row < held.Count; row++) newer.Give(world, held[row].Entity, row, held[row].IsOn);
        RemadeComponents += held.Count;
    }

    /// <summary>Who has a component, and whether it is switched on there, in the world's order.</summary>
    private static List<(EntityId Entity, bool IsOn)> HoldersOf(Ecs.World world, ushort id)
    {
        var held = new List<(EntityId, bool)>();
        var other = world.InfoOf(id).Other;
        for (var table = 0; table < world.ArchetypeCount; table++)
        {
            var components = world.ComponentsOf(table);
            var isOn = components.Contains(id);
            if (!isOn && !components.Contains(other)) continue;
            foreach (var entity in world.EntitiesIn(table)) held.Add((entity, isOn));
        }
        return held;
    }

    /// <summary>Each value of the older type made one of the newer, which keeps them until they are given back.</summary>
    private void MakeAgain(Ecs.World world, List<(EntityId Entity, bool IsOn)> held, (ComponentRows Rows, Type Type) older, (ComponentRows Rows, Type Type) newer)
    {
        newer.Rows.Expect(held.Count);
        var copy = MakingOf(older.Type)!.Copy;
        // One object of each type, written over for each row.
        var (value, made) = (RuntimeHelpers.GetUninitializedObject(older.Type), Make(newer.Type, MadeByConstructor(newer.Type)));
        newer.Rows.Begin(made);
        for (var row = 0; row < held.Count; row++)
        {
            older.Rows.Read(world, held[row].Entity, value);
            newer.Rows.StartOver(made);
            copy(this, value, made, newer.Type.Name);
            newer.Rows.Keep(row, made);
        }
    }

    private static ComponentRows RowsOf(Type component) => (ComponentRows)Activator.CreateInstance(typeof(ComponentRows<>).MakeGenericType(component))!;

    /// <summary>The values of one component type, for code that knows the type at run time alone.</summary>
    private abstract class ComponentRows
    {
        public abstract ushort IdIn(Ecs.World world);
        public abstract void Read(Ecs.World world, EntityId entity, object into);
        public abstract void Remove(Ecs.World world, EntityId entity);

        public abstract void Expect(int count);
        /// <summary>Takes what a new one holds.</summary>
        public abstract void Begin(object made);
        /// <summary>Makes <paramref name="made"/> hold again what a new one does.</summary>
        public abstract void StartOver(object made);
        public abstract void Keep(int row, object made);
        public abstract void Give(Ecs.World world, EntityId entity, int row, bool isOn);
    }

    private sealed class ComponentRows<T> : ComponentRows where T : unmanaged
    {
        /// <summary>A tag is in no bytes, so there is nothing to read of it.</summary>
        private readonly bool _isTag = ComponentSchemas.TryGet<T>(out _, out var schema) && schema.IsTag;
        private T _new;
        private T[] _kept = [];

        public override ushort IdIn(Ecs.World world) => world.Id<T>();
        public override void Read(Ecs.World world, EntityId entity, object into)
        {
            if (!_isTag) Unsafe.Unbox<T>(into) = world.FindEvenDisabled<T>(entity);
        }

        public override void Remove(Ecs.World world, EntityId entity) => world.Remove<T>(entity);

        public override void Expect(int count) => _kept = new T[count];
        public override void Begin(object made) => _new = Unsafe.Unbox<T>(made);
        public override void StartOver(object made) => Unsafe.Unbox<T>(made) = _new;
        public override void Keep(int row, object made) => _kept[row] = Unsafe.Unbox<T>(made);
        public override void Give(Ecs.World world, EntityId entity, int row, bool isOn)
        {
            world.Add(entity, _kept[row]);
            if (!isOn) world.SetEnabled<T>(entity, false);
        }
    }
}
