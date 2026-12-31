// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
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
    /// <summary>Where its shader's values are among the drawing's blocks, and what covers it, and its shader's own pictures.</summary>
    public int ValuesAt, CoverAt;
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
    /// <summary>The places of those worn by things that have something otherwise: things that have the same are drawn together.</summary>
    private readonly Dictionary<(Handle<Material2D> Material, MaterialValues2D Values), int> _own = new(new ByBytes());
    /// <summary>What a thing is drawn by that is covered and has no shader of its own; read when there is the first.</summary>
    private readonly Lazy<Shader2D> _plain = new(Shader2D.ReadPlain);
    /// <summary>Where the cover of what nothing covers is among the drawing's blocks.</summary>
    private int _noCoverAt;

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
        _noCoverAt = Reserve(default);
        _places.Clear();
        _own.Clear();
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

    /// <summary>The same for a thing that has something otherwise than its material.</summary>
    public ref readonly WornMaterial Of(Handle<Material2D> handle, in MaterialValues2D values)
    {
        if (!values.IsAnything) return ref Of(handle);
        if (!_own.TryGetValue((handle, values), out var place)) _own[(handle, values)] = place = AddOwn(Of(handle), _resources.Get(handle), values);
        return ref _worn[place];
    }

    private int AddOwn(WornMaterial shared, Material2D? material, in MaterialValues2D values)
    {
        // Without a shader there is nothing to give the values to.
        if (shared.Shader is null && values.Cover.A <= 0) return shared.Number;
        var place = NewPlace();
        ref var worn = ref _worn[place];
        var pictures = worn.Pictures ?? new TextureId[FlatShader.MostPictures];
        shared.Pictures.CopyTo(pictures, 0);
        worn = shared with { Shader = shared.Shader ?? _plain.Value, Pictures = pictures, Number = place };
        var cover = values.Cover;
        worn.CoverAt = Reserve(new(cover.R, cover.G, cover.B, Math.Clamp(cover.A, 0, 1)));
        if (shared.Shader is not { } shader) return place;
        worn.ValuesAt = _blocks.Reserve(shader.Defaults.Length);
        var block = _blocks.At(worn.ValuesAt, shader.Defaults.Length);
        material!.GiveTo(shader, block, pictures);
        for (var at = 0; at < NamedValues.Most; at++)
            if (values.Values[at] is { Name.IsNone: false } given && shader.IndexOf(given.Name.ToString()) is >= 0 and var index)
                FlatShader.Put(block, shader.Values[index], given.Value, shader.Values[index].Count);
        return place;
    }

    private int NewPlace()
    {
        if (_count == _worn.Length) Array.Resize(ref _worn, _worn.Length * 2);
        return _count++;
    }

    private int Reserve(Vector4 cover)
    {
        var at = _blocks.Reserve(Marshal.SizeOf<Vector4>());
        MemoryMarshal.Write(_blocks.At(at, Marshal.SizeOf<Vector4>()), cover);
        return at;
    }

    private int Add(Material2D material)
    {
        var place = NewPlace();
        ref var worn = ref _worn[place];
        var tint = material.Tint;
        worn = new WornMaterial { Tint = new(tint.R, tint.G, tint.B, tint.A), Blend = material.Blend, Filter = material.TextureFilter, Pictures = worn.Pictures ?? new TextureId[FlatShader.MostPictures] };
        if (_resources.Get(material.Shader) is { } shader && !_pipelines.Of(shader, SpriteBlend.Alpha).Pipeline.IsNone)
        {
            (worn.Shader, worn.Reach, worn.CoverAt) = (shader, shader.Reach, _noCoverAt);
            worn.ValuesAt = _blocks.Reserve(shader.Defaults.Length);
            material.GiveTo(shader, _blocks.At(worn.ValuesAt, shader.Defaults.Length), worn.Pictures);
        }
        if (worn.Shader is not null || worn.Filter != PictureFilter.Project) worn.Number = place;
        return place;
    }

    /// <summary>The values go to the card, before the pass that reads them.</summary>
    public void Send() => _blocks.Send();

    /// <summary>What a shader is drawn by; without a pipeline for one that the driver refuses.</summary>
    public FlatShaderPipelines.Made MadeOf(Shader2D shader, SpriteBlend blend) => _pipelines.Of(shader, blend);

    /// <summary>Binds what the worn shader reads beside the thing's own picture: its values, its pictures and the screen.</summary>
    public void Bind(CommandList list, in WornMaterial worn, in FlatShaderPipelines.Made made, Texture screen)
    {
        var smooth = _textures.SamplerFor(TextureFilter.Linear, TextureWrap.Clamp);
        if (FlatShaderPipelines.IsRead(made.Screen)) list.SetTexture(made.Screen, screen.IsNone ? _pipelines.StandIn(ShaderPictureStandIn.Black) : screen, smooth);
        if (FlatShaderPipelines.IsRead(made.Cover)) list.SetUniformBuffer(made.Cover, _blocks.Buffer, (uint)worn.CoverAt, (uint)Marshal.SizeOf<Vector4>());
        _pipelines.BindOwn(list, worn.Shader!, made, _blocks.Buffer, worn.ValuesAt, worn.Pictures, _textures, smooth, worn.Filter);
    }

    /// <summary>Two are one where all their bytes are.</summary>
    private sealed class ByBytes : IEqualityComparer<(Handle<Material2D> Material, MaterialValues2D Values)>
    {
        private static ReadOnlySpan<byte> BytesOf(in MaterialValues2D values) => MemoryMarshal.AsBytes(new ReadOnlySpan<MaterialValues2D>(in values));

        public bool Equals((Handle<Material2D> Material, MaterialValues2D Values) one, (Handle<Material2D> Material, MaterialValues2D Values) other) =>
            one.Material == other.Material && BytesOf(one.Values).SequenceEqual(BytesOf(other.Values));

        public int GetHashCode((Handle<Material2D> Material, MaterialValues2D Values) worn)
        {
            var hash = new HashCode();
            hash.Add(worn.Material);
            hash.AddBytes(BytesOf(worn.Values));
            return hash.ToHashCode();
        }
    }

    public void Dispose()
    {
        _pipelines.Dispose();
        _blocks.Dispose();
    }
}
