// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What a frame streamed of materials' pictures: the bytes their kept levels hold on the GPU, the most they
/// may, and what every level of them would; how many pictures are streamed, how many were made finer and coarser, and
/// how many are kept coarser than the culling saw them needed.</summary>
public readonly record struct PictureStreaming3D(long KeptBytes, long Budget, long WholeBytes, int Pictures, int Finer, int Coarser, int Missing);

/// <summary>The levels of the pictures materials draw with, kept on the GPU from the coarsest up to the finest that a
/// meshlet of theirs seen by the culling needs, within a budget. Each meshlet seen writes how many UV a radian of the
/// eye's view spans over it at its nearest, the least of any meshlet of its material; read back behind the frame, that
/// says each of the material's pictures' finest level needed: its texels a pixel, and a level finer for the sampler's
/// anisotropy. A picture made finer or coarser is made again with those levels at a new place in the table and its
/// materials are written again, the old texture and place let go once no frame in flight reads them, as a table's places
/// are not written under one. A picture's levels at most 64 texels a side are always kept.</summary>
internal sealed class PictureStreaming : IDisposable
{
    /// <summary>What the pictures' textures on the graphics card are counted under (<see cref="HeldMemory"/>).</summary>
    internal const string CardLabel = "3D picture" + HeldMemory.OwnName;
    private const int TailSide = 64;
    /// <summary>Levels finer than the texels a pixel say, for the sampler's anisotropy.</summary>
    private const int FinerBy = 1;
    /// <summary>Frames until no frame in flight reads a texture or a place let go.</summary>
    private const long RetireFrames = 4;
    /// <summary>Frames a picture keeps levels no meshlet seen has needed since, while there is room.</summary>
    private const long ForgetFrames = 60;
    private const long DefaultFrameBytes = 8 << 20;
    /// <summary>As the culling codes a rate: RateSteps times RateBias less its log2.</summary>
    private const float RateBias = 32, RateSteps = 256;
    private const int BlockSide = 4;

    private sealed class Streamed
    {
        public required Picture Picture;
        /// <summary>The coarsest first level it is kept from, always kept.</summary>
        public required int Tail;
        public int First, Wanted;
        public long WantedFrame = -1;
        public Texture Texture;
        public long Bytes;
        public readonly List<int> Materials = [];
    }

    private readonly Device _device;
    private readonly MaterialTable _table;
    private readonly List<Streamed> _streamed = [];
    private readonly Dictionary<Picture, Streamed> _byPicture = new(ReferenceEqualityComparer.Instance);
    private readonly List<List<Streamed>?> _ofMaterial = [];
    private readonly List<(Texture Texture, int Place, long Frame)> _retiring = [];
    private readonly uint[] _rates = new uint[Counter.MaterialRates];
    private Readback _readback;
    private bool _reading;
    private int _readCount;
    private float _pixelsPerRadian;
    private long _frame, _keptBytes, _wholeBytes;
    private Streamed[] _finer = [], _coarser = [];
    private long[] _finerKeys = [], _coarserKeys = [];

    public PictureStreaming(Device device, MaterialTable table) => (_device, _table) = (device, table);

    /// <summary>Bytes of the GPU the pictures' levels may take; nought keeps every level of every picture.</summary>
    public long Budget { get; set; }
    public long FrameBytes { get; set; } = DefaultFrameBytes;
    public PictureStreaming3D Stats { get; private set; }
    internal int Count => _streamed.Count;

    /// <summary>Whether a picture a material draws with is streamed: with a budget, and with levels above 64 texels a
    /// side that a compressed picture can start from in whole blocks.</summary>
    public bool Takes(Picture picture, bool ofMaterial) => Budget > 0 && ofMaterial && TailOf(picture) > 0;

    /// <summary>A streamed picture's first texture, of its coarsest levels.</summary>
    public Texture Add(Picture picture)
    {
        var tail = TailOf(picture);
        var streamed = new Streamed { Picture = picture, Tail = tail, First = tail, Wanted = tail };
        (streamed.Texture, streamed.Bytes) = (Texture(_device, picture, tail), BytesFrom(picture, tail));
        _keptBytes += streamed.Bytes;
        _wholeBytes += BytesFrom(picture, 0);
        _streamed.Add(streamed);
        _byPicture.Add(picture, streamed);
        return streamed.Texture;
    }

