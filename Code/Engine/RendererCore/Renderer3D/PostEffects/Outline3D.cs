// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Draws an edge round chosen meshes over a finished picture of their world, for a tool to show what is picked. The
/// edge goes round all of what is chosen as one, and shows through whatever stands before it. A mesh that bends with a
/// skeleton is outlined as it was made, not as it is posed.</summary>
public sealed class Outline3D : IDisposable
{
    private const string Label = "outline", EdgeShader = "Fluxion.Renderer3D.outline-edge.fxs";

    /// <summary>The widest edge: how far outline-edge.fxs looks.</summary>
    public const float MostWidth = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct EdgeBlock
    {
        public Vector4 Color;
        public float Width;
        private readonly Vector3 _unused;
    }

    private readonly Device _device;
    private readonly ChosenMask3D _mask;
    private readonly Pipeline _edge;
    private readonly GpuBuffer _edgeBlock;
    private readonly CommandList _commands = new();

    public Outline3D(GraphicsDevice graphics, ResourceManager resources)
    {
        _mask = new(graphics, resources, isHidden: false, Label);
        _device = graphics.Device;
        _edge = graphics.CreatePicturePipeline(typeof(Outline3D).Assembly, EdgeShader, GraphicsDevice.ColorFormat, BlendState.Alpha);
        _edgeBlock = _device.CreateBuffer(BufferKind.Uniform, (nuint)Marshal.SizeOf<EdgeBlock>(), true, Label);
    }

    /// <summary>The edge's colour, as the screen shows it.</summary>
    public Vector4 Color { get; set; } = Vector4.One;

    /// <summary>In pixels, up to <see cref="MostWidth"/>.</summary>
    public float Width { get; set; } = 2;

    /// <summary>Draws the edge round the meshes of <paramref name="chosen"/> and of all that hangs from them, as
    /// <paramref name="camera"/> sees them, over <paramref name="target"/>. Hidden ones have none.</summary>
    /// <param name="changes">Another number each time something in the world changed. With the number and the list of the last time only the
    /// camera is another, and thousands of things are not looked at again; null where nobody counts.</param>
    public void Draw(IReadOnlyList<Entity> chosen, ViewCamera3D camera, in RenderTarget target, int? changes = null)
    {
        _commands.Clear();
        if (!_mask.Draw(_commands, chosen, camera, target.Width, target.Height, changes)) return;
        var block = new EdgeBlock { Color = Color, Width = Math.Clamp(Width, 0, MostWidth) };
        _device.UpdateBuffer<EdgeBlock>(_edgeBlock, 0, new ReadOnlySpan<EdgeBlock>(in block));
        _commands.BeginPass((target with { Clear = null }).Pass());
        _commands.SetViewport(new Viewport(0, 0, target.Width, target.Height));
        _commands.SetPipeline(_edge);
        _commands.SetUniformBuffer(0, _edgeBlock);
        _commands.SetTexture(0, _mask.Picture, _mask.Sampler);
        _commands.Draw(3);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    public void Dispose()
    {
        _mask.Dispose();
        _device.Destroy(_edgeBlock);
        _device.Destroy(_edge);
    }
}
