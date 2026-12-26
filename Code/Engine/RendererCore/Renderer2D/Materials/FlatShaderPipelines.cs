// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer2D;

/// <summary>A shader made for a device, with what a pipeline needs to know of it.</summary>
/// <param name="Blocks">The names of its uniform blocks, each at its slot.</param>
/// <param name="Textures">Those of its textures.</param>
internal readonly record struct FlatStages(Fluxion.Rhi.Shader Shader, string[] Blocks, string[] Textures, string Label)
{
    public static FlatStages Of(GraphicsDevice graphics, string source, string label)
    {
        var (shader, module) = graphics.CreateShader(source, label);
        var (blocks, textures) = (new string[module.Blocks.Length], new string[module.Textures.Length]);
        foreach (var block in module.Blocks) blocks[block.Slot] = block.Name;
        foreach (var texture in module.Textures) textures[texture.Slot] = texture.Name;
        return new(shader, blocks, textures, label);
    }
}

/// <summary>What a device draws flat shaders by (<see cref="FlatShader"/>): a pipeline for each shader and each way it is laid over what is there, made
/// the first time it is asked for and let go with its shader.</summary>
/// <param name="setupOf">What the pipelines of whoever draws have in common: their corners, and what they draw into.</param>
/// <param name="sourceOf">Which of its whole shaders each is drawn by, where that is not the one for the way it is laid over what is there.</param>
internal sealed class FlatShaderPipelines(GraphicsDevice graphics, Func<FlatStages, SpriteBlend, PipelineSetup> setupOf, Func<FlatShader, SpriteBlend, string>? sourceOf = null) : IDisposable
{
    private const uint None = uint.MaxValue;

    /// <summary>A shader made for this device, and the slots of what it reads; none of a pipeline where the driver refused it.</summary>
    internal readonly record struct Made(Fluxion.Rhi.Shader Shader, Pipeline Pipeline)
    {
        /// <summary>The slots of the engine's uniform block and its own, and those of what the thing shows and of the screen.</summary>
        public uint Engine { get; init; } = None;
        public uint Values { get; init; } = None;
        public uint Picture { get; init; } = None;
        public uint Screen { get; init; } = None;
        /// <summary>Those of a 3D world's depths, and of its normals and motions, which a pass over its picture reads.</summary>
        public uint Depth { get; init; } = None;
        public uint Surface { get; init; } = None;
        /// <summary>Those of its own pictures, in the order of <see cref="FlatShader.Pictures"/>; none for one that nothing reads.</summary>
        public uint[] Own { get; init; } = [];
    }

    private readonly Device _device = graphics.Device;
    private readonly Dictionary<(FlatShader Shader, SpriteBlend Blend), Made> _made = [];
    private readonly List<(FlatShader, SpriteBlend)> _gone = [];
    private readonly Texture[] _standIns = new Texture[Enum.GetValues<ShaderPictureStandIn>().Length];

    /// <summary>What <paramref name="shader"/> is drawn by; without a pipeline where it cannot be, which the log then has once.</summary>
    public Made Of(FlatShader shader, SpriteBlend blend)
    {
        if (_made.TryGetValue((shader, blend), out var made)) return made;
        if (shader.Problem is not null) shader.Say();
        else
            try
            {
                made = Make(shader, blend);
            }
            catch (Exception refused) when (refused is ShaderException or RhiException)
            {
                shader.Refuse($" {_device.Backend}: {refused.Message}");
            }
        return _made[(shader, blend)] = made;
    }

    private Made Make(FlatShader shader, SpriteBlend blend)
    {
        var stages = FlatStages.Of(graphics, sourceOf?.Invoke(shader, blend) ?? shader.SourceFor(blend), shader.Name);
        static uint SlotOf(string[] names, Predicate<string> isIt) => Array.FindIndex(names, isIt) is >= 0 and var slot ? (uint)slot : None;
        return new Made(stages.Shader, _device.CreatePipeline(setupOf(stages, blend)))
        {
            Engine = SlotOf(stages.Blocks, name => name != shader.File.BlockName), Values = SlotOf(stages.Blocks, name => name == shader.File.BlockName),
            Picture = SlotOf(stages.Textures, FlatShader.IsPicture), Screen = SlotOf(stages.Textures, FlatShader.IsScreen),
            Depth = SlotOf(stages.Textures, static name => name == PassShader.DepthTexture), Surface = SlotOf(stages.Textures, static name => name == PassShader.SurfaceTexture),
            Own = [.. shader.Pictures.Select(picture => SlotOf(stages.Textures, name => name == picture.Name))],
        };
    }

    public static bool IsRead(uint slot) => slot != None;

