// SPDX-License-Identifier: MIT OR Apache-2.0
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
    /// <summary>A custom command is drawn between the surrounding UI batches. Its number's highest bit is the engine's, for
    /// controls drawn by a <see cref="ControlShader"/>, and such a command is not given to the game.</summary>
    public delegate void CustomDraw(in Command command, Rect? scissor, in RenderTarget target);
    private const string Label = "interface";
    private const int FirstRoom = 1024;
    private const int InitialCommands = 256;
    private const uint QuadCorners = 4;

    private readonly Device _device;
    private readonly CommandList _commands = new(InitialCommands);
    private readonly Batcher _batcher;
    private readonly ControlShaderRenderer _shaders;
    // The batcher's glyph atlas, asked for once: each ask makes a new wrapper.
    private readonly Atlas _glyphs;
    private readonly Fluxion.Rhi.Shader _shader;
    private readonly Pipeline _pipeline;
    private readonly Texture _atlas;
    private readonly Sampler _sampler;
    private readonly GpuBuffer _quad, _frame;
    private GpuBuffer _instances;
    private int _capacity, _uploadedCount;
    private readonly nint _stride = Marshal.SizeOf<Instance>();
    private Instance[] _uploaded = new Instance[FirstRoom];
    private uint _width, _height;

    /// <summary>For each part that a letter can cover of a pixel, as how much it is drawn; null where the two are the same.</summary>
    private byte[]? _weights;
    private byte[] _weighted = [];
    private bool _atlasIsOld;

    /// <summary>How heavy words are drawn, without another width or place. At 1 a letter's edge is as light as the part of the
    /// pixel it covers, and bright words on a dark ground look thinner so than dark ones on a bright ground; more than 1 has the
    /// edges stand out more.</summary>
    public float LetterWeight
    {
        get;
        set
        {
            if (field == value) return;
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            (field, _atlasIsOld) = (value, true);
            _weights = value == 1 ? null : [.. Enumerable.Range(0, byte.MaxValue + 1).Select(covered => (byte)MathF.Round(byte.MaxValue * MathF.Pow(covered / (float)byte.MaxValue, 1 / value)))];
        }
    } = 1;

    public InterfaceRenderer(GraphicsDevice graphics, FontFace face)
    {
        _device = graphics.Device;
        _batcher = new Batcher(face, FirstRoom);
        _shaders = new ControlShaderRenderer(graphics);
        var (shader, module) = graphics.CreateShader(Batcher.Shader, Label);
        _shader = shader;
        _glyphs = _batcher.Atlas;
        _glyphs.Pixels(out var atlasWidth, out var atlasHeight);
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

    /// <summary>The atlas as <see cref="LetterWeight"/> wants it. A letter's pixels are white with the part it covers as alpha, and those
    /// of a coloured glyph have no colour above their alpha, so only the former are changed.</summary>
    private ReadOnlySpan<byte> Weighted(ReadOnlySpan<byte> pixels)
    {
        if (_weights is not { } weights) return pixels;
        if (_weighted.Length < pixels.Length) _weighted = new byte[pixels.Length];
        var weighted = _weighted.AsSpan(0, pixels.Length);
        pixels.CopyTo(weighted);
        const uint White = 0x00FFFFFF;
        const int AlphaAt = 24;
        foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(weighted))
            if ((pixel & White) == White) pixel = White | (uint)weights[pixel >> AlphaAt] << AlphaAt;
        return weighted;
    }

    private static uint Offset(string field) => (uint)Marshal.OffsetOf<Instance>(field);

    /// <summary>The batcher: the faces a run's font index names, the pictures an image command's index names.</summary>
    public Batcher Batcher => _batcher;

    /// <summary>How many draws the last frame took.</summary>
    public int DrawCalls { get; private set; }

    public CustomDraw? DrawCustom { get; set; }

    /// <summary>Draws <paramref name="commands"/> over what <paramref name="target"/> holds, <paramref name="time"/>
    /// seconds in, for the effects that move.</summary>
    public void Draw(ReadOnlySpan<Command> commands, in RenderTarget target, double time) => Draw(commands, target, time, []);

    /// <summary>Whether <paramref name="shader"/> can draw a control on this device.</summary>
    internal bool CanDraw(CanvasShader shader) => _shaders.CanDraw(shader);

    /// <summary>The same, with the controls drawn by their own shaders that the custom commands of
    /// <see cref="ShadedControl.CommandOf"/> name.</summary>
    internal void Draw(ReadOnlySpan<Command> commands, in RenderTarget target, double time, ReadOnlySpan<ShadedControl> shaded)
    {
        DrawCalls = 0;
        float width = target.Width, height = target.Height;
        _batcher.SetTime(time);
        if (_batcher.Build(commands, width, height) != 0) return;
        // Only the rows of the atlas a new glyph went into.
        var atlas = _glyphs;
        if (atlas.DirtyRows(out var first, out var end) || _atlasIsOld)
        {
            var pixels = atlas.Pixels(out var atlasWidth, out var atlasHeight);
            if (_atlasIsOld) (first, end, _atlasIsOld) = (0, atlasHeight, false);
            var rowBytes = (int)atlasWidth * 4;
            _device.WriteTexture(_atlas, Weighted(pixels.Slice((int)first * rowBytes, (int)(end - first) * rowBytes)),
                new TextureRegion(0, 0, first, 0, atlasWidth, end - first, 1), (nuint)rowBytes);
        }
        atlas.MarkClean();
        var instances = _batcher.Instances();
        var batches = _batcher.Batches();
        if (batches.IsEmpty && target.Clear is null) return;
        if (instances.Length > _capacity)
        {
            while (_capacity < instances.Length) _capacity *= 2;
            _device.Destroy(_instances);
            _instances = _device.CreateBuffer(BufferKind.Vertex, (nuint)(_capacity * _stride), true, "interface instances");
            _uploaded = new Instance[_capacity];
            _uploadedCount = 0;
        }
        // A HUD often holds the same quads for many frames. Keep those on the device until something changes.
        if (instances.Length > 0 && (_uploadedCount != instances.Length ||
            !MemoryMarshal.AsBytes(instances).SequenceEqual(MemoryMarshal.AsBytes(_uploaded.AsSpan(0, _uploadedCount)))))
        {
            _device.UpdateBuffer(_instances, 0, instances);
            instances.CopyTo(_uploaded);
            _uploadedCount = instances.Length;
        }
        if (_width != target.Width || _height != target.Height)
        {
            ReadOnlySpan<float> viewport = [width, height, 0, 0];
            _device.UpdateBuffer(_frame, 0, viewport);
            (_width, _height) = (target.Width, target.Height);
        }

        _shaders.Prepare(commands, shaded, target.Width, target.Height, time);
        BeginPass(target);
        var preserved = target with { Clear = null };
        var stride = (uint)_stride;
        foreach (ref readonly var batch in batches)
        {
            if (batch.Custom != uint.MaxValue)
            {
                if (batch.Custom >= commands.Length) continue;
                var custom = commands[(int)batch.Custom];
                if (ShadedControl.IndexOf(custom.As.Custom.Data) is var index and >= 0)
                {
                    if (index >= shaded.Length) continue;
                    if (_shaders.WantsCopy(index, shaded, preserved))
                    {
                        EndPass();
                        _shaders.Copy(preserved);
                        BeginPass(preserved);
                    }
                    Clip(batch);
                    if (_shaders.Draw(_commands, index, shaded, _sampler)) DrawCalls++;
                    Bind();
                    continue;
                }
                if (DrawCustom is null) continue;
                EndPass();
                var scissor = batch.HasScissor ? new Rect(batch.Scissor.X, batch.Scissor.Y, batch.Scissor.Width, batch.Scissor.Height) : (Rect?)null;
                DrawCustom(in custom, scissor, in preserved);
                _shaders.Drew();
                BeginPass(preserved);
                continue;
            }
            if (batch.Count == 0) continue;
            Clip(batch);
            _commands.SetTexture(0, batch.HasTexture ? new Texture(batch.Texture) : _atlas, _sampler);
            _commands.SetVertexBuffer(1, _instances, batch.First * stride);
            _commands.Draw(QuadCorners, batch.Count);
            DrawCalls++;
            _shaders.Drew();
        }
        EndPass();
    }

    private void Clip(in Batch batch)
    {
        if (batch.HasScissor) _commands.SetScissor(new Rect(batch.Scissor.X, batch.Scissor.Y, batch.Scissor.Width, batch.Scissor.Height));
        else _commands.NoScissor();
    }

    private void BeginPass(in RenderTarget target)
    {
        _commands.Clear();
        _commands.BeginPass(target.Pass());
        _commands.SetViewport(new Fluxion.Rhi.Viewport(0, 0, target.Width, target.Height));
        Bind();
    }

    /// <summary>What every batch is drawn with.</summary>
    private void Bind()
    {
        _commands.SetPipeline(_pipeline);
        _commands.SetVertexBuffer(0, _quad);
        _commands.SetUniformBuffer(0, _frame);
    }

    private void EndPass()
    {
        _commands.NoScissor();
        _commands.EndPass();
        _device.Submit(_commands);
    }

    public void Dispose()
    {
        _shaders.Dispose();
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
