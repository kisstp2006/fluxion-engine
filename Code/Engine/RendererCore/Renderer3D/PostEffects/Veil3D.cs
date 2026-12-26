// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Lays a veil over all of a finished picture but the chosen meshes, for a tool to show what is worked at among all the rest. What stands before
/// a chosen one is veiled too.</summary>
public sealed class Veil3D : IDisposable
{
    private const string Label = "veil", VeilShader = "Fluxion.Renderer3D.veil.fxs";

    private readonly Device _device;
    private readonly ChosenMask3D _mask;
    private readonly Pipeline _veil;
    private readonly GpuBuffer _colour;
    private readonly CommandList _commands = new();

    public Veil3D(GraphicsDevice graphics, ResourceManager resources)
    {
        _mask = new(graphics, resources, isHidden: true, Label);
        _device = graphics.Device;
        _veil = graphics.CreatePicturePipeline(typeof(Veil3D).Assembly, VeilShader, GraphicsDevice.ColorFormat, BlendState.Alpha);
        _colour = _device.CreateBuffer(BufferKind.Uniform, (nuint)(4 * sizeof(float)), true, Label);
    }

    /// <summary>The veil's colour as the screen shows it, and in its alpha how much it hides.</summary>
    public Vector4 Color { get; set; } = new(0.5f, 0.5f, 0.5f, 0.5f);

    /// <summary>Lays the veil over <paramref name="target"/>. With no mesh among <paramref name="chosen"/> there is none.</summary>
    /// <param name="depth">What <see cref="SceneRenderer3D.DepthInto"/> was given when the picture was drawn.</param>
    /// <param name="changes">As <see cref="Outline3D.Draw"/> takes it.</param>
    public void Draw(IReadOnlyList<Entity> chosen, ViewCamera3D camera, in RenderTarget target, Texture depth, int? changes = null)
    {
        _commands.Clear();
        if (!_mask.Draw(_commands, chosen, camera, target.Width, target.Height, changes, depth)) return;
        var colour = Color;
        _device.UpdateBuffer<Vector4>(_colour, 0, new ReadOnlySpan<Vector4>(in colour));
        _commands.BeginPass((target with { Clear = null }).Pass());
        _commands.SetViewport(new Viewport(0, 0, target.Width, target.Height));
        _commands.SetPipeline(_veil);
        _commands.SetUniformBuffer(0, _colour);
        _commands.SetTexture(0, _mask.Picture, _mask.Sampler);
        _commands.Draw(3);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    public void Dispose()
    {
        _mask.Dispose();
        _device.Destroy(_colour);
        _device.Destroy(_veil);
    }
}
