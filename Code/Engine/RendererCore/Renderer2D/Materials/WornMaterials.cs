// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>A material as what is drawn now wears it.</summary>
internal struct WornMaterial
{
    /// <summary>What draws it; null for the engine's own shader.</summary>
    public Shader2D? Shader;
    public Vector4 Tint;
    public MaterialBlend2D Blend;
    public PictureFilter Filter;
    /// <summary>How far its shader moves a corner at most.</summary>
    public float Reach;
    /// <summary>What quads of it are told apart from others by, its place among those worn; nought where it draws them as they would be without it.</summary>
    public int Number;
    /// <summary>Where its shader's values are among the drawing's blocks, and its shader's own pictures.</summary>
    public int ValuesAt;
    public TextureId[] Pictures;

    public readonly SpriteBlend BlendOf(SpriteBlend own) => Blend == MaterialBlend2D.Own ? own : (SpriteBlend)(Blend - MaterialBlend2D.Alpha);

    public readonly Color TintOf(in Color own) => new(own.R * Tint.X, own.G * Tint.Y, own.B * Tint.Z, own.A * Tint.W);
}

/// <summary>The materials that the sprites, texts and tiles of a drawing wear, each looked up once a drawing, with their shaders' values in one buffer
/// and what those are drawn by.</summary>
internal sealed class WornMaterials : IDisposable
{
    private const string Label = "2D materials";
    private const int FirstRoom = 16;

    private readonly ResourceManager _resources;
    private readonly Textures2D _textures;
    private readonly FlatShaderPipelines _pipelines;
    private readonly BlocksOfADrawing _blocks;
    private readonly Dictionary<Handle<Material2D>, int> _places = [];
    private WornMaterial[] _worn = new WornMaterial[FirstRoom];
    private int _count;
    private Handle<Material2D> _last;
    private int _lastPlace;

    public WornMaterials(GraphicsDevice graphics, ResourceManager resources, Textures2D textures, Func<FlatStages, SpriteBlend, PipelineSetup> setupOf)
    {
        (_resources, _textures) = (resources, textures);
        _pipelines = new FlatShaderPipelines(graphics, setupOf);
        _blocks = new BlocksOfADrawing(graphics.Device, Label);
    }

    public ref readonly WornMaterial this[int number] => ref _worn[number];

    /// <summary>Another drawing begins.</summary>
    public void Begin()
    {
        _pipelines.LetGo();
        _blocks.Begin();
        _places.Clear();
        (_last, _lastPlace) = (default, 0);
        _worn[0] = new WornMaterial { Tint = Vector4.One, Pictures = [] };
        _count = 1;
    }

    /// <summary>The material as it is worn in this drawing; as if there were none for one that is not there.</summary>
    public ref readonly WornMaterial Of(Handle<Material2D> handle)
    {
        if (handle != _last)
        {
            if (!_places.TryGetValue(handle, out var place)) _places[handle] = place = _resources.Get(handle) is { } material ? Add(material) : 0;
            (_last, _lastPlace) = (handle, place);
        }
        return ref _worn[_lastPlace];
    }

    private int Add(Material2D material)
    {
        if (_count == _worn.Length) Array.Resize(ref _worn, _worn.Length * 2);
        var place = _count++;
        ref var worn = ref _worn[place];
        var tint = material.Tint;
        worn = new WornMaterial { Tint = new(tint.R, tint.G, tint.B, tint.A), Blend = material.Blend, Filter = material.TextureFilter, Pictures = worn.Pictures ?? new TextureId[FlatShader.MostPictures] };
        if (_resources.Get(material.Shader) is { } shader && !_pipelines.Of(shader, SpriteBlend.Alpha).Pipeline.IsNone)
        {
            (worn.Shader, worn.Reach) = (shader, shader.Reach);
            worn.ValuesAt = _blocks.Reserve(shader.Defaults.Length);
            var block = _blocks.At(worn.ValuesAt, shader.Defaults.Length);
            shader.Defaults.CopyTo(block);
            foreach (var (name, value) in material.ShaderValues)
                if (shader.IndexOf(name) is >= 0 and var index) FlatShader.Put(block, shader.Values[index], value, shader.Values[index].Count);
            Array.Clear(worn.Pictures);
            foreach (var (name, picture) in material.ShaderPictures)
                if (shader.File.IndexOfPicture(name) is >= 0 and var index) worn.Pictures[index] = picture;
        }
        if (worn.Shader is not null || worn.Filter != PictureFilter.Project) worn.Number = place;
        return place;
    }

    /// <summary>The values go to the card, before the pass that reads them.</summary>
    public void Send() => _blocks.Send();

    /// <summary>What a shader is drawn by; without a pipeline for one that the driver refuses.</summary>
    public FlatShaderPipelines.Made MadeOf(Shader2D shader, SpriteBlend blend) => _pipelines.Of(shader, blend);

    /// <summary>The sampler a picture is read with: as itself says, or as the material does.</summary>
    public Sampler SamplerOf(in WornMaterial worn, in Textures2D.Entry texture) => worn.Filter switch
    {
        PictureFilter.Linear => _textures.SamplerFor(TextureFilter.Linear, texture.Wrap),
        PictureFilter.Nearest => _textures.SamplerFor(TextureFilter.Nearest, texture.Wrap),
        _ => texture.Sampler,
    };

    /// <summary>Binds what the worn shader reads beside the thing's own picture: its values, its pictures and the screen.</summary>
    public void Bind(CommandList list, in WornMaterial worn, in FlatShaderPipelines.Made made, Texture screen)
    {
        var shader = worn.Shader!;
        var smooth = _textures.SamplerFor(TextureFilter.Linear, TextureWrap.Clamp);
        if (FlatShaderPipelines.IsRead(made.Values)) list.SetUniformBuffer(made.Values, _blocks.Buffer, (uint)worn.ValuesAt, (uint)shader.Defaults.Length);
        if (FlatShaderPipelines.IsRead(made.Screen)) list.SetTexture(made.Screen, screen.IsNone ? _pipelines.StandIn(ShaderPictureStandIn.Black) : screen, smooth);
        for (var index = 0; index < made.Own.Length; index++)
        {
            if (!FlatShaderPipelines.IsRead(made.Own[index])) continue;
            if (worn.Pictures[index].IsNone) list.SetTexture(made.Own[index], _pipelines.StandIn(shader.Pictures[index].StandIn), smooth);
            else
            {
                ref readonly var picture = ref _textures.EntryOf(worn.Pictures[index]);
                list.SetTexture(made.Own[index], picture.Gpu, SamplerOf(worn, picture));
            }
        }
    }

    public void Dispose()
    {
        _pipelines.Dispose();
        _blocks.Dispose();
    }
}
