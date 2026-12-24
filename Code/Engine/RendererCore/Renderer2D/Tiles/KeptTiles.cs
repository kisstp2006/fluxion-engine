// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>All that the quads of a chunk's tiles are made of beside its cells: where the tiles are on their sheets
/// (<see cref="TileSet.SheetsVersion"/>, nought with no set), the map's origin, the ways to the next cell and the tint.</summary>
internal readonly record struct TileLook(ulong Sheets, Vector2 Origin, Vector2 Across, Vector2 Down, Vector4 Tint);

/// <summary>Quads of one chunk that show one texture, on the card: how many from which one on of which buffer.</summary>
internal readonly record struct TilePiece(int Buffer, int First, int Count, int Source);

/// <summary>What is known of a chunk that was drawn lately: how it looked, since when, and its quads on the card once they
/// are there.</summary>
internal sealed class KeptChunk
{
    public TileLook Look;
    public uint Revision;
    public ulong SameSince, UsedAt;
    public readonly List<TilePiece> Pieces = [];
}

/// <summary>The quads of tile chunks that stay as they are, kept on the card so that a frame neither makes nor sends them
/// again: a draw more costs less than going over the cells of even a nearly empty chunk. Every few frames those that have settled go into one buffer together, in the order they are drawn in, so that
/// tiles drawn together are still one draw. A buffer is never written again, and goes with the last chunk in it.</summary>
internal sealed class KeptTiles(Device device) : IDisposable
{
    /// <summary>The number of the frame's own buffer, which is none of these.</summary>
    public const int FrameBuffer = 0;
    private const string Label = "still tiles";
    /// <summary>Chunks settle on every so many frames, and only if nothing of them changed since the time before.</summary>
    private const int SettleEveryFrames = 8;
    /// <summary>A chunk not drawn for this many frames is let go of.</summary>
    private const int ForgetAfterFrames = 64;
    /// <summary>The most quads in one buffer: a megabyte, so that a chunk that stays holds on to no more than that.</summary>
    private const int MostInBuffer = 16_384;

    /// <summary>How many pieces of chunks a buffer holds; free where there are none.</summary>
    private struct Held
    {
        public GpuBuffer Buffer;
        public int Pieces;
    }

    private readonly Dictionary<TileChunk, KeptChunk> _chunks = [];
    private readonly List<TileChunk> _forgotten = [];
    private readonly Stack<KeptChunk> _spare = [];
    private readonly List<KeptChunk> _settling = [];
    /// <summary>The first is the frame's own.</summary>
    private readonly List<Held> _buffers = [default];
    private ulong _frame;

    public GpuBuffer this[int buffer] => _buffers[buffer].Buffer;

    public void BeginFrame(ulong frame)
    {
        _frame = frame;
        if (frame % ForgetAfterFrames == 0) Forget();
    }

    /// <summary>What is kept of <paramref name="chunk"/> if it looks as it did when it was last drawn; else its quads go
    /// from the card.</summary>
    public KeptChunk Find(TileChunk chunk, in TileLook look)
    {
        if (!_chunks.TryGetValue(chunk, out var kept))
        {
            kept = _spare.Count > 0 ? _spare.Pop() : new KeptChunk();
            kept.Revision = 0;
            _chunks[chunk] = kept;
        }
        kept.UsedAt = _frame;
        if (kept.Revision != chunk.Revision || kept.Look != look)
        {
            Release(kept);
            (kept.Revision, kept.Look, kept.SameSince) = (chunk.Revision, look, _frame);
        }
        return kept;
    }

    /// <summary>Has the quads of <paramref name="kept"/>, which the frame draws from its own buffer, go to the card with
    /// this frame if they have settled.</summary>
    /// <returns>Its number for <see cref="Keep"/>, or nought where they stay the frame's.</returns>
    public int Settle(KeptChunk kept)
    {
        if (_frame % SettleEveryFrames != 0 || kept.SameSince + SettleEveryFrames > _frame) return 0;
        _settling.Add(kept);
        return _settling.Count;
    }

    /// <summary>Whether this frame has quads to <see cref="Keep"/>.</summary>
    public bool HasSettling => _settling.Count > 0;

    /// <summary>Puts the runs of the settling chunks on the card, in the order they are drawn in.</summary>
    /// <param name="scratch">Room for all of <paramref name="instances"/>, written over.</param>
    public void Keep(ReadOnlySpan<SpriteRun> runs, ReadOnlySpan<SpriteInstance> instances, Span<SpriteInstance> scratch)
    {
        var (count, buffer) = (0, NextFree());
        foreach (ref readonly var run in runs)
        {
            if (run.Settling == 0) continue;
            if (count + run.Count > MostInBuffer)
            {
                Make(buffer, scratch[..count]);
                (count, buffer) = (0, NextFree());
            }
            instances.Slice(run.First, run.Count).CopyTo(scratch[count..]);
            _settling[run.Settling - 1].Pieces.Add(new TilePiece(buffer, count, run.Count, run.Source));
            CollectionsMarshal.AsSpan(_buffers)[buffer].Pieces++;
            count += run.Count;
        }
        if (count > 0) Make(buffer, scratch[..count]);
        _settling.Clear();
    }

    private void Make(int buffer, ReadOnlySpan<SpriteInstance> instances) =>
        CollectionsMarshal.AsSpan(_buffers)[buffer].Buffer = device.CreateBuffer(BufferKind.Vertex, instances, label: Label);

    private int NextFree()
    {
        for (var buffer = FrameBuffer + 1; buffer < _buffers.Count; buffer++)
            if (_buffers[buffer].Pieces == 0) return buffer;
        _buffers.Add(default);
        return _buffers.Count - 1;
    }

    private void Release(KeptChunk kept)
    {
        foreach (var piece in kept.Pieces)
        {
            ref var held = ref CollectionsMarshal.AsSpan(_buffers)[piece.Buffer];
            if (--held.Pieces > 0) continue;
            device.Destroy(held.Buffer);
            held.Buffer = default;
        }
        kept.Pieces.Clear();
    }

    /// <summary>Lets go of chunks not drawn for a while: gone, hidden, or out of sight.</summary>
    private void Forget()
    {
        foreach (var (chunk, kept) in _chunks)
            if (kept.UsedAt + ForgetAfterFrames < _frame) _forgotten.Add(chunk);
        foreach (var chunk in _forgotten)
        {
            _chunks.Remove(chunk, out var kept);
            Release(kept!);
            _spare.Push(kept!);
        }
        _forgotten.Clear();
    }

    public void Dispose()
    {
        foreach (var kept in _chunks.Values) Release(kept);
        _chunks.Clear();
    }
}
