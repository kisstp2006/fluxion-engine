// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Rhi;
using RhiFilter = Fluxion.Rhi.Filter;

namespace Fluxion.Renderer2D;

/// <summary>A texture of the 2D world's: none is the white texel, which a tint turns into any colour.</summary>
public struct TextureId : IEquatable<TextureId>
{
    public uint Index;

    public TextureId(uint index) => Index = index;

    public static TextureId None => default;
    public readonly bool IsNone => Index == 0;
    public readonly bool Equals(TextureId other) => Index == other.Index;
    public override readonly bool Equals(object? other) => other is TextureId id && Equals(id);
    public override readonly int GetHashCode() => (int)Index;
    public static bool operator ==(TextureId left, TextureId right) => left.Index == right.Index;
    public static bool operator !=(TextureId left, TextureId right) => left.Index != right.Index;
}

/// <summary>How a texture is read between its texels when it is drawn bigger or smaller.</summary>
public enum TextureFilter : byte
{
    /// <summary>Smooth.</summary>
    Linear,
    /// <summary>Square texels: pixel art.</summary>
    Nearest,
}

/// <summary>What a texture shows past its edge.</summary>
public enum TextureWrap : byte { Clamp, Repeat, Mirror }

/// <summary>The 2D world's textures: made from pixels or read from the game's files, on the GPU when there is one, with
/// their sizes kept either way so a game with no window lays out and collides as one with.</summary>
public sealed class Textures2D : IDisposable
{
    private const uint WhiteTexelSize = 1;
    private const int BytesPerPixel = 4;
    private const int FilterCount = 2;
    private const int WrapCount = 3;

    /// <summary>What a texture is: its GPU texture and sampler, and its size.</summary>
    internal struct Entry
    {
        public Texture Gpu;
        public Sampler Sampler;
        public uint Width, Height;
        public bool Live, External;
    }

    private readonly Device? _device;
    private readonly Sampler[] _samplers = new Sampler[FilterCount * WrapCount];
    private Entry[] _entries = new Entry[16];
    private int _count;
    private readonly Stack<uint> _free = [];

    internal Textures2D(Device? device)
    {
        _device = device;
        if (device is not null)
            for (var filter = 0; filter < FilterCount; filter++)
                for (var wrap = 0; wrap < WrapCount; wrap++)
                    _samplers[filter * WrapCount + wrap] = device.CreateSampler(SamplerOf((TextureFilter)filter, (TextureWrap)wrap));
        // Index nought is the white texel, which none draws with.
        ReadOnlySpan<byte> white = [0xFF, 0xFF, 0xFF, 0xFF];
        Add(WhiteTexelSize, WhiteTexelSize, white, TextureFilter.Nearest, TextureWrap.Clamp, "white texel");
    }

    /// <summary>How many textures are held, the white texel among them.</summary>
    public int Count => _count - _free.Count;

    /// <summary>A texture <paramref name="width"/> by <paramref name="height"/> of RGBA bytes, the top row first.</summary>
    public TextureId FromPixels(uint width, uint height, ReadOnlySpan<byte> rgba, TextureFilter filter = TextureFilter.Linear,
                                TextureWrap wrap = TextureWrap.Clamp, string? label = null)
    {
        if (width == 0 || height == 0) throw new ArgumentException("a texture has no size", nameof(width));
        if (rgba.Length != (int)(width * height * BytesPerPixel)) throw new ArgumentException($"{width}x{height} pixels are {width * height * BytesPerPixel} bytes, not {rgba.Length}", nameof(rgba));
        return new(Add(width, height, rgba, filter, wrap, label));
    }

    /// <summary>A PNG, JPEG or other picture from the game's files.</summary>
    public TextureId Load(GameFiles files, string path, TextureFilter filter = TextureFilter.Linear, TextureWrap wrap = TextureWrap.Clamp)
    {
        var picture = Fluxion.Image.Image.Decode(files.ReadBytes(path));
        return FromPixels((uint)picture.Width, (uint)picture.Height, picture.Pixels, filter, wrap, path);
    }

