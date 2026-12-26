// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.RendererCore.UI;
using Fluxion.Rhi;
using Command = Fluxion.RendererCore.UI.Command;

namespace Fluxion.Plugins.UI;

/// <summary>A control its shader draws this frame: the shader, the control's values, its picture (none for a white one),
/// the part of it shown, and its colour. A custom command of the interface names its place in the frame's list.</summary>
internal readonly record struct ShadedControl(CanvasShader Shader, ControlShaderValues.Entry? Values, Texture Picture, Vector4 Region, Vector4 Color)
{
    /// <summary>The bit of a custom command's number that says it is the engine's, a place in the list.</summary>
    private const uint Mark = 1u << 31;

    public static uint CommandOf(int index) => Mark | (uint)index;

    /// <summary>The place in the list a custom command names; -1 for one of the game's.</summary>
    public static int IndexOf(uint custom) => (custom & Mark) != 0 ? (int)(custom & ~Mark) : -1;
}

/// <summary>What the interface draws controls with their own shaders by. Every such control's blocks are uploaded together
/// before the pass, and the control is then a draw within it. Only for one that reads the screen is the pass broken off,
/// for what is drawn so far to be copied into a texture of the same size, and not again until more has been drawn.</summary>
internal sealed class ControlShaderRenderer(GraphicsDevice graphics) : IDisposable
{
    private const uint Corners = 4;

    /// <summary>ControlFrame of control.fxs.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameBlock
    {
        public Vector4 Place, Down, Region, Color, Fade;
        public Vector2 PixelSize;
        public float Time, Flip;
    }

    /// <summary>One draw of this frame: what draws it, and where its two blocks are in the buffer.</summary>
    private readonly record struct Prepared(FlatShaderPipelines.Made Made, uint FrameAt, uint ValuesAt);

    private readonly float _flip = (graphics.Device.Caps.Features & Features.RenderTargetOriginBottomLeft) != 0 ? 1 : -1;
    private readonly FlatShaderPipelines _pipelines = new(graphics, static (stages, _) => new PipelineSetup
    {
        Shader = stages.Shader, UniformBlocks = stages.Blocks, Textures = stages.Textures, Topology = Topology.TriangleStrip, Blend = BlendState.Alpha,
        ColorFormats = [GraphicsDevice.ColorFormat], Label = stages.Label,
    });
    private readonly ScreenCopies _copies = new(graphics, "interface screen copy");
    private readonly BlocksOfADrawing _blocks = new(graphics.Device, "interface control shaders");
    /// <summary>What shaders' own pictures are read with: those are patterns more often than not, so they go on past their edges.</summary>
    private readonly Sampler _repeating = graphics.Device.CreateSampler(new SamplerDesc { WrapU = Wrap.Repeat, WrapV = Wrap.Repeat });
    private Prepared[] _prepared = [];
    private Texture _screen;