    /// <summary>The texture a streamed picture is read from now; none for another.</summary>
    public Texture TextureOf(Picture picture) => _byPicture.TryGetValue(picture, out var streamed) ? streamed.Texture : default;

    /// <summary>A picture let go of: its texture, for the table to destroy, or none where it is not streamed.</summary>
    public Texture Remove(Picture picture)
    {
        if (!_byPicture.Remove(picture, out var streamed)) return default;
        _streamed.Remove(streamed);
        foreach (var material in streamed.Materials) _ofMaterial[material]!.Remove(streamed);
        _keptBytes -= streamed.Bytes;
        _wholeBytes -= BytesFrom(picture, 0);
        return streamed.Texture;
    }

    /// <summary>That a material, by its place, draws with a picture: told each time the material is written.</summary>
    public void Uses(int material, Picture picture)
    {
        if (material >= Counter.MaterialRates || !_byPicture.TryGetValue(picture, out var streamed)) return;
        while (_ofMaterial.Count <= material) _ofMaterial.Add(null);
        var pictures = _ofMaterial[material] ??= [];
        if (pictures.Contains(streamed)) return;
        pictures.Add(streamed);
        streamed.Materials.Add(material);
    }

    /// <summary>A texture of a picture's levels from <paramref name="first"/>.</summary>
    public static Texture Texture(Device device, Picture picture, int first)
    {
        var texture = device.CreateTexture(DescOf(picture, first), picture.Kept[first], CardLabel + picture.Name);
        for (var level = first + 1; level < picture.Kept.Count; level++)
            device.WriteTexture(texture, picture.Kept[level], new TextureRegion((uint)(level - first), 0, 0, 0, 0, 0, 1));
        GC.KeepAlive(picture);
        return texture;
    }

    /// <summary>What a texture of a picture's levels from <paramref name="first"/> is.</summary>
    internal static TextureDesc DescOf(Picture picture, int first) => new()
    {
        Width = (uint)Math.Max(picture.Width >> first, 1), Height = (uint)Math.Max(picture.Height >> first, 1),
        MipLevels = (uint)(picture.Kept.Count - first), Format = picture.Format, Usage = Usage.Sampled,
    };

    /// <summary>The materials' rates the culling wrote this frame asked for, behind it, and those asked for before taken
    /// once the GPU has copied them: after the frame is drawn.</summary>
    public void Read(GpuBuffer counters, in Matrix4x4 projection, uint height, int materialCount)
    {
        if (_streamed.Count == 0) return;
        if (_reading)
        {
            if (!SceneRenderer3D.TryTake(_device, _readback, _rates.AsSpan(0, _readCount))) return;
            _reading = false;
            Want();
        }
        var count = Math.Min(Math.Min(materialCount, Counter.MaterialRates), _ofMaterial.Count);
        if (count == 0) return;
        _readback = _device.ReadBufferLater(counters, Counter.Count * sizeof(uint), (nuint)(count * sizeof(uint)));
        (_reading, _readCount, _pixelsPerRadian) = (true, count, projection.M22 * height / 2);
    }

    /// <summary>Each picture's finest level its materials' meshlets were seen to need.</summary>
    private void Want()
    {
        for (var material = 0; material < _readCount; material++)
        {
            var code = _rates[material];
            if (code == 0 || _ofMaterial[material] is not { } pictures) continue;
            var uvPerPixel = MathF.Pow(2, RateBias - code / RateSteps) / _pixelsPerRadian;
            foreach (var streamed in pictures)
            {
                var side = Math.Max(streamed.Picture.Width, streamed.Picture.Height);
                var level = Math.Clamp((int)MathF.Floor(MathF.Log2(uvPerPixel * side)) - FinerBy, 0, streamed.Tail);
                if (streamed.WantedFrame != _frame) (streamed.Wanted, streamed.WantedFrame) = (level, _frame);
                else streamed.Wanted = Math.Min(streamed.Wanted, level);
            }
        }
    }

