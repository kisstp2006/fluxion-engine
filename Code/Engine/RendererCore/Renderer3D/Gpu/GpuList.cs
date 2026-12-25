// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A list of <typeparamref name="T"/> kept on the CPU and in a GPU buffer, made again twice the size when the
/// list outgrows it. What changed is written before the next frame: a few items each where it goes; in a list that
/// scatters, more handed over packed, with the slot of each, for a compute pass to put in place; else, or when most of
/// the list changed, one span from the first changed to the last. What was added or given many at once is written in spans
/// of its own, however far apart they are.</summary>
internal sealed class GpuList<T>(Device device, string label, int capacity, BufferKind kind = BufferKind.Storage,
                                 BufferUsage usage = BufferUsage.None, bool scatters = false) : IGivesRoom, IDisposable
    where T : unmanaged
{
    /// <summary>The most groups a dispatch has across, and the threads in one.</summary>
    private const int MostGroups = 65535, GroupThreads = 64;
    /// <summary>So many changed items or fewer are written one by one.</summary>
    private const int WrittenAlone = 16;
    /// <summary>A change of more items at once is kept as a span, not item by item.</summary>
    private const int ItemsAtOnce = 64;
    /// <summary>Two spans with no more items between them than this are written as one.</summary>
    private const int MostBetween = 256;
    /// <summary>When more than a part this large of the list changed, it is written as one span.</summary>
    private const int SpanPart = 4;
    /// <summary>The most items one scatter pass puts in place, a word a thread: as many groups of 64 as a dispatch
    /// has across.</summary>
    private static int MostScattered => MostGroups * GroupThreads * sizeof(uint) / Unsafe.SizeOf<T>();
    private const int PackedAtLeast = 256;

    private T[] _items = new T[Math.Max(capacity, 1)];
    /// <summary>A mark for each item, of the upload it last changed before, and the changed items; only made for a list whose items
    /// change one by one, as they can be larger than the items.</summary>
    private uint[] _stamps = [];
    private int[] _changed = [];
    private int _changedCount;
    private uint _stamp = 1;
    /// <summary>The spans to write, in the order they changed.</summary>
    private readonly List<(int From, int To)> _spans = [];
    private int _gpuCapacity;
    private T[] _packed = [];
    private uint[] _targets = [];
    /// <summary>Room given back, from the start of the list to its end, no two pieces touching.</summary>
    private readonly List<(int At, int Count)> _free = [];

    public GpuBuffer Buffer { get; private set; }
    public int Count { get; private set; }

    /// <summary>In a list that scatters, the items handed over packed this frame, the slot of each, and how many.</summary>
    public GpuBuffer Packed { get; private set; }
    public GpuBuffer Targets { get; private set; }
    public int ScatteredCount { get; private set; }
    /// <summary>How many items the last upload wrote where they go.</summary>
    public int WrittenCount { get; private set; }
    public long ComputerBytes => (_items.Length + _packed.Length) * (long)Unsafe.SizeOf<T>() + (_stamps.Length + _changed.Length + _targets.Length) * (long)sizeof(uint);
    public Span<T> Items => _items.AsSpan(0, Count);

    public ref T this[int index] => ref _items[index];

    /// <summary>Adds <paramref name="values"/> at the end; where they start.</summary>
    public int Add(ReadOnlySpan<T> values)
    {
        var at = Count;
        Grow(Count + values.Length);
        values.CopyTo(_items.AsSpan(at));
        Count += values.Length;
        Changed(at, values.Length);
        return at;
    }

    public int Add(in T value)
    {
        Grow(Count + 1);
        _items[Count] = value;
        Changed(Count, 1);
        return Count++;
    }

    /// <summary>Room for <paramref name="count"/> more, left as they are, where some was given back or else at the end;
    /// where they start.</summary>
    public int Reserve(int count)
    {
        var free = _free.FindIndex(room => room.Count >= count);
        var at = free < 0 ? Count : _free[free].At;
        if (free < 0)
        {
            Grow(Count + count);
            Count += count;
        }
        else if (_free[free].Count == count) _free.RemoveAt(free);
        else _free[free] = (at + count, _free[free].Count - count);
        if (scatters) Changed(at, count);
        else if (count > 0) AddSpan(at, at + count);
        return at;
    }

    /// <summary>Has the list and its buffer grow at once to hold <paramref name="count"/> more items, where they would
    /// otherwise grow several times as those are added.</summary>
    public void MakeRoom(int count) => Grow(Count + count);

    /// <summary>Room no longer used, for <see cref="Reserve"/> to give again.</summary>
    public void GiveBack(int at, int count)
    {
        var after = _free.FindIndex(room => room.At > at);
        if (after < 0) after = _free.Count;
        if (after < _free.Count && at + count == _free[after].At)
        {
            count += _free[after].Count;
            _free.RemoveAt(after);
        }
        if (after > 0 && _free[after - 1].At + _free[after - 1].Count == at)
        {
            after--;
            (at, count) = (_free[after].At, _free[after].Count + count);
            _free.RemoveAt(after);
        }
        if (at + count == Count) Count = at;
        else _free.Insert(after, (at, count));
    }

    /// <summary>Forgets every item, keeping the room.</summary>
    public void Clear()
    {
        Count = 0;
        _free.Clear();
    }

    /// <summary>Writes items to the GPU now where the buffer already has room for them, else with the rest of what
    /// changed: for spans far apart, which <see cref="Upload"/> would write as one span from the first to the last.</summary>
    public void WriteThrough(int from, int count)
    {
        if (count <= 0) return;
        if (Buffer.IsNone || from + count > _gpuCapacity) Changed(from, count);
        else device.UpdateBuffer(Buffer, (nuint)(from * Unsafe.SizeOf<T>()), new ReadOnlySpan<T>(_items, from, count));
    }

    public void Set(int index, in T value)
    {
        _items[index] = value;
        Changed(index, 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Changed(int from, int count)
    {
        if (count <= 0) return;
        if (count > ItemsAtOnce)
        {
            AddSpan(from, from + count);
            return;
        }
        if (_stamps.Length < _items.Length) MakeMarks();
        for (var item = from; item < from + count; item++)
        {
            if (_stamps[item] == _stamp) continue;
            _stamps[item] = _stamp;
            _changed[_changedCount++] = item;
        }
    }

    private void MakeMarks()
    {
        Array.Resize(ref _stamps, _items.Length);
        Array.Resize(ref _changed, _items.Length);
    }

    /// <summary>A span to write: one that goes on where the last ended, as items added one after another do, makes that longer.</summary>
    private void AddSpan(int from, int to)
    {
        if (_spans.Count > 0 && _spans[^1] is var last && from >= last.From && from <= last.To + MostBetween) _spans[^1] = (last.From, Math.Max(last.To, to));
        else _spans.Add((from, to));
    }

    /// <summary>Writes the spans from the first in the list to the last, those that touch or nearly do as one.</summary>
    private void WriteSpans()
    {
        if (_spans.Count == 0) return;
        _spans.Sort();
        var (from, to) = _spans[0];
        foreach (var span in _spans)
        {
            if (span.From > to + MostBetween)
            {
                Write(from, to);
                from = span.From;
            }
            to = Math.Max(to, span.To);
        }
        Write(from, to);
        _spans.Clear();
    }

    private void Grow(int needed)
    {
        if (needed <= _items.Length) return;
        Array.Resize(ref _items, Math.Max(needed, _items.Length * 2));
    }

    /// <summary>Writes what changed to the GPU; true when a buffer was made again, and what binds it must take the new
    /// one.</summary>
    public bool Upload()
    {
        (ScatteredCount, WrittenCount) = (0, 0);
        var remade = false;
        if (Buffer.IsNone || Count > _gpuCapacity)
        {
            if (!Buffer.IsNone) device.Destroy(Buffer);
            _gpuCapacity = Math.Max(_items.Length, 1);
            Buffer = device.CreateBuffer(kind, (nuint)(_gpuCapacity * Unsafe.SizeOf<T>()), false, label, usage | BufferUsage.Storage);
            _spans.Clear();
            _spans.Add((0, Count));
            (_changedCount, remade) = (0, true);
        }
        if (scatters && Packed.IsNone) remade |= MakePacked(PackedAtLeast);
        var alone = _changedCount <= WrittenAlone;
        if (!alone && (!scatters || _changedCount > Count / SpanPart || _changedCount > MostScattered))
        {
            var (from, to) = (int.MaxValue, 0);
            for (var at = 0; at < _changedCount; at++) (from, to) = (Math.Min(from, _changed[at]), Math.Max(to, _changed[at] + 1));
            _spans.Add((from, to));
            _changedCount = 0;
        }
        WriteSpans();
        if (alone)
        {
            for (var at = 0; at < _changedCount; at++) Write(_changed[at], _changed[at] + 1);
        }
        else if (_changedCount > 0) remade |= Pack();
        _changedCount = 0;
        if (++_stamp == 0)
        {
            Array.Clear(_stamps);
            _stamp = 1;
        }
        return remade;
    }

    /// <summary>The changed items one after another, and the slot of each, for the scatter pass.</summary>
    private bool Pack()
    {
        var remade = _changedCount > _targets.Length && MakePacked(Math.Max(_changedCount, _targets.Length * 2));
        var count = 0;
        for (var at = 0; at < _changedCount; at++)
        {
            var item = _changed[at];
            if (item >= Count) continue;
            _packed[count] = _items[item];
            _targets[count++] = (uint)item;
        }
        if (count == 0) return remade;
        device.UpdateBuffer(Packed, 0, new ReadOnlySpan<T>(_packed, 0, count));
        device.UpdateBuffer(Targets, 0, new ReadOnlySpan<uint>(_targets, 0, count));
        ScatteredCount = count;
        return remade;
    }

    private bool MakePacked(int capacity)
    {
        if (!Packed.IsNone) device.Destroy(Packed);
        if (!Targets.IsNone) device.Destroy(Targets);
        _packed = new T[capacity];
        _targets = new uint[capacity];
        Packed = device.CreateBuffer(BufferKind.Storage, (nuint)(capacity * Unsafe.SizeOf<T>()), false, label + " changed", BufferUsage.Storage);
        Targets = device.CreateBuffer(BufferKind.Storage, (nuint)(capacity * sizeof(uint)), false, label + " targets", BufferUsage.Storage);
        return true;
    }

    private void Write(int from, int to)
    {
        to = Math.Min(to, Count);
        if (from >= to) return;
        device.UpdateBuffer(Buffer, (nuint)(from * Unsafe.SizeOf<T>()), new ReadOnlySpan<T>(_items, from, to - from));
        WrittenCount += to - from;
    }

    public void Dispose()
    {
        if (!Buffer.IsNone) device.Destroy(Buffer);
        if (!Packed.IsNone) device.Destroy(Packed);
        if (!Targets.IsNone) device.Destroy(Targets);
        (Buffer, Packed, Targets) = (default, default, default);
    }
}
