// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A store on the graphics card that a larger one takes the place of without holding a frame: the larger is made on another
/// thread, filled a piece a frame while all is drawn from the one in use, and put in its place once it is whole. Its room is counted in
/// parts: a volume's slices, a buffer's items, an array's layers. Only where something is to be drawn at once that has no room is all
/// of it done in the one frame.</summary>
internal abstract class GrowingStore
{
    /// <summary>What a frame copies on the graphics card from the one in use into the larger: about a millisecond of a middling card.</summary>
    protected const int CopiedAFrame = 16 << 20;
    /// <summary>What a frame writes from the processor into the larger, where only that has it.</summary>
    protected const int WrittenAFrame = 4 << 20;

    /// <summary>What larger ones are made on, one after another: a driver may let no frame through while it makes one. No thread but the
    /// makers of pipelines' works there, so that none a frame waits for stands behind it.</summary>
    public static TaskScheduler Maker { get; } = new ConcurrentExclusiveSchedulerPair(BackgroundWork.Awaited).ExclusiveScheduler;

    private bool _isMade;
    private uint _filled;

    /// <summary>The room of the larger on its way, or nought where there is none.</summary>
    public uint Coming { get; private set; }

    /// <summary>Whether the larger is there and being filled.</summary>
    internal bool IsFilling => _isMade;

    protected abstract uint PartsAFrame { get; }
    /// <summary>Has a larger one begun, with room for so many parts.</summary>
    protected abstract void Begin(uint room);
    /// <summary>Whether the larger is there, which is waited for if <paramref name="now"/>; asked until it is.</summary>
    protected abstract bool Make(bool now);
    /// <summary>Puts the parts from one to before the other into the larger, as they are in the one in use.</summary>
    protected abstract void Fill(uint from, uint to);
    /// <summary>Has the larger take the place of the one in use, which is let go.</summary>
    protected abstract void TakeOver();
    /// <summary>Lets go of the larger, made or not.</summary>
    protected abstract void Abandon();

    /// <summary>Has one with room for <paramref name="room"/> parts on its way, in place of any smaller that is.</summary>
    public void Grow(uint room)
    {
        if (room <= Coming) return;
        Stop();
        Begin(room);
        Coming = room;
    }

    /// <summary>The frame's part of the way there, or all that is left of it if <paramref name="now"/>, for a store whose first
    /// <paramref name="held"/> parts are in use. True when the larger has taken its place, and what binds it must take the new one.</summary>
    public bool Step(uint held, bool now)
    {
        if (Coming == 0 || !_isMade && !Make(now)) return false;
        _isMade = true;
        do
        {
            var to = Math.Min(_filled + PartsAFrame, held);
            if (to > _filled) Fill(_filled, to);
            _filled = Math.Max(_filled, to);
        }
        while (now && _filled < held);
        if (_filled < held) return false;
        TakeOver();
        (Coming, _filled, _isMade) = (0, 0, false);
        return true;
    }

    /// <summary>Lets go of the larger on its way, if there is one.</summary>
    public void Stop()
    {
        if (Coming > 0) Abandon();
        (Coming, _filled, _isMade) = (0, 0, false);
    }
}

/// <summary>Textures made on another thread, holding nothing.</summary>
internal sealed class TexturesInMaking
{
    private readonly Device _device;
    private readonly (TextureDesc Desc, string Label)[] _asked;
    private readonly Texture[] _made;
    private TextureInMaking? _making;
    private int _count;

    public TexturesInMaking(Device device, params (TextureDesc Desc, string Label)[] asked)
    {
        (_device, _asked, _made) = (device, asked, new Texture[asked.Length]);
        BeginNext();
    }

    public Texture this[int index] => _made[index];
    public Texture[] Made => _made;

    private void BeginNext() => _making = _device.BeginTexture(_asked[_count].Desc, _asked[_count].Label, GrowingStore.Maker);

    /// <summary>Whether all are made, which is waited for if <paramref name="now"/>.</summary>
    public bool Continue(bool now)
    {
        while (_count < _asked.Length)
        {
            if (!now && !_making!.IsReady) return false;
            WorkInTurns.PauseUntil(() => _making!.IsReady);
            var ready = _making!;
            _making = null;
            _made[_count++] = ready.Finish();
            if (_count < _asked.Length) BeginNext();
        }
        return true;
    }

    /// <summary>Lets go of them, made or not.</summary>
    public void LetGo()
    {
        if (_making is not null) _made[_count] = _making.FinishOrNone();
        foreach (ref var texture in _made.AsSpan()) _device.Release(ref texture);
        _making = null;
    }
}

/// <summary>Copies a piece of a storage buffer into another on the graphics card.</summary>
internal sealed class BufferCopy3D(Device device, ShaderLibrary3D shaders) : IDisposable
{
    /// <summary>Where a piece of a buffer may begin to be bound alone, on every card.</summary>
    public const int Alignment = 256;
    private const int GroupBytes = 64 * sizeof(uint);
    /// <summary>The most a dispatch copies, a word a thread.</summary>
    private const int MostAtOnce = 65535 * GroupBytes;