    /// <summary>The frame's pictures: those needed finer made so, the most levels short first, within the frame's bytes
    /// after the first; room made by making coarser those kept finer than needed, the longest unseen first; and the
    /// textures and places let go before the frames in flight let go too.</summary>
    public void Update()
    {
        _frame++;
        for (var at = _retiring.Count - 1; at >= 0; at--)
        {
            var (texture, place, frame) = _retiring[at];
            if (_frame - frame < RetireFrames) continue;
            _device.Destroy(texture);
            _table.GivePlace(place);
            _retiring[at] = _retiring[^1];
            _retiring.RemoveAt(_retiring.Count - 1);
        }
        if (_streamed.Count == 0)
        {
            Stats = new PictureStreaming3D(0, Budget, 0, 0, 0, 0, 0);
            return;
        }
        if (_finer.Length < _streamed.Count)
            (_finer, _coarser, _finerKeys, _coarserKeys) = (new Streamed[_streamed.Count], new Streamed[_streamed.Count], new long[_streamed.Count], new long[_streamed.Count]);
        int finerCount = 0, coarserCount = 0;
        foreach (var streamed in _streamed)
        {
            if (_frame - streamed.WantedFrame > ForgetFrames) streamed.Wanted = streamed.Tail;
            if (streamed.Wanted < streamed.First) (_finer[finerCount], _finerKeys[finerCount++]) = (streamed, streamed.Wanted - streamed.First);
            else if (streamed.Wanted > streamed.First) (_coarser[coarserCount], _coarserKeys[coarserCount++]) = (streamed, streamed.WantedFrame);
        }
        Array.Sort(_finerKeys, _finer, 0, finerCount);
        Array.Sort(_coarserKeys, _coarser, 0, coarserCount);
        int finer = 0, coarser = 0, coarsest = 0;
        long brought = 0;
        for (var at = 0; at < finerCount && (_frame == 1 || brought < FrameBytes); at++)
        {
            var streamed = _finer[at];
            var more = BytesFrom(streamed.Picture, streamed.Wanted) - streamed.Bytes;
            while (_keptBytes + more > Budget && coarsest < coarserCount)
            {
                var spare = _coarser[coarsest++];
                if (Remake(spare, spare.Wanted)) coarser++;
            }
            if (_keptBytes + more > Budget) continue;
            if (!Remake(streamed, streamed.Wanted)) break;
            brought += more;
            finer++;
        }
        var missing = 0;
        foreach (var streamed in _streamed) missing += streamed.First > streamed.Wanted ? 1 : 0;
        Stats = new PictureStreaming3D(_keptBytes, Budget, _wholeBytes, _streamed.Count, finer, coarser, missing);
    }

    /// <summary>A picture made again with its levels from <paramref name="first"/>, at a new place, its materials
    /// written again; false where the table has no place.</summary>
    private bool Remake(Streamed streamed, int first)
    {
        var picture = streamed.Picture;
        var texture = Texture(_device, picture, first);
        var place = _table.TakePlace(picture, texture);
        if (place < 0)
        {
            _device.Destroy(texture);
            return false;
        }
        _retiring.Add((streamed.Texture, picture.Places.In(_table), _frame));
        picture.Places.Put(_table, place);
        var isFiner = first < streamed.First;
        (streamed.Texture, streamed.First) = (texture, first);
        _table.PictureMoved();
        var bytes = BytesFrom(picture, first);
        _keptBytes += bytes - streamed.Bytes;
        streamed.Bytes = bytes;
        foreach (var material in streamed.Materials)
        {
            _table.Rewrite(material);
            if (isFiner) _table.ReadFiner(material, picture);
        }
        return true;
    }

    /// <summary>The coarsest level a picture is kept from: the first at most 64 texels a side, or the last before it
    /// that a compressed picture starts in whole blocks.</summary>
    private static int TailOf(Picture picture)
    {
        var block = picture.Format is >= Format.Bc1RgbaUnorm and <= Format.Bc7RgbaUnormSrgb ? BlockSide : 1;
        var tail = 0;
        while (tail + 1 < picture.Kept.Count && Math.Max(picture.Width >> tail, picture.Height >> tail) > TailSide
               && (picture.Width >> (tail + 1)) % block == 0 && (picture.Height >> (tail + 1)) % block == 0)
            tail++;
        return tail;
    }

    private static long BytesFrom(Picture picture, int first)
    {
        long bytes = 0;
        for (var level = first; level < picture.Kept.Count; level++) bytes += picture.Kept.LengthOf(level);
        return bytes;
    }

    public void Dispose()
    {
        if (_reading) _device.Drop(_readback);
        foreach (var streamed in _streamed) _device.Destroy(streamed.Texture);
        foreach (var (texture, _, _) in _retiring) _device.Destroy(texture);
    }
}
