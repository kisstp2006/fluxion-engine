// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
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

/// <summary>A letter's glyph: a font's own, or one of the fonts' for the letters others lack.</summary>
/// <param name="Font">Nought for the font itself, and else which of the others, counted from one.</param>
internal readonly record struct Letter(ushort Font, ushort Glyph);

/// <summary>One font: its face, and the sheet its glyphs are drawn into as text asks for them, those of the letters it lacks beside
/// its own.</summary>
internal sealed class FontFace(Fonts2D fonts, FontFile face, Device? device) : IDisposable
{
    /// <summary>The largest size a glyph is drawn at; bigger text stretches it.</summary>
    public const ushort LargestGlyph = 512;

    public readonly FontFile Face = face;
    private readonly GlyphSheet _sheet = new(fonts, device);
    private readonly Dictionary<int, Letter> _letters = [];
    private readonly Dictionary<uint, float> _scales = [];
    private readonly Dictionary<ushort, (float Ascent, float LineHeight)> _lines = [];

    public int Side => _sheet.Side;
    public Texture Texture => _sheet.Texture;
    /// <summary>Changes each time what was laid out in it before is to be laid out again.</summary>
    public int Version => _sheet.Version;

    /// <summary>The glyph of a letter: its own, or that of the first font for missing letters that has it, or its own for none.</summary>
    public Letter LetterFor(int codepoint)
    {
        if (_letters.TryGetValue(codepoint, out var letter)) return letter;
        letter = new Letter(0, Face.GlyphFor(codepoint));
        for (var other = 0; letter.Glyph == 0 && other < fonts.FallbackFiles.Count; other++)
            if (fonts.FallbackFiles[other].GlyphFor(codepoint) is var glyph and not 0) letter = new Letter((ushort)(other + 1), glyph);
        return _letters[codepoint] = letter;
    }

    public FontFile FileOf(ushort font) => font == 0 ? Face : fonts.FallbackFiles[font - 1];

    /// <summary>How long one of a font's own units is at <paramref name="pixels"/> to the em.</summary>
    public float ScaleOf(ushort font, ushort pixels)
    {
        var key = (uint)font << 16 | pixels;
        if (!_scales.TryGetValue(key, out var scale)) _scales[key] = scale = FileOf(font).ScaleFor(pixels);
        return scale;
    }

    /// <summary>How far under a line's top its letters stand, and how high it is: the font's own, whichever font its letters are of.</summary>
    public (float Ascent, float LineHeight) LineAt(ushort pixels)
    {
        if (_lines.TryGetValue(pixels, out var line)) return line;
        var scale = ScaleOf(0, pixels);
        return _lines[pixels] = (Face.Ascent(scale), Face.LineHeight(scale));
    }

    /// <summary>The glyph drawn at <paramref name="pixels"/> to the em, drawing it into the sheet the first time.</summary>
    public GlyphEntry Glyph(Letter letter, ushort pixels)
    {
        var key = (ulong)letter.Font << 32 | (uint)letter.Glyph << 16 | pixels;
        return _sheet.TryGet(key, out var entry) ? entry : _sheet.Add(key, FileOf(letter.Font).Render(letter.Glyph, ScaleOf(letter.Font, pixels)));
    }

    /// <summary>What was laid out before is still seen.</summary>
    public void Touch(LaidText laid) => _sheet.Touch(laid.Shelves);

    public void BeginPass() => _sheet.BeginPass();
    /// <summary>Sends what was drawn into the sheet since the last time to the graphics card.</summary>
    public void Upload() => _sheet.Upload();

    /// <summary>Forgets which font each letter is of, as the fonts for missing letters are others.</summary>
    public void ForgetLetters()
    {
        _letters.Clear();
        _scales.Clear();
        _sheet.Clear();
    }

    public void Dispose()
    {
        _sheet.Dispose();
        Face.Dispose();
    }
}

/// <summary>The 2D world's fonts: read from the game's files or the system's, each with its sheet of glyphs.</summary>
public sealed partial class Fonts2D : IDisposable
{
    /// <summary>The system's font: the one Windows writes its own windows in.</summary>
    public static string SystemFontPath => OperatingSystem.IsWindows() ? SystemFontNamed("segoeui.ttf")
        : OperatingSystem.IsMacOS() ? "/System/Library/Fonts/SFNS.ttf" : "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";

