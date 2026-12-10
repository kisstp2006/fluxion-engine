// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Every material drawn and the pictures they draw with, as the shaders read them: the materials two texels
/// each in a texture of floats, the pictures in a bindless table where the device has one, or else as the layers of
/// one array, each its picture made 256 texels across. Material 0 and picture 0 are white.</summary>
internal sealed class MaterialTable : IDisposable
{
    public const int MaterialsPerRow = 1024;
    private const int TexelsPerMaterial = 2, FloatsPerTexel = 4;
    private const int FirstRows = 1, FirstLayers = 8, MostPictures = 16384;
    private const int LayerSide = 256;
    private const int SamplerKinds = 8;
    private const uint FlagMasked = 1, FlagDoubleSided = 2, FlagUnlit = 4;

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

    public MaterialTable(Device device, ResourceManager resources)
    {
        _device = device;
        _resources = resources;
        _bindless = (device.Caps.Features & Features.Bindless) != 0;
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
        return picture.GpuIndex;
    }

    private void AddPicture(Picture picture)
    {
        picture.GpuIndex = _pictures.Count;
        _pictures.Add(picture);
        if (_bindless)
        {
            var texture = _device.CreateTexture(new TextureDesc
            {
                Width = (uint)picture.Width, Height = (uint)picture.Height, MipLevels = (uint)picture.Levels.Length, Format = picture.Format, Usage = Usage.Sampled,
            }, picture.Levels[0], picture.Name);
            for (var level = 1; level < picture.Levels.Length; level++)
                _device.WriteTexture(texture, picture.Levels[level], new TextureRegion((uint)level, 0, 0, 0, 0, 0, 1));
            _pictureTextures.Add(texture);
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
        for (var index = 0; index < _materials.Count; index++)
        {
            var material = _materials[index];
            if (_revisions[index] == material.Revision) continue;
            _revisions[index] = material.Revision;
            Write(index, material);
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

    private void Write(int index, Material material)
    {
        var picture = PictureOf(material.Picture);
        var sampling = material.Picture.IsNone ? 0 : (int)(_resources.Get(material.Picture)?.Sampling ?? 0);
        var flags = (material.AlphaMode == AlphaMode3D.Mask ? FlagMasked : 0) | (material.DoubleSided ? FlagDoubleSided : 0) | (material.Unlit ? FlagUnlit : 0);
        var at = index * TexelsPerMaterial * FloatsPerTexel;
        var color = material.Color;
        (_texels[at], _texels[at + 1], _texels[at + 2], _texels[at + 3]) = (color.X, color.Y, color.Z, color.W);
        var cutoff = material.AlphaMode == AlphaMode3D.Mask ? material.AlphaCutoff : 0;
        (_texels[at + 4], _texels[at + 5], _texels[at + 6], _texels[at + 7]) = (picture, sampling, cutoff, flags);
        _changedFrom = Math.Min(_changedFrom, index);
        _changedTo = Math.Max(_changedTo, index + 1);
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
        foreach (var texture in _pictureTextures) _device.Destroy(texture);
        if (!PictureArray.IsNone) _device.Destroy(PictureArray);
        if (_bindless) _device.Destroy(Table);
        _device.Destroy(MaterialTexture);
        foreach (var sampler in _samplers) _device.Destroy(sampler);
    }
}
