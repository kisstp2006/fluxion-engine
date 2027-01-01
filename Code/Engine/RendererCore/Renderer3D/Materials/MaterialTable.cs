// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The extensions a material has, as the shaders' look.fxs names them: what the lit passes compile in.</summary>
[Flags]
internal enum MaterialFeatures : uint
{
    None = 0,
    Masked = 1,
    /// <summary>A height picture that makes its surface hide and shade itself.</summary>
    Relief = 2,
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
    OpenPbr = 16384,
    Subsurface = 32768,
    /// <summary>Diffuse light let through a thin surface.</summary>
    Translucent = 65536,
    Blend = 131072,
    WeightedBlend = 262144,
    /// <summary>A custom surface shader's.</summary>
    Custom = 524288,
    /// <summary>Drawn by MToon and the toon extras.</summary>
    Toon = 1048576,
    /// <summary>OpenPBR's with more than a base that scatters and mirrors: a coat, fuzz, a thin film, a grain, or light
    /// let through or scattered under it.</summary>
    OpenPbrLayers = 4194304,
    /// <summary>Not a material's: a lit pass with the code of the debug views.</summary>
    DebugViews = 8388608,
    /// <summary>Not a material's: a pass with the code for a kind of light few frames have, <see cref="LightList"/>'s flag of it times
    /// <see cref="LightList.ExtraOfFlag"/>: area lights, light profiles, light pictures, and reflection probes or figures; for decals; for what glass
    /// does to the lights' shadows; for shadows in a picture that no others are gathered with; and for shadows of other lights than suns.</summary>
    FrameAreas = LightList.HasAreas * LightList.ExtraOfFlag, FrameProfiles = LightList.HasProfiles * LightList.ExtraOfFlag,
    FrameCookies = LightList.HasCookies * LightList.ExtraOfFlag, FrameProbes = LightList.HasProbes * LightList.ExtraOfFlag,
    FrameDecals = 134217728, FrameGlass = 268435456, FrameAlone = 536870912, FrameLampShadows = 2147483648,
    /// <summary>All of that.</summary>
    FrameExtras = FrameAreas | FrameProfiles | FrameCookies | FrameProbes | FrameDecals | FrameGlass | FrameAlone | FrameLampShadows,
    /// <summary>What a lit pass compiles in or leaves out.</summary>
    Compiled = Clearcoat | Sheen | Transmission | Volume | Specular | Iridescence | Anisotropy | OpenPbr | OpenPbrLayers | Subsurface | Translucent | Custom | Toon | Dispersion | Relief,
}

/// <summary>Every material drawn and the pictures they draw with, as the shaders read them: the materials 64 texels
/// each in a texture of floats (look.fxs lists them), the pictures in a bindless table where the device has
/// one, or else as the layers of one array, each its picture made <see cref="LayerSide"/> texels across. A picture is one number, its
/// place times eight plus its sampler, or -1. Material 0 and picture 0 are white.</summary>
internal sealed class MaterialTable : IDisposable
{
    public const int MaterialsPerRow = 128;
    private const int TexelsPerMaterial = 64, FloatsPerTexel = TexelRecords.FloatsPerTexel;
    /// <summary>Where one number of a picture is read, its code is the picture's times this plus the channel.</summary>
    private const int ChannelsPerCode = 4;
    /// <summary>The first micrometre of a thin film, in the nanometres the shaders take.</summary>
    private const float NanometresPerMicrometre = 1000;
    private const int FirstRows = 1;
    /// <summary>The places the picture table begins with, and the most it grows to, twice as large each time it is full:
    /// a device has room for only so many in all, which the tables of several renderers share.</summary>
    private const int FirstPictures = 2048, MostPictures = 16384;
    public const int DefaultLayerSide = 256;
    private const int LeastLayerSide = 16, MostLayerSide = 4096;
    public const Format LayerFormat = Format.Rgba8UnormSrgb;
    internal const int SamplerKinds = 8;
    private const int NotWriting = -1;
    /// <summary>The place of the white picture, which stands for one that is not there or has no room.</summary>
    private const int WhitePlace = 0;
    private const float NoPicture = -1;
    /// <summary>What is added to the cutoff of a material whose edges are soft, as look.fxs reads it.</summary>
    internal const float SoftCutoff = 2;

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly bool _bindless;
    private readonly List<Material> _materials = [];
    private readonly List<int> _revisions = [];
    /// <summary>What the meshes are laid out by for each material and where its holes are, as they were found last, and at which of its revisions.</summary>
    private readonly List<(int Revision, MaterialLayout Layout, MaterialHoles Holes)> _laidOut = [];
    /// <summary>The picture each alpha-tested material was last written with, and those whose holes are elsewhere as it is another or finer now.</summary>
    private readonly List<Picture?> _cutBy = [];
    private readonly HashSet<int> _cutAnew = [];
    /// <summary>The custom shader each material was last written with, the resource that was it, and the one it asks for, which it is written with
    /// as soon as a pass can run it.</summary>
    private readonly List<SurfaceShader3D?> _shaders = [], _asked = [];
    private readonly List<Handle<SurfaceShader3D>> _shaderFrom = [];
    /// <summary>Whether each material was drawn after the opaque surfaces when it was last written.</summary>
    private readonly List<bool> _after = [];
    /// <summary>What the shading of each material drawn after the opaque surfaces is compiled with, and the kinds of these there are.</summary>
    private readonly List<MaterialFeatures> _afterKindOf = [], _afterKinds = [];
    /// <summary>Whether each was alpha-tested then, and whether a custom surface shader says where its holes are.</summary>
    private readonly List<bool> _isCut = [], _cutByShader = [];
    /// <summary>The materials written while a picture of theirs was still on its way or not there, to be written again with it.</summary>
    private readonly HashSet<(int Material, Handle<Picture> Picture)> _awaiting = [];
    /// <summary>How each material was last written to meet a ray.</summary>
    private readonly List<(AlphaMode3D Alpha, Cull3D Cull)> _meetings = [];
    private readonly List<Picture> _pictures = [];
    private readonly Sampler[] _samplers = new Sampler[SamplerKinds];
    /// <summary>The textures of the pictures kept whole.</summary>
    private readonly Dictionary<Picture, Texture> _pictureTextures = new(ReferenceEqualityComparer.Instance);
    private readonly List<Picture> _gone = [];
    private readonly List<byte[][]> _layers = [];
    private float[] _texels = new float[MaterialsPerRow * TexelsPerMaterial * FloatsPerTexel * FirstRows];
    private int _rows = FirstRows;
    private int _changedFrom = int.MaxValue, _changedTo;
    private PictureLayers3D _pictureLayers;
    private bool _layersChanged;
    /// <summary>The layers of pictures let go of, for those that come, and those that another picture has now.</summary>
    private readonly Stack<int> _freeLayers = new();
    private readonly List<int> _layersToWrite = [];
    private int _tableSize;
    /// <summary>Whether the table can grow no more: a picture without a place in it has the one past its end.</summary>
    private bool _tableIsWhole;
    /// <summary>Tables outgrown, let go once no frame in flight reads them.</summary>
    private readonly LeavingThings<Bindless> _outgrown;
    private static int _made;
    /// <summary>Tells the names this table gives resources from another renderer's.</summary>
    internal readonly int Number = Interlocked.Increment(ref _made);
    private readonly Stack<int> _freePlaces = new();
    /// <summary>The subsurface profile slot of each material that has one, by its place.</summary>
    private readonly Dictionary<int, int> _profileSlots = [];
    /// <summary>A picture a view draws: with a table, the copy of it the table holds, its levels made, and the texture
    /// its place shows.</summary>
    private sealed class LivePicture(Picture picture)
    {
        public readonly Picture Picture = picture;
        public Texture Placed, Copy;
        public uint Width, Height;
    }

    private readonly List<LivePicture> _live = [];
    private readonly Dictionary<EntityId, Handle<Picture>> _viewPictures = [];
    /// <summary>Places a live picture moved out of or one let go had, and textures let go, given up once no frame in flight
    /// reads them.</summary>
    private readonly LeavingThings<int> _leaving;
    private readonly LeavingThings<Texture> _dropping;
    private Texture _white;
    /// <summary>The material being written, whose pictures are told to the streaming; NotWriting otherwise.</summary>
    private int _writing = NotWriting;

    public MaterialTable(Device device, ResourceManager resources)
    {
        _device = device;
        _resources = resources;
        (_outgrown, _leaving, _dropping) = (new LeavingThings<Bindless>(device, device.Destroy), new LeavingThings<int>(device, GivePlace), new LeavingThings<Texture>(device, device.Destroy));
        _pictureLayers = new PictureLayers3D(device, _layers, DefaultLayerSide, LayerFormat);
        Streaming = new PictureStreaming(device, this);
        using var halfMade = new HalfMade(this);
        _bindless = (device.Caps.Features & Fluxion.Rhi.Features.Bindless) != 0;
        MaterialTexture = MakeMaterialTexture();
        if (_bindless)
        {
            _tableSize = Math.Min(MostPlaces, FirstPictures);
            Table = MakeTable(_tableSize);
        }
        MakeSamplers();
        Default = new Material { Name = "default" };
        AddPicture(Picture.Solid(255, 255, 255));
        AddMaterial(Default);
        halfMade.IsWhole();
    }

