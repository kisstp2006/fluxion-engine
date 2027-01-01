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
    public const Format MomentFormat = Format.Rgba32Float;

    private readonly Device _device;
    private TexturesInMaking? _next, _nextMoments;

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
    /// <summary>The moments, and below them what glass does to the light (<see cref="ShadowGlass3D"/>) where there <see cref="HasGlass">is room for it</see>.</summary>
    public Texture Moments { get; private set; }
    public bool HasGlass { get; private set; }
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

    /// <summary>Has room for glass below the moments made beside the frames, and kept from then on. True when it came this frame: the moments
    /// then hold nothing.</summary>
    public bool MakeRoomForGlass(bool now)
    {
        if (HasGlass) return false;
        _nextMoments ??= new TexturesInMaking(_device, (MomentsOf(Side, hasGlass: true), MomentLabel));
        if (!_nextMoments.Continue(now)) return false;
        _device.Destroy(Moments);
        (Moments, HasGlass, _nextMoments) = (_nextMoments[0], true, null);
        return true;
    }

    private const string MomentLabel = "3D shadow moments";

    private static TextureDesc MomentsOf(int side, bool hasGlass) => new()
    {
        Width = (uint)side >> MomentShift, Height = (uint)(hasGlass ? 2 * side : side) >> MomentShift, Format = MomentFormat,
        Usage = hasGlass ? Usage.Storage | Usage.Sampled | Usage.RenderTarget : Usage.Storage | Usage.Sampled,
    };

    protected override void Begin(uint side)
    {
        var atlas = new TextureDesc { Width = side, Height = side, Format = Format.Depth32Float, Usage = Usage.RenderTarget | Usage.Sampled };
        var coarse = side >> HizShift;
        _next = new TexturesInMaking(_device, (atlas, "3D still shadows"), (atlas, "3D shadows"),
        (new TextureDesc
        {
            // The farthest of what stands still in the left half, the nearest in the right.
            Width = coarse * 2, Height = coarse, MipLevels = LevelsOf(side), Format = Format.R32Float, Usage = Usage.Storage | Usage.Sampled,
        }, "3D still shadows' coarse depth"),
        (MomentsOf((int)side, HasGlass), MomentLabel));
    }

    private static uint LevelsOf(uint side) => (uint)BitOperations.Log2(side >> HizShift) + 1;

    protected override bool Make(bool now) => _next!.Continue(now);

    protected override void Fill(uint from, uint to) { }

    protected override void TakeOver()
    {
        LetGo();
        (Still, Live, Hiz, Moments) = (_next![0], _next[1], _next[2], _next[3]);
        _nextMoments?.LetGo();
        _nextMoments = null;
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
        _nextMoments?.LetGo();
        LetGo();
    }
}
