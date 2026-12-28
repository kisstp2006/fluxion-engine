// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The shadows' atlas: the depth of what stands still and of all, the still depth's coarse levels, and the moments of soft
/// shadows. One of another size is made beside the frames; every view is drawn into it again, so nothing is brought over.</summary>
internal sealed class ShadowAtlas3D : GrowingStore, IDisposable
{
    /// <summary>How many times smaller than the atlas the coarse depth and the moments are, as a power of two.</summary>
    public const int HizShift = 3, MomentShift = 2;

    private readonly Device _device;
    private TexturesInMaking? _next;

    public ShadowAtlas3D(Device device, int side)
    {
        _device = device;
        using var halfMade = new HalfMade(this);
        Grow((uint)side);
        Step(0, now: true);
        halfMade.IsWhole();
    }

    public Texture Still { get; private set; }
    public Texture Live { get; private set; }
    public Texture Hiz { get; private set; }
    public Texture Moments { get; private set; }
    public uint HizLevels { get; private set; }
    public int Side { get; private set; }

    protected override uint PartsAFrame => 1;

    /// <summary>Has one of that side on its way, if it is another than the one there is.</summary>
    public void Ask(int side)
    {
        if (side == Side || side == Coming) return;
        Stop();
        Grow((uint)side);
    }

    protected override void Begin(uint side)
    {
        var atlas = new TextureDesc { Width = side, Height = side, Format = Format.Depth32Float, Usage = Usage.RenderTarget | Usage.Sampled };
        var (coarse, moments) = (side >> HizShift, side >> MomentShift);
        _next = new TexturesInMaking(_device, (atlas, "3D still shadows"), (atlas, "3D shadows"),
        (new TextureDesc
        {
            // The farthest of what stands still in the left half, the nearest in the right.
            Width = coarse * 2, Height = coarse, MipLevels = LevelsOf(side), Format = Format.R32Float, Usage = Usage.Storage | Usage.Sampled,
        }, "3D still shadows' coarse depth"),
        (new TextureDesc
        {
            Width = moments, Height = moments, Format = Format.Rgba32Float, Usage = Usage.Storage | Usage.Sampled,
        }, "3D shadow moments"));
    }

    private static uint LevelsOf(uint side) => (uint)BitOperations.Log2(side >> HizShift) + 1;

    protected override bool Make(bool now) => _next!.Continue(now);

    protected override void Fill(uint from, uint to) { }

    protected override void TakeOver()
    {
        LetGo();
        (Still, Live, Hiz, Moments) = (_next![0], _next[1], _next[2], _next[3]);
        (Side, HizLevels, _next) = ((int)Coming, LevelsOf(Coming), null);
    }

    protected override void Abandon()
    {
        _next!.LetGo();
        _next = null;
    }

    private void LetGo()
    {
        foreach (var texture in (ReadOnlySpan<Texture>)[Still, Live, Hiz, Moments])
            if (!texture.IsNone) _device.Destroy(texture);
    }

    public void Dispose()
    {
        Stop();
        LetGo();
    }
}
