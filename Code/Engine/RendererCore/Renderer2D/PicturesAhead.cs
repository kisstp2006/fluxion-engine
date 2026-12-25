// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Image;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

// A scene's pictures, decoded on the loading threads while it is on its way and given to the graphics card a few a frame: once its
// entities are made, there is nothing left to do for them.
public sealed partial class Textures2D
{
    private const long UsualMostAheadBytes = 256 << 20;

    /// <summary>A picture that no entity has asked for yet: on the graphics card, where there is one.</summary>
    private readonly record struct Waiting(Texture Gpu, uint Width, uint Height, PictureImport Import);

    private readonly Dictionary<string, Waiting> _ahead = new(StringComparer.Ordinal);
    private long _aheadBytes;

    /// <summary>How many bytes of decoded pictures of scenes on their way may wait for the graphics card at once: 256 MB unless a game
    /// says otherwise, and none decode ahead with nought. A picture there is no more room for is decoded as its first entity is made.</summary>
    public long MostAheadBytes { get; set; } = UsualMostAheadBytes;

    /// <summary>How many textures were taken from those made ahead.</summary>
    internal int TakenAhead { get; private set; }
    internal (int Count, long Bytes) WaitingAhead => (_ahead.Count, Interlocked.Read(ref _aheadBytes));

    /// <summary>Whether a scene that names the file needs it decoded: not where a texture of it is held already.</summary>
    internal bool IsWantedAhead(string path) => !_files.Assets.TryFindId(path, out var asset) || !_byAsset.ContainsKey((asset, null, null));

    /// <summary>Decodes the picture at <paramref name="path"/>, on any thread. One that cannot be read is left for who loads it, who
    /// says so.</summary>
    internal PixelsAhead? DecodeAhead(byte[] bytes, string path)
    {
        PixelsAhead? pixels = null;
        try
        {
            // One the engine's library reads goes straight to where its pixels wait.
            var decoded = PictureFormats.IsReadByLibrary(path) ? null : PictureFormats.Decode(path, bytes);
            var (width, height) = decoded is null ? Image.Image.SizeOf(bytes) : (decoded.Width, decoded.Height);
            pixels = new PixelsAhead(this, path, width, height, ImportFile.Read<PictureImport>(_files, path));
            if (WaitingAhead.Bytes <= MostAheadBytes)
            {
                using var decoder = new ImageDecoder();
                if (decoded is null) decoder.DecodeInto(bytes, pixels.Rgba);
                else decoded.Pixels.CopyTo(pixels.Rgba);
                return pixels;
            }
        }
        catch (Exception problem) when (problem is ImageException or IOException)
        {
        }
        pixels?.Dispose();
        return null;
    }

    /// <summary>A picture decoded and not yet on the graphics card. Its pixels are in memory of their own, given back the moment
    /// they are on the card: the runtime would keep that of a level's pictures long after.</summary>
    internal sealed unsafe class PixelsAhead : IDisposable
    {
        private readonly Textures2D _textures;
        private readonly int _length;
        private void* _pixels;

        public PixelsAhead(Textures2D textures, string path, int width, int height, PictureImport import)
        {
            (_textures, Path, Width, Height, Import) = (textures, path, (uint)width, (uint)height, import);
            _length = checked(width * height * BytesPerPixel);
            _pixels = NativeMemory.Alloc((nuint)_length);
            Interlocked.Add(ref textures._aheadBytes, _length);
        }

        public string Path { get; }
        public uint Width { get; }
        public uint Height { get; }
        public PictureImport Import { get; }
        public Span<byte> Rgba => new(_pixels, _length);

        public void Dispose()
        {
            if (_pixels == null) return;
            NativeMemory.Free(_pixels);
            _pixels = null;
            Interlocked.Add(ref _textures._aheadBytes, -_length);
        }
    }

    /// <summary>Has a picture wait for who loads it next; false where it already does.</summary>
    internal bool MakeAhead(PixelsAhead decoded)
    {
        if (_ahead.ContainsKey(decoded.Path)) return false;
        var gpu = _device?.CreateTexture(DescOf(decoded.Width, decoded.Height), decoded.Rgba, CardLabel + decoded.Path) ?? default;
        _ahead.Add(decoded.Path, new(gpu, decoded.Width, decoded.Height, decoded.Import));
        return true;
    }

    /// <summary>The texture made ahead of the picture at <paramref name="path"/>, where one waits.</summary>
    private TextureId? TakeAhead(string path, TextureFilter? filter, TextureWrap? wrap)
    {
        if (!_ahead.Remove(path, out var ahead)) return null;
        TakenAhead++;
        var (usualFilter, usualWrap) = UsualOf(ahead.Import);
        return Named(new(Keep(ahead.Gpu, ahead.Width, ahead.Height, filter ?? usualFilter, wrap ?? usualWrap)), path, ahead.Import, filter, wrap);
    }

    /// <summary>Lets go of a picture that nobody took.</summary>
    internal void ForgetAhead(string path)
    {
        if (_ahead.Remove(path, out var ahead)) _device?.Destroy(ahead.Gpu);
    }
}

/// <summary>What was made ahead of a file that a scene on its way names: of a picture, or of all that a <c>.frames</c> file's
/// animations show, by their paths.</summary>
internal sealed record PicturesAhead(IReadOnlyList<string> Paths);

/// <summary>The same, decoded and not yet on the graphics card.</summary>
internal sealed record DecodedAhead(IReadOnlyList<Textures2D.PixelsAhead> Pictures) : IDisposable
{
    public void Dispose()
    {
        foreach (var picture in Pictures) picture.Dispose();
    }
}

/// <summary>Reads the 2D pictures of a scene on its way (<see cref="ResourceManager.AddSceneKind{T}"/>).</summary>
internal sealed class PicturesAheadLoader(Textures2D textures, GameFiles files) : ResourceLoader<PicturesAhead, DecodedAhead>
{
    protected override DecodedAhead Decode(byte[] bytes, string path)
    {
        if (!path.EndsWith(SpriteFramesFile.Extension, StringComparison.OrdinalIgnoreCase)) return new(textures.DecodeAhead(bytes, path) is { } picture ? [picture] : []);
        var decoded = new ConcurrentBag<Textures2D.PixelsAhead>();
        Parallel.ForEach(PicturesIn(bytes), BackgroundWork.SharedAlike, name =>
        {
            var shown = files.Assets.PathOf(name) ?? name;
            if (files.TryReadBytes(shown, out var file) && textures.DecodeAhead(file, shown) is { } picture) decoded.Add(picture);
        });
        return new([.. decoded]);
    }

    protected override PicturesAhead Create(DecodedAhead decoded, string path)
    {
        using (decoded) return new([.. decoded.Pictures.Where(textures.MakeAhead).Select(static picture => picture.Path)]);
    }

    public override void Release(PicturesAhead resource)
    {
        foreach (var path in resource.Paths) textures.ForgetAhead(path);
    }

    /// <summary>The pictures a <c>.frames</c> file names; what is wrong with the file is said by who reads it whole.</summary>
    private static HashSet<string> PicturesIn(byte[] bytes)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var json = new Utf8JsonReader(bytes, HandWrittenJson.Reader);
            while (json.Read())
                if (json.TokenType == JsonTokenType.PropertyName && json.ValueTextEquals(SpriteFramesFile.TextureKey) && json.Read() && json.TokenType == JsonTokenType.String)
                    names.Add(json.GetString()!);
        }
        catch (JsonException)
        {
        }
        return names;
    }
}
