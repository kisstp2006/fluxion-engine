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

    private const string Source = """
        attribute vec2 a_corner : 0;
        attribute vec4 a_rect : 1;
        attribute vec4 a_color : 2;
        attribute vec4 a_radii : 3;
        attribute vec4 a_uv : 4;
        attribute vec4 a_params : 5;
        attribute vec4 a_motion : 6;
        attribute vec4 a_fade : 7;
        varying vec2 v_local;
        varying vec2 v_half;
        varying vec4 v_color;
        varying vec4 v_radii;
        varying vec2 v_uv;
        varying float v_border;
        varying float v_textured;
        varying vec4 v_sides;
        varying vec4 v_caster;
        uniform Frame : 0 { vec4 u_viewport; }
        texture2d u_atlas : 0;
        float roundedBox(vec2 p, vec2 b, vec4 r) {
            float radius = (p.x > 0.0) ? ((p.y < 0.0) ? r.y : r.z) : ((p.y < 0.0) ? r.x : r.w);
            vec2 q = abs(p) - b + radius;
            return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
        }
        vertex {
            vec2 pixel = a_rect.xy + a_corner * a_rect.zw;
            pixel = vec2(a_motion.x * pixel.x + a_motion.z * pixel.y, a_motion.y * pixel.x + a_motion.w * pixel.y) + a_params.zw;
            v_local = (a_corner - 0.5) * a_rect.zw;
            v_half = a_rect.zw * 0.5;
            float t = (a_params.y < 0.5) ? dot(a_corner, a_uv.xy) : 0.0;
            v_color = mix(a_color, a_fade, t);
            v_radii = a_radii;
            v_uv = mix(a_uv.xy, a_uv.zw, a_corner);
            v_border = a_params.x;
            v_textured = a_params.y;
            v_sides = a_fade;
            v_caster = a_uv;
            position = vec4(pixel.x / u_viewport.x * 2.0 - 1.0, 1.0 - pixel.y / u_viewport.y * 2.0, 0.0, 1.0);
        }
        fragment {
            if (v_textured > 3.5) {
                float sigma = max(v_border, 0.01);
                vec2 core = max(v_half - vec2(3.0 * sigma), vec2(0.0));
                float d = roundedBox(v_local, core, v_radii);
                float soft = 1.0 / (1.0 + exp(min(1.702 * d / sigma, 60.0)));
                if (v_caster.z > 0.0) {
                    float caster = roundedBox(v_local - v_caster.xy, v_caster.zw, v_sides);
                    soft = soft * (1.0 - clamp(0.5 - caster, 0.0, 1.0));
                }
                target = vec4(v_color.rgb, v_color.a * soft);
            } else if (v_textured > 2.5) {
                vec4 texel = sample(u_atlas, v_uv);
                target = vec4(texel.rgb / max(texel.a, 0.0001), texel.a * v_color.a);
            } else if (v_textured > 0.5 && v_textured < 1.5) {
                target = vec4(v_color.rgb, v_color.a * sample(u_atlas, v_uv).a);
            } else {
                float outer = roundedBox(v_local, v_half, v_radii);
                float alpha = clamp(0.5 - outer, 0.0, 1.0);
                if (v_textured > 1.5) {
                    vec4 texel = sample(u_atlas, v_uv);
                    target = vec4(texel.rgb * v_color.rgb, texel.a * v_color.a * alpha);
                } else {
                    if (v_border > 0.0) {
                        vec4 s = v_sides;
                        vec2 inner_half = max(v_half - vec2(s.x + s.z, s.y + s.w) * 0.5, vec2(0.0));
                        vec2 inner_centre = vec2(s.x - s.z, s.y - s.w) * 0.5;
                        vec4 inner_radii = max(v_radii - vec4(max(s.x, s.y), max(s.z, s.y), max(s.z, s.w), max(s.x, s.w)), vec4(0.0));
                        float inner = roundedBox(v_local - inner_centre, inner_half, inner_radii);
                        alpha *= clamp(0.5 + inner, 0.0, 1.0);
                    }
                    target = vec4(v_color.rgb, v_color.a * alpha);
                }
            }
        }
        """;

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
        var (shader, module) = graphics.CreateShader(Source, Label);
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
