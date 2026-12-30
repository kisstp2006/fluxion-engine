// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Rhi;
using RhiFilter = Fluxion.Rhi.Filter;

namespace Fluxion.Renderer2D;

/// <summary>A texture of the 2D world's: none is the white texel, which a tint turns into any colour. A scene names it
/// by its picture's <c>uid://</c>, or, read otherwise than its <c>.import</c> and the project say,
/// <c>{ "file": "uid://…", "filter": "nearest", "wrap": "repeat" }</c>; one made in code has no name to be saved by.</summary>
public struct TextureId : IEquatable<TextureId>, ISceneNamed<TextureId>
{
    private const string FileKey = "file", FilterKey = "filter", WrapKey = "wrap";
    private static readonly string[] FilterNames = ["linear", "nearest"];
    private static readonly string[] WrapNames = ["clamp", "repeat", "mirror"];

    public uint Index;

    public TextureId(uint index) => Index = index;

    public static TextureId None => default;
    public readonly bool IsNone => Index == 0;
    public readonly bool Equals(TextureId other) => Index == other.Index;
    public override readonly bool Equals(object? other) => other is TextureId id && Equals(id);
    public override readonly int GetHashCode() => (int)Index;
    public static bool operator ==(TextureId left, TextureId right) => left.Index == right.Index;
    public static bool operator !=(TextureId left, TextureId right) => left.Index != right.Index;

    static bool ISceneNamed<TextureId>.NamesAsset => true;

    static TextureId ISceneNamed<TextureId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        TextureFilter? filter = null;
        TextureWrap? wrap = null;
        if (json.TokenType == JsonTokenType.StartObject)
        {
            var fields = json;
            while (SceneReader.NextField(ref fields))
            {
                var isFilter = fields.ValueTextEquals(FilterKey);
                var isWrap = fields.ValueTextEquals(WrapKey);
                fields.Read();
                if (isFilter) filter = (TextureFilter)reader.Member(ref fields, FilterKey, FilterNames);
                else if (isWrap) wrap = (TextureWrap)reader.Member(ref fields, WrapKey, WrapNames);
                else fields.Skip();
            }
        }
        var asset = Graphics2D.AssetIn(reader, ref json, key);
        if (asset.IsNone) return None;
        var textures = Graphics2D.Of(reader, key).Textures;
        var texture = textures.LoadNamed(asset, filter, wrap);
        reader.Hold(new TextureHold(textures, texture));
        return texture;
    }

    static void ISceneNamed<TextureId>.Write(SceneWriter writer, TextureId texture)
    {
        var textures = Graphics2D.Of(writer.World)?.Textures;
        var asset = textures?.AssetOf(texture) ?? AssetId.None;
        var (filter, wrap) = textures?.SaidOf(texture) ?? default;
        if (asset.IsNone || filter is null && wrap is null)
        {
            writer.AssetValue(asset);
            return;
        }
        writer.Json.WriteStartObject();
        writer.Asset(FileKey, asset);
        if (filter is { } read) writer.Member(FilterKey, (long)read, FilterNames);
        if (wrap is { } edge) writer.Member(WrapKey, (long)edge, WrapNames);
        writer.Json.WriteEndObject();
    }
}

/// <summary>A scene's hold on a texture that it names.</summary>
internal sealed record TextureHold(Textures2D Textures, TextureId Texture) : ResourceHold
{
    public override void LetGo() => Textures.Release(Texture);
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
/// their sizes kept either way so a game with no window lays out and collides as one with. A picture is read as who loads
/// it says, else as its <c>.import</c> does (<see cref="PictureImport"/>), else as the project does.</summary>
public sealed partial class Textures2D : IDisposable
{
    /// <summary>What its textures on the graphics card are counted under (<see cref="HeldMemory"/>).</summary>
    private const string CardLabel = "2D picture" + HeldMemory.OwnName;
    private const uint WhiteTexelSize = 1;
    private const int BytesPerPixel = 4;
    private const int FilterCount = 2;
    private const int WrapCount = 3;

    /// <summary>A picture on the graphics card, once for all textures that show it: the same one read another way, or loaded with
    /// another word for the same way, is an entry of its own and no second picture.</summary>
    internal sealed class Held
    {
        public Texture Gpu;
        public int Entries = 1;
        /// <summary>Its texels are not the file's: white in place of one that could not be read, or painted by the game.</summary>
        public bool IsOther;
    }

