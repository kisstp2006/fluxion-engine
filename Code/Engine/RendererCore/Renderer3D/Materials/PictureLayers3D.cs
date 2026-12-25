// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The pictures of a device without a bindless table, a layer of one array each, which grows with them. The processor keeps
/// every layer, and writes them into the larger array.</summary>
internal sealed class PictureLayers3D(Device device, IReadOnlyList<byte[][]> layers, uint side, Format format) : GrowingStore, IDisposable
{
    private const uint AtFirst = 8;
    /// <summary>It grows to such a part more than it holds, up to so many layers at once, when less than such a part is free.</summary>
    private const uint GrownPart = 2, MostGrown = 128, FreePart = 8;
    /// <summary>A layer's texels of four bytes, and a third more for its smaller levels.</summary>
    private readonly uint _layerBytes = side * side * 4 * 4 / 3;

    private TexturesInMaking? _larger;
    private bool _isLargerMade;

    public Texture Array { get; private set; }
    /// <summary>How many layers it has.</summary>
    private uint Room { get; set; }
    /// <summary>How many of them are written.</summary>
    private uint _written;

    protected override uint PartsAFrame => Math.Max(WrittenAFrame / _layerBytes, 1);

    private (TextureDesc, string) Of(uint room) => (new TextureDesc
    {
        Dimension = Dimension.D2Array, Width = side, Height = side, DepthOrLayers = room, MipLevels = Rhi.Rhi.FullMips, Format = format, Usage = Usage.Sampled | Usage.RenderTarget,
    }, "3D picture layers");

    /// <summary>Whether <see cref="Write"/> has something left to do though no layer changed.</summary>
    public bool Grows => Coming > 0;

    /// <summary>Has the array hold every layer, those that changed written again; before what is drawn into the layers of
    /// pictures that live.</summary>
    public void Write(List<int> changed)
    {
        var count = (uint)layers.Count;
        var wanted = count;
        if (Room - wanted < Room / FreePart || wanted > Room || Room == 0)
            wanted = Math.Min(Math.Max(count + Math.Clamp(count / GrownPart, 1, MostGrown), AtFirst), device.Caps.Limits.MaxTextureLayers);
        if (Room == 0)
        {
            var (desc, label) = Of(wanted);
            (Array, Room) = (device.CreateTexture(desc, label: label), wanted);
        }
        else if (wanted > Room && count > Coming) Grow(wanted);
        foreach (var layer in changed)
            if (layer < _written) WriteLayer((uint)layer);
        changed.Clear();
        Step(_written, now: count > Room || SceneRenderer3D.Repeatable);
        for (; _written < count; _written++) WriteLayer(_written);
    }

    private void WriteLayer(uint layer)
    {
        WriteLayer(Array, layer);
        if (_isLargerMade) WriteLayer(_larger![0], layer);
    }

    private void WriteLayer(Texture array, uint layer)
    {
        var levels = layers[(int)layer];
        for (var level = 0; level < levels.Length; level++) device.WriteTexture(array, levels[level], new TextureRegion((uint)level, 0, 0, layer, 0, 0, 1));
    }

    protected override void Begin(uint room) => _larger = new TexturesInMaking(device, Of(room));

    protected override bool Make(bool now) => _isLargerMade = _larger!.Continue(now);

    protected override void Fill(uint from, uint to)
    {
        for (var layer = from; layer < to; layer++) WriteLayer(_larger![0], layer);
    }

    protected override void TakeOver()
    {
        device.Destroy(Array);
        (Array, Room) = (_larger![0], Coming);
        (_larger, _isLargerMade) = (null, false);
    }

    protected override void Abandon()
    {
        _larger!.LetGo();
        (_larger, _isLargerMade) = (null, false);
    }

    public void Dispose()
    {
        Stop();
        if (!Array.IsNone) device.Destroy(Array);
        Array = default;
    }
}