    /// <summary>The levels the materials' pictures are read at moved by this many, finer below nought: the log2 of how
    /// much smaller than the picture the world is drawn, where it is upscaled, so that a picture is as sharp after.
    /// Their samplers are made again when it changes.</summary>
    public float MipBias
    {
        get => _mipBias;
        set
        {
            if (value == _mipBias) return;
            _mipBias = value;
            MakeSamplers();
        }
    }

    private float _mipBias;

    /// <summary>How many times as long as wide the piece of a material's picture may be that a pixel reads. The samplers are made again when it
    /// changes.</summary>
    public int Anisotropy
    {
        get => _anisotropy;
        set
        {
            if (value == _anisotropy) return;
            _anisotropy = value;
            MakeSamplers();
        }
    }

    private int _anisotropy = QualityPreset3D.Default.Anisotropy;

    /// <summary>How many texels a layer of the array is across and down, a power of two. The pictures there are, are made again when it
    /// changes.</summary>
    public int LayerSide
    {
        get => _layerSide;
        set
        {
            var side = LayerSideFor(value);
            if (side == _layerSide) return;
            _layerSide = side;
            if (_bindless) return;
            for (var place = 0; place < _layers.Count; place++) _layers[place] = LayerOf(_pictures[place], side);
            _pictureLayers.Dispose();
            _pictureLayers = new PictureLayers3D(_device, _layers, (uint)side, LayerFormat);
            _layersChanged = true;
            // What reckons by a picture's size is reckoned again.
            PictureMoved();
        }
    }

    private int _layerSide = DefaultLayerSide;

    /// <summary>The side a layer has where <paramref name="wanted"/> is asked for.</summary>
    internal static int LayerSideFor(int wanted) => (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(wanted, LeastLayerSide, MostLayerSide));

    /// <summary>A sampler for each way a picture is read, at the mip bias, into the table where there is one.</summary>
    private void MakeSamplers()
    {
        for (var kind = 0; kind < SamplerKinds; kind++)
        {
            var sampling = (PictureSampling)kind;
            var filter = (sampling & PictureSampling.Nearest) != 0 ? Filter.Nearest : Filter.Linear;
            if (!_samplers[kind].IsNone) _device.Destroy(_samplers[kind]);
            _samplers[kind] = _device.CreateSampler(new SamplerDesc
            {
                MinFilter = filter, MagFilter = filter, MipFilter = MipFilter.Linear, MaxAnisotropy = (uint)_anisotropy, LodBias = _mipBias,
                WrapU = (sampling & PictureSampling.ClampU) != 0 ? Wrap.Clamp : Wrap.Repeat,
                WrapV = (sampling & PictureSampling.ClampV) != 0 ? Wrap.Clamp : Wrap.Repeat,
            });
            if (_bindless) _device.Put(Table, (uint)kind, _samplers[kind]);
        }
    }

    public Material Default { get; }
    public Texture MaterialTexture { get; private set; }
    /// <summary>The pictures, where the device has a table.</summary>
    public Bindless Table { get; private set; }
    /// <summary>The pictures as layers, where it has none.</summary>
    public Texture PictureArray => _pictureLayers.Array;
    /// <summary>What reads the array's layers.</summary>
    public Sampler ArraySampler => _samplers[0];
    public bool Bindless => _bindless;
    public int MaterialCount => _materials.Count;
    /// <summary>The places the table has given, and the pictures with a texture of theirs on the GPU, for the tests.</summary>
    internal int PictureCount => _pictures.Count;
    internal int PicturesKept => _pictureTextures.Count + Streaming.Count;
    /// <summary>The levels of materials' pictures kept on the GPU.</summary>
    public PictureStreaming Streaming { get; }
    /// <summary>Every extension a material of the table has: what the lit passes are compiled with.</summary>
    public MaterialFeatures Features { get; private set; }

    /// <summary>The most kinds of material drawn after the opaque surfaces that have a shading of their own; those that come later are drawn by the one with
    /// the code of all.</summary>
    private const int MostAfterKinds = 12;
    /// <summary>The kinds of material drawn after the opaque surfaces, in the order they came.</summary>
    public IReadOnlyList<MaterialFeatures> AfterKinds => _afterKinds;
    /// <summary>The kind of the material at <paramref name="index"/>, where it is drawn after the opaque surfaces.</summary>
    public MaterialFeatures AfterKind(int index) => _afterKindOf[index];

    /// <summary>What the shading of a material with <paramref name="features"/> is compiled with after the opaque surfaces, and whether it is weighted. An OpenPBR
    /// surface lets light through by its own layers and not as the other materials do.</summary>
    private static MaterialFeatures AfterKindOf(MaterialFeatures features) =>
        features & (MaterialFeatures.Compiled | MaterialFeatures.WeightedBlend) & ~((features & MaterialFeatures.OpenPbr) != 0 ? MaterialFeatures.Transmission : 0);

    /// <summary>Keeps which kind a material drawn after the opaque surfaces is of; one with a custom shader is drawn with all of these there are.</summary>
    private void NoteAfterKind(int index, MaterialFeatures features)
    {
        var kind = _afterKindOf[index] = AfterKindOf(features);
        if (_after[index] && (kind & MaterialFeatures.Custom) == 0 && _afterKinds.Count < MostAfterKinds && !_afterKinds.Contains(kind)) _afterKinds.Add(kind);
    }
    /// <summary>The subsurface profiles: for each slot a material with subsurface scattering took, how far light goes
    /// under it in metres for red, green and blue, and how reactive it is for temporal antialiasing.</summary>
    public List<Vector4> Profiles { get; } = [];
    /// <summary>Counts up when a profile is added or changed.</summary>
    public int ProfilesRevision { get; private set; }

    /// <summary>The custom surface shaders that materials ask for, by their numbers: those of the solid surfaces, which are run by a pass of their own
    /// each, and those of what is drawn after, which are compiled into its pass together.</summary>
    public IReadOnlyList<SurfaceShader3D> SolidShaders => FindShaders()._solidShaders;
    public IReadOnlyList<SurfaceShader3D> AfterShaders => FindShaders()._afterShaders;
    /// <summary>The custom surface shaders that move corners, for any surface: each has a pass of its own.</summary>
    public IReadOnlyList<SurfaceShader3D> Movers => FindShaders()._movers;
    /// <summary>The custom surface shaders that say where alpha-tested surfaces have their holes, which the passes that write depth are compiled with together:
    /// those the materials ask for and those they are drawn with until then.</summary>
    public IReadOnlyList<SurfaceShader3D> Cutters => FindShaders()._cutters;
    /// <summary>How many times <see cref="AfterShaders"/> became others.</summary>
    public int SurfacesRevision => FindShaders()._surfacesRevision;
    /// <summary>The numbers of the shaders that solid surfaces are drawn with now.</summary>
    public HashSet<int> SolidDrawn => FindDrawn()._solidDrawn;

    private List<SurfaceShader3D> _solidShaders = [], _afterShaders = [], _movers = [], _cutters = [];
    private int _surfacesRevision;
    private bool _shadersChanged;
    /// <summary>Whether some material is drawn with another shader than it asks for.</summary>
    private bool _waitsForShaders;
    /// <summary>The numbers of the shaders that can be run now.</summary>
    private IReadOnlySet<int> _solidRuns = new HashSet<int>(), _afterRuns = new HashSet<int>(), _movingRuns = new HashSet<int>(), _cutRuns = new HashSet<int>(), _cutsSettled = new HashSet<int>();
    private IReadOnlyList<SurfaceShader3D> _afterMadeOf = [];

    private MaterialTable FindShaders()
    {
        if (!_shadersChanged) return this;
        _shadersChanged = false;
        _movers = Those(_asked, (_, shader) => shader.MovesCorners);
        _solidShaders = Those(_asked, (index, shader) => shader.SaysSurface && !_after[index]);
        _cutters = Those([.. _asked, .. _shaders], (index, shader) => CutsHoles(index % _materials.Count, shader));
        var laterShaders = Those(_asked, (index, shader) => shader.SaysSurface && _after[index]);
        if (!laterShaders.Select(shader => shader.Number).SequenceEqual(_afterShaders.Select(shader => shader.Number))) _surfacesRevision++;
        _afterShaders = laterShaders;
        return this;
    }

    /// <summary>Those of <paramref name="shaders"/> that <paramref name="isWanted"/> takes, each once, by their numbers.</summary>
    private static List<SurfaceShader3D> Those(List<SurfaceShader3D?> shaders, Func<int, SurfaceShader3D, bool> isWanted)
    {
        var wanted = new SortedDictionary<int, SurfaceShader3D>();
        for (var index = 0; index < shaders.Count; index++)
            if (shaders[index] is { } shader && isWanted(index, shader)) wanted[shader.Number] = shader;
        return [.. wanted.Values];
    }

    /// <summary>Whether a shader says where a material has its holes, by its place.</summary>
    private bool CutsHoles(int index, SurfaceShader3D? shader) => _isCut[index] && !_after[index] && shader is { CutsHoles: true };

    /// <summary>Whether a solid surface asks for the shader of this number or is drawn with it.</summary>
    public bool RunsOnSolids(int number) => SolidDrawn.Contains(number) || SolidShaders.Any(shader => shader.Number == number);

    /// <summary>Whether something asks for the shader of this number to move its corners, or has them moved by it.</summary>
    public bool RunsOnCorners(int number) => Movers.Any(shader => shader.Number == number) || _shaders.Exists(shader => shader is { MovesCorners: true } && shader.Number == number);

