// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A list of <typeparamref name="T"/> kept on the CPU and in a GPU buffer. Before the list outgrows the buffer a larger
/// one is made beside the frames and filled by the GPU from it (<see cref="GrowingStore"/>), if there is what copies one; a list
/// without has one made and filled at once. What changed is written before the next frame: a few items each where it goes; in a list that
/// scatters, more handed over packed, with the slot of each, for a compute pass to put in place; else, or when most of
/// the list changed, one span from the first changed to the last. What was added or given many at once is written in spans
/// of its own, however far apart they are.</summary>
internal sealed class GpuList<T>(Device device, string label, int capacity, BufferKind kind = BufferKind.Storage,
                                 BufferUsage usage = BufferUsage.None, bool scatters = false, BufferCopy3D? copy = null) : IGivesRoom, IDisposable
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

    /// <summary>A buffer grows to such a part more than it holds, up to so many bytes at once.</summary>
    private const int GrownPart = 2, MostGrownBytes = 64 << 20;
    /// <summary>A buffer with less than such a part of its room free grows.</summary>
    private const int FreePart = 8;

    private readonly RoomThatGrows<T> _items = new(Math.Max(capacity, 1));
    /// <summary>A mark for each item, of the upload it last changed before, and the changed items; there is only room for a list whose
    /// items change one by one, as they can be larger than the items.</summary>
    private readonly RoomThatGrows<uint> _stamps = new(0);
    private readonly RoomThatGrows<int> _changed = new(0);
    private readonly GrowingBuffer _buffer = new(device, copy, kind, usage, label, Unsafe.SizeOf<T>());
    /// <summary>How many items the list was said to come to.</summary>
    private int _expected;
    /// <summary>The stamp of the frame the larger buffer was begun in: what the scatter pass put in place since is only in the one in use.</summary>
    private uint _grownSince;
    private int _changedCount;
    private uint _stamp = 1;
    /// <summary>The spans to write, in the order they changed.</summary>
    private readonly List<(int From, int To)> _spans = [];
    private T[] _packed = [];
    private uint[] _targets = [];
    /// <summary>Room given back, from the start of the list to its end, no two pieces touching.</summary>
    private readonly List<(int At, int Count)> _free = [];

    public GpuBuffer Buffer => _buffer.Buffer;
    public int Count { get; private set; }

    /// <summary>Whether room asked for by <see cref="MakeRoom"/> is still on its way: what is added before is waited for in a frame.</summary>
    public bool MakesRoom => _expected > _buffer.Room && _buffer.Coming > 0;

    /// <summary>The room of a larger buffer on its way, or nought.</summary>
    internal uint Coming => _buffer.Coming;

    /// <summary>In a list that scatters, the items handed over packed this frame, the slot of each, and how many.</summary>
    public GpuBuffer Packed { get; private set; }
    public GpuBuffer Targets { get; private set; }
    public int ScatteredCount { get; private set; }
    /// <summary>How many items the last upload wrote where they go.</summary>
    public int WrittenCount { get; private set; }
    public long ComputerBytes => _items.Bytes + _stamps.Bytes + _changed.Bytes + _packed.Length * (long)Unsafe.SizeOf<T>() + _targets.Length * (long)sizeof(uint);
    public Span<T> Items => _items.Slice(0, Count);

    public ref T this[int index] => ref _items[index];

    /// <summary>Adds <paramref name="values"/> at the end; where they start.</summary>
    public int Add(ReadOnlySpan<T> values)
    {
        var at = Count;
        Grow(Count + values.Length);
        values.CopyTo(_items.Slice(at, values.Length));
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

    /// <summary>Says that the list comes to hold <paramref name="count"/> more items, for the buffer to grow once to so many and not
    /// several times as they are added.</summary>
    public void MakeRoom(int count)
    {
        _expected = Math.Max(_expected, Count + count);
        Grow(_expected);
    }

    /// <summary>Says that a pass of this frame writes these items, for a larger buffer on its way to have them too.</summary>
    public void WrittenByPass(int from, int count) => _buffer.WrittenByPass(from, count);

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
        if (Buffer.IsNone || from + count > _buffer.Room) Changed(from, count);
        else _buffer.Write<T>(from, _items.Slice(from, count));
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
        _stamps.Grow(_items.Length);
        _changed.Grow(_items.Length);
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

    private void Grow(int needed) => _items.Grow(needed);

    /// <summary>The room a buffer of <paramref name="room"/> items is to have for so many: its own while enough of it is free.</summary>
    private static int RoomFor(int wanted, int room)
    {
        var most = MostGrownBytes / Unsafe.SizeOf<T>();
        return room - wanted < Math.Min(room / FreePart, most / 2) ? wanted + Math.Clamp(wanted / GrownPart, 1, most) : room;
    }

    /// <summary>Has the buffer hold the list, making it larger ahead of what comes; true when it is another.</summary>
    private bool GrowBuffer()
    {
        var wanted = Math.Max(Count, _expected);
        var room = _buffer.Room;
        if (room == 0 || copy is null && Count > room)
        {
            _buffer.MakeAnew(RoomFor(wanted, Math.Max(capacity, 1)));
            _spans.Clear();
            _spans.Add((0, Count));
            _changedCount = 0;
            return true;
        }
        if (copy is null) return false;
        if (wanted > _buffer.Coming && RoomFor(wanted, room) is var larger && larger > room)
        {
            _grownSince = _stamp;
            _buffer.Grow((uint)larger);
        }
        if (!_buffer.Step((uint)Math.Min(Count, room), Count > room || SceneRenderer3D.Repeatable)) return false;
        if (!scatters) return true;
        for (var item = 0; item < Math.Min(Math.Min(Count, room), _stamps.Length); item++)
            if (_stamps[item] >= _grownSince) Changed(item, 1);
        return true;
    }

    /// <summary>Writes what changed to the GPU; true when a buffer was made again, and what binds it must take the new
    /// one.</summary>
    public bool Upload()
    {
        (ScatteredCount, WrittenCount) = (0, 0);
        var remade = GrowBuffer();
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
            _stamps.Slice(0, _stamps.Length).Clear();
            (_stamp, _grownSince) = (1, 0);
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
        _buffer.Write<T>(from, _items.Slice(from, to - from));
        WrittenCount += to - from;
    }

    public void Dispose()
    {
        _buffer.Dispose();
        _items.Dispose();
        _stamps.Dispose();
        _changed.Dispose();
        Count = 0;
        if (!Packed.IsNone) device.Destroy(Packed);
        if (!Targets.IsNone) device.Destroy(Targets);
        (Packed, Targets) = (default, default);
    }
}
