// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Scenes;
using Fluxion.Rhi;
using FontFile = Fluxion.RendererCore.Fonts.Font;

namespace Fluxion.Renderer2D;

/// <summary>A font of the 2D world's: none is the default, the system's own unless another was made the default. A scene
/// names it by its file's <c>uid://</c>.</summary>
public struct FontId : IEquatable<FontId>, ISceneNamed<FontId>
{
    public uint Index;

    public FontId(uint index) => Index = index;

    public static FontId None => default;
    public readonly bool IsNone => Index == 0;
    public readonly bool Equals(FontId other) => Index == other.Index;
    public override readonly bool Equals(object? other) => other is FontId id && Equals(id);
    public override readonly int GetHashCode() => (int)Index;
    public static bool operator ==(FontId left, FontId right) => left.Index == right.Index;
    public static bool operator !=(FontId left, FontId right) => left.Index != right.Index;

    static bool ISceneNamed<FontId>.NamesAsset => true;

    static FontId ISceneNamed<FontId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        var asset = Graphics2D.AssetIn(reader, ref json, key);
        return asset.IsNone ? None : Graphics2D.Of(reader, key).Fonts.LoadNamed(asset);
    }

    static void ISceneNamed<FontId>.Write(SceneWriter writer, FontId font) =>
        writer.AssetValue(Graphics2D.Of(writer.World)?.Fonts.AssetOf(font) ?? AssetId.None);
}

/// <summary>A glyph's place in its font's atlas and where it sits from the pen, in pixels of the size it was drawn at.</summary>
internal readonly record struct GlyphEntry(ushort X, ushort Y, ushort Width, ushort Height, float Left, float Top);

/// <summary>One font: its face, and the atlas its glyphs are drawn into as text asks for them, white with the coverage
/// in the alpha, in rows of shelves.</summary>
internal sealed class FontFace : IDisposable
{
    public const int FirstAtlasSide = 1024;
    public const int LargestAtlasSide = 4096;
    /// <summary>The largest size a glyph is drawn at; bigger text stretches it.</summary>
    public const ushort LargestGlyph = 512;
    private const int Padding = 1;
    private const int BytesPerPixel = 4;
    private const byte Opaque = 0xFF;

    public readonly FontFile Face;
    private readonly Device? _device;
    private readonly Dictionary<uint, GlyphEntry> _entries = [];
    private readonly Dictionary<int, ushort> _glyphs = [];
    private readonly Dictionary<ushort, (float Scale, float Ascent, float LineHeight)> _metrics = [];
    private byte[] _pixels;
    private int _shelfTop = Padding, _shelfHeight, _pen = Padding;
    private bool _dirty;
    private bool _remade;

    public FontFace(FontFile face, Device? device)
    {
        Face = face;
        _device = device;
        Side = FirstAtlasSide;
        _pixels = BlankAtlas(Side);
        if (device is not null) Texture = MakeTexture(device, Side, _pixels);
    }

    public int Side { get; private set; }
    public Texture Texture { get; private set; }
    public ushort GlyphFor(int codepoint)
    {
        if (!_glyphs.TryGetValue(codepoint, out var glyph)) _glyphs[codepoint] = glyph = Face.GlyphFor(codepoint);
        return glyph;
    }

    public (float Scale, float Ascent, float LineHeight) MetricsAt(ushort pixels)
    {
        if (_metrics.TryGetValue(pixels, out var held)) return held;
        var scale = Face.ScaleFor(pixels);
        held = (scale, Face.Ascent(scale), Face.LineHeight(scale));
        _metrics[pixels] = held;
        return held;
    }

    /// <summary>The glyph drawn at <paramref name="pixels"/> to the em, drawing it into the atlas the first time.</summary>
    public GlyphEntry Glyph(ushort glyph, ushort pixels)
    {
        var key = (uint)glyph << 16 | pixels;
        if (_entries.TryGetValue(key, out var entry)) return entry;
        var drawn = Face.Render(glyph, MetricsAt(pixels).Scale);
        if (drawn.Width == 0 || drawn.Height == 0) entry = new GlyphEntry(0, 0, 0, 0, drawn.Left, drawn.Top);
        else
        {
            var (x, y) = Room((int)drawn.Width, (int)drawn.Height);
            for (var row = 0; row < drawn.Height; row++)
            {
                var start = ((y + row) * Side + x) * BytesPerPixel;
                for (var column = 0; column < drawn.Width; column++)
                    _pixels[start + column * BytesPerPixel + 3] = drawn.Pixels[row * drawn.Width + column];
            }
            _dirty = true;
            entry = new GlyphEntry((ushort)x, (ushort)y, (ushort)drawn.Width, (ushort)drawn.Height, drawn.Left, drawn.Top);
        }
        _entries[key] = entry;
        return entry;
    }

    /// <summary>Sends what was drawn into the atlas since the last frame to the GPU.</summary>
    public void Upload()
    {
        if (_device is null || !_dirty) return;
        _dirty = false;
        if (_remade)
        {
            _remade = false;
            _device.Destroy(Texture);
            Texture = MakeTexture(_device, Side, _pixels);
            return;
        }
        _device.WriteTexture(Texture, _pixels);
    }

    private (int X, int Y) Room(int width, int height)
    {
        while (true)
        {
            if (width + Padding * 2 <= Side)
            {
                if (_pen + width + Padding > Side)
                {
                    _shelfTop += _shelfHeight + Padding;
                    _shelfHeight = 0;
                    _pen = Padding;
                }
                if (_shelfTop + height + Padding <= Side)
                {
                    var at = (_pen, _shelfTop);
                    _pen += width + Padding;
                    _shelfHeight = Math.Max(_shelfHeight, height);
                    return at;
                }
            }
            Grow();
        }
    }