    /// <summary>Whether the shader of any material moves corners now, and that of one of them; null where none does.</summary>
    public bool MoveCorners => FindDrawn()._moveCorners;
    public SurfaceShader3D? MoverOf(int index) => _shaders[index] is { MovesCorners: true } shader ? shader : null;

    /// <summary>A rise each time what a material's shader moves corners by is written: its values, or a finer one of its pictures.</summary>
    public int CornersWrittenOf(int index) => _cornersWritten[index];

    private readonly List<int> _cornersWritten = [];
    private readonly HashSet<int> _movedOtherwise = [];

    /// <summary>Draws the materials with the custom surface shaders they ask for, as far as the passes can run those: the solid surfaces' of
    /// <paramref name="solid"/>, of what is drawn after them those of <paramref name="after"/>, corners moved by those of <paramref name="moving"/> and
    /// holes cut by those that <paramref name="cutting"/> runs. Another keeps the last one it had, and one that never had any is drawn plain.</summary>
    public void RunWith(IReadOnlySet<int> solid, IReadOnlyList<SurfaceShader3D> after, IReadOnlySet<int> moving, CutOuts3D cutting)
    {
        var others = !ReferenceEquals(after, _afterMadeOf);
        if (others) (_afterMadeOf, _afterRuns) = (after, after.Select(shader => shader.Number).ToHashSet());
        var cutOtherwise = !ReferenceEquals(cutting.Runs, _cutRuns);
        (_solidRuns, _movingRuns, _cutRuns, _cutsSettled) = (solid, moving, cutting.Runs, cutting.Settled);
        if (!others && !cutOtherwise && !_waitsForShaders) return;
        _waitsForShaders = false;
        for (var index = 0; index < _materials.Count; index++)
        {
            if (_asked[index] is null && _shaders[index] is null) continue;
            var before = _shaders[index];
            if (!ReferenceEquals(DrawnWith(index), before) || _cutByShader[index] != IsCutBy(index, before)) WriteNow(index);
        }
    }

    /// <summary>The shader a material can be drawn with now.</summary>
    private SurfaceShader3D? DrawnWith(int index)
    {
        var surfaces = _after[index] ? _afterRuns : _solidRuns;
        // One that says what the surface is, moves it and cuts it is drawn with once all of it can be done.
        bool Runs(SurfaceShader3D shader) => (!shader.SaysSurface || surfaces.Contains(shader.Number)) && (!shader.MovesCorners || _movingRuns.Contains(shader.Number))
            && (!CutsHoles(index, shader) || _cutsSettled.Contains(shader.Number));
        var (asked, last) = (_asked[index], _shaders[index]);
        if (asked is null) return null;
        if (Runs(asked)) return asked;
        _waitsForShaders = true;
        return last is not null && Runs(last) ? last : null;
    }

    /// <summary>Whether a material's holes are where <paramref name="shader"/>, which it is drawn with, says.</summary>
    private bool IsCutBy(int index, SurfaceShader3D? shader) => CutsHoles(index, shader) && _cutRuns.Contains(shader!.Number);

    /// <summary>Looked for once it is asked for: many materials may be written in one frame.</summary>
    private MaterialTable FindDrawn()
    {
        if (!_drawnChanged) return this;
        _drawnChanged = false;
        _solidDrawn.Clear();
        _moveCorners = false;
        for (var index = 0; index < _materials.Count; index++)
        {
            if (_shaders[index] is not { } shader) continue;
            _moveCorners |= shader.MovesCorners;
            if (shader.SaysSurface && !_after[index]) _solidDrawn.Add(shader.Number);
        }
        return this;
    }
    private readonly HashSet<int> _solidDrawn = [];
    private bool _drawnChanged, _moveCorners;

    /// <summary>A material's place, adding it the first time; the default for none or one not loaded.</summary>
    public (int Index, Material Material) Resolve(Handle<Material> handle)
    {
        var material = handle.IsNone ? null : _resources.Get(handle);
        if (material is null) return (0, Default);
        var place = material.Places.In(this);
        return (place < 0 ? AddMaterial(material) : place, material);
    }

    /// <summary>Whether a material, by its place, is alpha-tested or shows both faces.</summary>
    public Material At(int index) => _materials[index];

    /// <summary>Places given back, for the next that are taken: at once, and once no mesh is laid out for what stood there.</summary>
    private readonly List<int> _leftRows = [];
    private readonly Stack<int> _freeRows = new();
    /// <summary>What stands in a place that is given back.</summary>
    private readonly Material _nobodys = new() { Name = "nobody's" };

    /// <summary>A place for a material that is let go of before the table is (<see cref="GiveBackRow"/>).</summary>
    internal int TakeRow(Material material)
    {
        if (!_freeRows.TryPop(out var place)) return AddMaterial(material);
        material.Places.Put(this, place);
        _laidOut[place] = (material.Revision, material.Layout, material.Holes);
        PutInto(place, material);
        return place;
    }

    internal void GiveBackRow(int place)
    {
        _materials[place].Places.Forget(this);
        PutInto(place, _nobodys);
        _leftRows.Add(place);
    }

    /// <summary>All else that is known of the place is told apart from what stands there now once it is written.</summary>
    private void PutInto(int place, Material material) => (_materials[place], _revisions[place]) = (material, material.Revision - 1);

    private int AddMaterial(Material material)
    {
        var place = _materials.Count;
        material.Places.Put(this, place);
        _materials.Add(material);
        _revisions.Add(material.Revision - 1);
        _meetings.Add((material.AlphaMode, material.Cull));
        _laidOut.Add((material.Revision, material.Layout, material.Holes));
        _cutBy.Add(null);
        _shaders.Add(null);
        _asked.Add(null);
        _shaderFrom.Add(default);
        _after.Add(false);
        _afterKindOf.Add(MaterialFeatures.None);
        _isCut.Add(false);
        _cutByShader.Add(false);
        _cornersWritten.Add(0);
        if (_materials.Count > _rows * MaterialsPerRow)
        {
            _rows *= 2;
            Array.Resize(ref _texels, MaterialsPerRow * TexelsPerMaterial * FloatsPerTexel * _rows);
            _device.Destroy(MaterialTexture);
            MaterialTexture = MakeMaterialTexture();
            (_changedFrom, _changedTo) = (0, _materials.Count);
        }
        return place;
    }

    /// <summary>Writes the changed materials whose shaders move corners before the scene is gathered, so that a frame's shapes are of the same values as its
    /// surfaces.</summary>
    internal void WriteMovers()
    {
        if (!MoveCorners) return;
        for (var index = 0; index < _materials.Count; index++)
            if (_shaders[index] is { MovesCorners: true }) WriteChanged(index);
    }

