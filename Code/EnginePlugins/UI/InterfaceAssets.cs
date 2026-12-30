// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.RendererCore.UI;
using Fluxion.Rhi;
using UiImage = Fluxion.RendererCore.UI.Image;
using PictureFormats = Fluxion.Core.Graphics.PictureFormats;
using Font = Fluxion.RendererCore.Fonts.Font;

namespace Fluxion.Plugins.UI;

/// <summary>Resources shared by the interface's text measurement and its GPU batches.</summary>
internal sealed partial class InterfaceAssets : IDisposable
{
    /// <summary>The check mark's picture, in pixels a side; its stroke's three points and half its width, as shares of it.</summary>
    private const int CheckMarkSide = 64;
    private const float CheckMarkStroke = 0.075f;
    private static readonly Vector2 CheckMarkStart = new(0.16f, 0.52f), CheckMarkKnee = new(0.40f, 0.76f), CheckMarkEnd = new(0.84f, 0.26f);
    internal readonly record struct Picture(uint Slot, uint Width, uint Height);
    // A rich-text picture path decoded on the stack up to this many characters.
    private const int LongestStackPath = 512;
    private readonly Dictionary<string, Picture?> _pictures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ushort> _fonts = new(StringComparer.Ordinal);
    private readonly List<Font> _faces;
    /// <summary>The name of the first font's file; none for the system's.</summary>
    private readonly string? _firstName;
    private readonly List<ushort> _fallbacks = [];
    private readonly List<ulong> _textures = [];
    private readonly Dictionary<ulong, uint> _external = [];
    private readonly HashSet<uint> _externalSlots = [];
    private Device? _device;
    private Batcher? _batcher;
    private GCHandle _context;
    private int _fontCount;
    private int _textureCount;
    private Picture? _checkMark;

    /// <param name="files">The game's files.</param>
    /// <param name="resources">What reads them again as they change.</param>
    /// <param name="first">The font of all that names none.</param>
    /// <param name="firstName">Its file; null for the system's.</param>
    public InterfaceAssets(GameFiles files, ResourceManager resources, Font first, string? firstName)
    {
        (Files, Resources, _faces, _firstName) = (files, resources, [first], firstName);
        if (firstName is not null) _fonts[firstName] = 0;
        resources.AddReloader(this);
    }

    public nint Context => GCHandle.ToIntPtr(_context.IsAllocated ? _context : _context = GCHandle.Alloc(this));

    public void Attach(Device device, Batcher batcher)
    {
        _device = device;
        _batcher = batcher;
    }

    public ResourceManager Resources { get; }
    private GameFiles Files { get; }

    /// <summary>The texture a picture's slot names; none for one let go.</summary>
    public Texture TextureOf(Picture picture) => new(_textures[(int)picture.Slot]);

    public Font Face(ushort slot) => _faces[slot < _faces.Count ? slot : 0];

    public Picture External(Texture texture, uint width, uint height)
    {
        if (!_external.TryGetValue(texture.Bits, out var slot))
        {
            slot = (uint)_textures.Count;
            _textures.Add(texture.Bits);
            _external[texture.Bits] = slot;
            _externalSlots.Add(slot);
        }
        return new(slot, width, height);
    }

    public void ForgetExternal(Texture texture)
    {
        if (!_external.Remove(texture.Bits, out var slot)) return;
        _textures[(int)slot] = 0;
        _externalSlots.Remove(slot);
        _textureCount = -1;
    }

