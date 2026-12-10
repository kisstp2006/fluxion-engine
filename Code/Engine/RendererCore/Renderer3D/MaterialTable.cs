// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The extensions a material has, as the shaders' look.fxs names them: what the lit passes compile in.</summary>
[Flags]
internal enum MaterialFeatures : uint
{
    None = 0,
    Masked = 1,
    DoubleSided = 2,
    Unlit = 4,
    Clearcoat = 8,
    Sheen = 16,
    Transmission = 32,
    Volume = 64,
    Specular = 128,
    Iridescence = 256,
    Anisotropy = 512,
    Dispersion = 1024,
    NormalMap = 2048,
    OcclusionMap = 4096,
    BentNormals = 8192,
    /// <summary>What a lit pass compiles in or leaves out.</summary>
    Compiled = Clearcoat | Sheen | Transmission | Volume | Specular | Iridescence | Anisotropy,
}

/// <summary>Every material drawn and the pictures they draw with, as the shaders read them: the materials sixteen
/// texels each in a texture of floats (look.fxs lists them), the pictures in a bindless table where the device has
/// one, or else as the layers of one array, each its picture made 256 texels across. A picture after the base one is
/// one number, its place times eight plus its sampler, or -1. Material 0 and picture 0 are white.</summary>
internal sealed class MaterialTable : IDisposable
{
    public const int MaterialsPerRow = 256;
    private const int TexelsPerMaterial = 16, FloatsPerTexel = 4;
    private const int FirstRows = 1, FirstLayers = 8, MostPictures = 16384;
    private const int LayerSide = 256;
    private const int SamplerKinds = 8;
    private const int NotWriting = -1;
    private const float NoPicture = -1;

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly bool _bindless;
    private readonly List<Material> _materials = [];
    private readonly List<int> _revisions = [];
    private readonly List<Picture> _pictures = [];
    private readonly Sampler[] _samplers = new Sampler[SamplerKinds];
    private readonly List<Texture> _pictureTextures = [];
    private readonly List<byte[][]> _layers = [];
    private float[] _texels = new float[MaterialsPerRow * TexelsPerMaterial * FloatsPerTexel * FirstRows];
    private int _rows = FirstRows;
    private int _changedFrom = int.MaxValue, _changedTo;
    private bool _layersChanged;
    private int _layersWritten;
    private readonly int _tableSize;
    private readonly Stack<int> _freePlaces = new();
    /// <summary>The material being written, whose pictures are told to the streaming; NotWriting otherwise.</summary>
    private int _writing = NotWriting;

    public MaterialTable(Device device, ResourceManager resources)
    {
        _device = device;
        _resources = resources;
        Streaming = new PictureStreaming(device, this);
        _bindless = (device.Caps.Features & Fluxion.Rhi.Features.Bindless) != 0;
        for (var kind = 0; kind < SamplerKinds; kind++)
        {
            var sampling = (PictureSampling)kind;
            var filter = (sampling & PictureSampling.Nearest) != 0 ? Filter.Nearest : Filter.Linear;
            _samplers[kind] = device.CreateSampler(new SamplerDesc
            {
                MinFilter = filter, MagFilter = filter, MipFilter = MipFilter.Linear, MaxAnisotropy = 8,
                WrapU = (sampling & PictureSampling.ClampU) != 0 ? Wrap.Clamp : Wrap.Repeat,
                WrapV = (sampling & PictureSampling.ClampV) != 0 ? Wrap.Clamp : Wrap.Repeat,
            });
        }
        MaterialTexture = MakeMaterialTexture();
        if (_bindless)
        {
            _tableSize = (int)Math.Min(device.Caps.Limits.MaxBindlessTextures, MostPictures);
            Table = device.CreateBindless((uint)_tableSize, SamplerKinds, "3D pictures");
            for (var kind = 0; kind < SamplerKinds; kind++) device.Put(Table, (uint)kind, _samplers[kind]);
        }
        Default = new Material { Name = "default" };
        AddPicture(Picture.Solid(255, 255, 255));
        AddMaterial(Default);
    }