    /// <summary>Twice the side, what was drawn kept where it was: only the texture coordinates change.</summary>
    private void Grow()
    {
        if (Side >= LargestAtlasSide) throw new InvalidOperationException($"the glyphs of a frame do not fit a font atlas of {Side} pixels a side");
        var side = Side * 2;
        var grown = BlankAtlas(side);
        for (var row = 0; row < Side; row++)
            _pixels.AsSpan(row * Side * BytesPerPixel, Side * BytesPerPixel).CopyTo(grown.AsSpan(row * side * BytesPerPixel));
        // The shelves go on below what was drawn, the full width of the new side.
        _shelfTop += _shelfHeight + Padding;
        _shelfHeight = 0;
        _pen = Padding;
        _pixels = grown;
        Side = side;
        _dirty = _remade = true;
    }

    private static byte[] BlankAtlas(int side)
    {
        var pixels = new byte[side * side * BytesPerPixel];
        // White and clear everywhere, so a glyph only writes its alpha.
        for (var at = 0; at < pixels.Length; at += BytesPerPixel) pixels[at] = pixels[at + 1] = pixels[at + 2] = Opaque;
        return pixels;
    }

    private static Texture MakeTexture(Device device, int side, byte[] pixels) => device.CreateTexture(new TextureDesc
    {
        Dimension = Dimension.D2, Width = (uint)side, Height = (uint)side, DepthOrLayers = 1, MipLevels = 1, Samples = 1,
        Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
    }, pixels, "font atlas");

    public void Dispose()
    {
        if (_device is not null) _device.Destroy(Texture);
        Face.Dispose();
    }
}

/// <summary>The 2D world's fonts: read from the game's files or the system's, each with its atlas.</summary>
public sealed class Fonts2D : IDisposable
{
    /// <summary>Where the system's font is, by platform.</summary>
    public const string WindowsSystemFont = "C:/Windows/Fonts/segoeui.ttf";
    public const string MacSystemFont = "/System/Library/Fonts/SFNS.ttf";
    public const string LinuxSystemFont = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";

    private readonly Device? _device;
    // Index nought is the default's place; the default is one of the others.
    private readonly List<FontFace?> _faces = [null];
    private readonly List<AssetId> _assets = [AssetId.None];
    private readonly Dictionary<AssetId, FontId> _byAsset = [];
    private readonly GameFiles _files;
    private uint _default;
    private bool _triedSystem;

    internal Fonts2D(Device? device, GameFiles files) => (_device, _files) = (device, files);

    /// <summary>What a label with no font of its own is set in: the first font loaded, or the system's.</summary>
    public FontId Default
    {
        get => new(DefaultIndex());
        set => _default = value.Index;
    }

    /// <summary>A font file's bytes: TrueType or OpenType.</summary>
    public FontId FromBytes(byte[] bytes)
    {
        var made = Add(new FontFace(new FontFile(bytes), _device), AssetId.None);
        if (_default == 0) _default = made.Index;
        return made;
    }

    /// <summary>The font of an asset: read once, held after that.</summary>
    public FontId Load(AssetId asset)
    {
        if (_byAsset.TryGetValue(asset, out var held)) return held;
        return _byAsset[asset] = Load(_files, _files.Assets.PathOf(asset) ?? throw new FileNotFoundException($"no font has the id {asset}"));
    }

    public FontId Load(GameFiles files, string path)
    {
        var made = FromBytes(files.ReadBytes(path));
        if (files.Assets.TryFindId(path, out var asset)) _assets[(int)made.Index] = asset;
        return made;
    }

    /// <summary>The font a scene names. One that cannot be had is said once, is the default's letters, and keeps its name
    /// for the scene to be saved with.</summary>
    internal FontId LoadNamed(AssetId asset)
    {
        try
        {
            return Load(asset);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"a scene's font cannot be had ({failed.Message}): its words are in the default one");
            return _byAsset[asset] = Add(null, asset);
        }
    }

    /// <summary>The asset a font was read from: none for the system's, or one given as bytes.</summary>
    public AssetId AssetOf(FontId font) => font.Index < (uint)_assets.Count ? _assets[(int)font.Index] : AssetId.None;

    private FontId Add(FontFace? face, AssetId asset)
    {
        _faces.Add(face);
        _assets.Add(asset);
        return new((uint)(_faces.Count - 1));
    }

    /// <summary>The system's own font, the first time loaded and after that the one already held.</summary>
    public FontId LoadSystemFont()
    {
        if (SystemFontIndex() is { } held) return new(held);
        var path = OperatingSystem.IsWindows() ? WindowsSystemFont : OperatingSystem.IsMacOS() ? MacSystemFont : LinuxSystemFont;
        var made = FromBytes(File.ReadAllBytes(path));
        _systemFont = made.Index;
        return made;
    }

    private uint _systemFont;

    private uint? SystemFontIndex() => _systemFont == 0 ? null : _systemFont;

    private uint DefaultIndex()
    {
        if (_default != 0 || _triedSystem) return _default;
        _triedSystem = true;
        try
        {
            LoadSystemFont();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or Fluxion.RendererCore.Fonts.FontException)
        {
            // No font: labels are not drawn.
        }
        return _default;
    }

    internal FontFace? FaceOf(FontId font)
    {
        if (font.Index < (uint)_faces.Count && _faces[(int)font.Index] is { } face) return face;
        var index = DefaultIndex();
        return index < (uint)_faces.Count ? _faces[(int)index] : null;
    }

    internal int Count => _faces.Count;

    internal FontFace? At(int index) => _faces[index];

    public void Dispose()
    {
        foreach (var face in _faces) face?.Dispose();
        _faces.Clear();
    }
}
