// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the screen's light from everywhere (<see cref="ScreenGi3D"/>) is worked out with and in: its pipelines, and the
/// half-sized textures and rays a frame leaves behind it. A headset's eyes, drawn one after the other, work in the same. They are
/// there while the screen's light or reflections are on.</summary>
internal sealed class ScreenWork3D : IDisposable
{
    private const int RayBytes = 32;

    private readonly Device _device;
    private readonly WorkTextures _textures;
    private BufferInMaking? _raysMaking;
    private int _raysHeld, _raysComing;

    public ScreenWork3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        _device = device;
        _textures = new WorkTextures(device, Shapes);
        using var halfMade = new HalfMade(this);
        Depth = shaders.CreateCompute("gi-screen-depth");
        Reduce = shaders.CreateCompute("gi-screen-reduce");
        Light = shaders.CreateCompute("gi-screen-light");
        Reflect = shaders.CreateCompute("gi-screen-reflect");
        Trace = shaders.CreateCompute("gi-reflect-trace");
        Shade = shaders.CreateCompute(bindless ? "gi-reflect-shade" : "gi-reflect-shade-array");
        Glow = shaders.CreateCompute("gi-reflect-glow");
        Resolve = shaders.CreateCompute("gi-screen-resolve");
        Point = device.CreateSampler(Samplers3D.Nearest);
        Linear = device.CreateSampler(Samplers3D.Trilinear);
        Repeat = device.CreateSampler(Samplers3D.Repeated);
        halfMade.IsWhole();
    }

    public Pipeline Depth { get; }
    public Pipeline Reduce { get; }
    public Pipeline Light { get; }
    public Pipeline Reflect { get; }
    public Pipeline Trace { get; }
    public Pipeline Shade { get; }
    public Pipeline Glow { get; }
    public Pipeline Resolve { get; }
    public Sampler Point { get; }
    public Sampler Linear { get; }
    public Sampler Repeat { get; }

    /// <summary>The nearest depths and their pyramid; what moved of itself; and the light from nearby and the reflections as found,
    /// unfiltered.</summary>
    public Texture Nearest => _textures[0];
    public Texture Moved => _textures[1];
    public Texture RawLight => _textures[2];
    public Texture RawReflections => _textures[3];
    public GpuBuffer Rays { get; private set; }

    /// <summary>The size the textures are made at, and the pyramid's levels.</summary>
    public int Width { get; private set; } = 1;
    public int Height { get; private set; } = 1;
    public uint Levels => (uint)BitOperations.Log2((uint)Math.Max(Width, Height)) + 1;

    public bool AreMade => _textures.AreMade && _raysHeld >= Width * Height;

    /// <summary>Has room for half-sized pictures <paramref name="width"/> by <paramref name="height"/>; what is there is made again at
    /// once where it is of another size. True where it was.</summary>
    public bool Fit(int width, int height)
    {
        if ((width, height) == (Width, Height)) return false;
        (Width, Height) = (width, height);
        var were = _textures.AreMade;
        _textures.Reshape();
        if (_raysHeld > 0) HoldRays(wanted: true, now: true);
        return were;
    }

    /// <summary>Has them there or on their way while <paramref name="wanted"/>, waited for if <paramref name="now"/>, and let go of when
    /// not. True where they came or went.</summary>
    public bool Hold(bool wanted, bool now) => _textures.Hold(wanted, now) | HoldRays(wanted, now);

    private bool HoldRays(bool wanted, bool now)
    {
        var asked = wanted ? Width * Height : 0;
        if (_raysMaking is { } making && (making.IsReady || now))
        {
            _raysMaking = null;
            var made = making.Finish();
            if (_raysComing == asked)
            {
                ReleaseRays();
                (Rays, _raysHeld) = (made, _raysComing);
                return true;
            }
            _device.Destroy(made);
        }
        if (asked == _raysHeld) return false;
        if (asked == 0)
        {
            ReleaseRays();
            return true;
        }
        if (_raysMaking is not null) return false;
        // Nothing to begin with: each frame writes a ray before it reads it.
        _raysMaking = _device.BeginBuffer(BufferKind.Storage, (nuint)asked * RayBytes, label: "3D GI reflection rays", scheduler: GrowingStore.Maker);
        _raysComing = asked;
        return now && HoldRays(wanted, now);
    }

    private void ReleaseRays()
    {
        if (_raysHeld > 0) _device.Destroy(Rays);
        (Rays, _raysHeld) = (default, 0);
    }

    private (TextureDesc, string)[] Shapes()
    {
        var half = new TextureDesc { Width = (uint)Width, Height = (uint)Height, MipLevels = 1, Usage = Usage.Storage | Usage.Sampled };
        return
        [
            (half with { MipLevels = Levels, Format = Format.R32Float }, "3D GI nearest depths"),
            (half with { Format = Format.Rg16Float }, "3D GI what moved of itself"),
            (half with { Format = Format.Rgba16Float }, "3D GI light from nearby, unfiltered"),
            (half with { Format = Format.Rgba16Float }, "3D GI reflections, unfiltered"),
        ];
    }

    public void Dispose()
    {
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[Depth, Reduce, Light, Reflect, Trace, Shade, Glow, Resolve]) _device.Destroy(pipeline);
        foreach (var sampler in (ReadOnlySpan<Sampler>)[Point, Linear, Repeat]) _device.Destroy(sampler);
        _textures.LetGo();
        if (_raysMaking is not null) _device.Destroy(_raysMaking.FinishOrNone());
        ReleaseRays();
    }
}
