// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Threading;
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>Whose <typeparamref name="T"/> came, was written or went since it was last followed. The entity store keeps
/// no change ticks, so the values are compared with what they were, bytes at a time: no write is missed, whatever made it,
/// and what stands still costs that comparison alone.</summary>
/// <param name="switchedOffToo">Whether entities that are switched off are followed as well.</param>
public sealed class ComponentChanges<T>(bool switchedOffToo = false) where T : unmanaged
{
    /// <summary>Rows compared at once; in a block that differs the rows that do are looked for.</summary>
    private const int Block = 32;
    /// <summary>The table of a <see cref="Place"/> among the rows put out of theirs.</summary>
    private const int PutOut = -1;

    /// <summary>One of the store's tables as last seen.</summary>
    private sealed class Table
    {
        public EntityId[] Entities = [];
        public T[] Values = [];
        public int Count;
        /// <summary>The pass that last found the store to have it.</summary>
        public ulong Pass;

        public void Reserve(int rows)
        {
            if (rows <= Entities.Length) return;
            var room = Math.Max(rows, Entities.Length * 2);
            Array.Resize(ref Entities, room);
            Array.Resize(ref Values, room);
        }
    }

    private readonly record struct Place(int Table, int Row);

    private readonly List<Table> _tables = [];
    /// <summary>Which of them the store's tables are, in its order.</summary>
    private readonly List<int> _order = [];
    /// <summary>Where each entity is, by its index: true only while that row holds it.</summary>
    private Place[] _placeOf = [];
    /// <summary>What stood in rows that others took, until it is found elsewhere or is gone.</summary>
    private readonly List<(EntityId Entity, T Value)> _putOut = [];
    private Ecs.World? _world;
    private ulong _structure, _pass;

    /// <summary>The entities whose value came or was written, each once, in the store's order.</summary>
    public List<EntityId> Changed { get; } = [];
    /// <summary>The entities that no longer have one, or are no longer alive, each once, in no set order.</summary>
    public List<EntityId> Gone { get; } = [];

    /// <summary>Whether <paramref name="entity"/> had one when last followed.</summary>
    public bool Has(EntityId entity) => TryPlace(entity, out _);

    private bool TryPlace(EntityId entity, out Place place)
    {
        place = entity.Index < (uint)_placeOf.Length ? _placeOf[entity.Index] : default;
        if (place.Table == PutOut) return place.Row < _putOut.Count && _putOut[place.Row].Entity == entity;
        return place.Table < _tables.Count && place.Row < _tables[place.Table].Count && _tables[place.Table].Entities[place.Row] == entity;
    }