    /// <summary>Where Windows, on whichever drive it is, keeps the font of this file name.</summary>
    public static string SystemFontNamed(string file) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file);

    private readonly Device? _device;
    // Index nought is the default's place; the default is one of the others.
    private readonly List<FontFace?> _faces = [null];
    private readonly List<AssetId> _assets = [AssetId.None];
    private readonly List<string?> _paths = [null];
    private readonly Dictionary<AssetId, FontId> _byAsset = [];
    private readonly GameFiles _files;
    private readonly TextSettings _settings;
    private uint _default;
    private bool _triedProject, _triedSystem;
    private IReadOnlyList<FontId>? _fallbacks;
    private FontFile[]? _fallbackFiles;

    internal Fonts2D(Device? device, GameFiles files, TextSettings settings) => (_device, _files, _settings) = (device, files, settings);

    /// <summary>What a label with no font of its own is set in: the project's <see cref="TextSettings.Font"/>, or where that is
    /// none the first font loaded, or the system's.</summary>
    public FontId Default
    {
        get => new(DefaultIndex());
        set => (_default, _triedProject) = (value.Index, true);
    }

    /// <summary>The fonts that give the letters a label's own lacks, the first that has one: the project's
    /// <see cref="TextSettings.FallbackFonts"/>, read once a letter is missing, until the game says others, as for another language.
    /// <code>
    /// fonts.Fallbacks = [fonts.Load(GameAssets.Fonts.Korean), .. fonts.Fallbacks];
    /// </code></summary>
    public IReadOnlyList<FontId> Fallbacks
    {
        get => _fallbacks ??= Array.ConvertAll(_settings.FallbackFonts, LoadNamed);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            (_fallbacks, _fallbackFiles) = ([.. value], null);
            foreach (var face in _faces) face?.ForgetLetters();
        }
    }

    /// <summary>The files of <see cref="Fallbacks"/> that could be had.</summary>
    internal IReadOnlyList<FontFile> FallbackFiles =>
        _fallbackFiles ??= [.. Fallbacks.Select(font => _faces[(int)font.Index]?.Face).OfType<FontFile>()];

    /// <summary>The labels that are seen at once are about to be gathered:
    /// <code>
    /// fonts.BeginPass();
    /// do Gather();
    /// while (fonts.MustGatherAgain());
    /// </code></summary>
    internal void BeginPass()
    {
        (_gatherings, Pass, _gatheredAt) = (0, Pass + 1, _arrangement);
        foreach (var face in _faces) face?.BeginPass();
    }

    /// <summary>Which pass this is, by which the glyphs longest not seen are told.</summary>
    internal ulong Pass { get; private set; }

    /// <summary>Glyphs came to stand elsewhere in a sheet, or a sheet became larger.</summary>
    internal void Rearranged() => _arrangement++;

    /// <summary>Sends the glyphs that were drawn to the graphics card, and says whether they were moved while the pass was gathered, so
    /// that what was gathered first no longer tells where they are.</summary>
    internal bool MustGatherAgain()
    {
        const int MostGatherings = 8;
        foreach (var face in _faces) face?.Upload();
        if (_arrangement == _gatheredAt || ++_gatherings == MostGatherings) return false;
        _gatheredAt = _arrangement;
        return true;
    }

    private uint _arrangement, _gatheredAt;
    private int _gatherings;

    /// <summary>A font file's bytes: TrueType or OpenType.</summary>
    public FontId FromBytes(byte[] bytes) => Add(new FontFile(bytes));

    private FontId Add(FontFile font)
    {
        var made = Add(new FontFace(this, font, _device), AssetId.None);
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
        _paths[(int)made.Index] = path;
        return made;
    }

    /// <summary>The font a scene or the project names. One that cannot be had is said once, is the default's letters, and keeps its name
    /// for the scene to be saved with.</summary>
    internal FontId LoadNamed(AssetId asset)
    {
        try
        {
            return Load(asset);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"A font could not be loaded ({failed.Message}). The default font is used.");
            return _byAsset[asset] = Add(null, asset);
        }
    }

    /// <summary>The asset a font was read from: none for the system's, or one given as bytes.</summary>
    public AssetId AssetOf(FontId font) => font.Index < (uint)_assets.Count ? _assets[(int)font.Index] : AssetId.None;

    private FontId Add(FontFace? face, AssetId asset)
    {
        _faces.Add(face);
        _assets.Add(asset);
        _paths.Add(null);
        return new((uint)(_faces.Count - 1));
    }

    /// <summary>The system's own font, the first time loaded and after that the one already held.</summary>
    public FontId LoadSystemFont()
    {
        if (SystemFontIndex() is { } held) return new(held);
        var made = Add(FontFile.Map(SystemFontPath));
        _systemFont = made.Index;
        return made;
    }

    private uint _systemFont;

    private uint? SystemFontIndex() => _systemFont == 0 ? null : _systemFont;

    private uint DefaultIndex()
    {
        if (!_triedProject)
        {
            _triedProject = true;
            if (!_settings.Font.IsNone && LoadNamed(_settings.Font) is var named && _faces[(int)named.Index] is not null) _default = named.Index;
        }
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

    public void Dispose()
    {
        foreach (var face in _faces) face?.Dispose();
        _faces.Clear();
    }
}
