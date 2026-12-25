// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Rhi;
using DrawnGlyph = Fluxion.RendererCore.Fonts.Glyph;

namespace Fluxion.Renderer2D;

/// <summary>A glyph's place in its font's sheet, the shelf it stands on there, and where it sits from the pen, in pixels of the
/// size it was drawn at.</summary>
internal readonly record struct GlyphEntry(ushort X, ushort Y, ushort Width, ushort Height, float Left, float Top, ushort Shelf);

/// <summary>The picture a font's glyphs are drawn into as text asks for them, white with the coverage in the alpha, in rows of
/// shelves. A full one grows to <see cref="UsualSide"/> pixels a side, and then gives up the glyphs longest not seen; it grows past
/// that only while more is seen at once than half of it holds.</summary>
internal sealed class GlyphSheet : IDisposable
{
    private const int FirstSide = 1024, UsualSide = 4096, LargestSide = 8192;
    /// <summary>Free round every glyph, as the pixel beside its edge is read too.</summary>
    private const int Padding = 1;
    /// <summary>What was drawn this many passes ago is taken as seen still: a frame is some passes, one for each view of a world.</summary>
    private const ulong StillSeen = 16;
    /// <summary>How many passes a sheet too small for all that was seen goes without the letters it left out before it tries again.</summary>
    private const ulong RestWhenFull = 120;
    /// <summary>How many rows go to the card at once.</summary>
    private const int RowsAtOnce = 256;
    private const int BytesPerPixel = 4;
    private const uint White = 0x00FFFFFF;
    private const int AlphaShift = 24;
    /// <summary>The shelf of a glyph that shows nothing, as a space does, and so stands on none.</summary>
    private const ushort NoShelf = ushort.MaxValue;

    private struct Shelf
    {
        public int Top, Height, Pen;
        public ulong UsedAt;
    }

    private readonly record struct Kept(ulong Key, GlyphEntry Entry, ulong UsedAt, int Pixels);

    private readonly Fonts2D _fonts;
    private readonly Device? _device;
    private readonly int _largestSide;
    private readonly Dictionary<ulong, GlyphEntry> _entries = [];
    /// <summary>The glyphs there was no room for.</summary>
    private readonly HashSet<ulong> _leftOut = [];
    private Shelf[] _shelves = new Shelf[16];
    private int _shelfCount;
    private byte[] _coverage = [];
    private int _changedFrom = int.MaxValue, _changedTo;
    private bool _outgrown;
    private ulong _fullUntil;
    private bool _saidFull;

    public GlyphSheet(Fonts2D fonts, Device? device)
    {
        (_fonts, _device, Side) = (fonts, device, FirstSide);
        _largestSide = device is null ? LargestSide : (int)Math.Min(device.Caps.Limits.MaxTexture2D, LargestSide);
    }

    public int Side { get; private set; }
    /// <summary>None until the first glyph was drawn.</summary>
    public Texture Texture { get; private set; }

    /// <summary>Changes each time glyphs were moved or given up: what was laid out before is laid out again.</summary>
    public int Version { get; private set; }

    /// <summary>Before a pass: what found no room is looked at again once in a while, as less may be seen by now.</summary>
    public void BeginPass()
    {
        if (_leftOut.Count == 0 || _fonts.Pass < _fullUntil) return;
        _leftOut.Clear();
        Version++;
    }

    /// <summary>The glyphs laid out before are still seen.</summary>
    public void Touch(List<ushort> shelves)
    {
        foreach (var shelf in shelves) _shelves[shelf].UsedAt = _fonts.Pass;
    }

    /// <summary>The glyph kept under <paramref name="key"/>, if it was drawn before; one there was no room for shows nothing.</summary>
    public bool TryGet(ulong key, out GlyphEntry entry)
    {
        if (!_entries.TryGetValue(key, out entry)) return _leftOut.Contains(key);
        if (entry.Width > 0) _shelves[entry.Shelf].UsedAt = _fonts.Pass;
        return true;
    }

