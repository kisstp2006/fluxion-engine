// SPDX-License-Identifier: BSD-3-Clause
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Rhi;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using Command = Fluxion.RendererCore.UI.Command;

namespace Fluxion.Plugins.UI;

/// <summary>Fluxion UI's commands drawn through the engine's device: the batcher's instances in one buffer, drawn a
/// batch at a time under one shader that tells a rectangle, a border, a shadow, a glyph, a colour glyph and a picture
/// apart by the instance's kind.</summary>
public sealed class InterfaceRenderer : IDisposable
{
    private const string Label = "interface";
    private const int FirstRoom = 1024;
    private const int InitialCommands = 256;
    private const uint QuadCorners = 4;

    private const string ShaderResource = "Fluxion.Plugins.UI.interface.fxs";

    private readonly Device _device;
    private readonly CommandList _commands = new(InitialCommands);
    private readonly Batcher _batcher;
    private readonly Fluxion.Rhi.Shader _shader;
    private readonly Pipeline _pipeline;
    private readonly Texture _atlas;
    private readonly Sampler _sampler;
    private readonly GpuBuffer _quad, _frame;
    private GpuBuffer _instances;
    private int _capacity;

    public InterfaceRenderer(GraphicsDevice graphics, FontFace face)
    {
        _device = graphics.Device;
        _batcher = new Batcher(face, FirstRoom);
        var (shader, module) = graphics.CreateShader(ReadShader(ShaderResource), Label);
        _shader = shader;
        _batcher.Atlas.Pixels(out var atlasWidth, out var atlasHeight);
        var size = (uint)Marshal.SizeOf<Instance>();
        _pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader,
            Attributes =
            [
                new(0, VertexFormat.Float2, 0, 0),
                new(1, VertexFormat.Float4, Offset(nameof(Instance.Rect)), 1),
                new(2, VertexFormat.Float4, Offset(nameof(Instance.Color)), 1),
                new(3, VertexFormat.Float4, Offset(nameof(Instance.Radii)), 1),
                new(4, VertexFormat.Float4, Offset(nameof(Instance.Uv)), 1),
                new(5, VertexFormat.Float4, Offset(nameof(Instance.Border)), 1),
                new(6, VertexFormat.Float4, Offset(nameof(Instance.Motion)), 1),
                new(7, VertexFormat.Float4, Offset(nameof(Instance.Fade)), 1),
            ],
            Buffers = [new(sizeof(float) * 2), new(size, VertexStep.PerInstance)],
            Topology = Topology.TriangleStrip,
            Blend = BlendState.Alpha,
            UniformBlocks = [.. module.Blocks.Select(block => block.Name)],
            Textures = [.. module.Textures.Select(texture => texture.Name)],
            ColorFormats = [GraphicsDevice.ColorFormat],
            Label = Label,
        });
        _atlas = _device.CreateTexture(new TextureDesc { Width = atlasWidth, Height = atlasHeight, Format = Format.Rgba8Unorm, Usage = Usage.Sampled },
            default, "interface glyphs");
        _sampler = _device.CreateSampler(new SamplerDesc());
        ReadOnlySpan<float> corners = [0, 0, 1, 0, 0, 1, 1, 1];
        _quad = _device.CreateBuffer(BufferKind.Vertex, corners, false, 0, "interface quad");
        _frame = _device.CreateBuffer(BufferKind.Uniform, sizeof(float) * 4, true, "interface frame");
        _capacity = FirstRoom;
        _instances = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_capacity * size), true, "interface instances");
    }

    private static uint Offset(string field) => (uint)Marshal.OffsetOf<Instance>(field);

    /// <summary>The batcher: the faces a run's font index names, the pictures an image command's index names.</summary>
    public Batcher Batcher => _batcher;

    /// <summary>How many draws the last frame took.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>Draws <paramref name="commands"/> over what <paramref name="target"/> holds, <paramref name="time"/>
    /// seconds in, for the effects that move.</summary>
    public void Draw(ReadOnlySpan<Command> commands, in RenderTarget target, double time)
    {
        DrawCalls = 0;
        float width = target.Width, height = target.Height;
        _batcher.SetTime(time);
        if (_batcher.Build(commands, width, height) != 0) return;
        // Only the rows of the atlas a new glyph went into.
        var atlas = _batcher.Atlas;
        if (atlas.DirtyRows(out var first, out var end))
        {
            var pixels = atlas.Pixels(out var atlasWidth, out _);
            var rowBytes = (int)atlasWidth * 4;
            _device.WriteTexture(_atlas, pixels.Slice((int)first * rowBytes, (int)(end - first) * rowBytes),
                new TextureRegion(0, 0, first, 0, atlasWidth, end - first, 1), (nuint)rowBytes);
        }
        atlas.MarkClean();
        var instances = _batcher.Instances();
        var batches = _batcher.Batches();
        if (instances.Length > _capacity)
        {
            while (_capacity < instances.Length) _capacity *= 2;
            _device.Destroy(_instances);
            _instances = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_capacity * Marshal.SizeOf<Instance>()), true, "interface instances");
        }
        if (instances.Length > 0) _device.UpdateBuffer(_instances, 0, instances);
        ReadOnlySpan<float> viewport = [width, height, 0, 0];
        _device.UpdateBuffer(_frame, 0, viewport);

        _commands.Clear();
        _commands.BeginPass(target.Pass());
        _commands.SetViewport(new Viewport(0, 0, width, height));
        _commands.SetPipeline(_pipeline);
        _commands.SetVertexBuffer(0, _quad);
        _commands.SetUniformBuffer(0, _frame);
        var stride = (uint)Marshal.SizeOf<Instance>();
        foreach (ref readonly var batch in batches)
        {
            // A custom command is the game's own drawing, which this renderer has none of.
            if (batch.Custom != uint.MaxValue || batch.Count == 0) continue;
            if (batch.HasScissor) _commands.SetScissor(new Rect(batch.Scissor.X, batch.Scissor.Y, batch.Scissor.Width, batch.Scissor.Height));
            else _commands.NoScissor();
            _commands.SetTexture(0, batch.HasTexture ? new Texture(batch.Texture) : _atlas, _sampler);
            _commands.SetVertexBuffer(1, _instances, batch.First * stride);
            _commands.Draw(QuadCorners, batch.Count);
            DrawCalls++;
        }
        _commands.NoScissor();
        _commands.EndPass();
        _device.Submit(_commands);
    }

    private static string ReadShader(string resource)
    {
        using var stream = typeof(InterfaceRenderer).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"no {resource} in the assembly");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public void Dispose()
    {
        _device.Destroy(_instances);
        _device.Destroy(_frame);
        _device.Destroy(_quad);
        _device.Destroy(_pipeline);
        _device.Destroy(_shader);
        _device.Destroy(_sampler);
        _device.Destroy(_atlas);
        _batcher.Dispose();
    }
}