    /// <summary>Finds what changed in <paramref name="world"/>; in another world than last time, all of it came.</summary>
    public void Follow(Ecs.World world)
    {
        Changed.Clear();
        Gone.Clear();
        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            foreach (var table in _tables) table.Count = 0;
        }
        else if (world.Structure == _structure)
        {
            var at = 0;
            foreach (var chunk in world.Query<T>(switchedOffToo))
            {
                var table = _tables[_order[at++]];
                for (var from = 0; from < table.Count; from += Block) CompareBlock(table, chunk.Column<T>(0), from, Math.Min(Block, table.Count - from));
            }
            return;
        }
        _structure = world.Structure;
        Rebuild(world);
    }

    private void CompareBlock(Table table, ReadOnlySpan<T> now, int from, int rows)
    {
        var here = MemoryMarshal.AsBytes(now.Slice(from, rows));
        var kept = MemoryMarshal.AsBytes(table.Values.AsSpan(from, rows));
        if (here.SequenceEqual(kept)) return;
        var size = Unsafe.SizeOf<T>();
        for (var row = 0; row < rows; row++)
        {
            // As far as the bytes are the same, so are the rows.
            row += here[(row * size)..].CommonPrefixLength(kept[(row * size)..]) / size;
            if (row < rows) Write(table, now, from + row);
        }
    }

    private void CompareRow(Table table, ReadOnlySpan<T> now, int row)
    {
        if (!Same(now.Slice(row, 1), table.Values.AsSpan(row, 1))) Write(table, now, row);
    }

    private void Write(Table table, ReadOnlySpan<T> now, int row)
    {
        table.Values[row] = now[row];
        Changed.Add(table.Entities[row]);
    }

    /// <summary>Each table gone through against what it was, as entities came, went or moved between them: nearly all of
    /// them stand where they stood.</summary>
    private void Rebuild(Ecs.World world)
    {
        _pass++;
        _order.Clear();
        foreach (var chunk in world.Query<T>(switchedOffToo))
        {
            var index = TableOf(chunk.Entities);
            _order.Add(index);
            _tables[index].Pass = _pass;
            Rebuild(index, chunk.Entities, chunk.Column<T>(0));
        }
        for (var index = 0; index < _tables.Count; index++)
            if (_tables[index].Pass != _pass) Cut(index, 0);
        foreach (var (entity, _) in _putOut)
            if (!TryPlace(entity, out var place) || place.Table == PutOut) Gone.Add(entity);
        _putOut.Clear();
    }

    /// <summary>Which table the store's one with these entities was: the one whose middle row still holds the same; an
    /// empty one for none.</summary>
    private int TableOf(ReadOnlySpan<EntityId> entities)
    {
        var middle = entities.Length / 2;
        if (TryPlace(entities[middle], out var place) && place.Table != PutOut && place.Row == middle && _tables[place.Table].Pass != _pass) return place.Table;
        for (var index = 0; index < _tables.Count; index++)
            if (_tables[index].Count == 0 && _tables[index].Pass != _pass) return index;
        _tables.Add(new Table());
        return _tables.Count - 1;
    }

    private void Rebuild(int index, ReadOnlySpan<EntityId> entities, ReadOnlySpan<T> now)
    {
        var table = _tables[index];
        table.Reserve(now.Length);
        for (var from = 0; from < now.Length; from += Block)
        {
            var rows = Math.Min(Block, now.Length - from);
            if (from + rows <= table.Count && Same(entities.Slice(from, rows), table.Entities.AsSpan(from, rows)))
            {
                CompareBlock(table, now, from, rows);
                continue;
            }
            WorkInTurns.MayPause();
            for (var row = from; row < from + rows; row++)
            {
                if (row < table.Count && table.Entities[row] == entities[row]) CompareRow(table, now, row);
                else Take(index, row, entities[row], now.Slice(row, 1));
            }
        }
        Cut(index, now.Length);
    }

    /// <summary>A row that now holds another entity: one that came, or that stood somewhere else.</summary>
    private void Take(int index, int row, EntityId entity, ReadOnlySpan<T> now)
    {
        var table = _tables[index];
        if (!TryPlace(entity, out var was)) Changed.Add(entity);
        else
        {
            var before = was.Table == PutOut ? _putOut[was.Row].Value : _tables[was.Table].Values[was.Row];
            if (!Same(now, new ReadOnlySpan<T>(in before))) Changed.Add(entity);
        }
        if (row < table.Count) TakeOut(index, row);
        (table.Entities[row], table.Values[row]) = (entity, now[0]);
        if (entity.Index >= (uint)_placeOf.Length) Array.Resize(ref _placeOf, (int)Math.Max(entity.Index + 1, _placeOf.Length * 2));
        _placeOf[entity.Index] = new Place(index, row);
    }

    /// <summary>A table that has only so many <paramref name="rows"/> now.</summary>
    private void Cut(int index, int rows)
    {
        for (var row = rows; row < _tables[index].Count; row++) TakeOut(index, row);
        _tables[index].Count = rows;
    }

    /// <summary>What stood in a row kept aside, unless it was found elsewhere already.</summary>
    private void TakeOut(int index, int row)
    {
        var (entity, here) = (_tables[index].Entities[row], new Place(index, row));
        if (TryPlace(entity, out var place) && place != here) return;
        // Its index may be another's already, that came after it went.
        if (_placeOf[entity.Index] == here) _placeOf[entity.Index] = new Place(PutOut, _putOut.Count);
        _putOut.Add((entity, _tables[index].Values[row]));
    }

    private static bool Same<TRow>(ReadOnlySpan<TRow> now, ReadOnlySpan<TRow> kept) where TRow : unmanaged =>
        MemoryMarshal.AsBytes(now).SequenceEqual(MemoryMarshal.AsBytes(kept));
}