    public Material Default { get; }
    public Texture MaterialTexture { get; private set; }
    /// <summary>The pictures, where the device has a table.</summary>
    public Bindless Table { get; }
    /// <summary>The pictures as layers, where it has none.</summary>
    public Texture PictureArray { get; private set; }
    /// <summary>What reads the array's layers.</summary>
    public Sampler ArraySampler => _samplers[0];
    public bool Bindless => _bindless;
    public int MaterialCount => _materials.Count;
    /// <summary>The levels of materials' pictures kept on the GPU.</summary>
    public PictureStreaming Streaming { get; }
    /// <summary>Every extension a material of the table has: what the lit passes are compiled with.</summary>
    public MaterialFeatures Features { get; private set; }

    /// <summary>A material's place, adding it the first time; the default for none or one not loaded.</summary>
    public (int Index, Material Material) Resolve(Handle<Material> handle)
    {
        var material = handle.IsNone ? null : _resources.Get(handle);
        if (material is null) return (0, Default);
        if (material.GpuIndex < 0) AddMaterial(material);
        return (material.GpuIndex, material);
    }

    /// <summary>Whether a material, by its place, is alpha-tested or shows both faces.</summary>
    public Material At(int index) => _materials[index];

    private void AddMaterial(Material material)
    {
        material.GpuIndex = _materials.Count;
        _materials.Add(material);
        _revisions.Add(material.Revision - 1);
        if (_materials.Count > _rows * MaterialsPerRow)
        {
            _rows *= 2;
            Array.Resize(ref _texels, MaterialsPerRow * TexelsPerMaterial * FloatsPerTexel * _rows);
            _device.Destroy(MaterialTexture);
            MaterialTexture = MakeMaterialTexture();
            (_changedFrom, _changedTo) = (0, _materials.Count);
        }
    }

    private Texture MakeMaterialTexture() => _device.CreateTexture(new TextureDesc
    {
        Width = MaterialsPerRow * TexelsPerMaterial, Height = (uint)_rows, Format = Format.Rgba32Float, Usage = Usage.Sampled,
    }, label: "3D materials");

    /// <summary>A picture's place, adding it the first time; white for none or one not loaded.</summary>
    private int PictureOf(Handle<Picture> handle)
    {
        var picture = handle.IsNone ? null : _resources.Get(handle);
        if (picture is null) return 0;
        if (picture.GpuIndex < 0) AddPicture(picture);
        if (_writing != NotWriting) Streaming.Uses(_writing, picture);
        return picture.GpuIndex;
    }

    /// <summary>A new place in the table for a streamed picture made again, from those given back first; -1 where
    /// the table is full.</summary>
    internal int TakePlace(Picture picture, Texture texture)
    {
        int place;
        if (_freePlaces.Count > 0)
        {
            place = _freePlaces.Pop();
            _pictures[place] = picture;
        }
        else if (_pictures.Count < _tableSize)
        {
            place = _pictures.Count;
            _pictures.Add(picture);
        }
        else return -1;
        _device.Put(Table, (uint)place, texture);
        return place;
    }

    /// <summary>A place no frame in flight reads any more.</summary>
    internal void GivePlace(int place) => _freePlaces.Push(place);

    /// <summary>A material written again in the next upload: one of its pictures has moved.</summary>
    internal void Rewrite(int material) => _revisions[material] = _materials[material].Revision - 1;

    private void AddPicture(Picture picture)
    {
        picture.GpuIndex = _pictures.Count;
        _pictures.Add(picture);
        if (_bindless)
        {
            var streamed = Streaming.Takes(picture, _writing != NotWriting);
            var texture = streamed ? Streaming.Add(picture) : PictureStreaming.Texture(_device, picture, 0);
            if (!streamed) _pictureTextures.Add(texture);
            if (_pictures.Count > _tableSize) Log.Warning($"the 3D renderer's picture table holds {_tableSize} pictures; {picture.Name} is drawn white");
            else _device.Put(Table, (uint)picture.GpuIndex, texture);
        }
        else
        {
            _layers.Add(LayerOf(picture));
            _layersChanged = true;
        }
    }

