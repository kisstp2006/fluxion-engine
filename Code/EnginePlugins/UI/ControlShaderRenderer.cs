// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.RendererCore.UI;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;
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
/// for what is drawn so far to be copied into a texture of the same size, and not again until more has been drawn. The
/// copies of a size nothing asked for lately are let go.</summary>
internal sealed class ControlShaderRenderer(GraphicsDevice graphics) : IDisposable
{
    /// <summary>What a block's place in a uniform buffer is a multiple of, on every API.</summary>
    private const int BlockAlignment = 256;
    private const int FirstRoom = 8 * BlockAlignment;
    /// <summary>How many draws of an interface a copy of the screen is kept through unused.</summary>
    private const int CopyKeptFor = 240;
    private const uint Corners = 4, FrameSlot = 0;

    /// <summary>ControlFrame of control.fxs.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameBlock
    {
        public Vector4 Place, Down, Region, Color, Fade;
        public Vector2 PixelSize;
        public float Time, Flip;
    }

    /// <summary>A shader made for this device; none where the driver refused it.</summary>
    private readonly record struct Made(Fluxion.Rhi.Shader Shader, Pipeline Pipeline);

    /// <summary>One draw of this frame, and where its two blocks are in the buffer.</summary>
    private readonly record struct Prepared(Pipeline Pipeline, uint FrameAt, uint ValuesAt);

    private sealed class ScreenCopy
    {
        public Texture Texture;
        public long Used;
    }

    private readonly Device _device = graphics.Device;
    private readonly float _flip = (graphics.Device.Caps.Features & Features.RenderTargetOriginBottomLeft) != 0 ? 1 : -1;
    private readonly Dictionary<CanvasShader, Made> _made = [];
    private readonly List<CanvasShader> _gone = [];
    private readonly Dictionary<(uint Width, uint Height), ScreenCopy> _copies = [];
    private readonly List<(uint, uint)> _oldCopies = [];
    private Prepared[] _prepared = [];
    private byte[] _bytes = new byte[FirstRoom];
    private int _used, _room;
    private GpuBuffer _blocks;
    private Texture _white, _screen;
    private bool _copied;
    private long _draws;

    /// <summary>Makes ready what <paramref name="commands"/> draw of <paramref name="controls"/>: their pipelines, and
    /// their blocks in the buffer. Outside a pass.</summary>
    public void Prepare(ReadOnlySpan<Command> commands, ReadOnlySpan<ShadedControl> controls, uint width, uint height, double time)
    {
        _draws++;
        _copied = false;
        LetGo();
        if (controls.IsEmpty) return;
        if (_prepared.Length < controls.Length) _prepared = new Prepared[Math.Max(controls.Length, _prepared.Length * 2)];
        Array.Clear(_prepared);
        _used = 0;
        var size = new Vector2(width, height);
        foreach (ref readonly var command in commands)
        {
            if (command.Kind != RendererCore.UI.CommandKind.Custom || ShadedControl.IndexOf(command.As.Custom.Data) is not (var index and >= 0) || index >= controls.Length) continue;
            ref readonly var control = ref controls[index];
            var made = MadeOf(control.Shader);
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
            var frameAt = Reserve(Marshal.SizeOf<FrameBlock>());
            MemoryMarshal.Write(_bytes.AsSpan(frameAt), frame);
            var block = control.Shader.Block;
            var valuesAt = Reserve(block.Length);
            block.CopyTo(_bytes, valuesAt);
            control.Values?.Put(control.Shader, _bytes.AsSpan(valuesAt, block.Length));
            _prepared[index] = new Prepared(made.Pipeline, (uint)frameAt, (uint)valuesAt);
        }
        if (_used == 0) return;
        if (_room < _bytes.Length)
        {
            if (!_blocks.IsNone) _device.Destroy(_blocks);
            _room = _bytes.Length;
            _blocks = _device.CreateBuffer(BufferKind.Uniform, (nuint)_room, true, "interface control shaders");
        }
        _device.UpdateBuffer<byte>(_blocks, 0, _bytes.AsSpan(0, _used));
    }

