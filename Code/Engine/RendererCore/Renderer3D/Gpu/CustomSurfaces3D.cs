// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// What runs the custom surface shaders of the solid surfaces, drawn between the prepass and the shading, which reads what the shaders left from three
/// layers of the picture's size.
/// </summary>
/// <param name="setup">The pipeline of the shaders told as custom-surfaces.fxs says them (<see cref="ShaderLibrary3D.Surfaces"/>).</param>
internal sealed class CustomSurfaces3D(Device device, ShaderLibrary3D shaders, string name, Func<string, HlslOptimization, PipelineSetup> setup)
    : ShaderRunners3D(device, shaders, name, shader => ShaderLibrary3D.Surfaces([shader]), (surfaces, optimization) =>
    {
        var made = setup(surfaces, optimization);
        return new BegunPipeline(made.Shader, device.BeginPipeline(made, BackgroundWork.Awaited));
    })
{
    /// <summary>The surface's colour, the light it gives off, and its shape and material (custom-surface-pixel.fxs).</summary>
    public const int Layers = 3;
    public const Format LayerFormat = Format.Rgba16Float;
    private const int LayerTexelBytes = 8;

    private readonly Device _device = device;

    /// <summary>Layers a texel across in which no shader ran: what the shading reads where there is nothing to run.</summary>
    public Texture Untouched1x1 { get; } = device.CreateTexture(LayersDesc(1, 1), new byte[Layers * LayerTexelBytes], "3D no custom surfaces");

    public static TextureDesc LayersDesc(uint width, uint height) => new()
    {
        Dimension = Dimension.D2Array, Width = width, Height = height, DepthOrLayers = Layers, Format = LayerFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    };

    public override void Dispose()
    {
        base.Dispose();
        _device.Destroy(Untouched1x1);
    }
}