    /// <summary>A picture as a layer of the array: its texels made 256 across, and their levels.</summary>
    private static byte[][] LayerOf(Picture picture)
    {
        byte[]? texels = null;
        var (width, height) = (picture.Width, picture.Height);
        if (picture.Format == Format.Rgba8UnormSrgb || picture.Format == Format.Rgba8Unorm) texels = picture.Levels[0];
        else if (picture.Source is { } source)
        {
            try
            {
                var decoded = Fluxion.Image.Image.Decode(source);
                (texels, width, height) = (decoded.Pixels, decoded.Width, decoded.Height);
            }
            catch (Exception problem)
            {
                Log.Warning($"{picture.Name} could not be read for the 3D renderer's picture array: {problem.Message}");
            }
        }
        texels ??= [255, 255, 255, 255];
        if (texels.Length < 4) (texels, width, height) = ([255, 255, 255, 255], 1, 1);
        var levels = new List<byte[]> { Picture.Shrunk(texels, width, height, LayerSide, LayerSide) };
        for (var side = LayerSide / 2; side >= 1; side /= 2) levels.Add(Picture.Shrunk(levels[^1], side * 2, side * 2, side, side));
        return [.. levels];
    }

    /// <summary>Writes the materials added or changed since the last frame, and the array again if it grew.</summary>
    public void Upload()
    {
        Streaming.Update();
        for (var index = 0; index < _materials.Count; index++)
        {
            var material = _materials[index];
            if (_revisions[index] == material.Revision) continue;
            _revisions[index] = material.Revision;
            _writing = index;
            Write(index, material);
            _writing = NotWriting;
        }
        if (_changedFrom < _changedTo)
        {
            var firstRow = _changedFrom / MaterialsPerRow;
            var lastRow = (_changedTo - 1) / MaterialsPerRow;
            var rowFloats = MaterialsPerRow * TexelsPerMaterial * FloatsPerTexel;
            var rows = new ReadOnlySpan<float>(_texels, firstRow * rowFloats, (lastRow - firstRow + 1) * rowFloats);
            _device.WriteTexture(MaterialTexture, System.Runtime.InteropServices.MemoryMarshal.AsBytes(rows),
                new TextureRegion(0, 0, (uint)firstRow, 0, MaterialsPerRow * TexelsPerMaterial, (uint)(lastRow - firstRow + 1), 1));
            (_changedFrom, _changedTo) = (int.MaxValue, 0);
        }
        if (_layersChanged) WriteLayers();
    }

    /// <summary>A picture as the lit passes find it, added to the table the first time: its place times eight plus its
    /// sampler, or -1 for none.</summary>
    public float CodeOf(Handle<Picture> handle) => PictureCode(handle);

    /// <summary>The array's layers written again where pictures were added since: a light's cookie, say.</summary>
    public void WritePictures()
    {
        if (_layersChanged) WriteLayers();
    }

    private float PictureCode(Handle<Picture> handle)
    {
        if (handle.IsNone || _resources.Get(handle) is not { } picture) return NoPicture;
        return PictureOf(handle) * SamplerKinds + (int)picture.Sampling;
    }

    private static MaterialFeatures FeaturesOf(Material material)
    {
        var features = MaterialFeatures.None;
        if (material.AlphaMode == AlphaMode3D.Mask) features |= MaterialFeatures.Masked;
        if (material.DoubleSided) features |= MaterialFeatures.DoubleSided;
        if (material.Unlit) features |= MaterialFeatures.Unlit;
        if (material.Clearcoat > 0) features |= MaterialFeatures.Clearcoat;
        if (material.SheenColor != Vector3.Zero) features |= MaterialFeatures.Sheen;
        if (material.Transmission > 0) features |= MaterialFeatures.Transmission;
        if (material.Transmission > 0 && material.Thickness > 0) features |= MaterialFeatures.Volume;
        if (material.Specular != 1 || material.SpecularColor != Vector3.One || !material.SpecularPicture.IsNone || !material.SpecularColorPicture.IsNone)
            features |= MaterialFeatures.Specular;
        if (material.Iridescence > 0) features |= MaterialFeatures.Iridescence;
        if (material.Anisotropy != 0) features |= MaterialFeatures.Anisotropy;
        if (material.Dispersion != 0) features |= MaterialFeatures.Dispersion;
        if (!material.NormalPicture.IsNone) features |= MaterialFeatures.NormalMap;
        if (!material.OcclusionPicture.IsNone) features |= MaterialFeatures.OcclusionMap;
        if (!material.BentNormalPicture.IsNone) features |= MaterialFeatures.BentNormals;
        return features;
    }

