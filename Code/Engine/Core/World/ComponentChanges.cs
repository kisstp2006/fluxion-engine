// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>Whose <typeparamref name="T"/> came, was written or went since it was last followed. The entity store keeps
/// no change ticks, so the values are compared with what they were, bytes at a time: no write is missed, whatever made it,
/// and what stands still costs that comparison alone.</summary>
/// <param name="switchedOffToo">Whether entities that are switched off are followed as well.</param>
public sealed class ComponentChanges<T>(bool switchedOffToo = false) where T : unmanaged
{
    /// <summary>Rows compared at once; a block that differs is compared row by row.</summary>
    private const int Block = 32;

    // The entities and their values in the store's order, and the last ones, for when that order changes.
    private EntityId[] _entities = [], _entitiesBefore = [];
    private T[] _values = [], _valuesBefore = [];
    private int[] _rowOf = [];
    private int _count;
    private Ecs.World? _world;
    private ulong _structure;

    /// <summary>The entities whose value came or was written, each once, in the store's order.</summary>
    public List<EntityId> Changed { get; } = [];
    /// <summary>The entities that no longer have one, or are no longer alive.</summary>
    public List<EntityId> Gone { get; } = [];

    /// <summary>Whether <paramref name="entity"/> had one when last followed.</summary>
    public bool Has(EntityId entity) => RowOf(entity) >= 0;

    private int RowOf(EntityId entity)
    {
        if (entity.Index >= (uint)_rowOf.Length) return -1;
        var row = _rowOf[entity.Index];
        return row < _count && _entities[row] == entity ? row : -1;
    }

    /// <summary>Finds what changed in <paramref name="world"/>; in another world than last time, all of it came.</summary>
    public void Follow(Ecs.World world)
    {
        Changed.Clear();
        Gone.Clear();
        if (!ReferenceEquals(world, _world)) (_world, _count) = (world, 0);
        else if (world.Structure == _structure)
        {
            Compare(world);
            return;
        }
        _structure = world.Structure;
        Rebuild(world);
    }

    private void Compare(Ecs.World world)
    {
        var first = 0;
        foreach (var chunk in world.Query<T>(switchedOffToo))
        {
            ReadOnlySpan<T> now = chunk.Column<T>(0);
            var kept = _values.AsSpan(first, now.Length);
            for (var from = 0; from < now.Length; from += Block)
            {
                var rows = Math.Min(Block, now.Length - from);
                if (Same(now.Slice(from, rows), kept.Slice(from, rows))) continue;
                for (var row = from; row < from + rows; row++)
                {
                    if (Same(now.Slice(row, 1), kept.Slice(row, 1))) continue;
                    kept[row] = now[row];
                    Changed.Add(_entities[first + row]);
                }
            }
            first += now.Length;
        }
    }

    /// <summary>The rows laid out anew, as entities came, went or moved between the store's tables.</summary>
    private void Rebuild(Ecs.World world)
    {
        (_entities, _entitiesBefore) = (_entitiesBefore, _entities);
        (_values, _valuesBefore) = (_valuesBefore, _values);
        var before = _count;
        _count = 0;
        foreach (var chunk in world.Query<T>(switchedOffToo))
        {
            ReadOnlySpan<T> now = chunk.Column<T>(0);
            ReadOnlySpan<EntityId> entities = chunk.Entities;
            if (_count + now.Length > _entities.Length)
            {
                var room = Math.Max(_count + now.Length, _entities.Length * 2);
                Array.Resize(ref _entities, room);
                Array.Resize(ref _values, room);
            }
            entities.CopyTo(_entities.AsSpan(_count));
            now.CopyTo(_values.AsSpan(_count));
            for (var from = 0; from < now.Length; from += Block)
            {
                var rows = Math.Min(Block, now.Length - from);
                if (!TakeAsBefore(entities.Slice(from, rows), now.Slice(from, rows), _count + from, before)) TakeEach(entities.Slice(from, rows), now.Slice(from, rows), _count + from, before);
            }
            _count += now.Length;
        }
        foreach (var entity in _entitiesBefore.AsSpan(0, before))
            if (!entity.IsNone) Gone.Add(entity);
    }

    /// <summary>A block of the new layout, its first row at <paramref name="first"/>, where the same entities stood together
    /// among the <paramref name="before"/> rows there were, as nearly all do; false where they did not.</summary>
    private bool TakeAsBefore(ReadOnlySpan<EntityId> entities, ReadOnlySpan<T> now, int first, int before)
    {
        if (entities[0].Index >= (uint)_rowOf.Length) return false;
        var was = _rowOf[entities[0].Index];
        if (was + entities.Length > before) return false;
        var stood = _entitiesBefore.AsSpan(was, entities.Length);
        if (!Same<EntityId>(entities, stood)) return false;
        stood.Clear();
        if (was != first)
            for (var row = 0; row < entities.Length; row++) _rowOf[entities[row].Index] = first + row;
        var values = _valuesBefore.AsSpan(was, now.Length);
        if (Same(now, values)) return true;
        for (var row = 0; row < now.Length; row++)
            if (!Same(now.Slice(row, 1), values.Slice(row, 1))) Changed.Add(entities[row]);
        return true;
    }

    /// <summary>A block whose entities stood apart, or were not there: each looked up by itself.</summary>
    private void TakeEach(ReadOnlySpan<EntityId> entities, ReadOnlySpan<T> now, int first, int before)
    {
        for (var row = 0; row < now.Length; row++)
        {
            var entity = entities[row];
            if (entity.Index >= (uint)_rowOf.Length) Array.Resize(ref _rowOf, (int)Math.Max(entity.Index + 1, _rowOf.Length * 2));
            var was = _rowOf[entity.Index];
            if (was >= before || _entitiesBefore[was] != entity) Changed.Add(entity);
            else
            {
                if (!Same(now.Slice(row, 1), _valuesBefore.AsSpan(was, 1))) Changed.Add(entity);
                _entitiesBefore[was] = default;
            }
            _rowOf[entity.Index] = first + row;
        }
    }

    private static bool Same<TRow>(ReadOnlySpan<TRow> now, ReadOnlySpan<TRow> kept) where TRow : unmanaged =>
        MemoryMarshal.AsBytes(now).SequenceEqual(MemoryMarshal.AsBytes(kept));
}
