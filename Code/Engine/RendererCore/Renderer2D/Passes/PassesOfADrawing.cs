// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>What the engine gives a pass's shader: PassFrame of pass.fxs.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PassFrame
{
    /// <summary>From the picture back into the world, and from there to where it was on the picture a frame ago; nothing over a 2D world.</summary>
    public Matrix4x4 Unseen, Before;
    public Vector4 Eye;
    public Vector2 ScreenPixelSize;
    public float Time;
    /// <summary>Which way SCREEN_UV counts down.</summary>
    public float ScreenFlip;
    public float Strength;
    /// <summary>The most a colour is: what the picture can hold.</summary>
    public float Brightest;
    /// <summary>One where the picture's alpha is how much of a pixel is covered, and what the pass draws covers it too.</summary>
    public float Covers;
    private float _unused;
}

/// <summary>The pipelines passes are drawn by, for each format of a picture: shared by all that draw into such ones.</summary>
internal sealed class PassPipelines(GraphicsDevice graphics) : IDisposable
{
    private readonly Dictionary<(Format Format, bool IsThrough), FlatShaderPipelines> _made = [];

    /// <param name="isThrough">Whether the shader reads the picture and writes it with itself over it into another, and is not blended over it.</param>
    public FlatShaderPipelines For(Format format, bool isThrough) =>
        _made.TryGetValue((format, isThrough), out var made) ? made : _made[(format, isThrough)] = Make(format, isThrough);

    private FlatShaderPipelines Make(Format format, bool isThrough) => new(graphics, (stages, _) => new PipelineSetup
    {
        Shader = stages.Shader, UniformBlocks = stages.Blocks, Textures = stages.Textures, ColorFormats = [format], Label = stages.Label,
        Blend = isThrough ? default : format == LightFormat ? OverTheLight : OverThePicture,
    }, (shader, _) => ((PassShader)shader).SourceFor(isThrough));

    /// <summary>By its alpha, and the picture keeps the alpha it has.</summary>
    private static readonly BlendState OverThePicture =
        new(true, BlendFactor.SrcAlpha, BlendFactor.OneMinusSrcAlpha, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add);

    /// <summary>What a 3D world's light is kept in. Its alpha is how much of a pixel is covered, or more for a mark of the renderer's: what a pass draws
    /// covers what was not, and takes no mark away.</summary>
    internal const Format LightFormat = Format.Rgba16Float;
    private static readonly BlendState OverTheLight =
        new(true, BlendFactor.SrcAlpha, BlendFactor.OneMinusSrcAlpha, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Max);

    /// <summary>What shaders the resources let go were drawn with, given back.</summary>
    public void LetGo()
    {
        foreach (var made in _made.Values) made.LetGo();
    }

    public void Dispose()
    {
        foreach (var made in _made.Values) made.Dispose();
    }
}

/// <summary>A pass as a drawing draws it.</summary>
internal struct ReadyPass
{
    public PassShader Shader;
    /// <summary>Whether it reads the picture and writes it with itself over it into another, and is not blended over it.</summary>
    public bool IsThrough;
    public float Strength;
    public FlatShaderPipelines Pipelines;
    public FlatShaderPipelines.Made Made;
    public int FrameAt, ValuesAt;
    public TextureId[] Pictures;
}

/// <summary>The passes over one picture: found once a drawing, their values in one buffer, and each then drawn over the whole of what it is told to be
/// drawn into.</summary>
internal sealed class PassesOfADrawing(GraphicsDevice graphics, ResourceManager resources, PassPipelines pipelines, string label) : IDisposable
{
    private const uint CoveringVertices = 3;

    private readonly BlocksOfADrawing _blocks = new(graphics.Device, label);
    private ReadyPass[] _ready = [];

    public int Count { get; private set; }
    public ref readonly ReadyPass this[int index] => ref _ready[index];

    /// <summary>Another drawing begins.</summary>
    public void Begin()
    {
        _blocks.Begin();
        Count = 0;
    }