    /// <summary>Makes an existing render texture available to sprites without taking ownership of it.</summary>
    public TextureId Attach(Texture texture, uint width, uint height, TextureFilter filter = TextureFilter.Linear)
    {
        if (_device is null || texture.IsNone || width == 0 || height == 0) throw new ArgumentException("a live texture and size are required");
        uint index;
        if (_free.Count > 0) index = _free.Pop();
        else
        {
            if (_count == _entries.Length) Array.Resize(ref _entries, _count * 2);
            index = (uint)_count++;
        }
        _entries[index] = new Entry
        {
            Gpu = texture, Width = width, Height = height, Live = true, External = true,
            Sampler = SamplerFor(filter, TextureWrap.Clamp),
        };
        return new(index);
    }

    /// <summary>Lets the texture go; its id draws as the white texel until it is given to another.</summary>
    public void Release(TextureId texture)
    {
        if (texture.IsNone || texture.Index >= _count || !_entries[texture.Index].Live) return;
        ref var entry = ref _entries[texture.Index];
        if (_device is not null && !entry.External) _device.Destroy(entry.Gpu);
        entry = default;
        _free.Push(texture.Index);
    }

    /// <summary>Its size in texels, or the white texel's for one not held.</summary>
    public (uint Width, uint Height) SizeOf(TextureId texture)
    {
        ref readonly var entry = ref EntryOf(texture);
        return (entry.Width, entry.Height);
    }

    /// <summary>Rewrites its pixels, as a texture painted at run time is.</summary>
    public void Write(TextureId texture, ReadOnlySpan<byte> rgba)
    {
        ref readonly var entry = ref EntryOf(texture);
        if (texture.IsNone || entry.Width * entry.Height * BytesPerPixel != rgba.Length) throw new ArgumentException("the pixels are not the texture's size", nameof(rgba));
        _device?.WriteTexture(entry.Gpu, rgba);
    }

    internal ref readonly Entry EntryOf(TextureId texture)
    {
        var index = texture.Index;
        if (index < (uint)_count && _entries[index].Live) return ref _entries[index];
        return ref _entries[0];
    }

    internal Sampler SamplerFor(TextureFilter filter, TextureWrap wrap) => _samplers[(int)filter * WrapCount + (int)wrap];

    private uint Add(uint width, uint height, ReadOnlySpan<byte> rgba, TextureFilter filter, TextureWrap wrap, string? label)
    {
        var entry = new Entry { Width = width, Height = height, Live = true };
        if (_device is not null)
        {
            entry.Gpu = _device.CreateTexture(new TextureDesc
            {
                Dimension = Dimension.D2, Width = width, Height = height, DepthOrLayers = 1, MipLevels = 1, Samples = 1,
                Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
            }, rgba, label);
            entry.Sampler = SamplerFor(filter, wrap);
        }
        uint index;
        if (_free.Count > 0) index = _free.Pop();
        else
        {
            if (_count == _entries.Length) Array.Resize(ref _entries, _count * 2);
            index = (uint)_count++;
        }
        _entries[index] = entry;
        return index;
    }

    private static SamplerDesc SamplerOf(TextureFilter filter, TextureWrap wrap)
    {
        var read = filter == TextureFilter.Nearest ? RhiFilter.Nearest : RhiFilter.Linear;
        var edge = wrap switch { TextureWrap.Repeat => Wrap.Repeat, TextureWrap.Mirror => Wrap.Mirror, _ => Wrap.Clamp };
        return new SamplerDesc { MinFilter = read, MagFilter = read, MipFilter = MipFilter.None, WrapU = edge, WrapV = edge, WrapW = edge };
    }

    public void Dispose()
    {
        if (_device is null) return;
        for (var index = 0; index < _count; index++)
            if (_entries[index].Live && !_entries[index].External) _device.Destroy(_entries[index].Gpu);
        foreach (var sampler in _samplers) _device.Destroy(sampler);
        _count = 0;
    }
}
