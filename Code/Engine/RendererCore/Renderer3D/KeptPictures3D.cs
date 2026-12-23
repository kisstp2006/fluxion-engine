// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Lays the last picture of a camera over its new one, at the share of it that stays: what moves smears.</summary>
internal sealed class KeptPictures3D(GraphicsDevice graphics) : IDisposable
{
    private const string ShaderResource = "Fluxion.Renderer3D.keep-picture.fxs";
    private const uint CoveringVertices = 3;
    private static readonly uint BlockBytes = (uint)Unsafe.SizeOf<Vector4>();

    private readonly CommandList _commands = new();
    private readonly Pipeline _pipeline = graphics.CreatePicturePipeline(typeof(KeptPictures3D).Assembly, ShaderResource, GraphicsDevice.ColorFormat, BlendState.Alpha);
    private readonly Sampler _point = graphics.Device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest });

    /// <summary>The share of a view's last picture that stays, kept apart for each view: several are drawn a frame.</summary>
    public GpuBuffer MakeShare() => graphics.Device.CreateBuffer(BufferKind.Uniform, BlockBytes, true, "kept picture");

    /// <summary>Draws <paramref name="last"/> over <paramref name="picture"/>, both of one size, leaving <paramref name="stays"/>
    /// of it, by <paramref name="share"/>.</summary>
    public void Keep(Texture last, Texture picture, uint width, uint height, float stays, GpuBuffer share)
    {
        var block = new Vector4(stays, 0, 0, 0);
        graphics.Device.UpdateBuffer(share, 0, new ReadOnlySpan<Vector4>(in block));
        _commands.Clear();
        _commands.BeginPass(new RenderTarget(default, picture, width, height, null).Pass());
        _commands.SetViewport(new Viewport(0, 0, width, height));
        _commands.SetPipeline(_pipeline);
        _commands.SetUniformBuffer(0, share, 0, BlockBytes);
        _commands.SetTexture(0, last, _point);
        _commands.Draw(CoveringVertices);
        _commands.EndPass();
        graphics.Device.Submit(_commands);
    }

    public void Dispose()
    {
        graphics.Device.Destroy(_pipeline);
        graphics.Device.Destroy(_point);
    }
}