    /// <summary>The pass that <paramref name="worn"/> names and its shader, where both are there and the shader can be drawn.</summary>
    public bool TryFind(in WornPass worn, out PicturePass pass, out PassShader shader)
    {
        (pass, shader) = (null!, null!);
        if (resources.Get(worn.Pass) is not { } found || resources.Get(found.Shader) is not { } drawnBy) return false;
        (pass, shader) = (found, drawnBy);
        if (shader.Problem is null) return true;
        shader.Say();
        return false;
    }

    /// <summary>Makes a pass ready to be drawn after those before it, into a picture of <paramref name="format"/>; false where the driver refuses its
    /// shader, and where nothing is to be seen of it, though what draws it is made then: it may come in at any moment, and shall not halt a frame.</summary>
    public bool Add(in WornPass worn, PicturePass pass, PassShader shader, Format format, bool isThrough, in PassFrame frame)
    {
        var by = pipelines.For(format, isThrough);
        var made = by.Of(shader, SpriteBlend.Alpha);
        if (made.Pipeline.IsNone || !(worn.Strength > 0)) return false;
        if (Count == _ready.Length) Array.Resize(ref _ready, Math.Max(_ready.Length * 2, PassList.Most));
        ref var ready = ref _ready[Count++];
        ready = new ReadyPass
        {
            Shader = shader, IsThrough = isThrough, Strength = Math.Clamp(worn.Strength, 0, 1), Pipelines = by, Made = made,
            Pictures = ready.Pictures ?? new TextureId[PassShader.MostPictures],
            FrameAt = _blocks.Reserve(Marshal.SizeOf<PassFrame>()), ValuesAt = _blocks.Reserve(shader.Defaults.Length),
        };
        // One that reads what is there changes it, and covers no more of it.
        MemoryMarshal.Write(_blocks.At(ready.FrameAt, Marshal.SizeOf<PassFrame>()), frame with { Strength = ready.Strength, Covers = shader.ReadsScreen ? 0 : frame.Covers });
        pass.GiveTo(shader, _blocks.At(ready.ValuesAt, shader.Defaults.Length), ready.Pictures);
        return true;
    }

    /// <summary>Adds what the passes are drawn with to <paramref name="told"/>, which is another once a picture with them would be.</summary>
    public void Tell(ref HashCode told, float time)
    {
        for (var index = 0; index < Count; index++)
        {
            ref readonly var ready = ref _ready[index];
            told.Add((ready.Shader, ready.Strength, ready.Shader.ReadsTime ? time : 0));
            told.AddBytes(_blocks.At(ready.ValuesAt, ready.Shader.Defaults.Length));
            foreach (var picture in ready.Pictures.AsSpan(0, ready.Shader.Pictures.Count)) told.Add(picture);
        }
    }

    /// <summary>The values go to the card, before the passes that read them.</summary>
    public void Send() => _blocks.Send();

    /// <summary>Draws a pass over the whole of what <paramref name="list"/> has begun a pass into.</summary>
    /// <param name="screen">The picture so far; none for a pass that goes straight over it.</param>
    /// <param name="depth">The 3D world's depths, and <paramref name="surface"/> its normals and motions; none over a 2D world.</param>
    public void Draw(CommandList list, int index, Textures2D? textures, Sampler smooth, Texture screen, Texture depth = default, Texture surface = default, Sampler sharp = default)
    {
        ref readonly var ready = ref _ready[index];
        ref readonly var made = ref ready.Made;
        list.SetPipeline(made.Pipeline);
        list.SetUniformBuffer(made.Engine, _blocks.Buffer, (uint)ready.FrameAt, (uint)Marshal.SizeOf<PassFrame>());
        if (FlatShaderPipelines.IsRead(made.Screen)) list.SetTexture(made.Screen, screen, smooth);
        if (FlatShaderPipelines.IsRead(made.Depth)) list.SetTexture(made.Depth, depth, sharp);
        if (FlatShaderPipelines.IsRead(made.Surface)) list.SetTexture(made.Surface, surface, sharp);
        ready.Pipelines.BindOwn(list, ready.Shader, made, _blocks.Buffer, ready.ValuesAt, ready.Pictures, textures, smooth);
        list.Draw(CoveringVertices);
    }

    public void Dispose() => _blocks.Dispose();
}