    /// <summary>Makes ready what <paramref name="commands"/> draw of <paramref name="controls"/>: their pipelines, and
    /// their blocks in the buffer. Outside a pass.</summary>
    public void Prepare(ReadOnlySpan<Command> commands, ReadOnlySpan<ShadedControl> controls, uint width, uint height, double time)
    {
        _copies.Begin();
        _pipelines.LetGo();
        _blocks.Begin();
        Drew();
        if (controls.IsEmpty) return;
        if (_prepared.Length < controls.Length) _prepared = new Prepared[Math.Max(controls.Length, _prepared.Length * 2)];
        Array.Clear(_prepared);
        var size = new Vector2(width, height);
        foreach (ref readonly var command in commands)
        {
            if (command.Kind != RendererCore.UI.CommandKind.Custom || ShadedControl.IndexOf(command.As.Custom.Data) is not (var index and >= 0) || index >= controls.Length) continue;
            ref readonly var control = ref controls[index];
            var made = _pipelines.Of(control.Shader, SpriteBlend.Alpha);
            if (made.Pipeline.IsNone) continue;
            var (box, transform, tint) = (command.Box, command.Transform, command.As.Custom.Tint);
            var fade = new Vector4(tint.R, tint.G, tint.B, tint.A);
            var corner = transform.XAxis * box.X + transform.YAxis * box.Y + transform.Origin;
            var (across, down) = (transform.XAxis * box.Width, transform.YAxis * box.Height);
            var frame = new FrameBlock
            {
                Place = new(corner, across.X, across.Y), Down = new(down, width, height), Region = control.Region, Color = control.Color * fade,
                Fade = control.Shader.ReadsColor ? Vector4.One : fade, PixelSize = Vector2.One / size, Time = (float)time, Flip = _flip,
            };
            var frameAt = _blocks.Reserve(Marshal.SizeOf<FrameBlock>());
            MemoryMarshal.Write(_blocks.At(frameAt, Marshal.SizeOf<FrameBlock>()), frame);
            var defaults = control.Shader.Defaults;
            var valuesAt = _blocks.Reserve(defaults.Length);
            var block = _blocks.At(valuesAt, defaults.Length);
            defaults.CopyTo(block);
            control.Values?.Put(control.Shader, block);
            _prepared[index] = new Prepared(made, (uint)frameAt, (uint)valuesAt);
        }
        _blocks.Send();
    }

    /// <summary>Whether what is drawn so far has to be copied, outside a pass, before the control at
    /// <paramref name="index"/> is drawn into <paramref name="target"/>.</summary>
    public bool WantsCopy(int index, ReadOnlySpan<ShadedControl> controls, in RenderTarget target) =>
        _screen.IsNone && !_prepared[index].Made.Pipeline.IsNone && controls[index].Shader.ReadsScreen && !target.Texture.IsNone;

    public void Copy(in RenderTarget target) => _screen = _copies.Of(target);

    /// <summary>Something was drawn since the last copy.</summary>
    public void Drew() => _screen = default;

    /// <summary>Draws the control at <paramref name="index"/> within the pass <paramref name="list"/> has begun; false for
    /// one there is nothing to draw with.</summary>
    public bool Draw(CommandList list, int index, ReadOnlySpan<ShadedControl> controls, Sampler sampler)
    {
        var (made, frameAt, valuesAt) = _prepared[index];
        if (made.Pipeline.IsNone) return false;
        ref readonly var control = ref controls[index];
        var shader = control.Shader;
        Texture Given(Texture texture, ShaderPictureStandIn otherwise) => texture.IsNone ? _pipelines.StandIn(otherwise) : texture;
        list.SetPipeline(made.Pipeline);
        list.SetUniformBuffer(made.Engine, _blocks.Buffer, frameAt, (uint)Marshal.SizeOf<FrameBlock>());
        if (FlatShaderPipelines.IsRead(made.Values)) list.SetUniformBuffer(made.Values, _blocks.Buffer, valuesAt, (uint)shader.Defaults.Length);
        if (FlatShaderPipelines.IsRead(made.Picture)) list.SetTexture(made.Picture, Given(control.Picture, ShaderPictureStandIn.White), sampler);
        if (FlatShaderPipelines.IsRead(made.Screen)) list.SetTexture(made.Screen, Given(_screen, ShaderPictureStandIn.White), sampler);
        for (var own = 0; own < made.Own.Length; own++)
            if (FlatShaderPipelines.IsRead(made.Own[own])) list.SetTexture(made.Own[own], Given(control.Values?.PictureAt(own) ?? default, shader.Pictures[own].StandIn), _repeating);
        list.Draw(Corners);
        Drew();
        return true;
    }

    /// <summary>Whether <paramref name="shader"/> can be drawn: made for this device the first time it is asked for, and
    /// said in the log once where it cannot.</summary>
    public bool CanDraw(CanvasShader shader) => !_pipelines.Of(shader, SpriteBlend.Alpha).Pipeline.IsNone;

    public void Dispose()
    {
        _pipelines.Dispose();
        _copies.Dispose();
        _blocks.Dispose();
        graphics.Device.Destroy(_repeating);
    }
}