    public GlyphEntry Add(ulong key, DrawnGlyph drawn)
    {
        var (width, height) = ((int)drawn.Width, (int)drawn.Height);
        if (width == 0 || height == 0) return _entries[key] = new GlyphEntry(0, 0, 0, 0, drawn.Left, drawn.Top, NoShelf);
        if (_coverage.Length == 0) Begin();
        var place = Place(width, height);
        while (place is null && MakeRoom(width, height)) place = Place(width, height);
        if (place is not { } at)
        {
            LeaveOut(key);
            return default;
        }
        for (var row = 0; row < height; row++) drawn.Pixels.AsSpan(row * width, width).CopyTo(_coverage.AsSpan((at.Y + row) * Side + at.X));
        Changed(at.Y, at.Y + height);
        _shelves[_shelfCount - 1].UsedAt = _fonts.Pass;
        return _entries[key] = new GlyphEntry((ushort)at.X, (ushort)at.Y, (ushort)width, (ushort)height, drawn.Left, drawn.Top, (ushort)(_shelfCount - 1));
    }

    /// <summary>Lets go of every glyph: other fonts are to give the letters this one lacks.</summary>
    public void Clear()
    {
        _entries.Clear();
        _leftOut.Clear();
        _shelfCount = 0;
        Array.Clear(_coverage);
        Rearranged();
    }

    private void Begin()
    {
        (_coverage, _outgrown) = (new byte[Side * Side], true);
        Changed(0, Side);
        _fonts.Rearranged();
    }

    private (int X, int Y)? Place(int width, int height)
    {
        if (width + 2 * Padding > Side) return null;
        if (_shelfCount == 0) AddShelf(Bottom);
        if (_shelves[_shelfCount - 1].Pen + width + Padding > Side)
        {
            if (Bottom + height + Padding > Side) return null;
            AddShelf(Bottom);
        }
        ref var shelf = ref _shelves[_shelfCount - 1];
        if (shelf.Top + height + Padding > Side) return null;
        var at = (shelf.Pen, shelf.Top);
        shelf.Pen += width + Padding;
        shelf.Height = Math.Max(shelf.Height, height);
        return at;
    }

    /// <summary>The first row under the last shelf.</summary>
    private int Bottom => _shelfCount == 0 ? Padding : _shelves[_shelfCount - 1].Top + _shelves[_shelfCount - 1].Height + Padding;

    private void AddShelf(int top)
    {
        if (_shelfCount == _shelves.Length) Array.Resize(ref _shelves, 2 * _shelfCount);
        _shelves[_shelfCount++] = new Shelf { Top = top, Pen = Padding };
    }

    /// <summary>Whether there is more room than there was, for a glyph that found none.</summary>
    private bool MakeRoom(int width, int height)
    {
        var side = Math.Max(width, height) + 2 * Padding;
        if (side > _largestSide || _fonts.Pass < _fullUntil) return false;
        var wantsLarger = side > Side || PixelsSeen() > Side * Side / 2;
        if (Side < UsualSide || wantsLarger && Side < _largestSide) return Grow();
        return GiveUpOldest();
    }

    /// <summary>How many of its pixels hold glyphs that are seen still.</summary>
    private int PixelsSeen()
    {
        var pixels = 0;
        foreach (var entry in _entries.Values)
            if (entry.Width > 0 && _shelves[entry.Shelf].UsedAt + StillSeen >= _fonts.Pass) pixels += PixelsOf(entry);
        return pixels;
    }

    private static int PixelsOf(in GlyphEntry entry) => (entry.Width + Padding) * (entry.Height + Padding);

    /// <summary>Twice the side, what was drawn kept where it was: only the texture coordinates change.</summary>
    private bool Grow()
    {
        if (2 * Side > _largestSide) return false;
        var grown = new byte[4 * Side * Side];
        for (var row = 0; row < Side; row++) _coverage.AsSpan(row * Side, Side).CopyTo(grown.AsSpan(row * 2 * Side));
        // The shelves go on below what was drawn, the full width of the new side.
        AddShelf(Bottom);
        (_coverage, Side, _outgrown) = (grown, 2 * Side, true);
        Changed(0, Side);
        _fonts.Rearranged();
        return true;
    }