    private void Write(int index, Material material)
    {
        var picture = PictureOf(material.Picture);
        var sampling = material.Picture.IsNone ? 0 : (int)(_resources.Get(material.Picture)?.Sampling ?? 0);
        var features = FeaturesOf(material);
        Features |= features;
        var texels = new Span<float>(_texels, index * TexelsPerMaterial * FloatsPerTexel, TexelsPerMaterial * FloatsPerTexel);
        var cutoff = material.AlphaMode == AlphaMode3D.Mask ? material.AlphaCutoff : 0;
        Put(texels, 0, material.Color.X, material.Color.Y, material.Color.Z, material.Color.W);
        Put(texels, 1, picture, sampling, cutoff, (float)features);
        Put(texels, 2, material.Metallic, material.Roughness, PictureCode(material.MetalRoughPicture), PictureCode(material.NormalPicture));
        Put(texels, 3, material.NormalScale, material.OcclusionStrength, PictureCode(material.OcclusionPicture), PictureCode(material.EmissionPicture));
        Put(texels, 4, material.Emission.X, material.Emission.Y, material.Emission.Z, material.Ior);
        Put(texels, 5, material.Specular, material.SpecularColor.X, material.SpecularColor.Y, material.SpecularColor.Z);
        Put(texels, 6, PictureCode(material.SpecularPicture), PictureCode(material.SpecularColorPicture), material.Clearcoat, material.ClearcoatRoughness);
        Put(texels, 7, PictureCode(material.ClearcoatPicture), PictureCode(material.ClearcoatRoughnessPicture), PictureCode(material.ClearcoatNormalPicture),
            material.ClearcoatNormalScale);
        Put(texels, 8, material.SheenColor.X, material.SheenColor.Y, material.SheenColor.Z, material.SheenRoughness);
        Put(texels, 9, PictureCode(material.SheenColorPicture), PictureCode(material.SheenRoughnessPicture), material.Transmission,
            PictureCode(material.TransmissionPicture));
        Put(texels, 10, material.AttenuationColor.X, material.AttenuationColor.Y, material.AttenuationColor.Z, material.AttenuationDistance);
        Put(texels, 11, material.Thickness, PictureCode(material.ThicknessPicture), material.Iridescence, material.IridescenceIor);
        Put(texels, 12, material.IridescenceThicknessMinimum, material.IridescenceThicknessMaximum, PictureCode(material.IridescencePicture),
            PictureCode(material.IridescenceThicknessPicture));
        Put(texels, 13, material.Anisotropy, material.AnisotropyRotation, PictureCode(material.AnisotropyPicture), material.Dispersion);
        Put(texels, 14, material.PictureOffset.X, material.PictureOffset.Y, material.PictureScale.X, material.PictureScale.Y);
        Put(texels, 15, material.PictureRotation, material.Reactive, PictureCode(material.BentNormalPicture), 0);
        _changedFrom = Math.Min(_changedFrom, index);
        _changedTo = Math.Max(_changedTo, index + 1);
    }

    private static void Put(Span<float> texels, int texel, float x, float y, float z, float w)
    {
        var at = texel * FloatsPerTexel;
        (texels[at], texels[at + 1], texels[at + 2], texels[at + 3]) = (x, y, z, w);
    }

    private void WriteLayers()
    {
        _layersChanged = false;
        var count = _layers.Count;
        var capacity = PictureArray.IsNone ? 0 : (int)_device.InfoOf(PictureArray).DepthOrLayers;
        if (count > capacity)
        {
            if (!PictureArray.IsNone) _device.Destroy(PictureArray);
            PictureArray = _device.CreateTexture(new TextureDesc
            {
                Dimension = Dimension.D2Array, Width = LayerSide, Height = LayerSide, DepthOrLayers = (uint)Math.Max(count * 2, FirstLayers),
                MipLevels = Rhi.Rhi.FullMips, Format = Format.Rgba8UnormSrgb, Usage = Usage.Sampled,
            }, label: "3D picture layers");
            _layersWritten = 0;
        }
        for (var layer = _layersWritten; layer < count; layer++)
            for (var level = 0; level < _layers[layer].Length; level++)
                _device.WriteTexture(PictureArray, _layers[layer][level], new TextureRegion((uint)level, 0, 0, (uint)layer, 0, 0, 1));
        _layersWritten = count;
    }

    public void Dispose()
    {
        Streaming.Dispose();
        foreach (var texture in _pictureTextures) _device.Destroy(texture);
        if (!PictureArray.IsNone) _device.Destroy(PictureArray);
        if (_bindless) _device.Destroy(Table);
        _device.Destroy(MaterialTexture);
        foreach (var sampler in _samplers) _device.Destroy(sampler);
    }
}