    /// <summary>The materials that changed since the last call so that meshes are laid out otherwise for them, by their places, those that
    /// have their holes elsewhere, and those whose shader moves corners otherwise.</summary>
    internal void FindChangedLayouts(HashSet<int> laidOut, HashSet<int> cut, HashSet<int> moved)
    {
        laidOut.Clear();
        cut.Clear();
        moved.Clear();
        moved.UnionWith(_movedOtherwise);
        _movedOtherwise.Clear();
        cut.UnionWith(_cutAnew);
        _cutAnew.Clear();
        laidOut.UnionWith(_leftRows);
        foreach (var place in _leftRows) _freeRows.Push(place);
        _leftRows.Clear();
        var known = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_laidOut);
        for (var index = 0; index < known.Length; index++)
        {
            var material = _materials[index];
            ref var last = ref known[index];
            if (last.Revision == material.Revision) continue;
            var (layout, holes) = (material.Layout, material.Holes);
            if (layout != last.Layout) laidOut.Add(index);
            else if (holes != last.Holes) cut.Add(index);
            last = (material.Revision, layout, holes);
        }
    }

    /// <summary>What a mesh is laid out by for the material <paramref name="handle"/> names, or the default one where that is not there.</summary>
    internal MaterialLayout LayoutOf(Handle<Material> handle) => handle.IsNone ? default : _resources.Get(handle)?.Layout ?? default;

    /// <summary>Whether <paramref name="handle"/> names a material that is still on its way.</summary>
    internal bool IsMissing(Handle<Material> handle) => !handle.IsNone && _resources.Get(handle) is null;

    private Texture MakeMaterialTexture() => _device.CreateTexture(new TextureDesc
    {
        Width = MaterialsPerRow * TexelsPerMaterial, Height = (uint)_rows, Format = Format.Rgba32Float, Usage = Usage.Sampled,
    }, label: "3D materials");

    /// <summary>The picture <paramref name="view"/> draws, as a resource: made the first time it is asked for.</summary>
    public Handle<Picture> PictureOfView(EntityId view)
    {
        if (!_viewPictures.TryGetValue(view, out var handle))
            _viewPictures[view] = handle = _resources.Add($"#view-{Number}-{view.Value:x}", Picture.OfView(view));
        return handle;
    }

    /// <summary>Whether a picture a view draws is read here, put where it is read each frame.</summary>
    public bool DrawsLive => _live.Count > 0;

    /// <summary>The live pictures given places before the frame is drawn: with a table, each view's picture a copy of
    /// its own, in a place of its own - a new place when the copy changes, so no frame in flight finds its place
    /// changed - and white while the view draws nothing.</summary>
    /// <param name="world">The world drawn, whose views they are.</param>
    public void PlaceLive(ViewPictures views, GameWorld world)
    {
        _outgrown.NewFrame();
        _leaving.NewFrame();
        _dropping.NewFrame();
        if (!_bindless) return;
        var moved = false;
        foreach (var live in _live)
        {
            Texture wanted;
            if (views.TryGet(world.EntityOf(live.Picture.View), out var drawn))
            {
                if (live.Copy.IsNone || live.Width != drawn.Width || live.Height != drawn.Height)
                {
                    if (!live.Copy.IsNone) _dropping.Add(live.Copy);
                    live.Copy = _device.CreateTexture(new TextureDesc
                    {
                        Width = drawn.Width, Height = drawn.Height, MipLevels = Rhi.Rhi.FullMips, Format = LayerFormat,
                        Usage = Usage.Sampled | Usage.RenderTarget,
                    }, label: "3D view picture");
                    (live.Width, live.Height) = (drawn.Width, drawn.Height);
                }
                wanted = live.Copy;
            }
            else
            {
                if (!live.Copy.IsNone) _dropping.Add(live.Copy);
                live.Copy = default;
                if (_white.IsNone) _white = PictureStreaming.Texture(_device, Picture.Solid(255, 255, 255), 0);
                wanted = _white;
            }
            if (wanted == live.Placed) continue;
            var place = TakePlace(live.Picture, wanted);
            if (place < 0) continue;
            Leave(live.Picture);
            live.Picture.Places.Put(this, place);
            live.Placed = wanted;
            moved = true;
        }
        // A moved picture's code is in the materials that show it.
        if (!moved) return;
        PictureMoved();
        for (var index = 0; index < _materials.Count; index++) Rewrite(index);
    }

    /// <summary>Each picture a view drew put where it is read (picture-layer.fxs): into its copy, or without a table
    /// into its layer of the array; and the smaller levels made again from it.</summary>
    public void DrawLive(CommandList list, ViewPictures views, GameWorld world, Pipeline pipeline, Sampler sampler)
    {
        var drewLayer = false;
        foreach (var live in _live)
        {
            if (!views.TryGet(world.EntityOf(live.Picture.View), out var drawn)) continue;
            var (into, layer, width, height) = _bindless ? (live.Copy, 0u, live.Width, live.Height) : (PictureArray, (uint)live.Picture.Places.In(this), (uint)_layerSide, (uint)_layerSide);
            if (into.IsNone || (!_bindless && layer == WhitePlace)) continue;
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = into, Layer = layer, Load = LoadOp.DontCare };
            list.BeginPass(pass);
            list.SetViewport(new Viewport(0, 0, width, height));
            list.SetPipeline(pipeline);
            list.SetTexture(0, drawn.Texture, sampler);
            list.Draw(3);
            list.EndPass();
            if (_bindless) list.GenerateMips(into);
            else drewLayer = true;
        }
        if (drewLayer) list.GenerateMips(PictureArray);
    }

    /// <summary>A picture that the material being written has; one on its way has it written again once it is there.</summary>
    private Picture? Written(Handle<Picture> handle)
    {
        if (handle.IsNone) return null;
        var picture = _resources.Get(handle);
        if (picture is null && _writing != NotWriting && _resources.StateOf(handle) is ResourceState.Loading or ResourceState.Failed) _awaiting.Add((_writing, handle));
        return picture;
    }

    /// <summary>A picture's place, adding it the first time; white for none or one not loaded.</summary>
    private int PictureOf(Handle<Picture> handle)
    {
        if (Written(handle) is not { } picture) return 0;
        var place = picture.Places.In(this);
        if (place < 0) place = AddPicture(picture);
        if (_writing != NotWriting) Streaming.Uses(_writing, picture);
        return place;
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
        else if (_pictures.Count < _tableSize || Grow())
        {
            place = _pictures.Count;
            _pictures.Add(picture);
        }
        else return -1;
        _device.Put(Table, (uint)place, texture);
        return place;
    }

    /// <summary>A place no frame in flight reads any more. A picture the full table had no room for has the one past its end,
    /// which is nobody's to be given.</summary>
    internal void GivePlace(int place)
    {
        if (place < _tableSize) _freePlaces.Push(place);
    }

    /// <summary>A picture's place given to others once no frame in flight reads it.</summary>
    private void Leave(Picture picture)
    {
        var place = picture.Places.In(this);
        if (place < _tableSize) _leaving.Add(place);
    }

    private int MostPlaces => (int)Math.Min(_device.Caps.Limits.MaxBindlessTextures, MostPictures);

    private int MostLayers => (int)_device.Caps.Limits.MaxTextureLayers;

    private Bindless MakeTable(int places) => _device.CreateBindless((uint)places, SamplerKinds, "3D pictures");

    /// <summary>Makes the table twice as large, its pictures where they were in it; false where the device has no room for
    /// more. Where it has none beside the old table, that is let go first, once the GPU has read all it was asked to.</summary>
    private bool Grow()
    {
        if (_tableIsWhole || !_bindless) return false;
        var (places, before) = (Math.Min(_tableSize * 2, MostPlaces), _tableSize);
        if (places > before)
        {
            try
            {
                var larger = MakeTable(places);
                _outgrown.Add(Table);
                (Table, _tableSize) = (larger, places);
            }
            catch (RhiException)
            {
                _device.Wait(_device.SubmitTo(Queue.Graphics, new CommandList(capacity: 1)));
                _outgrown.LetAllGo();
                _device.Destroy(Table);
                try
                {
                    (Table, _tableSize) = (MakeTable(places), places);
                }
                catch (RhiException)
                {
                    Table = MakeTable(before);
                }
            }
            for (var kind = 0; kind < SamplerKinds; kind++) _device.Put(Table, (uint)kind, _samplers[kind]);
            for (var place = 0; place < _pictures.Count; place++) _device.Put(Table, (uint)place, TextureOf(_pictures[place]));
        }
        _tableIsWhole = _tableSize == before;
        return !_tableIsWhole;
    }

    /// <summary>The texture a picture of the table is read from.</summary>
    private Texture TextureOf(Picture picture)
    {
        if (!picture.View.IsNone && _live.Find(live => live.Picture == picture) is { Placed.IsNone: false } live) return live.Placed;
        return _pictureTextures.TryGetValue(picture, out var whole) ? whole : Streaming.TextureOf(picture);
    }

    /// <summary>A material written again in the next upload: one of its pictures has moved.</summary>
    internal void Rewrite(int material) => _revisions[material] = _materials[material].Revision - 1;

    /// <summary>A picture of a material is read finer than before: so are the holes it cuts.</summary>
    internal void ReadFiner(int material, Picture picture)
    {
        if (_cutBy[material] == picture || _cutByShader[material]) _cutAnew.Add(material);
        _cornersWritten[material]++;
    }

    private int AddPicture(Picture picture)
    {
        // Putting one on the card takes a while, and the first picture of a world may bring hundreds.
        WorkInTurns.MayPause();
        int place;
        if (!picture.View.IsNone) _live.Add(new LivePicture(picture));
        if (_bindless)
        {
            var streamed = Streaming.Takes(picture, _writing != NotWriting);
            var isReady = _readied.Remove(picture, out var readied);
            var texture = streamed ? Streaming.Add(picture) : isReady && readied!.IsWhole ? readied.Texture : PictureStreaming.Texture(_device, picture, 0);
            if (isReady && texture != readied!.Texture) _device.Destroy(readied.Texture);
            if (!streamed) _pictureTextures.Add(picture, texture);
            place = TakePlace(picture, texture);
            if (place < 0)
            {
                Log.Warning($"The texture table of the 3D renderer is full ({_tableSize} textures). {picture.Name} is drawn white.");
                place = _tableSize;
            }
            if (picture.View.IsNone && !isReady) picture.LetGo += _gone.Add;
        }
        else if (_freeLayers.Count == 0 && _layers.Count == MostLayers)
        {
            Log.Warning($"The 3D renderer is limited to {MostLayers} textures on this device. {picture.Name} is drawn white.");
            place = WhitePlace;
            if (picture.View.IsNone) picture.LetGo += _gone.Add;
        }
        else
        {
            // Made on a loading thread, unless the layers have another size by now.
            var layer = picture.Layer is { } ready && ready[0].Length == _layerSide * _layerSide * TexelBytes ? ready : LayerOf(picture, _layerSide);
            picture.Layer = null;
            if (_freeLayers.TryPop(out place))
            {
                (_pictures[place], _layers[place]) = (picture, layer);
                _layersToWrite.Add(place);
            }
            else
            {
                place = _pictures.Count;
                _pictures.Add(picture);
                _layers.Add(layer);
            }
            _layersChanged = true;
            if (picture.View.IsNone) picture.LetGo += _gone.Add;
        }
        picture.Places.Put(this, place);
        return place;
    }

    /// <summary>A picture on its way to the graphics card, that is to take another's place.</summary>
    private sealed class ReadiedPicture(Texture texture)
    {
        public readonly Texture Texture = texture;
        /// <summary>What comes next of it: a level, and the first of its rows not written yet.</summary>
        public int Level, Row;
        public bool IsWhole;
    }

    /// <summary>How much of a picture goes to the graphics card in a frame: about a millisecond's worth. With more, the
    /// frame could come to wait for the card.</summary>
    private const int BytesAFrame = 4 << 20;
    private readonly Dictionary<Picture, ReadiedPicture> _readied = [];

    /// <summary>Puts some of a picture on the graphics card before it takes another's place, so that no frame waits for all of
    /// it; true once all of it is there, or where there is nothing to wait for: a streamed one comes small, and one of the
    /// picture array was made on a loading thread.</summary>
    internal bool MakeReady(Picture picture, long until)
    {
        if (!_bindless || picture.Places.In(this) >= 0 || Streaming.Takes(picture, ofMaterial: true)) return true;
        if (!_readied.TryGetValue(picture, out var readied))
        {
            readied = new ReadiedPicture(_device.CreateTexture(PictureStreaming.DescOf(picture, 0), label: PictureStreaming.CardLabel + picture.Name));
            _readied.Add(picture, readied);
            picture.LetGo += _gone.Add;
            // Room for a large one takes its own time.
            if (System.Diagnostics.Stopwatch.GetTimestamp() >= until) return false;
        }
        // Compressed texels stand in blocks, four rows of them in one.
        var left = BytesAFrame;
        var texelRows = picture.Format is Format.Rgba8UnormSrgb or Format.Rgba8Unorm ? 1 : CompressedBlockSide;
        while (readied.Level < picture.Kept.Count)
        {
            var bytes = picture.Kept[readied.Level];
            var (width, height) = (Math.Max(picture.Width >> readied.Level, 1), Math.Max(picture.Height >> readied.Level, 1));
            var rows = (height + texelRows - 1) / texelRows;
            var rowBytes = bytes.Length / rows;
            var count = Math.Min(Math.Max(left / rowBytes, 1), rows - readied.Row);
            var firstTexel = readied.Row * texelRows;
            _device.WriteTexture(readied.Texture, bytes.Slice(readied.Row * rowBytes, count * rowBytes),
                new TextureRegion((uint)readied.Level, 0, (uint)firstTexel, 0, (uint)width, (uint)Math.Min(count * texelRows, height - firstTexel), 1));
            readied.Row += count;
            left -= count * rowBytes;
            if (readied.Row == rows) (readied.Level, readied.Row) = (readied.Level + 1, 0);
            if (readied.Level < picture.Kept.Count && (left <= 0 || System.Diagnostics.Stopwatch.GetTimestamp() >= until)) return false;
        }
        GC.KeepAlive(picture);
        return readied.IsWhole = true;
    }

    private const int CompressedBlockSide = 4;

    /// <summary>The pictures made ready for the array on this thread, any one, and as many cores, where the device has no
    /// table: made as they are first drawn, a model's would hold the frame up.</summary>
    public void Ready(IReadOnlyList<Picture?> pictures)
    {
        if (_bindless)
        {
            // Read as they were compressed: the files they came from are let go.
            foreach (var picture in pictures)
                if (picture is not null) picture.Source = null;
            return;
        }
        Parallel.ForEach(pictures, BackgroundWork.SharedAlike, picture =>
        {
            if (picture is not null) picture.Layer = LayerOf(picture, _layerSide);
        });
    }

    private const int TexelBytes = 4;

    /// <summary>A picture as a layer of the array: its texels made <paramref name="side"/> across, and their levels.</summary>
    internal static byte[][] LayerOf(Picture picture, int side) =>
        picture.Format is Format.Rgba8UnormSrgb or Format.Rgba8Unorm ? LayerOf(picture.Levels[0], picture.Width, picture.Height, side, UseOf(picture.Format))
        : picture.Source is { } source ? LayerOf(source, picture.Name, picture.IsOfFile, side, UseOf(picture.Format)) : LayerOf(null, 0, 0, side, PictureUse.Colour);

    /// <summary>What a picture kept so is read as: its layer's levels are averaged as its own are.</summary>
    private static PictureUse UseOf(Format format) => format switch
    {
        Format.Bc5RgUnorm => PictureUse.Normal,
        Format.Rgba8Unorm or Format.Bc7RgbaUnorm => PictureUse.Data,
        _ => PictureUse.Colour,
    };

    /// <summary>The layer made of a picture's file, or kept on disk of an earlier run.</summary>
    /// <param name="isOfFile">Whether <paramref name="name"/> is a file's, whose ending says what reads it; a model's own picture is of any name.</param>
    internal static byte[][] LayerOf(byte[] file, string name, bool isOfFile, int side, PictureUse use)
    {
        var path = isOfFile ? name : "";
        return PictureCache.Of(file, $"layer {side} {use}" + PictureFormats.MarkOf(path), inMemory: true, () => LayerOf(file, name, path, side, use)).Levels;
    }

    private static Picture LayerOf(byte[] file, string name, string path, int side, PictureUse use)
    {
        var (texels, width, height) = ((byte[]?)null, 0, 0);
        try
        {
            var decoded = PictureFormats.Decode(path, file);
            (texels, width, height) = (decoded.Pixels, decoded.Width, decoded.Height);
        }
        catch (Exception problem)
        {
            Log.Warning($"{name} could not be loaded into the texture array of the 3D renderer: {problem.Message}");
        }
        return new Picture(side, side, Format.Rgba8UnormSrgb, LayerOf(texels, width, height, side, use));
    }

    private static byte[][] LayerOf(byte[]? texels, int width, int height, int layerSide, PictureUse use)
    {
        // A picture that could not be read, or holds fewer texels than it says, is a white one.
        if (texels is null || texels.Length < width * height * TexelBytes) (texels, width, height) = ([255, 255, 255, 255], 1, 1);
        var levels = new List<byte[]> { PictureLevelsMade.Shrunk(texels, width, height, layerSide, layerSide, use) };
        for (var side = layerSide / 2; side >= 1; side /= 2) levels.Add(PictureLevelsMade.Shrunk(levels[^1], side * 2, side * 2, side, side, use));
        return [.. levels];
    }

    /// <summary>Counts up when pictures moved in the table or left it: a code of a picture kept from before may be another's now.</summary>
    internal int PicturesMoved { get; private set; }

    internal void PictureMoved() => PicturesMoved++;

    /// <summary>A rise each time a material is seen from other sides, or lets rays by, than before: what was gathered for rays
    /// to meet is stale.</summary>
    internal int MeetingRevision { get; private set; }

    /// <summary>A rise each time a material is written: what was drawn with them before is stale.</summary>
    internal int WrittenRevision { get; private set; }

    /// <summary>Whether the table has a material as it is now, its pictures on the GPU.</summary>
    public bool Holds(Material material) => material.Places.In(this) is >= 0 and var place && _revisions[place] == material.Revision;

    /// <summary>Gives a material that is to be drawn soon its place, its pictures put on the GPU first until the time
    /// <paramref name="until"/>, one at least; whether all of it is there. Streamed pictures come small, and so together.</summary>
    public bool Take(Material material, long until)
    {
        if (Streaming.Budget == 0)
            foreach (var handle in (ReadOnlySpan<Handle<Picture>>)
                     [material.Picture, material.MetalRoughPicture, material.MetallicPicture, material.RoughnessPicture, material.NormalPicture, material.OcclusionPicture, material.HeightPicture, material.EmissionPicture,
                      .. material.SurfacePictures.Values])
            {
                if (_resources.Get(handle) is not { } picture || picture.Places.In(this) >= 0) continue;
                AddPicture(picture);
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= until) return false;
            }
        WriteChanged(material.Places.In(this) is >= 0 and var place ? place : AddMaterial(material));
        return true;
    }

    /// <summary>The custom shader a material asks for: its own, or the last good one of it while its text has a mistake.</summary>
    private SurfaceShader3D? AskedOf(int index, Material material)
    {
        if (material.Surface.IsNone) return null;
        if (_resources.Get(material.Surface) is { Problem: null } shader) return shader;
        return _shaderFrom[index] == material.Surface ? _shaders[index] : null;
    }

    private void WriteChanged(int index)
    {
        var material = _materials[index];
        var asked = AskedOf(index, material);
        if (_revisions[index] == material.Revision && ReferenceEquals(_asked[index], asked)) return;
        _revisions[index] = material.Revision;
        if (_valuePlaces.Contains(index)) return;
        var isCut = material.AlphaMode == AlphaMode3D.Mask;
        if (!ReferenceEquals(_asked[index], asked) || _after[index] != material.DrawnAfter || _isCut[index] != isCut) _shadersChanged = true;
        (_asked[index], _after[index], _isCut[index]) = (asked, material.DrawnAfter, isCut);
        WriteNow(index);
    }

    private void WriteNow(int index)
    {
        var material = _materials[index];
        WrittenRevision++;
        if (_meetings[index] != (material.AlphaMode, material.Cull))
        {
            _meetings[index] = (material.AlphaMode, material.Cull);
            MeetingRevision++;
        }
        _writing = index;
        var (before, drawn) = (_shaders[index], DrawnWith(index));
        _shaders[index] = drawn;
        if (drawn is not null && ReferenceEquals(drawn, _asked[index])) _shaderFrom[index] = material.Surface;
        // What it was drawn with need not be compiled in any more.
        if (!ReferenceEquals(before, drawn) && CutsHoles(index, before)) _shadersChanged = true;
        var wasCutByShader = _cutByShader[index];
        _cutByShader[index] = IsCutBy(index, drawn);
        Write(index, material);
        _writing = NotWriting;
        _drawnChanged |= before is not null || drawn is not null;
        _cornersWritten[index]++;
        if (!ReferenceEquals(before, drawn) && (before is { MovesCorners: true } || drawn is { MovesCorners: true })) _movedOtherwise.Add(index);
        // Its shader may have cut by any of what was written.
        if (wasCutByShader || _cutByShader[index]) _cutAnew.Add(index);
        var cutBy = material.AlphaMode == AlphaMode3D.Mask ? _resources.Get(material.Picture) : null;
        if (cutBy == _cutBy[index]) return;
        _cutBy[index] = cutBy;
        if (material.AlphaMode == AlphaMode3D.Mask) _cutAnew.Add(index);
    }

    /// <summary>The pictures let go of since the last frame leave the GPU, once no frame in flight reads them; what drew
    /// with them is written again without.</summary>
    private void DropGone()
    {
        if (_gone.Count == 0) return;
        foreach (var picture in _gone)
        {
            picture.LetGo -= _gone.Add;
            // Let go of twice since the last frame: it has left already.
            var place = picture.Places.In(this);
            if (_readied.Remove(picture, out var readied)) _device.Destroy(readied.Texture);
            if (place < 0) continue;
            if (!_bindless)
            {
                // Its layer is the next picture's, written in order after the frames that read it.
                if (place != WhitePlace) _freeLayers.Push(place);
                _pictures[place] = _pictures[WhitePlace];
                picture.Places.Forget(this);
                continue;
            }
            var texture = _pictureTextures.Remove(picture, out var whole) ? whole : Streaming.Remove(picture);
            _dropping.Add(texture);
            Leave(picture);
            if (place < _pictures.Count) _pictures[place] = _pictures[0];
            picture.Places.Forget(this);
        }
        _gone.Clear();
        PictureMoved();
        for (var index = 0; index < _materials.Count; index++) Rewrite(index);
    }

    /// <summary>Writes the materials added or changed since the last frame, and those whose pictures move as they are at
    /// <paramref name="seconds"/>, for <see cref="Send"/>.</summary>
    public void Update(float seconds)
    {
        Streaming.Update();
        DropGone();
        Animate(seconds);
        if (_awaiting.Count > 0)
            _awaiting.RemoveWhere(late =>
            {
                if (_resources.StateOf(late.Picture) is ResourceState.Loading or ResourceState.Failed) return false;
                Rewrite(late.Material);
                return true;
            });
        // One whose shader has many numbers takes a place more as it is written.
        for (var index = 0; index < _materials.Count; index++) WriteChanged(index);
    }

    /// <summary>Hands the GPU what was written since it was last, and the array of pictures again if it grew.</summary>
    public void Send()
    {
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
        if (_layersChanged || _pictureLayers.Grows) WriteLayers();
    }

    /// <summary>A picture as the lit passes find it, added to the table the first time: its place times eight plus its
    /// sampler, or -1 for none.</summary>
    public float CodeOf(Handle<Picture> handle) => PictureCode(handle);

    /// <summary>The array's layers written again where pictures were added since: a light's cookie, say.</summary>
    public void WritePictures()
    {
        if (_layersChanged) WriteLayers();
    }

    /// <summary>A picture's code, read with its own sampling and the sampling <paramref name="also"/> says: a ramp's
    /// ends are never wrapped into each other.</summary>
    private float PictureCode(Handle<Picture> handle, PictureSampling also = 0)
    {
        if (Written(handle) is not { } picture) return NoPicture;
        return PictureOf(handle) * SamplerKinds + (int)(picture.Sampling | also);
    }

    /// <summary>The code of one number of a picture, in <paramref name="channel"/> of it.</summary>
    private float NumberCode(Handle<Picture> handle, PictureChannel channel) => PictureCode(handle) is >= 0 and var code ? code * ChannelsPerCode + (int)channel : NoPicture;

    /// <summary>How many texels a picture is across and down for the shaders: all alike where they are the layers of one array.</summary>
    private (int Width, int Height) SizeOf(Handle<Picture> handle) =>
        handle.IsNone ? (1, 1) : !_bindless ? (_layerSide, _layerSide) : _resources.Get(handle) is { } picture ? (picture.Width, picture.Height) : (1, 1);

    private const PictureSampling Clamped = PictureSampling.ClampU | PictureSampling.ClampV;

    private static MaterialFeatures FeaturesOf(Material material, bool hasShader)
    {
        var features = MaterialFeatures.None;
        if (material.AlphaMode == AlphaMode3D.Mask) features |= MaterialFeatures.Masked;
        if (material.Unlit) features |= MaterialFeatures.Unlit;
        if (material.Shading == Shading3D.Standard)
        {
            if (material.Clearcoat > 0) features |= MaterialFeatures.Clearcoat;
            if (material.SheenColor != Vector3.Zero) features |= MaterialFeatures.Sheen;
            if (material.Transmission > 0) features |= MaterialFeatures.Transmission;
            if (material.Transmission > 0 && material.Thickness > 0) features |= MaterialFeatures.Volume;
            if (material.Specular != 1 || material.SpecularColor != Vector3.One || !material.SpecularPicture.IsNone || !material.SpecularColorPicture.IsNone)
                features |= MaterialFeatures.Specular;
            if (material.Iridescence > 0) features |= MaterialFeatures.Iridescence;
            if (material.Anisotropy != 0) features |= MaterialFeatures.Anisotropy;
            if (material.Dispersion != 0) features |= MaterialFeatures.Dispersion;
            if (material.Subsurface > 0) features |= MaterialFeatures.Subsurface;
        }
        if (material.DiffuseTransmission > 0 && material.Shading is Shading3D.Standard or Shading3D.Openpbr) features |= MaterialFeatures.Translucent;
        if (material.Toon is not null) features |= MaterialFeatures.Toon;
        else if (material.OpenPbr is { } open)
        {
            features |= MaterialFeatures.OpenPbr;
            if (open.CoatWeight > 0 || open.FuzzWeight > 0 || open.ThinFilmWeight > 0 || open.SpecularRoughnessAnisotropy > 0
                || open.TransmissionWeight > 0 || open.SubsurfaceWeight > 0) features |= MaterialFeatures.OpenPbrLayers;
            if (open.TransmissionWeight > 0) features |= MaterialFeatures.Transmission;
            if (open.SubsurfaceWeight > 0 && !open.GeometryThinWalled) features |= MaterialFeatures.Subsurface;
            if (open.SubsurfaceWeight > 0 && open.GeometryThinWalled) features |= MaterialFeatures.Translucent;
        }
        if (material.AlphaMode == AlphaMode3D.Blend)
            features |= material.Transparency == Transparency3D.WeightedBlended ? MaterialFeatures.WeightedBlend : MaterialFeatures.Blend;
        if (!material.NormalPicture.IsNone) features |= MaterialFeatures.NormalMap;
        if (!material.OcclusionPicture.IsNone) features |= MaterialFeatures.OcclusionMap;
        if (!material.BentNormalPicture.IsNone) features |= MaterialFeatures.BentNormals;
        if (hasShader) features |= MaterialFeatures.Custom;
        else if (!material.HeightPicture.IsNone && material.ReliefDepth > 0 && material.Toon is null) features |= MaterialFeatures.Relief;
        return features;
    }

    private void Write(int index, Material material)
    {
        var sampling = material.Picture.IsNone ? 0 : (int)(_resources.Get(material.Picture)?.Sampling ?? 0);
        var metal = material.MetallicPicture.IsNone ? NumberCode(material.MetalRoughPicture, PictureChannel.Blue) : NumberCode(material.MetallicPicture, material.MetallicChannel);
        var rough = material.RoughnessPicture.IsNone ? NumberCode(material.MetalRoughPicture, PictureChannel.Green) : NumberCode(material.RoughnessPicture, material.RoughnessChannel);
        var shader = _shaders[index];
        var valuesAt = PlaceForValues(index, shader);
        var features = FeaturesOf(material, shader is { SaysSurface: true });
        // A solid surface has its shader run before it is shaded; what is drawn after is compiled with those it asks for.
        Features |= features & ~MaterialFeatures.Custom | (_after[index] && _asked[index] is { SaysSurface: true } ? MaterialFeatures.Custom : 0);
        NoteAfterKind(index, features);
        var texels = TexelsOf(index);
        // Below nought, it is for the shader's own ALPHA, and past one for a soft edge (cut-out.fxs).
        var cutoff = material.AlphaMode != AlphaMode3D.Mask ? 0 : (material.SoftEdges ? SoftCutoff : 0) + material.AlphaCutoff;
        if (_cutByShader[index]) cutoff = -cutoff;
        texels.Put(MaterialTexel.Color, material.Color.X, material.Color.Y, material.Color.Z, material.Color.W);
        texels.Put(MaterialTexel.Details, PictureOf(material.Picture) * SamplerKinds + sampling, rough, cutoff, (float)features);
        texels.Put(MaterialTexel.Metal, material.Metallic, material.Roughness, metal, PictureCode(material.NormalPicture));
        texels.Put(MaterialTexel.Maps, material.NormalScale, material.OcclusionStrength, NumberCode(material.OcclusionPicture, material.OcclusionChannel), PictureCode(material.EmissionPicture));
        texels.Put(MaterialTexel.Emission, material.Emission.X, material.Emission.Y, material.Emission.Z, material.Ior);
        texels.Put(MaterialTexel.Specular, material.Specular, material.SpecularColor.X, material.SpecularColor.Y, material.SpecularColor.Z);
        texels.Put(MaterialTexel.Coat, NumberCode(material.SpecularPicture, material.SpecularChannel), PictureCode(material.SpecularColorPicture), material.Clearcoat, material.ClearcoatRoughness);
        texels.Put(MaterialTexel.CoatMaps, NumberCode(material.ClearcoatPicture, material.ClearcoatChannel), NumberCode(material.ClearcoatRoughnessPicture, material.ClearcoatRoughnessChannel), PictureCode(material.ClearcoatNormalPicture),
            material.ClearcoatNormalScale);
        texels.Put(MaterialTexel.Sheen, material.SheenColor.X, material.SheenColor.Y, material.SheenColor.Z, material.SheenRoughness);
        texels.Put(MaterialTexel.SheenMaps, PictureCode(material.SheenColorPicture), NumberCode(material.SheenRoughnessPicture, material.SheenRoughnessChannel), material.Transmission,
            NumberCode(material.TransmissionPicture, material.TransmissionChannel));
        texels.Put(MaterialTexel.Attenuation, material.AttenuationColor.X, material.AttenuationColor.Y, material.AttenuationColor.Z, material.AttenuationDistance);
        texels.Put(MaterialTexel.Thickness, material.Thickness, NumberCode(material.ThicknessPicture, material.ThicknessChannel), material.Iridescence, material.IridescenceIor);
        texels.Put(MaterialTexel.Film, material.IridescenceThicknessMinimum, material.IridescenceThicknessMaximum, NumberCode(material.IridescencePicture, material.IridescenceChannel),
            NumberCode(material.IridescenceThicknessPicture, material.IridescenceThicknessChannel));
        texels.Put(MaterialTexel.Anisotropy, material.Anisotropy, material.AnisotropyRotation, PictureCode(material.AnisotropyPicture), material.Dispersion);
        texels.Put(MaterialTexel.Placing, material.PictureOffset.X, material.PictureOffset.Y, material.PictureScale.X, material.PictureScale.Y);
        texels.Put(MaterialTexel.Turn, material.PictureRotation, material.Reactive, PictureCode(material.BentNormalPicture), Moves(material) ? 1 : 0);
        var (acrossHeights, downHeights) = SizeOf(material.HeightPicture);
        texels.Put(MaterialTexel.Relief, NumberCode(material.HeightPicture, material.HeightChannel), material.ReliefDepth, acrossHeights, downHeights);
        var (acrossHoles, downHoles) = SizeOf(material.Picture);
        texels.Put(MaterialTexel.Cut, acrossHoles, downHoles, 0, 0);
        SetMoving(index, material);
        WriteScattering(texels, index, material, (features & MaterialFeatures.Subsurface) != 0);
        if (material.Toon is { } toon) WriteToon(texels, toon);
        else if (material.OpenPbr is { } open) WriteOpenPbr(texels, material, open);
        WriteSurface(texels, material, shader, valuesAt, valuesAt == index ? texels : TexelsOf(valuesAt));
        Changed(index);
        if (valuesAt != index) Changed(valuesAt);
    }

    private Span<float> TexelsOf(int index) => new(_texels, index * TexelsPerMaterial * FloatsPerTexel, TexelsPerMaterial * FloatsPerTexel);

    private void Changed(int index)
    {
        _changedFrom = Math.Min(_changedFrom, index);
        _changedTo = Math.Max(_changedTo, index + 1);
    }

    /// <summary>The materials whose pictures move with time.</summary>
    private readonly SortedSet<int> _moving = [];
    private float _seconds;

    /// <summary>The alpha-tested materials whose holes move, with their pictures or by their shader.</summary>
    private readonly HashSet<int> _movingHoles = [];

    internal bool CutOutsMove => _movingHoles.Count > 0;
    internal bool MovesCutOut(int index) => _movingHoles.Contains(index);

    private static bool Moves(Material material) =>
        material.Toon is { } toon && (toon.UvAnimationScrollXSpeed != 0 || toon.UvAnimationScrollYSpeed != 0 || toon.UvAnimationRotationSpeed != 0);

    private void SetMoving(int index, Material material)
    {
        if (Moves(material)) _moving.Add(index);
        else _moving.Remove(index);
        if (material.AlphaMode == AlphaMode3D.Mask && (Moves(material) || _cutByShader[index] && _shaders[index]!.MovesHoles)) _movingHoles.Add(index);
        else _movingHoles.Remove(index);
    }

    /// <summary>The moving pictures of every such material put where they are at <paramref name="seconds"/>: reckoned here,
    /// so that every pass that reads them finds them in one place.</summary>
    private void Animate(float seconds)
    {
        if (seconds == _seconds) return;
        _seconds = seconds;
        foreach (var index in _moving)
        {
            WriteAnimation(TexelsOf(index), _materials[index].Toon!);
            Changed(index);
            WrittenRevision++;
            _cornersWritten[index]++;
        }
    }

    private void WriteAnimation(Span<float> texels, ToonSurface toon) =>
        texels.Put(MaterialTexel.ToonAnimation, toon.UvAnimationScrollXSpeed * _seconds, toon.UvAnimationScrollYSpeed * _seconds,
            toon.UvAnimationRotationSpeed * _seconds, (float)toon.Part);

    /// <summary>The subsurface weight, picture and profile slot and which model draws it; the
    /// subsurface colour (or less than nought for the base colour) and how a blend is laid; diffuse transmission; how
    /// far light goes under the surface and how thick it is for light from behind.</summary>
    private void WriteScattering(Span<float> texels, int index, Material material, bool scatters)
    {
        var open = material.OpenPbr;
        var slot = -1f;
        var radius = Vector3.Max(open is null ? material.SubsurfaceRadius : open.SubsurfaceRadius * open.SubsurfaceRadiusScale, new Vector3(Least.Length));
        if (scatters) slot = ProfileSlot(index, new Vector4(radius, material.Reactive));
        texels.Put(MaterialTexel.Reach, radius.X, radius.Y, radius.Z, MathF.Max(material.Thickness, 0));
        var weight = open is null ? material.Subsurface : open.SubsurfaceWeight;
        var colour = open is null ? new Vector3(-1) : open.SubsurfaceColor;
        texels.Put(MaterialTexel.Subsurface, weight, NumberCode(material.SubsurfacePicture, material.SubsurfaceChannel), slot, open is null ? 0 : 1);
        texels.Put(MaterialTexel.SubsurfaceColor, colour.X, colour.Y, colour.Z, (float)material.Transparency);
        var through = material.DiffuseTransmissionColor;
        var translucent = open is { GeometryThinWalled: true } ? open.SubsurfaceWeight * 0.5f : material.DiffuseTransmission;
        texels.Put(MaterialTexel.Through, translucent, through.X, through.Y, through.Z);
        texels.Put(MaterialTexel.ThroughMaps, NumberCode(material.DiffuseTransmissionPicture, material.DiffuseTransmissionChannel), PictureCode(material.DiffuseTransmissionColorPicture), -1, 0);
    }

    /// <summary>The subsurface profile slot the material at <paramref name="index"/> keeps, taken the first time.</summary>
    private int ProfileSlot(int index, Vector4 profile)
    {
        if (!_profileSlots.TryGetValue(index, out var slot))
        {
            slot = Profiles.Count;
            Profiles.Add(profile);
            _profileSlots[index] = slot;
            ProfilesRevision++;
        }
        else if (Profiles[slot] != profile)
        {
            Profiles[slot] = profile;
            ProfilesRevision++;
        }
        return slot;
    }

    /// <summary>A place among the materials for the numbers of a shader that find no room after its pictures in the material's own texels, by the
    /// material; and those given back.</summary>
    private readonly Dictionary<int, int> _valuesOf = [];
    private readonly HashSet<int> _valuePlaces = [];
    private readonly Stack<int> _freeValuePlaces = new();

    /// <summary>The material whose texels have the shader's numbers: itself where they find room.</summary>
    private int PlaceForValues(int index, SurfaceShader3D? shader)
    {
        const int Room = TexelsPerMaterial - MaterialTexel.SurfaceValues;
        var hasPlace = _valuesOf.TryGetValue(index, out var place);
        if (shader is null || shader.Pictures.Count + shader.ValueTexels <= Room)
        {
            if (!hasPlace) return index;
            _valuesOf.Remove(index);
            _freeValuePlaces.Push(place);
            return index;
        }
        if (hasPlace) return place;
        if (!_freeValuePlaces.TryPop(out place))
        {
            place = AddMaterial(new Material { Name = "numbers of a surface shader" });
            _valuePlaces.Add(place);
        }
        return _valuesOf[index] = place;
    }

    /// <summary>Which custom surface shader says what the material is (nought: none), whether it writes the normal map's texel, and where its numbers are;
    /// then its pictures, each its code or what stands for it and its size, and its numbers as its uniform block lays them out, the material's own or
    /// else the shader's defaults, whole numbers rounded.</summary>
    /// <param name="valueTexels">The texels of the material that has the numbers, which may be another.</param>
    private void WriteSurface(Span<float> texels, Material material, SurfaceShader3D? surface, int valuesAt, Span<float> valueTexels)
    {
        if (surface is null)
        {
            texels.Put(MaterialTexel.Surface, 0, 0, 0, 0);
            return;
        }
        var firstValue = valueTexels == texels ? MaterialTexel.SurfaceValues + surface.Pictures.Count : 0;
        texels.Put(MaterialTexel.Surface, surface.SaysSurface ? surface.Number : 0, surface.WritesNormalMap ? 1 : 0, valuesAt, firstValue);
        for (var index = 0; index < surface.Pictures.Count; index++)
        {
            var picture = surface.Pictures[index];
            var given = GivenOf(material.SurfacePictures, picture.Name, picture.Hints, default);
            var code = PictureCode(given);
            var (width, height) = SizeOf(given);
            texels.Put(MaterialTexel.SurfaceValues + index, code < 0 ? NoPicture - (int)picture.StandIn : code, width, height, 0);
        }
        var values = valueTexels.Slice(firstValue * FloatsPerTexel, surface.ValueTexels * FloatsPerTexel);
        values.Clear();
        foreach (var value in surface.Values)
        {
            var given = GivenOf(material.SurfaceValues, value.Name, value.Hints, value.Default);
            for (var lane = 0; lane < value.Count; lane++) values[(int)value.Offset / sizeof(float) + lane] = value.IsWhole ? MathF.Round(given[lane]) : given[lane];
        }
    }

    /// <summary>What a material gives by a name of its shader's, or by one it had before.</summary>
    private static T GivenOf<T>(Dictionary<string, T> given, string name, FieldHints hints, T otherwise)
    {
        if (given.TryGetValue(name, out var found)) return found;
        foreach (var former in hints.Get<FormerNameAttribute>()?.Names ?? [])
            if (given.TryGetValue(former, out found)) return found;
        return otherwise;
    }

    /// <summary>OpenPBR's numbers, a few worked out once here, and its pictures' codes.</summary>
    private void WriteOpenPbr(Span<float> texels, Material material, OpenPbrSurface open)
    {
        var coatWeight = Math.Clamp(open.CoatWeight, 0, 1);
        var coatIor = MathF.Max(open.CoatIor, 1);
        var (specular, coat, fuzz) = (open.SpecularColor, open.CoatColor, open.FuzzColor);
        var (through, scatter) = (open.TransmissionColor, open.TransmissionScatter);
        texels.Put(MaterialTexel.OpenBase, Math.Clamp(open.BaseWeight, 0, 1), Math.Clamp(open.BaseDiffuseRoughness, 0, 1), MathF.Max(open.SpecularWeight, 0),
            Math.Clamp(open.SpecularRoughnessAnisotropy, 0, 1));
        texels.Put(MaterialTexel.OpenSpecular, specular.X, specular.Y, specular.Z, coatWeight);
        texels.Put(MaterialTexel.OpenCoat, coat.X, coat.Y, coat.Z, Math.Clamp(open.CoatRoughness, 0, 1));
        texels.Put(MaterialTexel.OpenCoatMore, Math.Clamp(open.CoatRoughnessAnisotropy, 0, 1), coatIor, Math.Clamp(open.CoatDarkening, 0, 1), CoatInternalReflection(coatIor));
        texels.Put(MaterialTexel.OpenFuzz, fuzz.X, fuzz.Y, fuzz.Z, Math.Clamp(open.FuzzWeight, 0, 1));
        texels.Put(MaterialTexel.OpenFilm, Math.Clamp(open.FuzzRoughness, 0.01f, 1), Math.Clamp(open.ThinFilmWeight, 0, 1), MathF.Max(open.ThinFilmThickness, 0) * NanometresPerMicrometre,
            MathF.Max(open.ThinFilmIor, 1));
        texels.Put(MaterialTexel.OpenTransmission, through.X, through.Y, through.Z, Math.Clamp(open.TransmissionWeight, 0, 1));
        texels.Put(MaterialTexel.OpenMedium, MathF.Max(open.TransmissionDepth, 0), Math.Clamp(open.TransmissionDispersionScale, 0, 1),
            MathF.Max(open.TransmissionDispersionAbbeNumber, 1), Math.Clamp(open.TransmissionScatterAnisotropy, -1, 1));
        texels.Put(MaterialTexel.OpenScatter, scatter.X, scatter.Y, scatter.Z, open.GeometryThinWalled ? 1 : 0);
        texels.Put(MaterialTexel.OpenTurn, open.GeometryTangentRotation, Math.Clamp(open.SubsurfaceScatterAnisotropy, -1, 1), 0, 0);
        var codes = texels.Slice(MaterialTexel.OpenMaps * FloatsPerTexel, ThreadGroups.For(OpenPbrSurface.MapCount, ChannelsPerCode) * FloatsPerTexel);
        codes.Fill(NoPicture);
        for (var input = 0; input < OpenPbrSurface.MapCount; input++)
        {
            var map = open.Maps[input];
            if (map.IsNone) continue;
            codes[input] = NumberCode(map.Picture, map.Channel);
        }
    }

    /// <summary>MToon's numbers and pictures and the toon extras', in place of OpenPBR's, which a toon
    /// material has none of.</summary>
    private void WriteToon(Span<float> texels, ToonSurface toon)
    {
        var (shade, matcap, rim, outline) = (toon.ShadeColor, toon.MatcapColor, toon.ParametricRimColor, toon.OutlineColor);
        var (highlight, ring, line) = (toon.HighlightColor, toon.AngelRingColor, toon.InnerLineColor);
        texels.Put(MaterialTexel.ToonShade, shade.X, shade.Y, shade.Z, PictureCode(toon.ShadeMultiplyPicture));
        texels.Put(MaterialTexel.ToonShift, Math.Clamp(toon.ShadingShift, -1, 1), NumberCode(toon.ShadingShiftPicture, toon.ShadingShiftChannel), toon.ShadingShiftPictureScale,
            Math.Clamp(toon.ShadingToony, 0, 1));
        texels.Put(MaterialTexel.ToonRim, Math.Clamp(toon.GiEqualization, 0, 1), PictureCode(toon.MatcapPicture), PictureCode(toon.RimMultiplyPicture),
            Math.Clamp(toon.RimLightingMix, 0, 1));
        texels.Put(MaterialTexel.ToonMatcap, matcap.X, matcap.Y, matcap.Z, MathF.Max(toon.ParametricRimFresnelPower, 0));
        texels.Put(MaterialTexel.ToonRimColor, rim.X, rim.Y, rim.Z, toon.ParametricRimLift);
        texels.Put(MaterialTexel.ToonOutline, toon.Outlined ? (float)toon.OutlineWidthMode : 0, MathF.Max(toon.OutlineWidth, 0), NumberCode(toon.OutlineWidthPicture, toon.OutlineWidthChannel),
            Math.Clamp(toon.OutlineLightingMix, 0, 1));
        texels.Put(MaterialTexel.ToonOutlineColor, outline.X, outline.Y, outline.Z, NumberCode(toon.UvAnimationMaskPicture, toon.UvAnimationMaskChannel));
        WriteAnimation(texels, toon);
        texels.Put(MaterialTexel.ToonMaps, PictureCode(toon.RampPicture, Clamped), PictureCode(toon.NightRampPicture, Clamped), PictureCode(toon.ControlPicture),
            NumberCode(toon.FaceShadowPicture, toon.FaceShadowChannel));
        texels.Put(MaterialTexel.ToonHighlight, highlight.X, highlight.Y, highlight.Z, MathF.Max(toon.HighlightGloss, 1));
        texels.Put(MaterialTexel.ToonRing, ring.X, ring.Y, ring.Z, MathF.Max(toon.AngelRingGloss, 1));
        texels.Put(MaterialTexel.ToonLine, line.X, line.Y, line.Z, toon.HairHighlightShift);
        texels.Put(MaterialTexel.ToonFace, MathF.Max(toon.FaceShadowSoftness, Least.Near), toon.StrandsAlongV ? 1 : 0, 0, 0);
    }

    /// <summary>How much of what leaves the base comes back from inside the coat (OpenPBR's internal diffuse reflection
    /// coefficient), as MaterialX estimates it: one less what the coat lets through face on over its IOR squared.</summary>
    private static float CoatInternalReflection(float coatIor)
    {
        var reflects = (coatIor - 1) / (coatIor + 1);
        return 1 - (1 - reflects * reflects) / (coatIor * coatIor);
    }

    private void WriteLayers()
    {
        _layersChanged = false;
        _pictureLayers.Write(_layersToWrite);
    }

    public void Dispose()
    {
        // The table's places may be another table's as soon as it is gone: no frame may be reading them.
        if (_bindless) WaitForFrames();
        Streaming.Dispose();
        // The pictures and the materials stay, for another renderer to take in, and know this one no more.
        foreach (var picture in _pictureTextures.Keys.Concat(_pictures))
        {
            picture.LetGo -= _gone.Add;
            picture.Places.Forget(this);
        }
        foreach (var material in _materials) material.Places.Forget(this);
        foreach (var view in _viewPictures.Values) _resources.Release(view);
        _outgrown.LetAllGo();
        foreach (var texture in _pictureTextures.Values) _device.Destroy(texture);
        foreach (var (picture, readied) in _readied)
        {
            picture.LetGo -= _gone.Add;
            _device.Destroy(readied.Texture);
        }
        _pictureLayers.Dispose();
        if (!_white.IsNone) _device.Destroy(_white);
        foreach (var live in _live)
            if (!live.Copy.IsNone) _device.Destroy(live.Copy);
        _dropping.LetAllGo();
        if (_bindless) _device.Destroy(Table);
        _device.Destroy(MaterialTexture);
        foreach (var sampler in _samplers) _device.Destroy(sampler);
    }

    /// <summary>Waits until no frame reads the table any more. A graphics card that stopped reads nothing either, and is no reason not to close: the log says it.</summary>
    private void WaitForFrames()
    {
        string? stopped = null;
        try
        {
            _device.Wait(_device.SubmitTo(Queue.Graphics, new CommandList(capacity: 1)));
            // One of Direct3D's that is not watched takes what it is given as if its card still went.
            if (StoppedCard.IsOf(_device)) stopped = _device.Diagnostics;
        }
        catch (RhiException refused)
        {
            stopped = refused.Message;
        }
        if (stopped is not null) Log.Warning($"The 3D renderer closed without the graphics card: {stopped}");
    }
}
