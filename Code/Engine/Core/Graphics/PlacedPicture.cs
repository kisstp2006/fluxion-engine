// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>Shows a picture in a part of a target, larger or smaller than it is, with its pixels kept square and sharp:
/// the game's picture in its window (<see cref="GraphicsDevice.Stretch"/>), and what a window opens with.</summary>
internal sealed class PlacedPicture : IDisposable
{
    private const string ShaderResource = "Fluxion.Core.stretch-picture.fxs";
    /// <summary>One triangle that covers the whole place.</summary>
    private const uint CoveringVertices = 3;

    private readonly Device _device;
    private readonly CommandList _commands = new(capacity: 8);
    private readonly Pipeline _pipeline;
    private readonly Sampler _smooth;
    private readonly GpuBuffer _placing;

    /// <summary>With <paramref name="blend"/> the picture lies over the background; without, it takes its place.</summary>
    public PlacedPicture(GraphicsDevice graphics, BlendState blend = default)
    {
        _device = graphics.Device;
        _pipeline = graphics.CreatePicturePipeline(typeof(PlacedPicture).Assembly, ShaderResource, GraphicsDevice.ColorFormat, blend);
        _smooth = _device.CreateSampler(new SamplerDesc { WrapU = Wrap.Clamp, WrapV = Wrap.Clamp });
        _placing = _device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<Vector4>(), true, "picture's place");
    }

    /// <summary>The picture, <paramref name="width"/> by <paramref name="height"/>, at <paramref name="place"/> in a target
    /// that is <paramref name="background"/> all round it.</summary>
    public void Draw(Texture picture, uint width, uint height, in RenderTarget into, Viewport place, Color4 background)
    {
        var scale = new Vector4(place.Width / width, place.Height / height, 0, 0);
        _device.UpdateBuffer(_placing, 0, new ReadOnlySpan<Vector4>(in scale));
        _commands.Clear();
        _commands.BeginPass((into with { Clear = background }).Pass());
        _commands.SetViewport(place);
        _commands.SetPipeline(_pipeline);
        _commands.SetUniformBuffer(0, _placing);
        _commands.SetTexture(0, picture, _smooth);
        _commands.Draw(CoveringVertices);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(_smooth);
        _device.Destroy(_placing);
    }
}