    private readonly Pipeline _copy = shaders.CreateCompute("copy-buffer");
    private readonly CommandList _list = new(capacity: 9);

    /// <summary>The bytes of <paramref name="from"/> from <paramref name="first"/> to before <paramref name="last"/>, and as few more as
    /// make a piece that can be bound, put where they are in <paramref name="into"/>.</summary>
    public void Copy(GpuBuffer from, GpuBuffer into, long first, long last)
    {
        for (var at = first / Alignment * Alignment; at < last; at += MostAtOnce)
        {
            var bytes = (uint)Math.Min(last - at, MostAtOnce);
            _list.Clear();
            _list.Barrier(from, Access.Storage);
            _list.Barrier(into, Access.Storage);
            _list.SetPipeline(_copy);
            _list.SetStorageBuffer(0, into, (uint)at, bytes);
            _list.SetStorageBuffer(1, from, (uint)at, bytes);
            _list.Dispatch((bytes + GroupBytes - 1) / GroupBytes);
            _list.Barrier(from, Access.Read);
            _list.Barrier(into, Access.Read);
            device.Submit(_list);
        }
    }

    public void Dispose() => device.Destroy(_copy);
}

/// <summary>A storage buffer that grows so. What is written into it goes into the larger on its way too.</summary>
internal sealed class GrowingBuffer(Device device, BufferCopy3D? copy, BufferKind kind, BufferUsage usage, string label, int itemBytes) : GrowingStore, IDisposable
{
    private const uint FreePart = 8;
    private BufferInMaking? _making;
    private GpuBuffer _larger;
    /// <summary>What passes wrote since the larger was begun, by where it starts, and how many.</summary>
    private readonly Dictionary<int, int> _writtenByPasses = [];

    public GpuBuffer Buffer { get; private set; }
    /// <summary>How many items it holds.</summary>
    public int Room { get; private set; }

    protected override uint PartsAFrame => (uint)Math.Max(CopiedAFrame / itemBytes, 1);

    /// <summary>One with room for so many items made at once, holding nothing, in place of any there is.</summary>
    public void MakeAnew(int room)
    {
        Dispose();
        (Buffer, Room) = (device.CreateBuffer(kind, (nuint)room * (nuint)itemBytes, false, label, usage | BufferUsage.Storage), room);
    }

    /// <summary>For a buffer each frame fills anew: has it hold so many items, <paramref name="most"/> at the most, one half as large again on its
    /// way before they are too many for it. True when it is another, with nothing in it.</summary>
    public bool Hold(uint items, uint most)
    {
        if (Room == 0)
        {
            MakeAnew((int)items);
            return true;
        }
        var room = (uint)Room;
        if (room < most && items > room - room / FreePart && items > Coming) Grow((uint)Math.Min(Math.Max(items, room) * 3L / 2, most));
        return Step(0, now: items > room || SceneRenderer3D.Repeatable);
    }

    public void Write<T>(int at, ReadOnlySpan<T> items) where T : unmanaged
    {
        var place = (nuint)at * (nuint)itemBytes;
        device.UpdateBuffer(Buffer, place, items);
        if (!_larger.IsNone) device.UpdateBuffer(_larger, place, items);
    }

    /// <summary>Has these items copied once more before the larger takes over: only the one in use gets what a pass writes.</summary>
    public void WrittenByPass(int at, int count)
    {
        if (Coming > 0) _writtenByPasses[at] = Math.Max(count, _writtenByPasses.GetValueOrDefault(at));
    }

    protected override void Begin(uint room) =>
        _making = device.BeginBuffer(kind, room * (nuint)itemBytes, label: label, usage: usage | BufferUsage.Storage, scheduler: GrowingStore.Maker);

    protected override bool Make(bool now)
    {
        if (!now && !_making!.IsReady) return false;
        var ready = _making!;
        _making = null;
        _larger = ready.Finish();
        return true;
    }

    protected override void Fill(uint from, uint to) => copy!.Copy(Buffer, _larger, (long)from * itemBytes, (long)to * itemBytes);

    protected override void TakeOver()
    {
        foreach (var (at, count) in _writtenByPasses) Fill((uint)at, (uint)Math.Min(at + count, Room));
        _writtenByPasses.Clear();
        device.Destroy(Buffer);
        (Buffer, Room, _larger) = (_larger, (int)Coming, default);
    }

    protected override void Abandon()
    {
        if (_making is not null) _larger = _making.FinishOrNone();
        device.Destroy(_larger);
        (_making, _larger) = (null, default);
        _writtenByPasses.Clear();
    }

    public void Dispose()
    {
        Stop();
        if (!Buffer.IsNone) device.Destroy(Buffer);
        (Buffer, Room) = (default, 0);
    }
}