    /// <summary>Room for a block in this frame's bytes, at a place it can be bound from.</summary>
    private int Reserve(int size)
    {
        var at = _used;
        _used += (size + BlockAlignment - 1) / BlockAlignment * BlockAlignment;
        if (_used > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_used, _bytes.Length * 2));
        return at;
    }

    /// <summary>Whether what is drawn so far has to be copied, outside a pass, before the control at
    /// <paramref name="index"/> is drawn into <paramref name="target"/>.</summary>
    public bool WantsCopy(int index, ReadOnlySpan<ShadedControl> controls, in RenderTarget target) =>
        !_copied && !_prepared[index].Pipeline.IsNone && controls[index].Shader.ReadsScreen && !target.Texture.IsNone;

    public void Copy(in RenderTarget target)
    {
        ref var copy = ref CollectionsMarshal.GetValueRefOrAddDefault(_copies, (target.Width, target.Height), out _);
        copy ??= new ScreenCopy
        {
            Texture = _device.CreateTexture(new TextureDesc
            {
                Width = target.Width, Height = target.Height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
            }, label: "interface screen copy"),
        };
        copy.Used = _draws;
        _screen = copy.Texture;
        graphics.CopyPicture(target.Texture, new RenderTarget(default, copy.Texture, target.Width, target.Height, null));
        _copied = true;
    }

    /// <summary>Something was drawn since the last copy.</summary>
    public void Drew() => _copied = false;

    /// <summary>Draws the control at <paramref name="index"/> within the pass <paramref name="list"/> has begun; false for
    /// one there is nothing to draw with.</summary>
    public bool Draw(CommandList list, int index, ReadOnlySpan<ShadedControl> controls, Sampler sampler)
    {
        var prepared = _prepared[index];
        if (prepared.Pipeline.IsNone) return false;
        ref readonly var control = ref controls[index];
        var shader = control.Shader;
        list.SetPipeline(prepared.Pipeline);
        list.SetUniformBuffer(FrameSlot, _blocks, prepared.FrameAt, (uint)Marshal.SizeOf<FrameBlock>());
        if (shader.Block.Length > 0) list.SetUniformBuffer(CanvasShader.ValuesSlot, _blocks, prepared.ValuesAt, (uint)shader.Block.Length);
        if (shader.ReadsPicture) list.SetTexture(CanvasShader.PictureSlot, control.Picture.IsNone ? White() : control.Picture, sampler);
        if (shader.ReadsScreen) list.SetTexture(shader.ScreenSlot, _copied ? _screen : White(), sampler);
        list.Draw(Corners);
        Drew();
        return true;
    }

    /// <summary>Whether <paramref name="shader"/> can be drawn: made for this device the first time it is asked for, and
    /// said in the log once where it cannot.</summary>
    public bool CanDraw(CanvasShader shader) => !MadeOf(shader).Pipeline.IsNone;

    private Made MadeOf(CanvasShader shader)
    {
        if (_made.TryGetValue(shader, out var made)) return made;
        if (shader.Problem is { } problem) shader.Say(problem);
        else
            try
            {
                var (compiled, module) = graphics.CreateShader(shader.Source, shader.Name);
                made = new Made(compiled, _device.CreatePipeline(new PipelineSetup
                {
                    Shader = compiled, Topology = Topology.TriangleStrip, Blend = BlendState.Alpha, ColorFormats = [GraphicsDevice.ColorFormat],
                    UniformBlocks = [.. module.Blocks.Select(block => block.Name)], Textures = [.. module.Textures.Select(texture => texture.Name)],
                    Label = shader.Name,
                }));
            }
            catch (Exception refused) when (refused is ShaderException or RhiException)
            {
                shader.Say($" the graphics driver refused it, {refused.Message}");
            }
        return _made[shader] = made;
    }

    private Texture White() => !_white.IsNone ? _white
        : _white = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, [255, 255, 255, 255], "interface white");

    /// <summary>What shaders the resources let go were drawn with, and copies of the screen long unused, given back.</summary>
    private void LetGo()
    {
        _gone.Clear();
        foreach (var shader in _made.Keys)
            if (shader.LetGo) _gone.Add(shader);
        foreach (var shader in _gone)
        {
            Destroy(_made[shader]);
            _made.Remove(shader);
        }
        _oldCopies.Clear();
        foreach (var (size, copy) in _copies)
            if (_draws - copy.Used > CopyKeptFor) _oldCopies.Add(size);
        foreach (var size in _oldCopies)
        {
            _device.Destroy(_copies[size].Texture);
            _copies.Remove(size);
        }
    }

    private void Destroy(Made made)
    {
        if (!made.Pipeline.IsNone) _device.Destroy(made.Pipeline);
        if (!made.Shader.IsNone) _device.Destroy(made.Shader);
    }

    public void Dispose()
    {
        foreach (var made in _made.Values) Destroy(made);
        foreach (var copy in _copies.Values) _device.Destroy(copy.Texture);
        if (!_blocks.IsNone) _device.Destroy(_blocks);
        if (!_white.IsNone) _device.Destroy(_white);
    }
}
