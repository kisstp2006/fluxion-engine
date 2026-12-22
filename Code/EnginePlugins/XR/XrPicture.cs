// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Plugins.XR;

/// <summary>A shader that fills an image of the headset, or is laid <paramref name="over"/> what is in it, with the block of
/// values it reads: made the first time it draws.</summary>
internal sealed class XrPicture<TBlock>(string shader, bool over = false) : IDisposable where TBlock : unmanaged
{
    /// <summary>One triangle that covers the whole image.</summary>
    private const uint CoveringVertices = 3;

    private Device? _device;
    private Pipeline _pipeline;
    private GpuBuffer _block;
    private Sampler _smooth;
    private Format _format;

    /// <summary>Records the drawing of <paramref name="image"/>, of <paramref name="format"/>, from
    /// <paramref name="values"/> and, where given, <paramref name="picture"/>.</summary>
    public void Draw(GraphicsDevice graphics, CommandList list, Texture image, Format format, in TBlock values, Texture picture = default)
    {
        Make(graphics, format);
        graphics.Device.UpdateBuffer(_block, 0, new ReadOnlySpan<TBlock>(in values));
        var pass = PassDesc.To(image);
        if (over) pass.Colors[0].Load = LoadOp.Keep;
        list.BeginPass(pass);
        list.SetPipeline(_pipeline);
        list.SetUniformBuffer(0, _block);
        if (!picture.IsNone) list.SetTexture(0, picture, _smooth);
        list.Draw(CoveringVertices);
        list.EndPass();
    }

    private void Make(GraphicsDevice graphics, Format format)
    {
        if (_device is not null && format == _format) return;
        Dispose();
        (_device, _format) = (graphics.Device, format);
        _pipeline = graphics.CreatePicturePipeline(typeof(XRPlugin).Assembly, $"Fluxion.XR.{shader}.fxs", format, over ? BlendState.Alpha : default);
        _block = _device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<TBlock>(), true, shader);
        _smooth = _device.CreateSampler(new SamplerDesc());
    }

    public void Dispose()
    {
        if (_device is null) return;
        _device.Destroy(_pipeline);
        _device.Destroy(_block);
        _device.Destroy(_smooth);
        _device = null;
    }
}