    /// <summary>What a texture is: its GPU texture and sampler, its size, how it is read, the asset it came from, and
    /// how many more than one hold it.</summary>
    internal struct Entry
    {
        public Held Held;
        public Sampler Sampler;
        /// <summary>The first texture that shows the same picture read the same way: what is drawn with either is one draw.</summary>
        public uint DrawnAs;
        public uint Width, Height;
        public bool Live, External;
        public TextureFilter Filter;
        public TextureWrap Wrap;
        public AssetId Asset;
        /// <summary>The file it was read from; null for one made in code.</summary>
        public string? File;
        /// <summary>What who loaded it said of how it is read, and what is so where nobody says.</summary>
        public TextureFilter? AskedFilter;
        public TextureWrap? AskedWrap;
        public TextureFilter UsualFilter;
        public TextureWrap UsualWrap;
        /// <summary>Which reading of its file it is of: see <see cref="Reload"/>.</summary>
        public int Reload;
        public int MoreHolders;
        /// <summary>A bit for each texel, set where it is not clear; none until it is asked for.</summary>
        public BitArray? Solid;

        public readonly Texture Gpu => Held.Gpu;
    }

    /// <summary>How a picture that does not say is read: the project's choice (<see cref="RenderingSettings2D"/>).</summary>
    public TextureFilter DefaultFilter { get; init; }

    private readonly Device? _device;
    private readonly GameFiles _files;
    private readonly Dictionary<(AssetId, TextureFilter?, TextureWrap?), TextureId> _byAsset = [];
    private readonly Sampler[] _samplers = new Sampler[FilterCount * WrapCount];
    private Entry[] _entries = new Entry[16];
    private int _count;
    private readonly Stack<uint> _free = [];

    internal Textures2D(Device? device, GameFiles files)
    {
        _device = device;
        _files = files;
        if (device is not null)
            for (var filter = 0; filter < FilterCount; filter++)
                for (var wrap = 0; wrap < WrapCount; wrap++)
                    _samplers[filter * WrapCount + wrap] = device.CreateSampler(SamplerOf((TextureFilter)filter, (TextureWrap)wrap));
        // Index nought is the white texel, which none draws with.
        Add(WhiteTexelSize, WhiteTexelSize, WhiteTexel, TextureFilter.Nearest, TextureWrap.Clamp, "white texel");
    }