    /// <summary>Keeps what was seen last, up to half of the room and all that this pass shows, and stands it closer together.</summary>
    private bool GiveUpOldest()
    {
        var (pass, bottom) = (_fonts.Pass, Bottom);
        var kept = new List<Kept>(_entries.Count);
        foreach (var (key, entry) in _entries)
            if (entry.Width > 0) kept.Add(new Kept(key, entry, _shelves[entry.Shelf].UsedAt, PixelsOf(entry)));
        kept.Sort(static (one, other) => other.UsedAt.CompareTo(one.UsedAt));
        var (room, count) = (Side * Side / 2, 0);
        while (count < kept.Count && (kept[count].UsedAt == pass || room >= kept[count].Pixels)) room -= kept[count++].Pixels;
        for (var at = count; at < kept.Count; at++) _entries.Remove(kept[at].Key);
        var gaveUp = count < kept.Count;
        kept.RemoveRange(count, kept.Count - count);
        // The highest first, so that a shelf holds glyphs of one height.
        kept.Sort(static (one, other) => other.Entry.Height.CompareTo(one.Entry.Height));

        var old = ArrayPool<byte>.Shared.Rent(_coverage.Length);
        _coverage.CopyTo(old, 0);
        Array.Clear(_coverage);
        _shelfCount = 0;
        foreach (var (key, entry, usedAt, _) in kept)
        {
            if (Place(entry.Width, entry.Height) is not { } at)
            {
                _entries.Remove(key);
                continue;
            }
            for (var row = 0; row < entry.Height; row++)
                old.AsSpan((entry.Y + row) * Side + entry.X, entry.Width).CopyTo(_coverage.AsSpan((at.Y + row) * Side + at.X));
            _entries[key] = entry with { X = (ushort)at.X, Y = (ushort)at.Y, Shelf = (ushort)(_shelfCount - 1) };
            ref var shelf = ref _shelves[_shelfCount - 1];
            shelf.UsedAt = Math.Max(shelf.UsedAt, usedAt);
        }
        ArrayPool<byte>.Shared.Return(old);
        _leftOut.Clear();
        Rearranged();
        return gaveUp || Bottom < bottom;
    }

    private void Rearranged()
    {
        Version++;
        Changed(0, Side);
        _fonts.Rearranged();
    }

    private void LeaveOut(ulong key)
    {
        _leftOut.Add(key);
        if (_fonts.Pass >= _fullUntil) _fullUntil = _fonts.Pass + RestWhenFull;
        if (_saidFull) return;
        _saidFull = true;
        Log.Warning($"more letters of one font are seen at once than a sheet of {Side} pixels a side holds: some are not drawn");
    }

    private void Changed(int from, int to) => (_changedFrom, _changedTo) = (Math.Min(_changedFrom, from), Math.Max(_changedTo, to));

    /// <summary>Sends the rows that changed since the last time to the card.</summary>
    public void Upload()
    {
        if (_device is null || _coverage.Length == 0 || _changedFrom >= _changedTo) return;
        if (_outgrown)
        {
            _outgrown = false;
            _device.Destroy(Texture);
            Texture = MakeTexture(_device);
        }
        SendRows(_device, _changedFrom, _changedTo);
        (_changedFrom, _changedTo) = (int.MaxValue, 0);
    }

    private Texture MakeTexture(Device device) => device.CreateTexture(new TextureDesc
    {
        Dimension = Dimension.D2, Width = (uint)Side, Height = (uint)Side, DepthOrLayers = 1, MipLevels = 1, Samples = 1,
        Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
    }, default, "font atlas");

    private void SendRows(Device device, int from, int to)
    {
        var rented = ArrayPool<byte>.Shared.Rent(Math.Min(to - from, RowsAtOnce) * Side * BytesPerPixel);
        for (var first = from; first < to; first += RowsAtOnce)
        {
            var rows = Math.Min(to - first, RowsAtOnce);
            var coverage = _coverage.AsSpan(first * Side, rows * Side);
            var bytes = rented.AsSpan(0, coverage.Length * BytesPerPixel);
            var pixels = MemoryMarshal.Cast<byte, uint>(bytes);
            for (var at = 0; at < coverage.Length; at++) pixels[at] = White | (uint)coverage[at] << AlphaShift;
            device.WriteTexture(Texture, bytes, new TextureRegion(0, 0, (uint)first, 0, (uint)Side, (uint)rows, 1));
        }
        ArrayPool<byte>.Shared.Return(rented);
    }

    public void Dispose()
    {
        if (_device is not null) _device.Destroy(Texture);
    }
}