    public ushort LoadFont(string? path)
    {
        if (string.IsNullOrEmpty(path)) return 0;
        if (_fonts.TryGetValue(path, out var slot)) return slot;
        try
        {
            if (_faces.Count >= ushort.MaxValue) return 0;
            slot = (ushort)_faces.Count;
            _faces.Add(new Font(Files.ReadBytes(path)));
        }
        catch (Exception problem) when (problem is IOException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"UI font '{path}' could not be loaded: {problem.Message}");
            slot = 0;
        }
        _fonts.Add(path, slot);
        return slot;
    }

    public void AddFallback(string path)
    {
        var slot = LoadFont(path);
        if (slot != 0 && !_fallbacks.Contains(slot)) _fallbacks.Add(slot);
    }

    /// <summary>A font whose characters are drawn wherever the text's own has none.</summary>
    public void AddFallback(Font font)
    {
        _fallbacks.Add((ushort)_faces.Count);
        _faces.Add(font);
    }

    public float Measure(ushort font, float size, ReadOnlySpan<byte> text)
    {
        var primary = Face(font);
        if (_fallbacks.Count == 0) return primary.Measure(primary.ScaleFor(size), text);
        // Keep kerning within runs of the same face and match the batcher's fallback order.
        var face = primary;
        var width = 0f;
        var start = 0;
        for (var index = 0; index < text.Length;)
        {
            var status = System.Text.Rune.DecodeFromUtf8(text[index..], out var rune, out var count);
            if (status != System.Buffers.OperationStatus.Done) count = Math.Max(count, 1);
            var active = primary;
            if (!primary.Has(rune.Value))
                foreach (var slot in _fallbacks)
                    if (_faces[slot].Has(rune.Value))
                    {
                        active = _faces[slot];
                        break;
                    }
            if (active != face)
            {
                width += face.Measure(face.ScaleFor(size), text[start..index]);
                start = index;
                face = active;
            }
            index += count;
        }
        return width + face.Measure(face.ScaleFor(size), text[start..]);
    }

    public Picture? LoadPicture(string? path)
    {
        if (string.IsNullOrEmpty(path) || _device is null) return null;
        if (_pictures.TryGetValue(path, out var found)) return found;
        Picture? picture = null;
        try
        {
            var image = PictureFormats.Read(Files, path);
            picture = AddPicture((uint)image.Width, (uint)image.Height, image.Pixels, path);
        }
        catch (Exception problem) when (problem is IOException or Fluxion.Image.ImageException)
        {
            Log.Warning($"UI texture '{path}' could not be loaded: {problem.Message}");
        }
        _pictures.Add(path, picture);
        return picture;
    }

    private Picture AddPicture(uint width, uint height, ReadOnlySpan<byte> pixels, string label)
    {
        var picture = new Picture((uint)_textures.Count, width, height);
        _textures.Add(MakeTexture(width, height, pixels, label).Bits);
        return picture;
    }

    private Texture MakeTexture(uint width, uint height, ReadOnlySpan<byte> pixels, string label) => _device!.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
    }, pixels, label);

    public Picture? CheckMark()
    {
        if (_device is null) return null;
        if (_checkMark is { } known) return known;
        const int edge = CheckMarkSide;
        var pixels = new byte[edge * edge * 4];
        var start = CheckMarkStart * edge;
        var knee = CheckMarkKnee * edge;
        var end = CheckMarkEnd * edge;
        for (var y = 0; y < edge; y++)
            for (var x = 0; x < edge; x++)
            {
                var cell = new Vector2(x + 0.5f, y + 0.5f);
                var distance = Math.Min(DistanceToStroke(cell, start, knee), DistanceToStroke(cell, knee, end));
                var coverage = Math.Clamp(edge * CheckMarkStroke - distance + 0.5f, 0, 1);
                var at = (y * edge + x) * 4;
                pixels[at] = pixels[at + 1] = pixels[at + 2] = 255;
                pixels[at + 3] = (byte)MathF.Round(coverage * 255);
            }
        return _checkMark = AddPicture(edge, edge, pixels, "UI check mark");
    }

    private static float DistanceToStroke(Vector2 point, Vector2 start, Vector2 end)
    {
        var stroke = end - start;
        var along = Math.Clamp(Vector2.Dot(point - start, stroke) / stroke.LengthSquared(), 0, 1);
        return Vector2.Distance(point, start + along * stroke);
    }

    public unsafe void BindPictures(ref Rich rich)
    {
        rich.PictureContext = (void*)Context;
        rich.FindPicture = &FindPicture;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe bool FindPicture(void* context, byte* path, nuint length, UiImage* output)
    {
        var assets = (InterfaceAssets)GCHandle.FromIntPtr((nint)context).Target!;
        // Asked for every frame the rich text is laid out: a picture seen before is found without a new string.
        var bytes = new ReadOnlySpan<byte>(path, (int)length);
        Span<char> name = bytes.Length <= LongestStackPath ? stackalloc char[bytes.Length] : new char[bytes.Length];
        name = name[..Encoding.UTF8.GetChars(bytes, name)];
        var found = assets._pictures.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var seen)
            ? seen : assets.LoadPicture(name.ToString());
        if (found is not { } picture) return false;
        *output = new UiImage { Texture = picture.Slot, Source = new Box { Width = 1, Height = 1 }, Tint = new Color(1, 1, 1, 1) };
        return true;
    }

    public void Upload()
    {
        if (_batcher is null) return;
        if (_faces.Count != _fontCount)
        {
            _batcher.SetFaces(CollectionsMarshal.AsSpan(_faces));
            _batcher.SetFallbacks(CollectionsMarshal.AsSpan(_fallbacks));
            _fontCount = _faces.Count;
            foreach (var older in _olderFaces) older.Dispose();
            _olderFaces.Clear();
        }
        if (_textures.Count != _textureCount)
        {
            _batcher.SetTextures(CollectionsMarshal.AsSpan(_textures));
            _textureCount = _textures.Count;
        }
    }

    public void Dispose()
    {
        Resources.RemoveReloader(this);
        if (_context.IsAllocated) _context.Free();
        if (_device is not null)
            for (var index = 0; index < _textures.Count; index++)
                if (!_externalSlots.Contains((uint)index) && _textures[index] != 0) _device.Destroy(new Texture(_textures[index]));
        foreach (var font in _faces.Concat(_olderFaces)) font.Dispose();
    }
}