    private static ReadOnlySpan<byte> WhiteTexel => [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>How many textures are held, the white texel among them.</summary>
    public int Count => _count - _free.Count;

    /// <summary>A texture <paramref name="width"/> by <paramref name="height"/> of RGBA bytes, the top row first.</summary>
    public TextureId FromPixels(uint width, uint height, ReadOnlySpan<byte> rgba, TextureFilter? filter = null,
                                TextureWrap wrap = TextureWrap.Clamp, string? label = null)
    {
        if (width == 0 || height == 0) throw new ArgumentException("a texture has no size", nameof(width));
        if (rgba.Length != (int)(width * height * BytesPerPixel)) throw new ArgumentException($"{width}x{height} pixels are {width * height * BytesPerPixel} bytes, not {rgba.Length}", nameof(rgba));
        return new(Add(width, height, rgba, filter ?? DefaultFilter, wrap, label));
    }

    /// <summary>The PNG, JPEG or other picture of an asset: read once, shared after that by all who read it the same
    /// way, each letting it go with <see cref="Release"/>.</summary>
    public TextureId Load(AssetId asset, TextureFilter? filter = null, TextureWrap? wrap = null)
    {
        if (_byAsset.TryGetValue((asset, filter, wrap), out var held))
        {
            _entries[held.Index].MoreHolders++;
            return held;
        }
        foreach (var otherFilter in EveryFilter)
            foreach (var otherWrap in EveryWrap)
                if (_byAsset.TryGetValue((asset, otherFilter, otherWrap), out var other) && _entries[other.Index] is { Held.IsOther: false } there) return Share(ReadAnew(there, filter, wrap), asset);
        var path = _files.Assets.PathOf(asset) ?? throw new FileNotFoundException($"no picture has the id {asset}");
        return Share(Load(_files, path, filter, wrap), asset);
    }

    /// <summary>The same with its picture decoded before on any thread, which is given to the card where no other has loaded it.</summary>
    internal TextureId Load(AssetId asset, PictureFile file) =>
        _byAsset.ContainsKey((asset, null, null)) ? Load(asset) : Share(Add(file), asset);

    /// <summary>All that can be said of how a picture is read, and that nothing is.</summary>
    private static readonly TextureFilter?[] EveryFilter = [null, .. Enum.GetValues<TextureFilter>()];
    private static readonly TextureWrap?[] EveryWrap = [null, .. Enum.GetValues<TextureWrap>()];

    /// <summary>Another texture of a picture that is held, read as its own loader says.</summary>
    private TextureId ReadAnew(Entry of, TextureFilter? filter, TextureWrap? wrap)
    {
        of.Held.Entries++;
        (of.AskedFilter, of.AskedWrap, of.MoreHolders) = (filter, wrap, 0);
        (of.Filter, of.Wrap) = (filter ?? of.UsualFilter, wrap ?? of.UsualWrap);
        of.Sampler = _device is null ? default : SamplerFor(of.Filter, of.Wrap);
        return new(Put(of));
    }

    /// <summary>Finds anew which of the textures that show one picture are drawn as one.</summary>
    private void Join(Held held)
    {
        for (var index = 0; index < _count; index++)
        {
            ref var entry = ref _entries[index];
            if (!entry.Live || entry.Held != held) continue;
            var first = 0;
            while (_entries[first] is var other && !(other.Live && other.Held == held && other.Filter == entry.Filter && other.Wrap == entry.Wrap)) first++;
            entry.DrawnAs = (uint)first;
        }
    }

    /// <summary>A PNG, JPEG or other picture from the game's files, a texture of its own each time.</summary>
    public TextureId Load(GameFiles files, string path, TextureFilter? filter = null, TextureWrap? wrap = null) =>
        files == _files && TakeAhead(files.Assets.PathOf(path) ?? path, filter, wrap) is { } ahead ? ahead : Add(PictureFile.Read(files, path), filter, wrap);

    /// <summary>A texture of a file's picture, decoded before on any thread.</summary>
    internal TextureId Add(PictureFile file, TextureFilter? filter = null, TextureWrap? wrap = null)
    {
        var (usualFilter, usualWrap) = UsualOf(file.Import);
        var made = FromPixels((uint)file.Picture.Width, (uint)file.Picture.Height, file.Picture.Pixels, filter ?? usualFilter, wrap ?? usualWrap, file.Path);
        return Named(made, file.Path, file.Import, filter, wrap);
    }

    /// <summary>A texture just made of a file's picture, with where it is from and how it was asked for.</summary>
    private TextureId Named(TextureId made, string path, PictureImport import, TextureFilter? filter, TextureWrap? wrap)
    {
        ref var entry = ref _entries[made.Index];
        (entry.File, entry.AskedFilter, entry.AskedWrap) = (path, filter, wrap);
        (entry.UsualFilter, entry.UsualWrap) = UsualOf(import);
        if (_files.Assets.TryFindId(path, out var asset)) entry.Asset = asset;
        return made;
    }

    /// <summary>How a picture is read where who loads it does not say.</summary>
    private (TextureFilter Filter, TextureWrap Wrap) UsualOf(PictureImport import) =>
        (import.Filter switch { PictureFilter.Linear => TextureFilter.Linear, PictureFilter.Nearest => TextureFilter.Nearest, _ => DefaultFilter },
         import.Wrap switch { PictureWrap.Repeat or PictureWrap.ClampU or PictureWrap.ClampV => TextureWrap.Repeat, PictureWrap.Mirror => TextureWrap.Mirror, _ => TextureWrap.Clamp });

    /// <summary>The texture a scene names. One that cannot be had is said once, is drawn as the white texel, and keeps
    /// its name for the scene to be saved with.</summary>
    internal TextureId LoadNamed(AssetId asset, TextureFilter? filter, TextureWrap? wrap)
    {
        try
        {
            return Load(asset, filter, wrap);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or Fluxion.Image.ImageException)
        {
            Log.Warning($"A texture could not be loaded ({failed.Message}). It is drawn white.");
            var white = FromPixels(WhiteTexelSize, WhiteTexelSize, WhiteTexel, filter, wrap ?? TextureWrap.Clamp);
            ref var entry = ref _entries[white.Index];
            (entry.File, entry.AskedFilter, entry.AskedWrap, entry.UsualFilter, entry.Held.IsOther) = (_files.Assets.PathOf(asset), filter, wrap, DefaultFilter, true);
            return Share(white, asset);
        }
    }

    private TextureId Share(TextureId texture, AssetId asset)
    {
        ref var entry = ref _entries[texture.Index];
        entry.Asset = asset;
        _byAsset[(asset, entry.AskedFilter, entry.AskedWrap)] = texture;
        if (entry.Held.Entries > 1) Join(entry.Held);
        return texture;
    }

    /// <summary>The id of the asset a file names, by its <c>uid://</c> or, in an older one, its path; none for a path
    /// with no <c>.uid</c> file beside it.</summary>
    internal AssetId IdOf(string name) =>
        _files.Assets.TryParse(name, out var asset) || _files.Assets.TryFindId(name, out asset) ? asset : AssetId.None;

    /// <summary>The asset a texture was read from: none for one made in code.</summary>
    public AssetId AssetOf(TextureId texture) => EntryOf(texture).Asset;

    internal (TextureFilter Filter, TextureWrap Wrap) ReadingOf(TextureId texture)
    {
        ref readonly var entry = ref EntryOf(texture);
        return (entry.Filter, entry.Wrap);
    }

    /// <summary>What a file has to say of how a texture is read: nothing where it is read as usual.</summary>
    internal (TextureFilter? Filter, TextureWrap? Wrap) SaidOf(TextureId texture)
    {
        ref readonly var entry = ref EntryOf(texture);
        return (entry.AskedFilter == entry.UsualFilter ? null : entry.AskedFilter, entry.AskedWrap == entry.UsualWrap ? null : entry.AskedWrap);
    }

    /// <summary>Makes an existing render texture available to sprites without taking ownership of it.</summary>
    public TextureId Attach(Texture texture, uint width, uint height, TextureFilter filter = TextureFilter.Linear)
    {
        if (_device is null || texture.IsNone || width == 0 || height == 0) throw new ArgumentException("a live texture and size are required");
        return new(Put(new Entry
        {
            Held = new() { Gpu = texture }, Width = width, Height = height, Live = true, External = true,
            Sampler = SamplerFor(filter, TextureWrap.Clamp),
        }));
    }

    /// <summary>Lets the texture go, for good once all who loaded it have; its id draws as the white texel until it is
    /// given to another.</summary>
    public void Release(TextureId texture)
    {
        if (texture.IsNone || texture.Index >= _count || !_entries[texture.Index].Live) return;
        ref var entry = ref _entries[texture.Index];
        if (entry.MoreHolders > 0)
        {
            entry.MoreHolders--;
            return;
        }
        var name = (entry.Asset, entry.AskedFilter, entry.AskedWrap);
        if (_byAsset.TryGetValue(name, out var shared) && shared == texture) _byAsset.Remove(name);
        var held = entry.Held;
        if (--held.Entries == 0 && !entry.External) _device?.Destroy(held.Gpu);
        entry = default;
        _free.Push(texture.Index);
        if (held.Entries > 0) Join(held);
    }

    /// <summary>Its size in texels, or the white texel's for one not held.</summary>
    public (uint Width, uint Height) SizeOf(TextureId texture)
    {
        ref readonly var entry = ref EntryOf(texture);
        return (entry.Width, entry.Height);
    }

    /// <summary>The texture itself, for a tool that draws it with a pipeline of its own; the white texel for one not held.</summary>
    public Texture TextureOf(TextureId texture) => EntryOf(texture).Gpu;

    /// <summary>Rewrites its pixels, as a texture painted at run time is.</summary>
    public void Write(TextureId texture, ReadOnlySpan<byte> rgba)
    {
        if (texture.IsNone || texture.Index >= _count || EntryOf(texture) is var entry && entry.Width * entry.Height * BytesPerPixel != rgba.Length)
            throw new ArgumentException("the pixels are not the texture's size", nameof(rgba));
        if (entry.Held.Entries > 1)
        {
            // Who loaded it another way goes on with the picture as it was.
            entry.Held.Entries--;
            _entries[texture.Index].Held = new() { Gpu = _device?.CreateTexture(DescOf(entry.Width, entry.Height), rgba, entry.File) ?? default };
            Join(entry.Held);
            Join(_entries[texture.Index].Held);
        }
        else _device?.WriteTexture(entry.Gpu, rgba);
        (_entries[texture.Index].Solid, _entries[texture.Index].Held.IsOther) = (null, true);
    }

    /// <summary>Alphas of less, out of 255, are clear to who points at a picture: the faint edge a painting tool leaves
    /// round one is not seen.</summary>
    private const byte LeastSeenAlpha = 8;

    /// <summary>Whether a picture shows nothing at <paramref name="at"/>, from nought to one across and down it. Its texels
    /// are read back from the GPU the first time and kept as a bit each. One drawn by a view, or with no GPU, is taken to
    /// show something everywhere.</summary>
    internal bool IsClearAt(TextureId texture, Vector2 at)
    {
        if (_device is null || texture.IsNone || texture.Index >= _count) return false;
        ref var entry = ref _entries[texture.Index];
        if (!entry.Live || entry.External) return false;
        if (entry.Solid is null)
        {
            var texels = new byte[entry.Width * entry.Height * BytesPerPixel];
            _device.ReadTexture(entry.Gpu, texels);
            entry.Solid = new BitArray((int)(entry.Width * entry.Height));
            for (var texel = 0; texel < entry.Solid.Length; texel++) entry.Solid[texel] = texels[texel * BytesPerPixel + BytesPerPixel - 1] >= LeastSeenAlpha;
        }
        var column = TexelAt(at.X, entry.Width, entry.Wrap);
        var line = TexelAt(at.Y, entry.Height, entry.Wrap);
        return !entry.Solid[(int)(line * entry.Width + column)];
    }

    private static long TexelAt(float at, uint texels, TextureWrap wrap)
    {
        at = wrap switch
        {
            TextureWrap.Repeat => at - MathF.Floor(at),
            TextureWrap.Mirror => 1 - MathF.Abs(at - 2 * MathF.Floor(at / 2) - 1),
            _ => at,
        };
        return Math.Clamp((long)(at * texels), 0, texels - 1);
    }

    internal ref readonly Entry EntryOf(TextureId texture)
    {
        var index = texture.Index;
        if (index < (uint)_count && _entries[index].Live) return ref _entries[index];
        return ref _entries[0];
    }

    internal Sampler SamplerFor(TextureFilter filter, TextureWrap wrap) => _samplers[(int)filter * WrapCount + (int)wrap];

    /// <summary>The sampler a texture is read with: as itself says, or as whoever draws it does.</summary>
    internal Sampler SamplerOf(in Entry texture, PictureFilter filter) => filter switch
    {
        PictureFilter.Linear => SamplerFor(TextureFilter.Linear, texture.Wrap),
        PictureFilter.Nearest => SamplerFor(TextureFilter.Nearest, texture.Wrap),
        _ => texture.Sampler,
    };

    private uint Add(uint width, uint height, ReadOnlySpan<byte> rgba, TextureFilter filter, TextureWrap wrap, string? label) =>
        Keep(_device?.CreateTexture(DescOf(width, height), rgba, label is null ? null : CardLabel + label) ?? default, width, height, filter, wrap);

    /// <summary>A place for a texture on the graphics card, none where there is no card.</summary>
    private uint Keep(Texture gpu, uint width, uint height, TextureFilter filter, TextureWrap wrap)
    {
        return Put(new Entry { Held = new() { Gpu = gpu }, Sampler = SamplerFor(filter, wrap), Width = width, Height = height, Live = true, Filter = filter, Wrap = wrap });
    }

    /// <summary>Gives an entry a place, drawn as itself.</summary>
    private uint Put(Entry entry)
    {
        uint index;
        if (_free.Count > 0) index = _free.Pop();
        else
        {
            if (_count == _entries.Length) Array.Resize(ref _entries, _count * 2);
            index = (uint)_count++;
        }
        entry.DrawnAs = index;
        _entries[index] = entry;
        return index;
    }

    private static TextureDesc DescOf(uint width, uint height) => new()
    {
        Dimension = Dimension.D2, Width = width, Height = height, DepthOrLayers = 1, MipLevels = 1, Samples = 1,
        Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
    };

    private static SamplerDesc SamplerOf(TextureFilter filter, TextureWrap wrap)
    {
        var read = filter == TextureFilter.Nearest ? RhiFilter.Nearest : RhiFilter.Linear;
        var edge = wrap switch { TextureWrap.Repeat => Wrap.Repeat, TextureWrap.Mirror => Wrap.Mirror, _ => Wrap.Clamp };
        return new SamplerDesc { MinFilter = read, MagFilter = read, MipFilter = MipFilter.None, WrapU = edge, WrapV = edge, WrapW = edge };
    }

    public void Dispose()
    {
        if (_device is null) return;
        foreach (var ahead in _ahead.Values) _device.Destroy(ahead.Gpu);
        _ahead.Clear();
        for (var index = 0; index < _count; index++)
            if (_entries[index] is { Live: true, External: false } entry && --entry.Held.Entries == 0) _device.Destroy(entry.Gpu);
        foreach (var sampler in _samplers) _device.Destroy(sampler);
        _count = 0;
    }
}