    /// <summary>What a picture of the shader's own is where nobody gives one.</summary>
    public Texture StandIn(ShaderPictureStandIn standIn)
    {
        ref var texture = ref _standIns[(int)standIn];
        if (!texture.IsNone) return texture;
        ReadOnlySpan<byte> texel = standIn switch
        {
            ShaderPictureStandIn.Black => [0, 0, 0, 0],
            ShaderPictureStandIn.Grey => [128, 128, 128, 255],
            ShaderPictureStandIn.FlatNormal => [128, 128, 255, 255],
            _ => [255, 255, 255, 255],
        };
        return texture = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, texel, $"{standIn} where no picture is");
    }

    /// <summary>Binds what is a shader's own: its values, and its pictures, each as the shader says it stands where none is given.</summary>
    /// <param name="textures">Where the pictures are; none where there are none.</param>
    /// <param name="filter">How they are read between their texels, where that is not as each says itself.</param>
    public void BindOwn(CommandList list, FlatShader shader, in Made made, GpuBuffer blocks, int valuesAt, ReadOnlySpan<TextureId> pictures, Textures2D? textures, Sampler smooth,
                        PictureFilter filter = PictureFilter.Project)
    {
        if (IsRead(made.Values)) list.SetUniformBuffer(made.Values, blocks, (uint)valuesAt, (uint)shader.Defaults.Length);
        for (var index = 0; index < made.Own.Length; index++)
        {
            if (!IsRead(made.Own[index])) continue;
            if (pictures[index].IsNone || textures is null) list.SetTexture(made.Own[index], StandIn(shader.Pictures[index].StandIn), smooth);
            else
            {
                ref readonly var picture = ref textures.EntryOf(pictures[index]);
                list.SetTexture(made.Own[index], picture.Gpu, textures.SamplerOf(picture, filter));
            }
        }
    }

    /// <summary>What shaders the resources let go were drawn with, given back.</summary>
    public void LetGo()
    {
        foreach (var key in _made.Keys)
            if (key.Shader.IsLetGo) _gone.Add(key);
        foreach (var key in _gone)
        {
            Destroy(_made[key]);
            _made.Remove(key);
        }
        _gone.Clear();
    }

    /// <summary>Compiles the shader for the driver on the calling thread, a loading one, and keeps that where the device looks for it: the frame that
    /// draws it first does not wait for a compiler. What is wrong with it is said when it is made.</summary>
    public static void CompileAhead(GraphicsDevice graphics, FlatShader shader)
    {
        if (graphics.Device.Backend is not (Backend.D3D11 or Backend.D3D12)) return;
        foreach (var source in shader.SourcesAhead)
        {
            var compiled = ShaderCompiler.ShaderCompiler.Compile(source, new ShaderOptions { Targets = ShaderTargets.Hlsl50 });
            if (compiled[ShaderTarget.Hlsl50] is not { VertexText: { } vertex, FragmentText: { } fragment }) return;
            graphics.Device.PrecompileHlsl(HlslTarget.Vertex, vertex);
            graphics.Device.PrecompileHlsl(HlslTarget.Fragment, fragment);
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
        foreach (var texture in _standIns)
            if (!texture.IsNone) _device.Destroy(texture);
    }
}

/// <summary>Copies of what is drawn so far, for shaders that read the screen: one for each size it is drawn in, let go once nothing asks for that size
/// any more.</summary>
internal sealed class ScreenCopies(GraphicsDevice graphics, string label) : IDisposable
{
    /// <summary>How many draws a copy is kept through unused.</summary>
    private const int KeptFor = 240;

    private sealed class Copy
    {
        public Texture Texture;
        public long Used;
    }

    private readonly Dictionary<(uint Width, uint Height), Copy> _copies = [];
    private readonly List<(uint, uint)> _old = [];
    private long _draws;

    /// <summary>Another drawing begins.</summary>
    public void Begin()
    {
        _draws++;
        foreach (var (size, copy) in _copies)
            if (_draws - copy.Used > KeptFor) _old.Add(size);
        foreach (var size in _old)
        {
            graphics.Device.Destroy(_copies[size].Texture);
            _copies.Remove(size);
        }
        _old.Clear();
    }

    /// <summary>What <paramref name="target"/> has now, copied outside a pass.</summary>
    public Texture Of(in RenderTarget target)
    {
        var copy = RoomFor(target);
        graphics.CopyPicture(target.Texture, new RenderTarget(default, copy, target.Width, target.Height, null));
        return copy;
    }

    /// <summary>A texture as large as <paramref name="target"/>, with whatever it has.</summary>
    public Texture RoomFor(in RenderTarget target)
    {
        if (!_copies.TryGetValue((target.Width, target.Height), out var copy))
            _copies[(target.Width, target.Height)] = copy = new Copy
            {
                Texture = graphics.Device.CreateTexture(new TextureDesc
                {
                    Width = target.Width, Height = target.Height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
                }, label: label),
            };
        copy.Used = _draws;
        return copy.Texture;
    }

    public void Dispose()
    {
        foreach (var copy in _copies.Values) graphics.Device.Destroy(copy.Texture);
    }
}

/// <summary>The uniform blocks of a drawing, sent to the card in one buffer before its pass.</summary>
internal sealed class BlocksOfADrawing(Device device, string label) : IDisposable
{
    /// <summary>What a block's place in a uniform buffer is a multiple of, on every API.</summary>
    private const int Alignment = 256;
    private const int FirstRoom = 8 * Alignment;

    private byte[] _bytes = new byte[FirstRoom];
    private int _used, _room;

    public GpuBuffer Buffer { get; private set; }

    public void Begin() => _used = 0;

    /// <summary>Room for a block, at a place it can be bound from.</summary>
    public int Reserve(int size)
    {
        var at = _used;
        _used += (size + Alignment - 1) / Alignment * Alignment;
        if (_used > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_used, _bytes.Length * 2));
        return at;
    }

    /// <summary>The bytes of a block, until the next is reserved.</summary>
    public Span<byte> At(int place, int size) => _bytes.AsSpan(place, size);

    public void Send()
    {
        if (_used == 0) return;
        if (_room < _bytes.Length)
        {
            if (!Buffer.IsNone) device.Destroy(Buffer);
            _room = _bytes.Length;
            Buffer = device.CreateBuffer(BufferKind.Uniform, (nuint)_room, true, label);
        }
        device.UpdateBuffer<byte>(Buffer, 0, _bytes.AsSpan(0, _used));
    }

    public void Dispose()
    {
        if (!Buffer.IsNone) device.Destroy(Buffer);
    }
}
