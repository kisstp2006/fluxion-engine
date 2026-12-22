// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>How the frame culls meshlets and draws them: task and mesh shaders where the GPU has them, or a compute
/// pass that writes their triangles' indices and indirect draws of them.</summary>
public enum GeometryPath3D { Compute, MeshShaders }

/// <summary>What the last frame's culling did, read back from the GPU when asked, and how long the GPU took over the
/// culling, the prepass and the depth pyramid together, and over the whole frame.</summary>
public readonly record struct Renderer3DStats(
    int Instances, int InstancesTested, int InstancesSeen, int InstancesSeenLate,
    int MeshletsTested, int MeshletsSeen, int OutsideFrustum, int FacingAway, int TooSmall, int Hidden,
    int Clusters, int Triangles, int Overflow, double CullingMilliseconds, double FrameMilliseconds);

/// <summary>How the picture is written: eight bits a channel through sRGB's curve, or for an HDR screen, scRGB's linear
/// half floats or HDR10's PQ in Rec. 2020, into a target of <see cref="Format.Rgba16Float"/> or
/// <see cref="Format.Rgb10A2Unorm"/>.</summary>
public enum Output3D : byte { Sdr, ScRgb, Hdr10 }

/// <summary>Draws a 3D world. Each frame the instances that changed are written; bent meshes are bent on the compute
/// queue; every instance is culled against the frustum and last frame's depth pyramid, the meshlets of those seen the
/// same way and by the way they face and how small they are, and what is left is drawn into depth, normals and motion.
/// The pyramid is built from that, what the first phase hid is culled again against it and drawn too, and the pyramid
/// is built again for the next frame. The lights are binned by depth and by tiles of the screen, the meshlets drawn are
/// lit into half floats of exposed light (or drawn as a debug view), gathered over frames by temporal antialiasing,
/// metered for the next frame's exposure, exposed locally and brought into the picture by a tone curve. Both drawing
/// paths cull with the same tests.</summary>
public sealed class SceneRenderer3D : RenderLayer, IDisposable
{
    private const int UniformSlot = 256;
    private const int InstanceSlots = 2, ArgumentSlots = 6, MeshletSlots = 4;
    private const int ArgumentsSlot = InstanceSlots, MeshletsSlot = ArgumentsSlot + ArgumentSlots;
    private const int PassSlotCount = MeshletsSlot + MeshletSlots;
    private const int StagesPerPhase = 3;
    private const int UniformBytes = ViewBlock.Size + PassSlotCount * UniformSlot;
    private const int LightingOffset = (UniformBytes + UniformSlot - 1) / UniformSlot * UniformSlot;
    private const int UniformBufferBytes = LightingOffset + LightingBlock.Size;
    private const uint GroupSize = 64, PyramidGroup = 8;
    private const uint AfterInstances = 0, AfterMeshlets = 1, AfterEmission = 2;
    private const uint ItemsAtLeast = 4096, InstancesAtLeast = 1024, ClustersAtLeast = 1 << 14;
    private const uint ClusterLimit = 1 << 21, VertexLimit = 1 << 22, IndexLimit = 1 << 23;
    private const uint RegionCount = 4, KindCount = 2;
    private const uint WorkItemBytes = 16, ClusterBytes = 16, ClusterVertexStride = 52;
    /// <summary>The GPU timing marks a frame puts down, which <see cref="ReadStats"/> reads: a second eye puts down the same
    /// ones after the first eye's, so a frame of two eyes keeps the second eye's. For <see cref="TryReadStereoMilliseconds"/>
    /// the first eye of two also puts down its start and its picture's end as its own, and before its graph's first pass
    /// where the frame starts, and the second eye after its graph's last pass where the frame ends; the passes are timed
    /// after them.</summary>
    internal const uint MarkStart = 0, MarkCulled = 1, MarkShaded = 2, MarkFirstEyeStart = 3, MarkFirstEyeShaded = 4, MarkFrameStart = 5, MarkFrameEnd = 6,
        MarkFirstPass = 7;
    /// <summary>The marks <see cref="TryReadStereoMilliseconds"/> needs.</summary>
    private const uint StereoMarks = 1u << (int)MarkStart | 1u << (int)MarkShaded | 1u << (int)MarkFirstEyeStart | 1u << (int)MarkFirstEyeShaded
        | 1u << (int)MarkFrameStart | 1u << (int)MarkFrameEnd;
    private const double NanosecondsPerMillisecond = 1e6;
    private const Format DepthFormat = Format.Depth32Float, PrepassFormat = Format.Rgba16Float, PyramidFormat = Format.R32Float;
    private const Format LightFormat = Format.Rgba16Float, HistoryDepthFormat = Format.R32Float, HistoryToonFormat = Format.R32Float, StateFormat = Format.Rgba32Float;
    // The texture and uniform slots the lit passes read, as lighting.fxs, lights.fxs and brdf.fxs name them.
    private const uint SlotLighting = 2, SlotMaterials = 1, SlotLights = 3, SlotTiles = 4, SlotBins = 5, SlotTables = 6;
    private const uint SlotMeshDecals = 7, SlotExposure = 9, SlotColourPyramid = 14, SlotSheets = 15;
    /// <summary>The colour pyramid's most levels, the first at half the picture's size: the last blurs the frame over
    /// 2^7 pixels, as far as a rough surface that lets light through blurs what is behind it (transparent-draw.fxs).</summary>
    private const uint ColourPyramidLevels = 7;
    /// <summary>The bytes of a texel of <see cref="ScreenGi3D.SurfaceFormat"/> and of
    /// <see cref="LightFormat"/>.</summary>
    private const int SurfaceBytes = 4, LightBytes = 8;
    /// <summary>What weighted blending keeps of what is behind: one channel.</summary>
    private const Format RevealFormat = Format.R16Float;
    /// <summary>The seconds after which the shaders' clock begins again: an hour, kept to the millisecond by a float.</summary>
    private const double ClockSeconds = 3600;
    /// <summary>The subsurface pass's tiles' side in pixels, and the words of an indirect draw's arguments.</summary>
    private const uint SubsurfaceTileSide = 8, SubsurfaceDrawWords = 4;
    private const uint DepthBins = 512, TilePixels = 16, LightsPerTileTexel = 64, LocalCellPixels = 32, LocalDepth = 16, HistogramBins = 256;
    private const uint ImageGroup = 8, HistogramGroup = 16, LocalBlurGroup = 4;
    /// <summary>How much FSR sharpens what it gathers, from 0 to 1.</summary>
    private const float FsrSharpness = 0.2f;
    /// <summary>The pixels across and down each thread of the histogram counts.</summary>
    private const uint HistogramPixels = 2;
    /// <summary>The stops local exposure's grid spans, from 2^-12 of the exposed light up.</summary>
    private const float LocalStops = 20;
    /// <summary>The least of each new frame a settled history takes, and the frames counted at most.</summary>
    private const float LeastCurrentShare = 0.1f;
    private const int MostTemporalFrames = 1024;
    /// <summary>The frames the view holds still before temporal antialiasing's box opens to every colour around, and
    /// as many again to open it: by then the history keeps no trail of the move.</summary>
    private const int StillFramesBeforeOpening = 8;
    private const float StartingEv100 = 10;
    /// <summary>tone.fxs's eight-bit outputs past <see cref="Output3D"/>'s: linear values into a target that encodes them
    /// as sRGB, and linear values kept as they are, in an eye's linear image.</summary>
    private const float ToneIntoSrgb = 3, ToneLinear = 4;
    /// <summary>The lighting block's flag past the kinds of light: local exposure is on; a headset's lens hides tiles of
    /// the eye drawn (LensMask3D).</summary>
    private const uint LocalExposureFlag = 8, SkyFlag = 32, MeshDecalsFlag = 128, StampsFlag = 256, TemporalFlag = 512, LensFlag = 1024;

    /// <summary>The prepass keeps the nearest (depth is reversed); shading draws only where the prepass left the same
    /// depth; the overdraw view adds up every layer.</summary>
    private static readonly DepthState Prepass = new(true, true, Compare.Greater);
    private static readonly DepthState Shading = new(true, false, Compare.Equal);
    private static readonly DepthState Everything = new(false, false);
    /// <summary>What is drawn after the opaque surfaces is drawn where it is in front of them, and hides nothing after it.</summary>
    private static readonly DepthState InFront = new(true, false, Compare.Greater);
    private static readonly DepthState CutInFront = new(true, true, Compare.Greater);
    /// <summary>What is drawn into the depth replaces what was there.</summary>
    internal static readonly DepthState Overwrite = new(true, true, Compare.Always);
    /// <summary>How far round it, in drawn pixels, a pixel's picture reads the frame through each pass that reads round
    /// it, each with a pixel for its filter: the temporal resolve's neighbours and its history's filter (taa.fxs), FSR's,
    /// SMAA's edges and their ends past its search, and the subsurface scattering's farthest step (subsurface.fxs).</summary>
    private const float TemporalReads = 3, FsrReads = 4, SmaaReads = 4, SubsurfaceReads = 65;
    /// <summary>The farthest the particles' sort keys reach, in metres, where the camera's far plane is farther.</summary>
    private const float FarthestSort = 10000;
    /// <summary>Light times its opacity over what is behind, and the opacity added to the alpha, which past one is how
    /// reactive the pixel is; light and weights added up; what is behind multiplied by what each lets through.</summary>
    private static readonly BlendState Over = new(true, BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Add);
    private static readonly BlendState Summed = new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Add);
    private static readonly BlendState Revealing = new(true, BlendFactor.Zero, BlendFactor.OneMinusSrcColor, BlendOp.Add, BlendFactor.Zero, BlendFactor.OneMinusSrcAlpha, BlendOp.Add);

    private static readonly VertexAttribute Place = new(0, VertexFormat.Float3, 0), PreviousPlace = new(1, VertexFormat.Float3, 12);
    private static readonly VertexAttribute Normal = new(2, VertexFormat.UInt, 24), PicturePlace = new(3, VertexFormat.Float2, 28);
    private static readonly VertexAttribute MaterialNumber = new(4, VertexFormat.UInt, 36), ClusterNumber = new(5, VertexFormat.UInt, 40);
    private static readonly VertexAttribute Facing = new(6, VertexFormat.UInt, 44), LightmapPlace = new(7, VertexFormat.UInt, 48);
    private static readonly VertexAttribute[] PrepassAttributes = [Place, PreviousPlace, Normal, Facing];
    private static readonly VertexAttribute[] MaskedAttributes = [Place, PreviousPlace, Normal, PicturePlace, MaterialNumber, Facing];
    private static readonly VertexAttribute[] ShadeAttributes = [Place, PreviousPlace, Normal, PicturePlace, MaterialNumber, ClusterNumber, Facing, LightmapPlace];
    /// <summary>The pool's vertices as the surfaces drawn after the opaque ones read them: a place, a folded normal and a
    /// place on the pictures (GpuVertex).</summary>
    private static readonly VertexAttribute[] PoolAttributes =
        [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.UInt, 12), new(2, VertexFormat.Float2, 16), new(3, VertexFormat.UInt, 24)];
    private static readonly uint PoolVertexStride = (uint)Unsafe.SizeOf<GpuVertex>();

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly RenderGraph _graph;
    private readonly CommandList _clearOnly = new(4);
    private readonly Pipeline _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound;
    private readonly Pipeline _cullMeshlets, _emit, _prepass, _prepassMasked;
    private readonly Pipeline _meshPrepass, _meshPrepassMasked;
    private readonly Pipeline _binDepth, _binTiles, _histogram, _adapt, _localSplat, _localBlur, _temporal, _temporalUpscale;
    private readonly Pipeline _fsrMotion, _fsrCoverage;
    private readonly Pipeline _boundDecals, _binDecalTiles;
    private Pipeline _shade, _overdraw, _meshShade, _meshOverdraw, _tone, _readTexels, _readVolume;
    /// <summary>The shading without the code for what few frames have, for the frames that have none of it: the same
    /// picture, drawn faster. Made with the other, so that neither is waited for in the middle of a game.</summary>
    private Pipeline _plainShade;
    private bool _frameHasExtras;
    private readonly Pipeline _subsurface, _subsurfaceBack, _colourPyramidFirst, _giColourFirst, _composite;
    private Pipeline _transparent, _accumulate, _reveal;
    private readonly TransparentDraws3D _after;
    private readonly ParticleRenderer3D _particles;
    private readonly BillboardRenderer3D _billboards;
    private readonly Func<CommandList, float, bool> _drawFlatFartherThan;
    private readonly Action<CommandList> _rebindTransparent;
    private int _particlesPass;

    /// <summary>The emitters' particles on the GPU: for the tests.</summary>
    internal ParticleRenderer3D ParticleRenderer => _particles;
    private readonly ToonRenderer3D _toon;
    /// <summary>Whether the frame's light is written in place by a compute pass too (line art), once a material is toon.</summary>
    private bool _lightStorage;
    /// <summary>The opaque frame's light blurred level by level, each pixel's depth along the view in its alpha, for what
    /// is drawn after to read what is behind it from.</summary>
    private Texture _colourPyramid;
    /// <summary>The surfaces the shading pass hands the next frame's screen reflections: their roughness.</summary>
    private Texture _surfaces;
    /// <summary>The materials' subsurface profiles, a texel each, as the subsurface pass reads them; the revision of
    /// <see cref="MaterialTable.Profiles"/> they were written from, and the floats they were written through.</summary>
    private Texture _profiles;
    /// <summary>The subsurface pass's two indirect draws, a frame's each, and the tiles of eight by eight pixels it
    /// worked on, which the draw puts back into the light.</summary>
    private GpuBuffer _subsurfaceDraws, _subsurfaceTiles;
    private int _profilesRevision = -1;
    /// <summary>How many times the materials' custom surface shaders had grown when the lit passes were made.</summary>
    private int _surfacesRevision;
    private float[] _profileFloats = [];
    private Format _toneFormat;
    private MaterialFeatures _shadeFeatures;
    private readonly Sampler _point, _linear, _trilinear;
    private readonly GpuBuffer _uniforms, _counters, _arguments, _histogramCounts;
    private GpuBuffer _localCounts;
    private readonly byte[] _uniformBytes = new byte[UniformBufferBytes];
    private readonly LightList _lights;
    private readonly DecalList3D _decals;
    private readonly MeshDecalRenderer3D _meshDecals;
    private readonly CharacterDecals3D _characterDecals;
    // BindPictures made a delegate once, for the stamps' draws.
    private readonly Action<CommandList> _bindPictures;
    private readonly LightingTables _tables;
    private readonly ShadowRenderer3D _shadows;
    private readonly SkyRenderer3D _sky;
    private readonly FogRenderer3D _fog;
    private readonly PostRenderer3D _post;
    private readonly ProbeRenderer3D? _probes;
    /// <summary>The light from everywhere, for a renderer that draws a camera's frames; a probe's faces are drawn with
    /// an empty block and atlas in its place.</summary>
    private readonly GiRenderer3D? _gi;
    /// <summary>The light from everywhere, for the tests to look into.</summary>
    internal GiRenderer3D? Gi => _gi;

    /// <summary>Starts baking <paramref name="world"/>'s lightmap with <paramref name="settings"/>, over its still
    /// instances whose meshes have lightmap UVs: each frame drawn after takes it further while the world has a
    /// <see cref="GlobalIllumination3D"/>, until <see cref="LightmapBake3D.Result"/> holds it.</summary>
    public LightmapBake3D BakeLightmap(GameWorld world, LightmapGI settings) =>
        _gi?.BakeLightmap(world, settings) ?? throw new InvalidOperationException("only a scene's own renderer bakes, not a capture's");
    private readonly GpuBuffer _noGiBlock;
    private readonly Texture _noGiAtlas;
    /// <summary>The renderer whose scene this one draws a probe's faces of, or none.</summary>
    private readonly SceneRenderer3D? _owner;
    private int _tonePass, _probeCopyPass;
    private readonly Texture[] _history = new Texture[2], _historyDepth = new Texture[2], _historyToon = new Texture[2];
    /// <summary>The exposure read and metered into: the renderer's own, or for a second eye its owner's, which it reads
    /// without metering.</summary>
    private Texture _exposureState;
    private readonly ResourceManager _resources;
    /// <summary>Whether the frame is drawn for <see cref="_eye"/>, as <see cref="RenderEyes"/> draws it.</summary>
    private bool _stereo;
    private StereoEye3D _eye;
    /// <summary>The other eye, while the first is drawn: what the fog's grid both eyes read is seen around.</summary>
    private StereoEye3D? _pairedEye;
    /// <summary>Whether the frame is the first eye <see cref="RenderEyes"/> draws: this renderer's, not its second eye's.</summary>
    private bool FirstEye => _stereo && _owner is null;
    private Texture _localBlurred;
    private uint _texelsPerTile = 1, _decalTexelsPerTile = 1, _localWidth, _localHeight;
    /// <summary>Whether the tiles hold the box decals' rows under the lights'.</summary>
    private bool _tilesHoldDecals;
    private int _meshDecalPass, _stampPass;
    /// <summary>Whether the frame draws mesh decals into the decal buffer for the opaque passes to read.</summary>
    private bool _meshDecalsOn;
    private int _parity, _temporalFrames, _stillFrames;
    private Vector4 _previousViewRow;
    private bool _temporalOn, _meteredOn, _meteredBefore;
    /// <summary>Whether the device has AMD's upscaler, whether this frame's light is gathered by it, and whether the
    /// last frame's was, so that its frames before are dropped when it starts again.</summary>
    private readonly bool _upscaler;
    private bool _fsrOn, _fsrBefore;
    private float _fsrNear, _fsrFar, _fsrFov, _frameSeconds;
    private GraphResource _gFsrMotion, _gFsrLight;
    private int _fsrMotionPass, _fsrPass, _fsrCoveragePass;
    private DebugView3D _debugView;
    private GpuBuffer _items, _retests, _clusters, _clusterVertices, _clusterIndices;
    private Texture _pyramid;
    private uint _pyramidWidth, _pyramidHeight, _pyramidLevels;
    private bool _pyramidHolds, _built;
    private uint _itemCapacity, _clusterCapacity, _vertexCapacity, _indexCapacity, _instanceCapacity, _itemsNeeded;

    private GraphResource _gInstances, _gMeshes, _gMeshlets, _gMeshletData, _gPool, _gSkinVertices, _gMorphRanges, _gMorphDeltas;
    private GraphResource _gMeshletSkins, _gMeshletBones, _gBones, _gWeights, _gSkinJobs, _gBoundsJobs, _gBounds;
    private GraphResource _gLevels, _gAfterIndices, _gSubsurfaceDraws, _gSubsurfaceTiles;
    private GraphResource _gCounters, _gArguments, _gItems, _gRetests, _gClusters, _gClusterVertices, _gClusterIndices;
    private GraphResource _gPyramid, _gDepth, _gPrepass, _gChanged, _gTargets;
    private GraphResource _gLight, _gBins, _gTiles, _gSpheres, _gMeshDecals, _gSheets, _gScattered, _gColourPyramid, _gAccumulated, _gRevealed, _gSurfaces;
    private GraphResource _gDecalBounds, _gDecalGroups;
    private readonly GraphResource[] _gHistory = new GraphResource[2], _gHistoryDepth = new GraphResource[2], _gHistoryToon = new GraphResource[2];
    private GraphResource _gExposure, _gHistogram, _gLocalCounts, _gLocalBlurred;
    private int _scatterPass, _skinPass, _boundPass, _shadePass, _overdrawPass;
    private int _skyDrawPass;
    private int _binDepthPass, _binTilesPass, _histogramPass, _localSplatPass, _localBlurPass, _adaptPass, _subsurfacePass, _subsurfaceBackPass;
    private int _boundDecalsPass, _binDecalTilesPass;
    private int _colourPyramidPass, _colourLevelsPass, _giColourPass, _giColourLevelsPass, _accumulatePass, _revealPass, _compositePass, _transparentPass;
    private int _toonShadowPass, _outlinePrepassPass, _outlinePass, _lineArtPass;
    private GraphResource _gToonAtlas;
    private readonly int[] _temporalPasses = new int[2];

    private RenderTarget _target;
    // The cameras drawing into pictures of their own, each through a renderer sharing this one's scene.
    private readonly RenderViews3D? _views;
    private Pipeline _pictureLayer;
    private ViewPictures? _viewPictures;
    private readonly WorldScreens3D? _screens;
    private int _pictureLayersPass;
    // The world's depth at the picture's size, for the layers drawn over it that it hides (GraphicsDevice.World3D).
    private Texture _overlayDepth;
    private Pipeline _overlayDepthCopy;
    private int _overlayDepthPass;
    // While a headset shows the game, the left eye toned again beside it ("mirror") at the size the window last drawn
    // shows it, and that picture drawn into the window (mirror.fxs), the pipeline made for the window's format.
    private Texture _mirrorPicture;
    private Pipeline _mirror;
    private Format _mirrorFormat;
    private int _mirrorPass;
    // What the eye drawn has hidden by its headset's lens: filled before it is shaded and painted over the picture.
    private readonly LensMask3D _lens;
    private int _lensFillPass;
    private uint _windowWidth, _windowHeight;
    private Format _windowFormat;
    private Vector4 _background;
    private CameraView3D _camera;
    private Matrix4x4 _previousPlain, _cullingPlain, _cullingPrevious;
    private Vector3 _cullingEye, _cullingForward;
    /// <summary>How many of the picture's pixels a unit of error covers a unit from the culling camera, over how many are
    /// too many: the levels are chosen for the picture an upscale shows, as the streamed levels and the pictures' mip bias
    /// are, not for the smaller world drawn into it.</summary>
    private float _cullingDetail;
    private bool _cullingOrthographic, _hasPrevious;
    private uint _viewLayers = uint.MaxValue;
    private long _frame;
    /// <summary>The size the world is drawn at, and the picture's: smaller where temporal antialiasing upscales.</summary>
    private uint _width, _height, _outWidth, _outHeight;
    private bool _upscaled;
    private GameWorld? _world;
    private bool _profiling;
    private int _profiledPast;
    private Timings _timings;

    /// <summary>A renderer drawing with <paramref name="graphics"/>, its meshes, materials and pictures from
    /// <paramref name="resources"/>, along <paramref name="path"/> or, for none, the fastest the GPU has.</summary>
    public SceneRenderer3D(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path = null)
        : this(graphics, resources, path, owner: null) { }

    /// <summary>A renderer that draws the faces of reflection probes for <paramref name="owner"/>'s <see cref="ProbeRenderer3D"/>: it draws
    /// the owner's meshes, materials and pictures where they stand (the owner has gathered and uploaded them this frame), reads no
    /// probes and keeps none of its own. As the owner's <paramref name="secondEye"/> it also reads the owner's sky.</summary>
    internal SceneRenderer3D(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path, SceneRenderer3D? owner, bool secondEye = false)
    {
        _device = graphics.Device;
        var features = _device.Caps.Features;
        if ((features & (Features.Compute | Features.Indirect)) != (Features.Compute | Features.Indirect))
            throw new NotSupportedException($"the 3D renderer needs compute shaders and indirect draws, which {_device.Backend} does not have");
        var meshShaders = (features & Features.MeshShaders) != 0 && _device.Backend != Backend.D3D11;
        _upscaler = (features & Features.Upscale) != 0;
        Path = path ?? (meshShaders ? GeometryPath3D.MeshShaders : GeometryPath3D.Compute);
        if (Path == GeometryPath3D.MeshShaders && !meshShaders) throw new NotSupportedException("this GPU draws no mesh shaders");
        Resources3D.MakeKeepable(resources);
        _resources = resources;
        _owner = owner;
        Pool = owner?.Pool ?? new GeometryPool(_device);
        Materials = owner?.Materials ?? new MaterialTable(_device, resources);
        Scene = owner?.Scene ?? new GpuScene(_device, Pool, Materials, resources);
        _shaders = new ShaderLibrary3D(_device);
        _point = _device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, MipFilter = MipFilter.Nearest });
        _linear = _device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Nearest, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp,
        });
        _trilinear = _device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Linear, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp,
        });
        _after = new TransparentDraws3D(_device);
        _toon = new ToonRenderer3D(_device, _shaders);
        if (owner is null) Scene.CharacterOf = _toon.CharacterOf;
        _uniforms = _device.CreateBuffer(BufferKind.Uniform, UniformBufferBytes, true, "3D view");
        _tables = new LightingTables(_device);
        _lights = new LightList(_device, resources, Materials, _tables);
        _decals = new DecalList3D(_device, resources, Materials);
        _meshDecals = new MeshDecalRenderer3D(_device, _shaders, resources, Materials);
        _characterDecals = new CharacterDecals3D(_device, _shaders, Materials);
        _bindPictures = BindPictures;
        _sky = new SkyRenderer3D(_device, _shaders, secondEye ? owner!._sky : null) { BindFrame = list => { BindView(list); BindLighting(list); }, DepthOf = () => _graph!.TextureOf(_gDepth) };
        _fog = new FogRenderer3D(_device, _shaders, LightFormat, secondEye && owner!.ShareFogGrid ? owner._fog : null)
        {
            BindFrame = list => { BindView(list); BindLighting(list); }, BindLights = BindFogLights, BindAir = BindAir,
            DepthOf = () => _graph!.TextureOf(_gDepth), PyramidOf = () => _graph!.TextureOf(_gPyramid), LightOf = () => _graph!.TextureOf(_gLight),
        };
        _particles = new ParticleRenderer3D(_device, _shaders, MakeBillboardDraw);
        _billboards = new BillboardRenderer3D(_device, resources, MakeBillboardDraw);
        _drawFlatFartherThan = DrawFlatFartherThan;
        _rebindTransparent = list => BindTransparent(list, _transparent);
        _probes = owner is null ? new ProbeRenderer3D(_device, _shaders, _sky, resources, Path, this) : null;
        _views = owner is null ? new RenderViews3D(this, resources) : null;
        _screens = owner is null ? new WorldScreens3D(resources, Materials) : null;
        if (owner is not null) _toon.ShareCharacters(owner._toon);
        if (owner is null) _gi = new GiRenderer3D(_device, _shaders, resources, Materials.Bindless) { BindShading = BindHitShading };
        _noGiBlock = _device.CreateBuffer<byte>(BufferKind.Uniform, new byte[GiBlock.Size], label: "3D no global illumination");
        _noGiAtlas = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Sampled },
            new byte[8], "3D no GI atlas");
        _reset = _shaders.CreateCompute("reset");
        _scatter = _shaders.CreateCompute("scatter");
        _cullInstances = _shaders.CreateCompute("cull-instances");
        _argumentsPipeline = _shaders.CreateCompute("arguments");
        _pyramidFirst = _shaders.CreateCompute("hiz-depth");
        _pyramidNext = _shaders.CreateCompute("hiz-reduce");
        _pyramidNextTwo = _shaders.CreateCompute("hiz-reduce-two");
        _skin = _shaders.CreateCompute("skin");
        _bound = _shaders.CreateCompute("skin-bounds");
        _boundDecals = _shaders.CreateCompute("bound-decals");
        _binDepth = _shaders.CreateCompute("bin-depth");
        _binTiles = _shaders.CreateCompute("bin-tiles");
        _binDecalTiles = _shaders.CreateCompute("bin-decal-tiles");
        _histogram = _shaders.CreateCompute("histogram");
        _adapt = _shaders.CreateCompute("adapt");
        _localSplat = _shaders.CreateCompute("local-splat");
        _localBlur = _shaders.CreateCompute("local-blur");
        _temporal = _shaders.CreateCompute("taa");
        _temporalUpscale = _shaders.CreateCompute("taa-upscale");
        _fsrMotion = _shaders.CreateCompute("fsr-motion");
        _fsrCoverage = _shaders.CreateCompute("fsr-coverage");
        _subsurface = _shaders.CreateCompute("subsurface");
        _colourPyramidFirst = _shaders.CreateCompute("colour-pyramid");
        _giColourFirst = _shaders.CreateCompute("gi-colour-pyramid");
        if (Path == GeometryPath3D.Compute)
        {
            _cullMeshlets = _shaders.CreateCompute("cull-meshlets");
            _emit = _shaders.CreateCompute("emit-clusters");
            _prepass = Raster("prepass", PrepassFormat, Prepass, default, PrepassAttributes);
            _prepassMasked = Raster(Materials.Bindless ? "prepass-masked" : "prepass-masked-array", PrepassFormat, Prepass, default, MaskedAttributes);
        }
        else
        {
            _meshPrepass = Raster("mesh-prepass", PrepassFormat, Prepass, default, []);
            _meshPrepassMasked = Raster("mesh-prepass-masked", PrepassFormat, Prepass, default, []);
        }
        MakeShading(Materials.Features & MaterialFeatures.Compiled);
        _subsurfaceBack = Raster("subsurface-back", LightFormat, Everything, default, [new VertexAttribute(0, VertexFormat.UInt, 0)], depthTarget: false,
            stride: sizeof(uint), step: VertexStep.PerInstance);
        _composite = Raster("weighted-composite", LightFormat, Everything, Over, [], depthTarget: false);
        _post = new PostRenderer3D(_device, _shaders, _point, _linear)
        {
            BindFrame = list => { BindView(list); BindLighting(list); },
            LightOf = () => _graph!.TextureOf(_gLight), DepthOf = () => _graph!.TextureOf(_gDepth), MotionsOf = () => _graph!.TextureOf(_gPrepass),
            GatheredOf = () => GatheredLight, SmaaBlendFor = format => Raster("smaa-blend", format, Everything, default, [], depthTarget: false),
        };
        _shadows = new ShadowRenderer3D(_device, _shaders, Path, Materials, BindView, BindLighting, DefaultShadowAtlas);
        _lens = new LensMask3D(_device, _shaders);
        // The scene's buffers are drawn by this renderer's captures and views too, each finding them read as it starts.
        _graph = new RenderGraph(_device) { RestsImports = true };
        _counters = _device.CreateBuffer(BufferKind.Storage, Counter.Words * sizeof(uint), false, "3D counters");
        _arguments = _device.CreateBuffer(BufferKind.Storage, ArgumentSlot.Count * ArgumentSlot.Stride, false, "3D arguments", BufferUsage.Indirect);
        _histogramCounts = _device.CreateBuffer<uint>(BufferKind.Storage, new uint[HistogramBins], false, HistogramBins * sizeof(uint), "3D exposure histogram");
        _subsurfaceDraws = _device.CreateBuffer<uint>(BufferKind.Storage, new uint[2 * SubsurfaceDrawWords], false, 2 * SubsurfaceDrawWords * sizeof(uint),
            "3D subsurface draws", BufferUsage.Indirect);
        ReadOnlySpan<float> starting = [Exposure(StartingEv100), Exposure(StartingEv100), Exposure(StartingEv100), StartingEv100];
        _exposureState = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = StateFormat, Usage = Usage.Storage | Usage.Sampled },
            MemoryMarshal.AsBytes(starting), "3D exposure");
        Resize(1, 1, 1, 1);
        Size(0, 0, 0);
        Build();
    }

    private Pipeline Raster(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features = ShaderLibrary3D.AllFeatures,
                            bool depthTarget = true, string? surfaces = null, uint stride = ClusterVertexStride, VertexStep step = VertexStep.PerVertex,
                            Format second = Format.None, Topology topology = Topology.Triangles)
    {
        var (shader, _) = _shaders.Create(name, features, surfaces);
        var pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader,
            Attributes = attributes,
            Buffers = attributes.Length > 0 ? [new VertexBufferLayout(stride, step)] : [],
            Topology = topology,
            Depth = depth,
            Blend = blend,
            Cull = Cull.None,
            ColorFormats = second == Format.None ? [color] : [color, second],
            DepthFormat = depthTarget ? DepthFormat : Format.None,
            Label = name,
        });
        _device.Destroy(shader);
        return pipeline;
    }

    /// <summary>The shading passes made again with the material extensions <paramref name="features"/> names compiled
    /// in: once at first, and again when a material brings one they lack.</summary>
    /// <summary>The lit passes' pipelines with the material extensions <paramref name="features"/> names and the
    /// custom surface shaders the materials have run; should those not compile together, as each did alone, without
    /// them, their materials drawn plain.</summary>
    private void MakeShading(MaterialFeatures features)
    {
        _shadeFeatures = features;
        _surfacesRevision = Materials.SurfacesRevision;
        var surfaces = Materials.Surfaces.Count > 0 ? ShaderLibrary3D.Surfaces(Materials.Surfaces) : null;
        try
        {
            MakeShading((uint)features, surfaces);
        }
        catch (ShaderException) when (surfaces is not null)
        {
            MakeShading((uint)features, null);
        }
    }

    private void MakeShading(uint plainFeatures, string? surfaces)
    {
        var features = plainFeatures | (uint)MaterialFeatures.FrameExtras;
        PrepareShading(plainFeatures, features, surfaces);
        Replace(ref _plainShade, Path == GeometryPath3D.Compute
            ? Raster(ShadeName, LightFormat, Shading, default, ShadeAttributes, plainFeatures, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat)
            : Raster(ShadeName, LightFormat, Shading, default, [], plainFeatures, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat));
        if (Path == GeometryPath3D.Compute)
        {
            Replace(ref _shade, Raster(ShadeName, LightFormat, Shading, default, ShadeAttributes, features, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat));
            Replace(ref _overdraw, Raster(ShadeName, LightFormat, Everything, BlendState.Additive, ShadeAttributes, features, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat));
        }
        else
        {
            Replace(ref _meshShade, Raster(ShadeName, LightFormat, Shading, default, [], features, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat));
            Replace(ref _meshOverdraw, Raster(ShadeName, LightFormat, Everything, BlendState.Additive, [], features, surfaces: surfaces, second: ScreenGi3D.SurfaceFormat));
        }
        if ((features & (uint)MaterialFeatures.Toon) != 0)
            _toon.MakePipelines(features, surfaces, Materials.Bindless, PrepassFormat, LightFormat, DepthFormat);
        if (Pool.AfterIndices.Count == 0) return;
        var transparent = Materials.Bindless ? "transparent" : "transparent-array";
        Replace(ref _transparent, Raster(transparent, LightFormat, InFront, Over, PoolAttributes, features, surfaces: surfaces, stride: PoolVertexStride));
        Replace(ref _accumulate, Raster(transparent, LightFormat, InFront, Summed, PoolAttributes, features, surfaces: surfaces, stride: PoolVertexStride));
        Replace(ref _reveal, Raster(transparent, RevealFormat, InFront, Revealing, PoolAttributes, features, surfaces: surfaces, stride: PoolVertexStride));
    }

    /// <summary>The lit passes <see cref="MakeShading(uint, string?)"/> is about to make, compiled ahead together.</summary>
    private void PrepareShading(uint plainFeatures, uint features, string? surfaces)
    {
        var wanted = new List<ShaderLibrary3D.Variant> { new(ShadeName, plainFeatures, surfaces), new(ShadeName, features, surfaces) };
        if ((features & (uint)MaterialFeatures.Toon) != 0) wanted.AddRange(ToonRenderer3D.Shaders(features, surfaces, Materials.Bindless));
        if (Pool.AfterIndices.Count > 0) wanted.Add(new(Materials.Bindless ? "transparent" : "transparent-array", features, surfaces));
        _shaders.Prepare(CollectionsMarshal.AsSpan(wanted));
    }

    /// <summary>The shader the opaque surfaces are shaded by.</summary>
    private string ShadeName => Path != GeometryPath3D.Compute ? "mesh-shade" : Materials.Bindless ? "shade" : "shade-array";

    private void Replace(ref Pipeline kept, Pipeline made)
    {
        if (!kept.IsNone) _device.Destroy(kept);
        kept = made;
    }

    /// <summary>What a nit is worth at an EV100: one over the light that would just white out a sensor there
    /// (Lagarde and de Rousiers 2014).</summary>
    private static float Exposure(float ev100) => 1 / (1.2f * MathF.Pow(2, ev100));

    public override int Order => RenderOrder.World;
    public override bool Surrounds => true;

    public GeometryPath3D Path { get; }

    /// <summary>How the picture is written; the target given must be of the format it asks.</summary>
    public Output3D Output { get; set; }
    /// <summary>The nits white paper is shown at on an HDR screen, and the brightest the screen shows.</summary>
    public float PaperWhite { get; set; } = 200;
    public float Peak { get; set; } = 1000;
    /// <summary>How the picture's edges are smoothed: temporal antialiasing by default, for a camera that jitters.</summary>
    public Antialiasing3D Antialiasing { get; set; } = Antialiasing3D.Temporal;

    /// <summary>Whether a camera that jitters has its frames gathered, by temporal antialiasing or FSR: on by default.
    /// Turning it on asks for temporal antialiasing, and off for none.</summary>
    public bool TemporalAntialiasing
    {
        get => Antialiasing is Antialiasing3D.Temporal or Antialiasing3D.Fsr;
        set => Antialiasing = value ? Antialiasing3D.Temporal : Antialiasing3D.None;
    }

    private const float LeastRenderScale = 0.25f;

    /// <summary>The share of the picture's width and height the world is drawn at while its frames are gathered, which
    /// upscales them to the picture: one draws it at the picture's size.</summary>
    public float RenderScale
    {
        get => _renderScale;
        set => _renderScale = Math.Clamp(value, LeastRenderScale, 1);
    }

    private float _renderScale = 1;

    /// <summary>The size the world was last drawn at: the picture's, or less while it is upscaled.</summary>
    public (uint Width, uint Height) DrawnSize => (_width, _height);

    private const int DefaultShadowAtlas = 4096, LeastShadowAtlas = 512, MostShadowAtlas = 16384;

    /// <summary>The shadow atlas's side in texels, a power of two: every shadowed light's views share it.</summary>
    public int ShadowAtlasSize
    {
        get => _shadows.AtlasSide;
        set => _shadows.ResizeAtlas((int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(value, LeastShadowAtlas, MostShadowAtlas)));
    }

    /// <summary>How the lit passes filter a shadow's edge.</summary>
    public ShadowFilter3D ShadowFilter { get => _shadows.ShadowFilter; set => _shadows.ShadowFilter = value; }

    /// <summary>How many point, spot and area lights cast shadows at most: those lighting the most of the screen.</summary>
    public int MostShadowedLights { get => _shadows.MostShadowedLights; set => _shadows.MostShadowedLights = Math.Max(value, 0); }

    /// <summary>The most views a sun's shadow is split into, whatever its <see cref="Shadow3D.Cascades"/> ask.</summary>
    public int MostSunCascades { get => _shadows.MostSunCascades; set => _shadows.MostSunCascades = Math.Clamp(value, 1, ShadowPlanner.MostSunCascades); }

    /// <summary>Whether short rays through the frame's depth add the shadows too fine for the atlas.</summary>
    public bool ContactShadows { get => _shadows.ContactShadows; set => _shadows.ContactShadows = value; }

    /// <summary>The quality preset last set, which sets the render scale, the shadows, the GI's probes and screen
    /// passes, the fog's grid and the picture passes' samples together; none until one is set, each setting as it is.</summary>
    public Quality3D? Quality
    {
        get => _quality;
        set
        {
            _quality = value;
            if (value is { } quality) Use(QualityPreset3D.Of(quality));
        }
    }

    private Quality3D? _quality;

    /// <summary>Sets what <paramref name="preset"/> holds, as a <see cref="Quality"/> does with its own: a game's own
    /// preset, or one of the four changed.</summary>
    public void Use(in QualityPreset3D preset)
    {
        RenderScale = preset.RenderScale;
        ShadowAtlasSize = preset.ShadowAtlasSize;
        ShadowFilter = preset.ShadowFilter;
        MostShadowedLights = preset.MostShadowedLights;
        MostSunCascades = preset.SunCascades;
        ContactShadows = preset.ContactShadows;
        if (_gi is not null)
        {
            _gi.Probes.Spread = preset.ProbeSpread;
            _gi.ScreenLightAllowed = preset.ScreenLight;
            _gi.ScreenReflectionsAllowed = preset.ScreenReflections;
        }
        _fog.CellPixels = preset.FogCellPixels;
        _post.FocusSamples = preset.FocusSamples;
        _post.BlurSamples = preset.BlurSamples;
        _post.GlowLevels = preset.GlowLevels;
        _post.GlowStart = preset.GlowStart;
        _post.SmaaSearch = preset.SmaaSearch;
    }

    /// <summary>What the shadows drew a few frames ago, as the GPU told it.</summary>
    public ShadowStatistics3D ShadowStatistics => _shadows.Statistics;
    /// <summary>The largest and the smallest of the last frame's shadow views, in texels across, for the tests.</summary>
    internal (int Largest, int Smallest) ShadowViewSides
    {
        get
        {
            var (largest, smallest) = (0, int.MaxValue);
            foreach (ref readonly var view in _shadows.Planner.Views)
                (largest, smallest) = (Math.Max(largest, (int)view.Info.X), Math.Min(smallest, (int)view.Info.X));
            return (largest, smallest);
        }
    }

    /// <summary>Whether something drawn after the opaque passes reads the shadows' moments, so that they are kept. The
    /// fog keeps them while it is worked out in its grid, whatever this says.</summary>
    public bool ShadowMomentsWanted { get; set; }

    /// <summary>The world drawn: the one set, or else the one the game service says is running.</summary>
    public GameWorld? World
    {
        get => _world ?? Source?.Invoke();
        set => _world = value;
    }

    internal Func<GameWorld?>? Source { get; set; }
    internal GeometryPool Pool { get; }
    internal MaterialTable Materials { get; }
    internal GpuScene Scene { get; }
    internal SkyRenderer3D Sky => _sky;
    internal FogRenderer3D Fog => _fog;
    internal ToonRenderer3D Toon => _toon;
    internal ProbeRenderer3D? Probes => _probes;

    /// <summary>The reflection probes captured again from the start: for light that changed, which a probe that is captured once
    /// would not see.</summary>
    public void CaptureProbesAgain() => _probes?.CaptureAgain();

    /// <summary>How a capturing renderer draws a probe's face, in place of the world's camera: set by the probes' renderer.</summary>
    internal ProbeCapture3D? Capture { get; set; }

    /// <summary>The camera a renderer that draws a render view sees through, in place of the world's: set by its owner,
    /// whose gathered and uploaded scene it draws after the owner's frame.</summary>
    internal EntityId ViewOf { get; init; }

    /// <summary>The CPU's time over the last frame drawn: gathering the scene, writing what changed and recording and
    /// handing over the passes.</summary>
    public double CpuMilliseconds { get; private set; }

    /// <summary>Whether each pass is timed on the GPU, for <see cref="ReadPassTimings"/>.</summary>
    public bool ProfilePasses
    {
        get => _profiling;
        set
        {
            _profiling = value;
            _graph.Profile(value ? (int)MarkFirstPass : -1, _profiledPast);
        }
    }

    /// <summary>How many of the frame's first passes <see cref="ProfilePasses"/> leaves out: a frame times
    /// <see cref="MostProfiledPasses"/> at most, so the rest are timed in frames of their own.</summary>
    public int ProfiledPast
    {
        get => _profiledPast;
        set
        {
            _profiledPast = value;
            ProfilePasses = _profiling;
        }
    }

    /// <summary>How many passes a frame times at most, while <see cref="ProfilePasses"/>.</summary>
    public int MostProfiledPasses => _graph.MostProfiled;

    /// <summary>The GPU's time over each pass of the frame <see cref="ReadStats"/> last read, while
    /// <see cref="ProfilePasses"/>.</summary>
    public List<(string Pass, double Milliseconds)> ReadPassTimings() => _graph.PassTimings(_timings);

    /// <summary>The depth pyramid's levels and the size of its first, for the tests.</summary>
    internal (uint Width, uint Height, uint Levels) PyramidSize => (_pyramidWidth, _pyramidHeight, _pyramidLevels);

    /// <summary>A level of the depth pyramid as the last frame left it, for the tests: as the device reads a texture
    /// back, eight bits a channel, the depth in red.</summary>
    internal void ReadPyramid(uint level, Span<byte> rgba) => _device.ReadTexture(_pyramid, rgba, new Subresource(level, 0));

    /// <summary>The surfaces the last frame's shading left, their roughness and how far along the view each is, cleared to
    /// one where nothing was shaded: for the tests.</summary>
    internal Texture ShadedSurfaces => _surfaces;

    /// <summary>How many times the lens's hidden area was placed on the eye's picture or a pipeline made for it, for the
    /// tests.</summary>
    internal int LensMade => _lens.Made;

    /// <summary>A colour texture's texels as they are, four floats each, the top row first: half floats and ten-bit
    /// ones too, which the rhi reads back only as eight bits. What an HDR capture reads.</summary>
    public void ReadLinear(Texture texture, Span<float> into)
    {
        var info = _device.InfoOf(texture);
        var count = info.Width * info.Height * 4;
        if (into.Length < count) throw new ArgumentException($"{count} floats are needed, not {into.Length}", nameof(into));
        if (_readTexels.IsNone) _readTexels = _shaders.CreateCompute("read-texels");
        var floats = _device.CreateBuffer(BufferKind.Storage, count * sizeof(float), false, "3D texels read");
        var list = new CommandList(capacity: 8);
        list.Barrier(floats, Access.Storage);
        list.SetPipeline(_readTexels);
        list.SetTexture(0, texture, _point);
        list.SetStorageBuffer(0, floats);
        list.Dispatch((info.Width + ImageGroup - 1) / ImageGroup, (info.Height + ImageGroup - 1) / ImageGroup);
        list.Barrier(floats, Access.Read);
        _device.Submit(list);
        _device.ReadBuffer(floats, 0, into[..(int)count]);
        _device.Destroy(floats);
    }

    /// <summary>A 3D texture's red channel as it is, a float a texel, x fastest, then y, then z: for the tests.</summary>
    internal float[] ReadVolume(Texture texture)
    {
        var info = _device.InfoOf(texture);
        var count = info.Width * info.Height * info.DepthOrLayers;
        if (_readVolume.IsNone) _readVolume = _shaders.CreateCompute("read-volume");
        var floats = _device.CreateBuffer(BufferKind.Storage, count * sizeof(float), false, "3D volume read");
        var list = new CommandList(capacity: 8);
        list.Barrier(floats, Access.Storage);
        list.SetPipeline(_readVolume);
        list.SetTexture(0, texture, _point);
        list.SetStorageBuffer(0, floats);
        list.Dispatch((info.Width + 3) / 4, (info.Height + 3) / 4, (info.DepthOrLayers + 3) / 4);
        list.Barrier(floats, Access.Read);
        _device.Submit(list);
        var into = new float[count];
        _device.ReadBuffer(floats, 0, into.AsSpan());
        _device.Destroy(floats);
        return into;
    }

    /// <summary>The render graph's passes in the order they run.</summary>
    public IEnumerable<string> Passes => _graph.Order;

    /// <summary>Whether the bending runs on the compute queue beside the drawing.</summary>
    public bool BendsBeside => _graph.HasComputeQueue;

    /// <summary>Instances written to the GPU in the last frame: none for a still world.</summary>
    public int InstancesWritten => Scene.Written;

    /// <summary>Bytes of the GPU the finer levels of unbent meshes may take, streamed a page at a time by the error each
    /// frame asks for; nought, as it starts, keeps every mesh whole. Set before the first mesh is drawn: a mesh is kept
    /// whole or streamed from the frame it is first drawn in.</summary>
    public long GeometryBudget
    {
        get => Pool.Streaming.Budget;
        set => Pool.Streaming.Budget = value;
    }

    /// <summary>Bytes of pages brought in a frame, after the first, which brings all it asks for.</summary>
    public long GeometryPerFrame
    {
        get => Pool.Streaming.FrameBytes;
        set => Pool.Streaming.FrameBytes = value;
    }

    /// <summary>What the last frame streamed of meshes' levels.</summary>
    public GeometryStreaming3D GeometryStreaming => Pool.Streaming.Stats;

    /// <summary>Bytes of the GPU the levels of materials' pictures may take, each kept from its coarsest up to the
    /// finest a meshlet seen needs; nought, as it starts, keeps every level. Set before the first picture is drawn: a
    /// picture is kept whole or streamed from the frame it is first drawn in. Only where the device has a picture
    /// table.</summary>
    public long TextureBudget
    {
        get => Materials.Streaming.Budget;
        set => Materials.Streaming.Budget = value;
    }

    /// <summary>What the last frame streamed of materials' pictures.</summary>
    public PictureStreaming3D TextureStreaming => Materials.Streaming.Stats;

    /// <summary>While true the layer draws no world into its window but mirrors the left eye: the eyes are drawn by
    /// <see cref="RenderEyes"/>, so that the world is drawn once a frame for the left eye, whose frames it gathers, and
    /// toned beside it for the window, which shows it a frame late, letterboxed.</summary>
    public bool Mirroring { get; set; }

    /// <summary>The renderer that draws the right eye over this one's scene, with the world's light from everywhere, this
    /// one's sky, exposure and fog's cells: made by <see cref="PrepareEyes"/>, or else at the first <see cref="RenderEyes"/>.</summary>
    internal SceneRenderer3D? SecondEye { get; private set; }

    /// <summary>How many times the fog's grid's textures were made, for the tests.</summary>
    internal int FogGridsMade => _fog.GridsMade;

    /// <summary>The shadow views planned for the last frame, for the tests.</summary>
    internal int ShadowViews => _shadows.PlannedViews;

    /// <summary>How many times the renderer was sized again, for the tests.</summary>
    internal int Resizes { get; private set; }

    /// <summary>How many times the tone pass's pipeline, the mirror's pipeline or the mirror's picture was made, for the
    /// tests.</summary>
    internal int OutputsMade { get; private set; }

    /// <summary>The passes the last frame turned on, for the tests.</summary>
    internal IEnumerable<string> PassesOn => _graph.Enabled;

    /// <summary>Whether the second eye, when it is made, integrates this renderer's fog cells, seen around both eyes,
    /// rather than working out cells of its own: for the tests to weigh the one against the other.</summary>
    internal bool ShareFogGrid { get; set; } = true;

    /// <summary>The left eye toned again for the window, of the eye's format and of the size the window last drawn shows
    /// it at, or the eye's before any window was: none until the eyes are prepared, or drawn while
    /// <see cref="Mirroring"/>.</summary>
    internal Texture MirrorPicture => _mirrorPicture;

    /// <summary>The frame into the window, or its mirror of the left eye while <see cref="Mirroring"/>: the window's size
    /// and format kept for the mirror to be made for.</summary>
    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        (_windowWidth, _windowHeight) = (target.Width, target.Height);
        _windowFormat = !target.Texture.IsNone ? _device.InfoOf(target.Texture).Format : GraphicsDevice.ColorFormat;
        if (Mirroring) DrawMirror(target);
        else Draw(graphics, target);
    }

    /// <summary>The largest rectangle of the eye's shape centred in the window; empty when either has no area.</summary>
    internal static Viewport MirrorPlace(uint windowWidth, uint windowHeight, uint eyeWidth, uint eyeHeight)
    {
        if (windowWidth == 0 || windowHeight == 0 || eyeWidth == 0 || eyeHeight == 0) return default;
        // As wide as the window where the window is the taller in shape, else as tall.
        var (width, height) = (ulong)windowWidth * eyeHeight <= (ulong)windowHeight * eyeWidth
            ? ((float)windowWidth, (float)((double)windowWidth * eyeHeight / eyeWidth))
            : ((float)((double)windowHeight * eyeWidth / eyeHeight), (float)windowHeight);
        return new Viewport((windowWidth - width) / 2, (windowHeight - height) / 2, width, height);
    }

    /// <summary>The window cleared black and the left eye last drawn shown in it, keeping its shape (mirror.fxs).</summary>
    private void DrawMirror(in RenderTarget target)
    {
        _clearOnly.Clear();
        var pass = target.Pass();
        (pass.Colors[0].Load, pass.Colors[0].ClearColor) = (LoadOp.Clear, Color4.Black);
        _clearOnly.BeginPass(pass);
        var info = _mirrorPicture.IsNone ? default : _device.InfoOf(_mirrorPicture);
        var place = MirrorPlace(target.Width, target.Height, info.Width, info.Height);
        if (place.Width > 0 && place.Height > 0)
        {
            MakeMirrorPipeline(_windowFormat);
            _clearOnly.SetViewport(place);
            _clearOnly.SetPipeline(_mirror);
            _clearOnly.SetTexture(0, _mirrorPicture, _linear);
            _clearOnly.Draw(3);
        }
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    /// <summary>The pipeline that draws the mirror into a window of <paramref name="format"/>, made where it is not yet.</summary>
    private void MakeMirrorPipeline(Format format)
    {
        if (!_mirror.IsNone && format == _mirrorFormat) return;
        var (shader, _) = _shaders.Create("mirror");
        Replace(ref _mirror, _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader, Depth = Everything, Cull = Cull.None, ColorFormats = [format], Label = "mirror",
        }));
        _device.Destroy(shader);
        _mirrorFormat = format;
        OutputsMade++;
    }

    /// <summary>Draws the current camera's scene for two eyes, this renderer the left, <see cref="SecondEye"/> the
    /// right; false with no world or camera, when the eyes are cleared. <paramref name="near"/> and
    /// <paramref name="far"/> are the planes the eyes were projected with.</summary>
    public bool RenderEyes(GraphicsDevice graphics, in StereoEye3D left, in StereoEye3D right, out float near, out float far)
    {
        // The second eye first, so that the left eye knows whether its fog's cells can be read by both.
        var second = MakeSecondEye(graphics);
        var drawn = DrawEye(graphics, left, second._fog.HasPartner ? right : null);
        (near, far) = (_camera.Near, _camera.Far);
        return second.DrawEye(graphics, right) && drawn;
    }

    /// <summary>Makes ready what <see cref="RenderEyes"/> draws eyes of <paramref name="left"/>'s and
    /// <paramref name="right"/>'s sizes, in images of <paramref name="format"/>, with, so that the first frame drawn for
    /// them waits on none of it: the second eye; both renderers sized to their eyes with their passes' targets made and
    /// their tone pass's pipeline for the eyes' format; the fog's grid where the world drew one last; and, for the window
    /// last drawn, the mirror's picture, black until an eye is drawn, and its pipeline. The eyes' images are not read.</summary>
    public void PrepareEyes(GraphicsDevice graphics, in StereoEye3D left, in StereoEye3D right, Format format)
    {
        var second = MakeSecondEye(graphics);
        SizeForEye(left, format);
        second.SizeForEye(right, format);
        // The fog's grid, where the world drew one last: each eye's integrated grid and the cells both read, or each eye's
        // own grid whole.
        if (_fog.GridOn && second._fog.HasPartner && SharedFogCells(left, right) is { } cells)
        {
            _fog.MakeIntegratedFor(_width, _height);
            second._fog.MakeIntegratedFor(second._width, second._height);
            _fog.HoldCells(cells.Across, cells.Down);
        }
        else if (_fog.GridOn)
        {
            _fog.MakeFor(_width, _height);
            second._fog.MakeFor(second._width, second._height);
        }
        if (_windowWidth == 0 || _windowHeight == 0) return;
        MakeMirrorPicture(format);
        MakeMirrorPipeline(_windowFormat);
    }

    /// <summary><see cref="SecondEye"/>, made the first time, with this renderer's world and settings.</summary>
    private SceneRenderer3D MakeSecondEye(GraphicsDevice graphics)
    {
        if (SecondEye is null)
        {
            SecondEye = new SceneRenderer3D(graphics, _resources, Path, this, secondEye: true);
            SecondEye.ReadExposureOf(this);
        }
        SecondEye.World = World;
        CopySettingsTo(SecondEye);
        return SecondEye;
    }

    /// <summary>The cells of the fog both eyes read, made ahead of their frames: those of their view where the runtime has
    /// said what <paramref name="left"/> and <paramref name="right"/> see, and none where that view is too wide to share;
    /// before it has, as many as a headset's eyes are likely to want, the view worked out once all the same for eyes that
    /// look ahead and see a right angle, so that the first frame runs none of it for the first time.</summary>
    private (uint Across, uint Down)? SharedFogCells(in StereoEye3D left, in StereoEye3D right)
    {
        var seen = FogView.Sees(left) && FogView.Sees(right);
        var view = FogView.Between(new Camera3D(), Core.Spatial.Transform3D.At(Vector3.Zero), seen ? left : left with { Lens = RightAngle, Rotation = Quaternion.Identity },
            seen ? right : right with { Lens = RightAngle, Rotation = Quaternion.Identity }, DrawnShare, _frame, _fog.WorkedCells, _fog.CellPixels);
        return seen ? view?.Cells : FogView.Likely(_width, _height, _fog.CellPixels);
    }

    /// <summary>A lens that sees a right angle across and down.</summary>
    private static readonly FieldOfView3D RightAngle = new(-MathF.PI / 4, MathF.PI / 4, MathF.PI / 4, -MathF.PI / 4);

    /// <summary>The renderer sized as <see cref="Draw"/> sizes it for <paramref name="eye"/>, its graph's targets made
    /// where that changed them, and the tone pass's pipeline for images of <paramref name="format"/>.</summary>
    private void SizeForEye(in StereoEye3D eye, Format format)
    {
        var scene = World is { } world && world.TryGetModule<Scene3D>(out var found) ? found : null;
        // An eye's frames are always jittered, so they are upscaled wherever the antialiasing gathers them.
        SizeTo(eye.Width, eye.Height, TemporalAntialiasing && _renderScale < 1 && (scene?.DebugView ?? DebugView3D.None) == DebugView3D.None);
        if (!_graph.Compiled) _graph.Compile();
        MakeTone(format);
        // The lens's hidden area placed on the eye's picture, and its pipelines.
        _lens.Ready(eye, _width, _height, DepthFormat, format);
    }

    /// <summary>Sizes the frame for a picture <paramref name="outWidth"/> by <paramref name="outHeight"/>, the world drawn
    /// smaller by the render scale where <paramref name="upscaled"/>; nothing is made again for the same sizes.</summary>
    private void SizeTo(uint outWidth, uint outHeight, bool upscaled)
    {
        _upscaled = upscaled;
        var (width, height) = upscaled
            ? ((uint)Math.Max(MathF.Round(outWidth * _renderScale), 1), (uint)Math.Max(MathF.Round(outHeight * _renderScale), 1))
            : (outWidth, outHeight);
        if (width != _width || height != _height || outWidth != _outWidth || outHeight != _outHeight)
            Resize(width, height, outWidth, outHeight);
    }

    /// <summary>Lets go of what <see cref="RenderEyes"/> made: the second eye's renderer and the window's mirror
    /// picture. Drawing eyes again makes them again.</summary>
    public void ReleaseEyes()
    {
        SecondEye?.Dispose();
        SecondEye = null;
        if (!_mirrorPicture.IsNone) _device.Destroy(_mirrorPicture);
        _mirrorPicture = default;
    }

    /// <summary>The frame for <paramref name="eye"/>; its fog's grid seen around both it and <paramref name="paired"/>
    /// where that is given.</summary>
    private bool DrawEye(GraphicsDevice graphics, in StereoEye3D eye, StereoEye3D? paired = null)
    {
        (_stereo, _eye, _pairedEye) = (true, eye, paired);
        try
        {
            return Draw(graphics, new RenderTarget(default, eye.Color, eye.Width, eye.Height, Color4.Black));
        }
        finally
        {
            (_stereo, _eye, _pairedEye) = (false, default, null);
        }
    }

    /// <summary>How much of the picture's size the world is drawn at, across and down.</summary>
    private Vector2 DrawnShare => new((float)_width / Math.Max(_outWidth, 1), (float)_height / Math.Max(_outHeight, 1));

    /// <summary>Reads <paramref name="owner"/>'s exposure in place of this renderer's own, as a second eye does: the
    /// eyes shown alike.</summary>
    private void ReadExposureOf(SceneRenderer3D owner)
    {
        _device.Destroy(_exposureState);
        _exposureState = owner._exposureState;
        _graph.Replace(_gExposure, _exposureState);
    }

    /// <summary>Gives <paramref name="other"/> what <see cref="Use"/> sets, but for the light from everywhere's, which
    /// it reads from this renderer, and the antialiasing and output: a setter that makes something again does so only on
    /// a change.</summary>
    private void CopySettingsTo(SceneRenderer3D other)
    {
        other.RenderScale = RenderScale;
        other.ShadowAtlasSize = ShadowAtlasSize;
        other.ShadowFilter = ShadowFilter;
        other.ShadowMomentsWanted = ShadowMomentsWanted;
        other.MostShadowedLights = MostShadowedLights;
        other.MostSunCascades = MostSunCascades;
        other.ContactShadows = ContactShadows;
        other._fog.CellPixels = _fog.CellPixels;
        other._post.FocusSamples = _post.FocusSamples;
        other._post.BlurSamples = _post.BlurSamples;
        other._post.GlowLevels = _post.GlowLevels;
        other._post.GlowStart = _post.GlowStart;
        other._post.SmaaSearch = _post.SmaaSearch;
        // The antialiasing says whether frames are gathered too: TemporalAntialiasing is read from it.
        other.Antialiasing = Antialiasing;
        other.Output = Output;
        other.PaperWhite = PaperWhite;
        other.Peak = Peak;
    }

    /// <summary>The frame into <paramref name="target"/>; false with no world or camera, when it is only cleared.</summary>
    private bool Draw(GraphicsDevice graphics, in RenderTarget target)
    {
        var started = Stopwatch.GetTimestamp();
        _frame++;
        _target = target;
        var world = World;
        Camera3D lens = default;
        Core.Spatial.Transform3D placed = default;
        Entity cameraEntity = default;
        var scene = world is not null && world.TryGetModule<Scene3D>(out var found) ? found : null;
        var capturing = Capture;
        _viewPictures = graphics.Views;
        var viewing = !ViewOf.IsNone;
        // The world's own frame: it gathers and uploads the scene, which captures, views and a second eye draw as it stands.
        var main = capturing is null && !viewing && _owner is null;
        var hasCamera = capturing is not null ? scene is not null
            : viewing ? scene is not null && scene.TryCamera(ViewOf, out cameraEntity, out lens, out placed)
            : scene is not null && scene.TryFindCamera(out cameraEntity, out lens, out placed);
        if (capturing is not null) (lens, placed) = (capturing.Lens, capturing.Placed);
        _background = scene?.Background ?? new World3D().Background;
        if (world is null || scene is null || !hasCamera)
        {
            ClearOnly(target);
            return false;
        }
        var head = placed;
        if (_stereo)
        {
            // The eye where the runtime puts it about the head, which is the camera, seeing through its own angles.
            placed = Core.Spatial.Transform3D.Compose(placed, Core.Spatial.Transform3D.At(_eye.Position) with { Rotation = _eye.Rotation });
            lens.FieldOfView = _eye.Lens.Up - _eye.Lens.Down;
            // A headset's eyes are gathered over frames whatever the camera says, so that the render scale draws them
            // smaller and upscales them.
            lens.Jitter = true;
        }
        FieldOfView3D? offAxis = _stereo ? _eye.Lens : null;
        // The world is drawn smaller and upscaled where its frames are gathered and the scale asks.
        SizeTo(target.Width, target.Height, capturing is null && lens.Jitter && TemporalAntialiasing && _renderScale < 1 && scene.DebugView == DebugView3D.None);
        if (_owner is null) Materials.MipBias = _upscaled ? MathF.Log2((float)_width / _outWidth) : 0;
        // Only gathering needs the jitter; the longer the cycle, the more of each picture pixel's places the drawn
        // world's samples fall on (FSR's eight times the square of the upscale).
        lens.Jitter &= TemporalAntialiasing;
        var jitterLength = CameraView3D.JitterCycle(_outWidth, _width);
        // A capture draws what its owner has gathered and uploaded, from a view the last frame did not see; a render
        // view what its owner has, from its own camera.
        var remade = !main;
        if (main)
        {
            _screens!.Update(world, Scene);
            if (_gi is not null) Scene.LightmapPlaces = _gi.FindLightmap(world);
            Scene.Gather(world, world.Time.Alpha);
            _meshDecals.Gather(world, scene.Transforms, world.Time.Alpha);
            _characterDecals.Gather(world, scene.Transforms, world.Time.Alpha, Scene, Pool);
            Pool.Streaming.Update(Scene, CameraView3D.From(lens, placed, _width, _height, _frame, jitterLength, offAxis), scene.LodErrorPixels, _outHeight);
            remade = Pool.Upload();
            remade |= Scene.Upload();
            Materials.PlaceLive(graphics.Views);
            Materials.Upload();
        }
        else if (capturing is not null) (_hasPrevious, _pyramidHolds) = (false, false);
        if ((Materials.Features & MaterialFeatures.Compiled & ~_shadeFeatures) != 0 || Materials.SurfacesRevision != _surfacesRevision ||
            (_transparent.IsNone && Pool.AfterIndices.Count > 0))
            MakeShading(_shadeFeatures | (Materials.Features & MaterialFeatures.Compiled));
        // A headset's eyes leave out the depth of field, as the wearer's own eyes focus, and the motion blur, which would
        // smear the world as the head turns.
        var focus = capturing is null && !_stereo && cameraEntity.TryGet<DepthOfField3D>(out var focusGiven) ? focusGiven.Value : (DepthOfField3D?)null;
        if ((_toon.Made || focus is not null) && !_lightStorage)
        {
            _lightStorage = true;
            _graph.Resize(_gLight, LightDesc());
        }
        _itemsNeeded = ItemsNeeded();
        remade |= Size(Scene.Count, Pool.Meshlets.Count, _itemsNeeded);
        if (remade) Reimport();
        _viewLayers = lens.CullMask & ~(_stereo ? RenderLayers3D.OthersEyes : RenderLayers3D.OwnEyes);
        _camera = CameraView3D.From(lens, placed, _width, _height, _frame, jitterLength, offAxis);
        if (main)
        {
            (scene.Seen, scene.SeenSize) = (_camera, new Vector2(_outWidth, _outHeight));
            // The window only mirrors a headset's eyes: there a hand points, or nothing does.
            var mouse = world.Input.Mouse;
            PointScreens(world, scene, _stereo || mouse.Locked || !mouse.Inside ? new Vector2(-1, -1) : mouse.Position);
        }
        WriteView(scene);
        _sky.Update(world, scene.Transforms, _camera, world.Time.Alpha, _frame, world.Time.Elapsed, _width, _height);
        _probes?.Update(world, scene.Transforms, world.Time.Alpha);
        // In stereo the reflection probes are left out: the second eye has none.
        _lights.Gather(world, scene.Transforms, _camera, world.Time.Alpha, _sky, _stereo ? null : _probes, capturing?.Shadows ?? true);
        if (capturing is null) _toon.Gather(world, scene.Transforms, world.Time.Alpha, _camera, _height);
        if (_toon.AtlasMade) _graph.Replace(_gToonAtlas, _toon.Atlas);
        // Two eyes read the fog's cells seen from behind them both, where their view is not too wide for that.
        FogView? sharedFog = _pairedEye is { } paired ? FogView.Between(lens, head, _eye, paired, DrawnShare, _frame, _fog.WorkedCells, _fog.CellPixels) : null;
        _fog.Update(world, scene.Transforms, _camera, world.Time.Alpha, _lights, _sky.Active, scene.DebugView == DebugView3D.None, capturing is not null,
            _frame, _width, _height, sharedFog);
        GatherFlat(world, scene, lens, capturing is null && scene.DebugView == DebugView3D.None);
        _shadows.MomentsWanted = ShadowMomentsWanted || _fog.CellsOn || _particles.Lighting;
        // Cells seen around both eyes are lit by lamps either eye sees and by the sun as far as either sees; the sun's
        // cascades still fit this eye.
        CameraView3D? seen = _fog.SharesCells && sharedFog is { } union ? union.Camera : null;
        _shadows.Plan(_lights, Scene, _camera, lens.Near, lens.Jitter && TemporalAntialiasing && scene.DebugView == DebugView3D.None, _frame,
            seen, seen is null ? null : SecondEye?._shadows);
        _decals.Gather(world, scene.Transforms, _camera, world.Time.Alpha, DecalList3D.MostFor(TilesAcross));
        _lights.ReserveDecalRows(_decals.Used || _characterDecals.Used ? _decals.Rows + _characterDecals.Rows : 0);
        _lights.Upload();
        // In stereo the screen's light is left out too: the second eye would see the left eye's.
        if (_gi is not null && capturing is null && _gi.Update(world, Scene, Pool, Materials, _lights, _camera.Eye, _camera.Orthographic || _stereo, (uint)_frame))
            _gi.Reimport(_graph);
        _decals.Upload(_lights);
        _characterDecals.Upload(_lights, _lights.DecalFirstRow + _decals.Rows);
        if (capturing is null) Materials.WritePictures();
        if (_lights.Remade) _graph.Replace(_gSpheres, _lights.Spheres);
        if (_decals.Remade)
        {
            _graph.Replace(_gDecalBounds, _decals.Bounds);
            _graph.Replace(_gDecalGroups, _decals.Groups);
        }
        SizeTiles((uint)_lights.BinnedCount, (uint)_decals.VisibleCount);
        _debugView = scene.DebugView;
        var lit = _debugView == DebugView3D.None;
        _meshDecalsOn = lit && _meshDecals.Count > 0;
        if (_meshDecalsOn)
        {
            _meshDecals.MakePipeline(Materials.Bindless, DepthFormat);
            if (_meshDecals.Fit(_width, _height)) _graph.Replace(_gMeshDecals, _meshDecals.Buffer);
        }
        // Stamps are drawn whatever the frame shows: they are made once.
        if (_characterDecals.Drawing) _characterDecals.MakePipelines(Materials.Bindless);
        if (_characterDecals.Fit()) _graph.Replace(_gSheets, _characterDecals.Sheets);
        _temporalOn = lit && lens.Jitter;
        _lens.Prepare(_stereo, _eye, _width, _height);
        // FSR sees through a perspective camera alone.
        _fsrOn = _temporalOn && _upscaler && Antialiasing == Antialiasing3D.Fsr && !_camera.Orthographic && capturing is null;
        (_fsrNear, _fsrFar, _fsrFov, _frameSeconds) = (lens.Near, lens.Far, lens.FieldOfView, world.Time.Delta);
        _meteredOn = lit && capturing is null;
        // A second eye reads the exposure its owner metered.
        if (_stereo) _meteredOn &= _owner is null;
        if (!_temporalOn) _temporalFrames = 0;
        if (_temporalOn) _parity ^= 1;
        _stillFrames = _hasPrevious && _camera.PlainViewProjection == _previousPlain ? Math.Min(_stillFrames + 1, MostTemporalFrames) : 0;
        var environment = EnvironmentOf(world);
        if (capturing is null && Antialiasing == Antialiasing3D.Smaa) _post.TonedFor(ToneFormat());
        WriteLighting(world, environment, cameraEntity, lens);
        var blur = capturing is null && !_stereo && cameraEntity.TryGet<MotionBlur3D>(out var blurGiven) ? blurGiven.Value : (MotionBlur3D?)null;
        // The window shows the left eye a frame late, when its light is gone: it is toned beside the eye now.
        var mirrored = _stereo && _owner is null && Mirroring;
        if (mirrored) MakeMirrorPicture(ToneFormat());
        var mirror = mirrored ? _device.InfoOf(_mirrorPicture) : default;
        _post.Prepare(new PostRenderer3D.Frame(lens, focus, blur, environment, _camera.Jitter, world.Time.Delta, _frame, lit && capturing is null,
            _upscaled && _temporalOn, capturing is null && Antialiasing == Antialiasing3D.Smaa, LinearTarget(), mirror.Width, mirror.Height));
        var binned = _lights.BinnedCount > 0 || _decals.VisibleCount > 0;
        _graph.SetEnabled(_scatterPass, main && Scene.Instances.ScatteredCount > 0);
        _graph.SetEnabled(_skinPass, main && Scene.SkinJobs.Count > 0);
        _graph.SetEnabled(_boundPass, main && Scene.BoundsJobs.Count > 0);
        _graph.SetEnabled(_meshDecalPass, _meshDecalsOn);
        _graph.SetEnabled(_stampPass, main && _characterDecals.Drawing);
        _graph.SetEnabled(_pictureLayersPass, main && Materials.DrawsLive);
        _graph.SetEnabled(_boundDecalsPass, _decals.VisibleCount > 0);
        _graph.SetEnabled(_binDepthPass, binned);
        _graph.SetEnabled(_binTilesPass, binned);
        _graph.SetEnabled(_binDecalTilesPass, _decals.VisibleCount > 0);
        _graph.SetEnabled(_shadePass, scene.DebugView != DebugView3D.Overdraw);
        _graph.SetEnabled(_overdrawPass, scene.DebugView == DebugView3D.Overdraw);
        var scatters = scene.DebugView != DebugView3D.Overdraw && (_shadeFeatures & MaterialFeatures.Subsurface) != 0 && Materials.Profiles.Count > 0;
        if (scatters) WriteProfiles();
        _graph.SetEnabled(_subsurfacePass, scatters);
        _graph.SetEnabled(_subsurfaceBackPass, scatters);
        _after.Begin(_camera.ViewProjection, LightList.ViewDepthRow(_camera.View), _viewLayers);
        if (lit) Scene.OfferDrawnAfter(_after);
        _after.Finish();
        var weighted = _after.WeightedCount > 0;
        _graph.SetEnabled(_colourPyramidPass, _after.Refracts);
        _graph.SetEnabled(_colourLevelsPass, _after.Refracts);
        var screenGi = capturing is null && _gi is not null && (_gi.ScreenLight || _gi.ScreenReflections);
        _graph.SetEnabled(_giColourPass, screenGi);
        _graph.SetEnabled(_giColourLevelsPass, screenGi);
        _graph.SetEnabled(_accumulatePass, weighted);
        _graph.SetEnabled(_revealPass, weighted);
        _graph.SetEnabled(_compositePass, weighted);
        _graph.SetEnabled(_transparentPass, _after.SortedCount > 0 || _particles.Drawing || _billboards.Drawing);
        _graph.SetEnabled(_particlesPass, _particles.Count > 0);
        _toon.Begin(_camera.ViewProjection, _viewLayers, Pool.Vertices.Buffer);
        if (_toon.Made && capturing is null) Scene.OfferToon(_toon);
        _toon.Finish();
        _graph.SetEnabled(_toonShadowPass, _toon.Made && _toon.Shadows);
        _graph.SetEnabled(_outlinePrepassPass, lit && _toon.OutlineCount > 0);
        _graph.SetEnabled(_outlinePass, lit && _toon.OutlineCount > 0);
        var lineArt = lit && _lightStorage && _toon.LineArt && _toon.InViewCount > 0;
        _graph.SetEnabled(_lineArtPass, lineArt);
        _graph.SetEnabled(_skyDrawPass, _sky.Active && lit);
        _graph.SetEnabled(_tonePass, capturing is null);
        _graph.SetEnabled(_mirrorPass, mirrored);
        _graph.SetEnabled(_probeCopyPass, capturing is not null);
        _graph.SetEnabled(_temporalPasses[0], _temporalOn && _parity == 0);
        _graph.SetEnabled(_temporalPasses[1], _temporalOn && _parity == 1);
        foreach (var pass in (ReadOnlySpan<int>)[_fsrMotionPass, _fsrPass, _fsrCoveragePass]) _graph.SetEnabled(pass, _fsrOn);
        _graph.SetEnabled(_histogramPass, _meteredOn);
        _graph.SetEnabled(_localSplatPass, _meteredOn);
        _graph.SetEnabled(_localBlurPass, _meteredOn);
        _graph.SetEnabled(_adaptPass, _meteredOn);
        if (_lens.On)
            _lens.Reach(LensReads(lineArt, scatters), _camera.PlainViewProjection, _hasPrevious ? _previousPlain : null, _camera.Eye, _camera.Forward,
                MathF.Max(_shadows.NearestSeen, _camera.Near));
        _graph.SetEnabled(_lensFillPass, _lens.Fills);
        _shadows.SetEnabled(_graph);
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes);
        _sky.Enable(_graph);
        _fog.Enable(_graph);
        _probes?.Enable(_graph);
        _gi?.Enable(_graph);
        _sky.Upload();
        _fog.Upload();
        _particles.Upload();
        _billboards.Upload();
        // An eye's depth goes to its own image, for the headset.
        var overlaid = _stereo ? !_eye.Depth.IsNone : main && graphics.WorldDepthWanted;
        if (overlaid && !_stereo) MakeOverlayDepth();
        _graph.SetEnabled(_overlayDepthPass, overlaid);
        // A frame of two eyes is timed from the first eye's first pass to the second eye's last.
        _graph.Execute(FirstEye ? (int)MarkFrameStart : -1, _stereo && _owner is not null ? (int)MarkFrameEnd : -1);
        if (main && !_stereo) graphics.World3D = new WorldView3D(_camera.PlainViewProjection, overlaid ? _overlayDepth : default, DepthFormat, ReversedDepth: true);
        if (main) Materials.Streaming.Read(_counters, _camera.Projection, _height, Materials.MaterialCount);
        _shadows.AfterFrame();
        CpuMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _pyramidHolds = true;
        _previousPlain = _camera.PlainViewProjection;
        _previousViewRow = LightList.ViewDepthRow(_camera.View);
        _hasPrevious = true;
        if (_temporalOn) _temporalFrames = Math.Min(_temporalFrames + 1, MostTemporalFrames);
        _fsrBefore = _fsrOn;
        _meteredBefore |= _meteredOn;
        _probes?.FrameDone();
        _probes?.Capture(graphics, world);
        _views?.Render(graphics, world);
        return true;
    }

    /// <summary>The tiles' texture as wide as the frame's binned lights and box decals need: four words of sixteen a
    /// texel; twice as tall, the decals' rows under the lights', once a frame has had decals, each tile's decal words
    /// after a texel saying which of them it has (bin-decal-tiles.fxs).</summary>
    private void SizeTiles(uint binned, uint decals)
    {
        var texels = Math.Max((binned + LightsPerTileTexel - 1) / LightsPerTileTexel, 1);
        var decalTexels = 1 + (decals + LightsPerTileTexel - 1) / LightsPerTileTexel;
        if (texels <= _texelsPerTile && decalTexels <= _decalTexelsPerTile && (decals == 0 || _tilesHoldDecals)) return;
        if (texels > _texelsPerTile) _texelsPerTile = Math.Max(texels, _texelsPerTile * 2);
        if (decalTexels > _decalTexelsPerTile) _decalTexelsPerTile = Math.Max(decalTexels, _decalTexelsPerTile * 2);
        _tilesHoldDecals |= decals > 0;
        _graph.Resize(_gTiles, TilesDesc());
    }

    /// <summary>Texels a tile for the decals: no more than the widest the tiles may be has room for.</summary>
    private uint DecalTexelsPerTile => Math.Min(_decalTexelsPerTile, (uint)DecalList3D.WidestTiles / TilesAcross);

    private TextureDesc TilesDesc() => new()
    {
        Width = TilesAcross * Math.Max(_texelsPerTile, _tilesHoldDecals ? DecalTexelsPerTile : 1),
        Height = TilesDown * (_tilesHoldDecals ? 2u : 1u), Format = Format.Rgba32Float, Usage = Usage.Storage | Usage.Sampled,
    };

    private uint TilesAcross => (_width + TilePixels - 1) / TilePixels;
    private uint TilesDown => (_height + TilePixels - 1) / TilePixels;

    /// <summary>The frame's light and how it is exposed and pictured, from the world's <see cref="Environment3D"/> and
    /// <see cref="World3D"/>, the camera's <see cref="Exposure3D"/> and the renderer's output.</summary>
    private void WriteLighting(GameWorld world, in Environment3D environment, Entity cameraEntity, in Camera3D lens)
    {
        var exposure = Capture is { } capturing ? Exposure3D.At(capturing.Ev100) : cameraEntity.TryGet<Exposure3D>(out var given) ? given.Value : new Exposure3D();
        var manual = exposure.Mode switch
        {
            ExposureMode3D.Camera => Exposure(lens.Ev100 - exposure.Compensation),
            ExposureMode3D.Fixed => Exposure(exposure.Ev100 - exposure.Compensation),
            _ => 0f,
        };
        Matrix4x4.Invert(_camera.PlainViewProjection, out var inverse);
        var viewRow = LightList.ViewDepthRow(_camera.View);
        var near = MathF.Max(lens.Near, 1e-4f);
        var far = Math.Clamp(MathF.Max(_lights.Farthest, _decals.Farthest), near * 2, MathF.Max(lens.Far, near * 2));
        // The world's sky lights what the ambient colour would: with one there is no stand-in.
        var ambient = _sky.Active ? Vector3.Zero : environment.AmbientColor.LinearRgb * environment.AmbientIntensity;
        // The eyes leave local exposure out: the second meters none, and each eye's would differ from the other's.
        var flags = _lights.Flags | (exposure.Local && !_stereo ? LocalExposureFlag : 0) | (_sky.Active ? SkyFlag : 0) | (_meshDecalsOn ? MeshDecalsFlag : 0)
            | (_characterDecals.Used ? StampsFlag : 0) | (_temporalOn ? TemporalFlag : 0) | (_lens.On ? LensFlag : 0);
        _frameHasExtras = (flags & (LightList.Extras | MeshDecalsFlag | StampsFlag)) != 0 || _decals.VisibleCount > 0;
        var block = new LightingBlock
        {
            InverseViewProjection = inverse,
            ViewDepthRow = viewRow,
            PreviousViewDepthRow = _hasPrevious ? _previousViewRow : viewRow,
            EyePlace = new Vector4(_camera.Eye, _camera.Orthographic ? 1 : 0),
            EyeForward = new Vector4(_camera.Forward, near),
            Ambient = new Vector4(ambient, 0),
            TileGrid = new Vector4(TilesAcross, TilesDown, _texelsPerTile, TilePixels),
            DepthGrid = new Vector4(near, far, DepthBins, 1 / (far - near)),
            ExposureSettings = new Vector4(manual, exposure.Compensation, exposure.MinimumEv100, exposure.MaximumEv100),
            Adaptation = new Vector4(exposure.AdaptToBright, exposure.AdaptToDark, _meteredBefore ? world.Time.UnscaledDelta : 0, (float)exposure.Metering),
            LocalExposure = new Vector4(exposure.HighlightContrast, exposure.ShadowContrast, exposure.Detail, LocalStops),
            LocalGrid = new Vector4(_localWidth, _localHeight, LocalDepth, _localWidth * _localHeight * LocalDepth * 2),
            PictureSettings = new Vector4((float)environment.Tonemap, ToneOutput(), PaperWhite, MathF.Max(Peak, PaperWhite)),
            Background = _background,
            Temporal = new Vector4(_stillFrames, StillFramesBeforeOpening, LeastCurrentShare, _temporalFrames),
            Clock = new Vector4((float)(world.Time.Elapsed % ClockSeconds), 0, 0, 0),
            DecalGrid = _decals.Grid(_lights, DecalTexelsPerTile),
            DirectionalCount = (uint)_lights.DirectionalCount, BinnedCount = (uint)_lights.BinnedCount, LightFlags = flags, LightingFrame = (uint)_frame,
        };
        MemoryMarshal.Write(_uniformBytes.AsSpan(LightingOffset), in block);
    }

    /// <summary>The world's <see cref="Environment3D"/>, or one as it starts.</summary>
    private static Environment3D EnvironmentOf(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<Environment3D>())
            if (chunk.Length > 0) return chunk.Column<Environment3D>(0)[0];
        return new Environment3D();
    }

    private void ClearOnly(in RenderTarget target)
    {
        _clearOnly.Clear();
        var pass = target.Pass();
        if (target.Clear is not null) pass.Colors[0].ClearColor = HoldsLight() ? new Color4(_background.X, _background.Y, _background.Z, _background.W) : Encoded(_background);
        _clearOnly.BeginPass(pass);
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    /// <summary>A linear colour as the eight-bit picture keeps it.</summary>
    private static Color4 Encoded(Vector4 linear) => Core.Graphics.Color.FromLinear(linear.X, linear.Y, linear.Z, linear.W);

    /// <summary>Work items enough for every instance's meshlets, in runs of 32 of one kind.</summary>
    private uint ItemsNeeded() => (uint)Math.Min(Scene.MeshletRuns + 1, int.MaxValue / (WorkItemBytes * RegionCount));

    /// <summary>The frame's lists made large enough for so many instances, meshlets and work items; true when one was
    /// made again.</summary>
    private bool Size(int instances, int meshlets, uint items)
    {
        var instanceCapacity = Math.Max((uint)instances, InstancesAtLeast);
        var itemCapacity = Math.Max(items, ItemsAtLeast);
        var clusterCapacity = (uint)Math.Clamp(Math.Max((long)meshlets * 2, instances), ClustersAtLeast, ClusterLimit);
        if (instanceCapacity <= _instanceCapacity && itemCapacity <= _itemCapacity && clusterCapacity <= _clusterCapacity) return false;
        _instanceCapacity = Math.Max(instanceCapacity, _instanceCapacity * 2);
        _itemCapacity = Math.Max(itemCapacity, _itemCapacity * 2);
        _clusterCapacity = Math.Min(Math.Max(clusterCapacity, _clusterCapacity * 2), ClusterLimit);
        _vertexCapacity = (uint)Math.Min((long)_clusterCapacity * GpuConstants.MeshletVertexLimit, VertexLimit);
        _indexCapacity = (uint)Math.Min((long)_clusterCapacity * GpuConstants.MeshletTriangleLimit * 3, IndexLimit);
        Destroy(ref _items);
        Destroy(ref _retests);
        Destroy(ref _clusters);
        Destroy(ref _clusterVertices);
        Destroy(ref _clusterIndices);
        _items = _device.CreateBuffer(BufferKind.Storage, (nuint)_itemCapacity * RegionCount * WorkItemBytes, false, "3D work items");
        _retests = _device.CreateBuffer(BufferKind.Storage, (nuint)_instanceCapacity * sizeof(uint), false, "3D retests");
        _clusters = _device.CreateBuffer(BufferKind.Storage, (nuint)_clusterCapacity * ClusterBytes, false, "3D clusters");
        if (Path == GeometryPath3D.Compute)
        {
            _clusterVertices = _device.CreateBuffer(BufferKind.Vertex, (nuint)_vertexCapacity * ClusterVertexStride, false, "3D cluster vertices", BufferUsage.Storage);
            _clusterIndices = _device.CreateBuffer(BufferKind.Index, (nuint)_indexCapacity * KindCount * sizeof(uint), false, "3D cluster indices", BufferUsage.Storage);
        }
        return true;
    }

    private void Destroy(ref GpuBuffer buffer)
    {
        if (!buffer.IsNone) _device.Destroy(buffer);
        buffer = default;
    }

    private void Resize(uint width, uint height, uint outWidth, uint outHeight)
    {
        Resizes++;
        (_width, _height) = (Math.Max(width, 1), Math.Max(height, 1));
        (_outWidth, _outHeight) = (Math.Max(outWidth, 1), Math.Max(outHeight, 1));
        _post.Resize(_width, _height, _outWidth, _outHeight);
        _shadows.Resize(_width, _height);
        _pyramidWidth = Math.Max((_width + 1) / 2, 1);
        _pyramidHeight = Math.Max((_height + 1) / 2, 1);
        _pyramidLevels = (uint)BitOperations.Log2(Math.Max(_pyramidWidth, _pyramidHeight)) + 1;
        if (!_pyramid.IsNone) _device.Destroy(_pyramid);
        _pyramid = _device.CreateTexture(new TextureDesc
        {
            Width = _pyramidWidth, Height = _pyramidHeight, MipLevels = _pyramidLevels, Format = PyramidFormat, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D depth pyramid");
        _pyramidHolds = false;
        if (!_subsurfaceTiles.IsNone) _device.Destroy(_subsurfaceTiles);
        var tiles = ((_width + SubsurfaceTileSide - 1) / SubsurfaceTileSide) * ((_height + SubsurfaceTileSide - 1) / SubsurfaceTileSide);
        _subsurfaceTiles = _device.CreateBuffer(BufferKind.Vertex, tiles * sizeof(uint), false, "3D subsurface tiles", BufferUsage.Storage);
        // The next frame reads both as the frame before's. Only Direct3D 12 begins a texture at nought, and elsewhere a
        // texture's memory may still hold what another renderer left: light, or a NaN, laid into the GI's history.
        var (pyramidWidth, pyramidHeight) = ((_width + 1) / 2, (_height + 1) / 2);
        var nought = new byte[Math.Max(_width * _height * SurfaceBytes, pyramidWidth * pyramidHeight * LightBytes)];
        if (!_surfaces.IsNone) _device.Destroy(_surfaces);
        _surfaces = _device.CreateTexture(Attachment(ScreenGi3D.SurfaceFormat), nought.AsSpan(0, (int)(_width * _height * SurfaceBytes)), "3D surfaces");
        _gi?.Resize((int)_width, (int)_height);
        if (!_colourPyramid.IsNone) _device.Destroy(_colourPyramid);
        var colourLevels = Math.Min((uint)BitOperations.Log2(Math.Max(pyramidWidth, pyramidHeight)) + 1, ColourPyramidLevels);
        _colourPyramid = _device.CreateTexture(new TextureDesc
        {
            Width = pyramidWidth, Height = pyramidHeight, MipLevels = colourLevels, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D colour pyramid");
        for (var level = 0; level < colourLevels; level++)
        {
            var (levelWidth, levelHeight) = (Math.Max(pyramidWidth >> level, 1), Math.Max(pyramidHeight >> level, 1));
            _device.WriteTexture(_colourPyramid, nought.AsSpan(0, (int)(levelWidth * levelHeight * LightBytes)),
                new TextureRegion((uint)level, 0, 0, 0, levelWidth, levelHeight, 1));
        }
        MakeHistory();
        if (!_built) return;
        _graph.Replace(_gPyramid, _pyramid);
        _graph.Replace(_gColourPyramid, _colourPyramid);
        _graph.Replace(_gSurfaces, _surfaces);
        _gi?.Reimport(_graph);
        _graph.Replace(_gSubsurfaceTiles, _subsurfaceTiles);
        _graph.Resize(_gAccumulated, Attachment(LightFormat));
        _graph.Resize(_gRevealed, Attachment(RevealFormat));
        _graph.Resize(_gDepth, Attachment(DepthFormat));
        _graph.Resize(_gPrepass, Attachment(PrepassFormat));
        _graph.Resize(_gLight, LightDesc());
        _graph.Resize(_gScattered, ScatteredDesc());
        _graph.Resize(_gFsrMotion, FsrMotionDesc());
        _graph.Resize(_gFsrLight, FsrLightDesc());
        _graph.Resize(_gTiles, TilesDesc());
        for (var at = 0; at < 2; at++)
        {
            _graph.Replace(_gHistory[at], _history[at]);
            _graph.Replace(_gHistoryDepth[at], _historyDepth[at]);
            _graph.Replace(_gHistoryToon[at], _historyToon[at]);
        }
        _graph.Replace(_gLocalCounts, _localCounts);
        _graph.Replace(_gLocalBlurred, _localBlurred);
    }

    /// <summary>What the frame keeps for the next at the picture's size, which the world may be drawn smaller than:
    /// temporal antialiasing's histories and local exposure's grid, started over.</summary>
    private void MakeHistory()
    {
        for (var at = 0; at < 2; at++)
        {
            if (!_history[at].IsNone) _device.Destroy(_history[at]);
            if (!_historyDepth[at].IsNone) _device.Destroy(_historyDepth[at]);
            if (!_historyToon[at].IsNone) _device.Destroy(_historyToon[at]);
            _history[at] = _device.CreateTexture(new TextureDesc
            {
                Width = _outWidth, Height = _outHeight, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled,
            }, label: "3D history");
            _historyDepth[at] = _device.CreateTexture(new TextureDesc
            {
                Width = _outWidth, Height = _outHeight, Format = HistoryDepthFormat, Usage = Usage.Storage | Usage.Sampled,
            }, label: "3D history depth");
            _historyToon[at] = _device.CreateTexture(new TextureDesc
            {
                Width = _outWidth, Height = _outHeight, Format = HistoryToonFormat, Usage = Usage.Storage | Usage.Sampled,
            }, label: "3D history toon share");
        }
        _temporalFrames = 0;
        (_localWidth, _localHeight) = ((_outWidth + LocalCellPixels - 1) / LocalCellPixels, (_outHeight + LocalCellPixels - 1) / LocalCellPixels);
        var words = _localWidth * _localHeight * LocalDepth * 2;
        if (!_localCounts.IsNone) _device.Destroy(_localCounts);
        _localCounts = _device.CreateBuffer<uint>(BufferKind.Storage, new uint[words], false, words * sizeof(uint), "3D local exposure counts");
        if (!_localBlurred.IsNone) _device.Destroy(_localBlurred);
        _localBlurred = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D3, Width = _localWidth, Height = _localHeight, DepthOrLayers = LocalDepth, Format = Format.Rgba16Float,
            Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D local exposure");
    }

    private TextureDesc Attachment(Format format) => new() { Width = _width, Height = _height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled };

    /// <summary>The frame's light: drawn into, read, and written in place by line art once a material is toon.</summary>
    private TextureDesc LightDesc() => Attachment(LightFormat) with
    {
        Usage = Usage.RenderTarget | Usage.Sampled | (_lightStorage ? Usage.Storage : 0),
    };

    private TextureDesc ScatteredDesc() => new() { Width = _width, Height = _height, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled };

    private TextureDesc FsrMotionDesc() => new() { Width = _width, Height = _height, Format = Format.Rg16Float, Usage = Usage.Storage | Usage.Sampled };

    private TextureDesc FsrLightDesc() => new() { Width = _outWidth, Height = _outHeight, Format = LightFormat, Usage = Usage.Storage | Usage.Sampled };

    /// <summary>Every buffer the graph knows, as they are now: some were made again, larger.</summary>
    private void Reimport()
    {
        _graph.Replace(_gInstances, Scene.Instances.Buffer);
        _graph.Replace(_gChanged, Scene.Instances.Packed);
        _graph.Replace(_gTargets, Scene.Instances.Targets);
        _graph.Replace(_gMeshes, Pool.Meshes.Buffer);
        _graph.Replace(_gLevels, Pool.Levels.Buffer);
        _graph.Replace(_gMeshlets, Pool.Meshlets.Buffer);
        _graph.Replace(_gMeshletData, Pool.MeshletData.Buffer);
        _graph.Replace(_gPool, Pool.Vertices.Buffer);
        _graph.Replace(_gAfterIndices, Pool.AfterIndices.Buffer);
        _graph.Replace(_gSkinVertices, Pool.SkinVertices.Buffer);
        _graph.Replace(_gMorphRanges, Pool.MorphRanges.Buffer);
        _graph.Replace(_gMorphDeltas, Pool.MorphDeltas.Buffer);
        _graph.Replace(_gMeshletSkins, Pool.MeshletSkins.Buffer);
        _graph.Replace(_gMeshletBones, Pool.MeshletBones.Buffer);
        _graph.Replace(_gBones, Scene.Bones.Buffer);
        _graph.Replace(_gWeights, Scene.MorphWeights.Buffer);
        _graph.Replace(_gSkinJobs, Scene.SkinJobs.Buffer);
        _graph.Replace(_gBoundsJobs, Scene.BoundsJobs.Buffer);
        _graph.Replace(_gBounds, Scene.Bounds.Buffer);
        _graph.Replace(_gItems, _items);
        _graph.Replace(_gRetests, _retests);
        _graph.Replace(_gClusters, _clusters);
        if (Path != GeometryPath3D.Compute) return;
        _graph.Replace(_gClusterVertices, _clusterVertices);
        _graph.Replace(_gClusterIndices, _clusterIndices);
    }

    /// <summary>The frame's passes, once: what each reads and writes, for the graph to order and put barriers between.</summary>
    private void Build()
    {
        Pool.Upload();
        Scene.Upload();
        var graph = _graph;
        _gInstances = graph.Import(Scene.Instances.Buffer, "instances");
        _gMeshes = graph.Import(Pool.Meshes.Buffer, "meshes");
        _gLevels = graph.Import(Pool.Levels.Buffer, "mesh levels");
        _gMeshlets = graph.Import(Pool.Meshlets.Buffer, "meshlets");
        _gMeshletData = graph.Import(Pool.MeshletData.Buffer, "meshlet words");
        _gPool = graph.Import(Pool.Vertices.Buffer, "vertices");
        _gAfterIndices = graph.Import(Pool.AfterIndices.Buffer, "corners drawn after");
        _gSkinVertices = graph.Import(Pool.SkinVertices.Buffer, "joints and weights");
        _gMorphRanges = graph.Import(Pool.MorphRanges.Buffer, "morph ranges");
        _gMorphDeltas = graph.Import(Pool.MorphDeltas.Buffer, "morph deltas");
        _gMeshletSkins = graph.Import(Pool.MeshletSkins.Buffer, "meshlet joints");
        _gMeshletBones = graph.Import(Pool.MeshletBones.Buffer, "meshlet joint list");
        _gBones = graph.Import(Scene.Bones.Buffer, "bones");
        _gWeights = graph.Import(Scene.MorphWeights.Buffer, "morph weights");
        _gSkinJobs = graph.Import(Scene.SkinJobs.Buffer, "skin jobs");
        _gBoundsJobs = graph.Import(Scene.BoundsJobs.Buffer, "bounds jobs");
        _gBounds = graph.Import(Scene.Bounds.Buffer, "bent bounds");
        _gCounters = graph.Import(_counters, "counters");
        _gArguments = graph.Import(_arguments, "arguments");
        _gItems = graph.Import(_items, "work items");
        _gRetests = graph.Import(_retests, "retests");
        _gClusters = graph.Import(_clusters, "clusters");
        (_gClusterVertices, _gClusterIndices) = Path == GeometryPath3D.Compute
            ? (graph.Import(_clusterVertices, "cluster vertices"), graph.Import(_clusterIndices, "cluster indices"))
            : (GraphResource.None, GraphResource.None);
        _gChanged = graph.Import(Scene.Instances.Packed, "changed instances");
        _gTargets = graph.Import(Scene.Instances.Targets, "changed instances' slots");
        _gPyramid = graph.Import(_pyramid, "depth pyramid", storage: true);
        _gDepth = graph.Transient(Attachment(DepthFormat), "depth");
        _gPrepass = graph.Transient(Attachment(PrepassFormat), "normals and motion");
        _gLight = graph.Transient(LightDesc(), "light");
        _gFsrMotion = graph.Transient(FsrMotionDesc(), "motion for FSR");
        _gFsrLight = graph.Transient(FsrLightDesc(), "light FSR gathered");
        _gToonAtlas = graph.Import(_toon.Atlas, "toon atlas");
        _gScattered = graph.Transient(ScatteredDesc(), "light under the surfaces");
        _gSubsurfaceDraws = graph.Import(_subsurfaceDraws, "subsurface draws");
        _gSubsurfaceTiles = graph.Import(_subsurfaceTiles, "subsurface tiles");
        _gColourPyramid = graph.Import(_colourPyramid, "colour pyramid", storage: true);
        _gSurfaces = graph.Import(_surfaces, "surfaces");
        _gAccumulated = graph.Transient(Attachment(LightFormat), "weighted light");
        _gRevealed = graph.Transient(Attachment(RevealFormat), "weighted revealage");
        _gBins = graph.Transient(new TextureDesc { Width = DepthBins, Height = 1, Format = Format.Rgba32Float, Usage = Usage.Storage | Usage.Sampled },
            "depth bins");
        _gTiles = graph.Transient(TilesDesc(), "light tiles");
        _gSpheres = graph.Import(_lights.Spheres, "light spheres");
        _gDecalBounds = graph.Import(_decals.Bounds, "decal bounds");
        _gDecalGroups = graph.Import(_decals.Groups, "decal groups");
        _gMeshDecals = graph.Import(_meshDecals.Buffer, "mesh decals");
        _gSheets = graph.Import(_characterDecals.Sheets, "decal sheets");
        _sky.Build(graph);
        _probes?.Build(graph);
        _gi?.Build(graph, _sky.AtlasResource);
        for (var at = 0; at < 2; at++)
        {
            _gHistory[at] = graph.Import(_history[at], $"gathered light {at}", storage: true);
            _gHistoryDepth[at] = graph.Import(_historyDepth[at], $"gathered depth {at}", storage: true);
            _gHistoryToon[at] = graph.Import(_historyToon[at], $"gathered toon share {at}", storage: true);
        }
        _gExposure = graph.Import(_exposureState, "exposure", storage: true);
        _gHistogram = graph.Import(_histogramCounts, "exposure histogram");
        _gLocalCounts = graph.Import(_localCounts, "local exposure counts");
        _gLocalBlurred = graph.Import(_localBlurred, "local exposure", storage: true);

        _pictureLayersPass = graph.AddPass("live pictures", DrawPictureLayers).Index;
        graph.AddPass("reset", Reset).Writes(_gCounters);
        _scatterPass = graph.AddPass("changed instances", Scatter).Binds(_gChanged).Binds(_gTargets).Writes(_gInstances).Index;
        _skinPass = graph.AddPass("bend", Bend, GraphQueue.AsyncCompute)
            .Binds(_gSkinJobs).Binds(_gSkinVertices).Binds(_gBones).Binds(_gMorphRanges).Binds(_gMorphDeltas).Binds(_gWeights).Writes(_gPool).Index;
        _boundPass = graph.AddPass("bound bent meshlets", BoundBent, GraphQueue.AsyncCompute)
            .Binds(_gBoundsJobs).Binds(_gMeshlets).Binds(_gMeshletSkins).Binds(_gMeshletBones).Binds(_gBones).Writes(_gBounds).Index;
        for (var phase = GpuConstants.FirstPhase; phase <= GpuConstants.SecondPhase; phase++)
        {
            var at = phase;
            var first = phase == GpuConstants.FirstPhase;
            var cull = graph.AddPass(first ? "cull instances" : "cull the hidden instances again", list => CullInstances(list, at))
                .Binds(_gInstances).Binds(_gMeshes).Binds(_gLevels).Reads(_gPyramid).Writes(_gCounters).Writes(_gItems).Writes(_gRetests);
            if (!first) cull.Reads(_gArguments);
            graph.AddPass(first ? "arguments for the meshlets" : "arguments for the hidden meshlets", list => Arguments(list, at, AfterInstances))
                .Writes(_gCounters).Writes(_gArguments);
            if (Path == GeometryPath3D.Compute)
            {
                graph.AddPass(first ? "cull meshlets" : "cull the hidden meshlets again", list => CullMeshlets(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gBounds).Reads(_gPyramid).Reads(_gArguments)
                    .Writes(_gItems).Writes(_gCounters).Writes(_gClusters);
                graph.AddPass(first ? "arguments for emission" : "arguments for the hidden's emission", list => Arguments(list, at, AfterMeshlets))
                    .Writes(_gCounters).Writes(_gArguments);
                graph.AddPass(first ? "emit clusters" : "emit the hidden clusters", list => Emit(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gClusters).Reads(_gArguments)
                    .Writes(_gCounters).Writes(_gClusterVertices).Writes(_gClusterIndices);
                graph.AddPass(first ? "arguments for the draws" : "arguments for the hidden's draws", list => Arguments(list, at, AfterEmission))
                    .Writes(_gCounters).Writes(_gArguments);
                graph.AddPass(first ? "prepass" : "prepass of the hidden", list => PrepassCompute(list, at))
                    .Reads(_gClusterVertices).Reads(_gClusterIndices).Reads(_gArguments).Draws(_gDepth).Draws(_gPrepass);
            }
            else
            {
                graph.AddPass(first ? "mesh prepass" : "mesh prepass of the hidden", list => PrepassMesh(list, at))
                    .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gBounds).Reads(_gPyramid).Reads(_gArguments)
                    .Writes(_gItems).Writes(_gCounters).Writes(_gClusters).Draws(_gDepth).Draws(_gPrepass);
                if (!first)
                    graph.AddPass("arguments for shading", list => Arguments(list, at, AfterMeshlets)).Writes(_gCounters).Writes(_gArguments);
            }
            // The toon outlines' hulls, into the second phase's depth: the next frame's culling sees them.
            if (!first)
                _outlinePrepassPass = graph.AddPass("toon outlines' prepass", list => Outlines(list, true))
                    .Reads(_gPool).Reads(_gAfterIndices).Draws(_gDepth).Draws(_gPrepass).Index;
            graph.AddPass(first ? "depth pyramid" : "depth pyramid for the next frame", list => BuildPyramid(list, at)).Reads(_gDepth).Writes(_gPyramid);
        }
        _shadows.AddPasses(graph, new ShadowRenderer3D.Inputs(_gInstances, _gMeshes, _gLevels, _gMeshlets, _gMeshletData, _gPool, _gBounds, _gDepth, Scene, Pool));
        _fog.Build(graph, _gPyramid, pass =>
        {
            pass.Binds(_gSpheres).Reads(_gExposure).Reads(_sky.AtlasResource);
            _shadows.ReadBy(pass);
        });
        var particlesPass = graph.AddPass("particles", RecordParticles).Binds(_gSpheres).Reads(_gExposure).Reads(_sky.AtlasResource);
        _shadows.ReadBy(particlesPass);
        _particlesPass = particlesPass.Index;
        _toonShadowPass = graph.AddPass("toon own shadows", ToonShadows).Reads(_gPool).Reads(_gAfterIndices).Draws(_gToonAtlas).Index;
        // The box decals are bound on the screen and binned with the lights; the mesh decals drawn into their buffer
        // once the depth is known.
        _boundDecalsPass = graph.AddPass("bound decals", BoundDecals).Writes(_gDecalBounds).Writes(_gDecalGroups).Index;
        _binDepthPass = graph.AddPass("bin lights by depth", BinByDepth).Binds(_gSpheres).Binds(_gDecalBounds).Binds(_gDecalGroups).Writes(_gBins).Index;
        _binTilesPass = graph.AddPass("bin lights into tiles", BinIntoTiles).Binds(_gSpheres).Reads(_gPyramid).Writes(_gTiles).Index;
        _binDecalTilesPass = graph.AddPass("bin decals into tiles", BinDecalsIntoTiles).Binds(_gDecalBounds).Binds(_gDecalGroups)
            .Reads(_gPyramid).Writes(_gTiles).Index;
        _meshDecalPass = graph.AddPass("mesh decals", DrawMeshDecals).Draws(_gDepth).Draws(_gMeshDecals).Index;
        // The decals stamped on bent meshes, into their sheets where the bend left their vertices.
        _stampPass = graph.AddPass("stamp decals", list => _characterDecals.Draw(list, _bindPictures, Pool.Vertices.Buffer))
            .Reads(_gPool).Draws(_gSheets).Index;
        _gi?.BuildScreen(graph, new ScreenInputs3D(_gDepth, _gPrepass, _gSurfaces, _gColourPyramid, _gExposure, BindScreenFrame));
        _lensFillPass = graph.AddPass("lens fill", FillLens).Draws(_gDepth).Index;
        if (Path == GeometryPath3D.Compute)
        {
            _shadePass = graph.AddPass("shade", list => ShadeCompute(list, false))
                .Reads(_gClusterVertices).Reads(_gClusterIndices).Reads(_gArguments).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource)
                .Draws(_gDepth).Draws(_gLight).Index;
            _overdrawPass = graph.AddPass("overdraw", list => ShadeCompute(list, true))
                .Reads(_gClusterVertices).Reads(_gClusterIndices).Reads(_gArguments).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource)
                .Draws(_gDepth).Draws(_gLight).Index;
        }
        else
        {
            _shadePass = graph.AddPass("shade", list => ShadeMesh(list, false))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Draws(_gDepth).Draws(_gLight).Index;
            _overdrawPass = graph.AddPass("overdraw", list => ShadeMesh(list, true))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Draws(_gDepth).Draws(_gLight).Index;
        }
        new RenderGraph.PassBuilder(graph, _shadePass).Reads(_gToonAtlas).Draws(_gSurfaces);
        new RenderGraph.PassBuilder(graph, _overdrawPass).Reads(_gToonAtlas).Draws(_gSurfaces);
        _outlinePass = graph.AddPass("toon outlines", list => Outlines(list, false))
            .Reads(_gPool).Reads(_gAfterIndices).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Reads(_sky.AtlasResource).Reads(_gToonAtlas)
            .Draws(_gDepth).Draws(_gLight).Index;
        _lineArtPass = graph.AddPass("line art", LineArt).Reads(_gDepth).Reads(_gPrepass).Writes(_gLight).Index;
        _sky.BuildClouds(graph, _gDepth);
        _skyDrawPass = graph.AddPass("sky", DrawSky)
            .Reads(_sky.SkyViewResource).Reads(_sky.TransmittanceResource).Reads(_sky.AtlasResource).Reads(_sky.CloudsResource(0)).Reads(_sky.CloudsResource(1)).Reads(_gExposure).Draws(_gDepth).Draws(_gLight).Index;
        new RenderGraph.PassBuilder(graph, _shadePass).Reads(_gMeshDecals).Reads(_gSheets);
        _subsurfacePass = graph.AddPass("subsurface", Subsurface).Reads(_gLight).Reads(_gDepth)
            .Writes(_gScattered).Writes(_gSubsurfaceDraws).Writes(_gSubsurfaceTiles).Index;
        _subsurfaceBackPass = graph.AddPass("subsurface back", SubsurfaceBack).Reads(_gScattered).Reads(_gSubsurfaceDraws).Reads(_gSubsurfaceTiles)
            .Draws(_gLight).Index;
        _fog.BuildApply(graph, _gLight, _gDepth, pass => pass.Reads(_gExposure).Reads(_sky.AtlasResource));
        _colourPyramidPass = graph.AddPass("colour pyramid", list => ColourPyramid(list, _colourPyramidFirst)).Reads(_gLight).Reads(_gDepth).Reads(_gExposure).Writes(_gColourPyramid).Index;
        _colourLevelsPass = graph.AddPass("colour pyramid levels", ColourLevels).Reads(_gColourPyramid).Index;
        // The weighted surfaces first, then the sorted ones over them.
        _accumulatePass = graph.AddPass("weighted transparency", list => DrawAfter(list, TransparentDraws3D.Mode.Accumulate))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gAccumulated).Index;
        _revealPass = graph.AddPass("weighted revealage", list => DrawAfter(list, TransparentDraws3D.Mode.Reveal))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gRevealed).Index;
        _compositePass = graph.AddPass("weighted composite", Composite).Reads(_gAccumulated).Reads(_gRevealed).Draws(_gLight).Index;
        _transparentPass = graph.AddPass("transparent", list => DrawAfter(list, TransparentDraws3D.Mode.Sorted))
            .Reads(_sky.AtlasResource).Reads(_gColourPyramid).Reads(_gPool).Reads(_gAfterIndices).Reads(_gBins).Reads(_gTiles).Reads(_gExposure).Draws(_gDepth).Draws(_gLight).Index;
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _shadePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _overdrawPass));
        if (_gi is not null)
            foreach (var pass in (ReadOnlySpan<int>)[_shadePass, _overdrawPass, _outlinePass, _accumulatePass, _revealPass, _transparentPass])
                new RenderGraph.PassBuilder(graph, pass).Reads(_gi.AtlasResource);
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _outlinePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _accumulatePass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _revealPass));
        _shadows.ReadBy(new RenderGraph.PassBuilder(graph, _transparentPass));
        foreach (var pass in (ReadOnlySpan<int>)[_accumulatePass, _revealPass, _transparentPass]) _fog.ReadBy(new RenderGraph.PassBuilder(graph, pass));
        // The colour pyramid again once all is drawn, for the next frame's screen GI to read what this one showed.
        _giColourPass = graph.AddPass("colour pyramid for the GI", list => ColourPyramid(list, _giColourFirst)).Reads(_gLight).Reads(_gDepth).Reads(_gExposure).Writes(_gColourPyramid).Index;
        _giColourLevelsPass = graph.AddPass("colour pyramid levels for the GI", ColourLevels).Reads(_gColourPyramid).Index;
        // A probe's face: the light as it is when the sky is on it, copied out for the probes' renderer.
        _probeCopyPass = graph.AddPass("probe capture", list => Capture?.Copy(list, _graph.TextureOf(_gLight))).Reads(_gLight).Index;
        // Depth of field into the light before it is gathered.
        _post.BuildFocus(graph, _gLight, _gDepth);
        // Two passes, one for each way round the histories go, so the graph knows each history's state from frame to
        // frame; one of them runs.
        for (var written = 0; written < 2; written++)
            _temporalPasses[written] = graph.AddPass("temporal antialiasing", Temporal)
                .Reads(_gLight).Reads(_gDepth).Reads(_gPrepass).Reads(_gHistory[written ^ 1]).Reads(_gHistoryDepth[written ^ 1]).Reads(_gHistoryToon[written ^ 1]).Reads(_gExposure)
                .Writes(_gHistory[written]).Writes(_gHistoryDepth[written]).Writes(_gHistoryToon[written]).Index;
        // FSR gathers the light again beside temporal antialiasing, which keeps the coverage and toon share it leaves.
        _fsrMotionPass = graph.AddPass("motion for FSR", FsrMotion).Reads(_gDepth).Reads(_gPrepass).Writes(_gFsrMotion).Index;
        _fsrPass = graph.AddPass("FSR", Fsr).Reads(_gLight).Reads(_gDepth).Reads(_gFsrMotion).Writes(_gFsrLight).Index;
        _fsrCoveragePass = graph.AddPass("coverage after FSR", FsrCoverage).Reads(_gHistory[0]).Reads(_gHistory[1]).Writes(_gFsrLight).Index;
        ReadOnlySpan<GraphResource> gathered = [_gLight, _gHistory[0], _gHistory[1], _gFsrLight];
        _post.BuildBlur(graph, gathered, _gDepth, _gPrepass);
        _histogramPass = graph.AddPass("exposure histogram", Histogram)
            .Reads(_gLight).Reads(_gHistory[0]).Reads(_gHistory[1]).Reads(_gFsrLight).Reads(_post.BlurredResource).Reads(_gExposure).Writes(_gHistogram).Index;
        _localSplatPass = graph.AddPass("local exposure grid", LocalSplat).Reads(_gLight).Reads(_gHistory[0]).Reads(_gHistory[1]).Reads(_gFsrLight).Reads(_post.BlurredResource)
            .Writes(_gLocalCounts).Index;
        _localBlurPass = graph.AddPass("local exposure blur", LocalBlur).Binds(_gLocalCounts).Writes(_gLocalBlurred).Index;
        _adaptPass = graph.AddPass("adapt exposure", Adapt).Writes(_gHistogram).Writes(_gLocalCounts).Writes(_gExposure).Index;
        _post.BuildGlowAndGrading(graph, gathered);
        _tonePass = graph.AddPass("tone", Tone).Reads(_gLight).Reads(_gHistory[0]).Reads(_gHistory[1]).Reads(_gFsrLight).Reads(_gHistoryToon[0]).Reads(_gHistoryToon[1]).Reads(_gLocalBlurred)
            .Reads(_post.BlurredResource).Reads(_post.GlowResource).Reads(_post.LookupResource).Draws(_post.TonedResource).Index;
        _mirrorPass = graph.AddPass("mirror", Mirror).Reads(_gLight).Reads(_gHistory[0]).Reads(_gHistory[1]).Reads(_gFsrLight).Reads(_gHistoryToon[0]).Reads(_gHistoryToon[1])
            .Reads(_gLocalBlurred).Reads(_post.BlurredResource).Reads(_post.GlowResource).Reads(_post.LookupResource).Index;
        _post.BuildSmaa(graph, () => _target, MarkShadedIn);
        _overlayDepthPass = graph.AddPass("depth for overlays", OverlayDepth).Reads(_gDepth).Index;
        graph.Compile();
        _built = true;
    }

    // --- The frame's numbers ---------------------------------------------------

    private void WriteView(Scene3D scene)
    {
        var plain = _camera.PlainViewProjection;
        if (!scene.FreezeCulling || !_hasPrevious)
        {
            _cullingPrevious = _hasPrevious ? _cullingPlain : plain;
            (_cullingPlain, _cullingEye, _cullingForward, _cullingOrthographic) = (plain, _camera.Eye, _camera.Forward, _camera.Orthographic);
            _cullingDetail = _camera.Projection.M22 * _outHeight / 2 / MathF.Max(scene.LodErrorPixels, Scene3D.LeastLodErrorPixels);
        }
        else _cullingPrevious = _cullingPlain;
        var view = new ViewBlock
        {
            ViewProjection = _camera.ViewProjection, MotionViewProjection = plain,
            PreviousViewProjection = _hasPrevious ? _previousPlain : plain,
            CullingViewProjection = _cullingPlain, CullingPreviousViewProjection = _cullingPrevious,
            Eye = new Vector4(_cullingEye, _cullingOrthographic ? 1 : 0), Forward = new Vector4(_cullingForward, _cullingDetail),
            Screen = new Vector4(_width, _height, 1f / _width, 1f / _height),
            Pyramid = new Vector4(_pyramidWidth, _pyramidHeight, _pyramidLevels, _pyramidHolds ? 1 : 0),
            InstanceCount = (uint)Scene.Count, ViewLayers = _viewLayers, DebugView = (uint)scene.DebugView, FrameIndex = (uint)_frame,
            ItemCapacity = _itemCapacity, ClusterCapacity = _clusterCapacity, VertexCapacity = _vertexCapacity, IndexCapacity = _indexCapacity,
        };
        CameraView3D.Planes(_cullingPlain, view.Frustum);
        MemoryMarshal.Write(_uniformBytes, in view);
        for (var slot = 0; slot < PassSlotCount; slot++)
        {
            var pass = PassOf(slot);
            MemoryMarshal.Write(_uniformBytes.AsSpan(ViewBlock.Size + slot * UniformSlot), in pass);
        }
    }

    /// <summary>The pass blocks, by slot: the instance culling and emission of each phase, the arguments of each phase
    /// and stage, and the meshlet culling of each phase and kind.</summary>
    private static PassBlock PassOf(int slot) => slot switch
    {
        < ArgumentsSlot => new PassBlock { Phase = (uint)slot },
        < MeshletsSlot => new PassBlock { Phase = (uint)((slot - ArgumentsSlot) / StagesPerPhase), Stage = (uint)((slot - ArgumentsSlot) % StagesPerPhase) },
        _ => new PassBlock { Phase = (uint)((slot - MeshletsSlot) / KindCount), Kind = (uint)((slot - MeshletsSlot) % KindCount) },
    };

    private void BindView(CommandList list) => list.SetUniformBuffer(0, _uniforms, 0, ViewBlock.Size);

    private void BindPass(CommandList list, int slot) => list.SetUniformBuffer(1, _uniforms, (uint)(ViewBlock.Size + slot * UniformSlot), UniformSlot);

    private static (uint Across, uint Down) Groups(uint groups) =>
        (Math.Clamp(groups, 1, GpuConstants.DispatchWidth), Math.Max((groups + GpuConstants.DispatchWidth - 1) / GpuConstants.DispatchWidth, 1));

    // --- The passes --------------------------------------------------------------

    private void Reset(CommandList list)
    {
        list.Timestamp(MarkStart);
        if (FirstEye) list.Timestamp(MarkFirstEyeStart);
        list.SetPipeline(_reset);
        list.SetStorageBuffer(0, _counters);
        list.Dispatch(Counter.Words / Counter.ResetGroup);
    }

    /// <summary>The instances that changed put where they go, a word a thread.</summary>
    private void Scatter(CommandList list)
    {
        var instances = Scene.Instances;
        var count = (uint)instances.ScatteredCount;
        var instanceBytes = (uint)Unsafe.SizeOf<GpuInstance>();
        list.SetPipeline(_scatter);
        list.SetStorageBuffer(0, instances.Buffer);
        list.SetStorageBuffer(1, instances.Packed, 0, count * instanceBytes);
        list.SetStorageBuffer(2, instances.Targets, 0, count * sizeof(uint));
        list.Dispatch((count * instanceBytes / sizeof(uint) + GroupSize - 1) / GroupSize);
    }

    private void Bend(CommandList list)
    {
        list.SetPipeline(_skin);
        list.SetStorageBuffer(0, Scene.SkinJobs.Buffer);
        list.SetStorageBuffer(1, Pool.Vertices.Buffer);
        list.SetStorageBuffer(2, Pool.SkinVertices.Buffer);
        list.SetStorageBuffer(3, Scene.Bones.Buffer);
        list.SetStorageBuffer(4, Pool.MorphRanges.Buffer);
        list.SetStorageBuffer(5, Pool.MorphDeltas.Buffer);
        list.SetStorageBuffer(6, Scene.MorphWeights.Buffer);
        list.Dispatch((uint)Math.Max(Scene.SkinChunks, 1), (uint)Scene.SkinJobs.Count);
    }

    private void BoundBent(CommandList list)
    {
        list.SetPipeline(_bound);
        list.SetStorageBuffer(0, Scene.BoundsJobs.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletSkins.Buffer);
        list.SetStorageBuffer(3, Pool.MeshletBones.Buffer);
        list.SetStorageBuffer(4, Scene.Bones.Buffer);
        list.SetStorageBuffer(5, Scene.Bounds.Buffer);
        list.Dispatch((uint)Math.Max(Scene.BoundsChunks, 1), (uint)Scene.BoundsJobs.Count);
    }

    private void CullInstances(CommandList list, uint phase)
    {
        list.SetPipeline(_cullInstances);
        BindView(list);
        BindPass(list, (int)phase);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshes.Buffer);
        list.SetStorageBuffer(2, _counters);
        list.SetStorageBuffer(3, _items);
        list.SetStorageBuffer(4, _retests);
        list.SetStorageBuffer(5, Pool.Levels.Buffer);
        list.SetTexture(0, _pyramid, _point);
        if (phase == GpuConstants.FirstPhase)
        {
            var (across, down) = Groups(((uint)Scene.Count + GroupSize - 1) / GroupSize);
            list.Dispatch(across, down);
        }
        else list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Retest));
    }

    private void Arguments(CommandList list, uint phase, uint stage)
    {
        list.SetPipeline(_argumentsPipeline);
        BindView(list);
        BindPass(list, ArgumentsSlot + (int)(phase * StagesPerPhase + stage));
        list.SetStorageBuffer(0, _counters);
        list.SetStorageBuffer(1, _arguments);
        list.Dispatch(1);
    }

    private void CullMeshlets(CommandList list, uint phase)
    {
        list.SetPipeline(_cullMeshlets);
        BindView(list);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, _items);
        list.SetStorageBuffer(3, _counters);
        list.SetStorageBuffer(4, _clusters);
        list.SetStorageBuffer(5, Scene.Bounds.Buffer);
        list.SetTexture(0, _pyramid, _point);
        for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
        {
            BindPass(list, MeshletsSlot + (int)(phase * KindCount + kind));
            list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Items + phase * KindCount + kind));
        }
    }

    private void Emit(CommandList list, uint phase)
    {
        list.SetPipeline(_emit);
        BindView(list);
        BindPass(list, (int)phase);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletData.Buffer);
        list.SetStorageBuffer(3, Pool.Vertices.Buffer);
        list.SetStorageBuffer(4, _clusters);
        list.SetStorageBuffer(5, _counters);
        list.SetStorageBuffer(6, _clusterVertices);
        list.SetStorageBuffer(7, _clusterIndices);
        list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Emit + phase));
    }

    private PassDesc PrepassTargets(uint phase)
    {
        var load = phase == GpuConstants.FirstPhase ? LoadOp.Clear : LoadOp.Keep;
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gPrepass), Load = load, ClearColor = new Color4(0, 0, 0, 0) };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = load, ClearDepth = 0 };
        return pass;
    }

    /// <summary>The "lens fill" pass: once what reads the scene's depth has read it, the depth of the tiles the lens hides
    /// beyond the frame's margin filled at the near plane, where nothing is then shaded.</summary>
    private void FillLens(CommandList list) => _lens.Fill(list, _graph.TextureOf(_gDepth), DepthFormat, _width, _height);

    /// <summary>How far round it, in drawn pixels, what a seen pixel shows reads the frame through the passes on, one
    /// after another (LensMask3D); without end where a refraction may read it anywhere.</summary>
    private float LensReads(bool lineArt, bool scatters)
    {
        if (_after.Refracts) return float.PositiveInfinity;
        var reads = _temporalOn ? TemporalReads : 0;
        if (_fsrOn) reads += FsrReads;
        if (_post.SmaaOn) reads += (_post.SmaaSearch + SmaaReads) * _width / (float)Math.Max(_outWidth, 1);
        if (lineArt) reads += _toon.LineReach;
        if (scatters) reads += SubsurfaceReads;
        return reads + _sky.CloudReach(_width);
    }

    /// <summary>The mesh decals into the decal buffer's layers, a pass each, over the frame's depth.</summary>
    private void DrawMeshDecals(CommandList list)
    {
        var buffer = _graph.TextureOf(_gMeshDecals);
        var depth = _graph.TextureOf(_gDepth);
        for (var layer = 0u; layer < MeshDecalRenderer3D.Layers; layer++)
        {
            list.BeginPass(MeshDecalRenderer3D.LayerPass(buffer, layer, depth));
            list.SetViewport(new Viewport(0, 0, _width, _height));
            _meshDecals.Use(list);
            BindView(list);
            BindPictures(list);
            _meshDecals.Draw(list, layer);
            list.EndPass();
        }
    }

    private void BindPictures(CommandList list)
    {
        list.SetTexture(1, Materials.MaterialTexture, _point);
        if (Materials.Bindless) list.SetBindless(Materials.Table);
        else list.SetTexture(2, Materials.PictureArray, Materials.ArraySampler);
    }

    private void PrepassCompute(CommandList list, uint phase)
    {
        list.BeginPass(PrepassTargets(phase));
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_prepass);
        BindView(list);
        list.SetVertexBuffer(0, _clusterVertices);
        list.SetIndexBuffer(_clusterIndices, IndexFormat.U32);
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Draw + phase * KindCount + GpuConstants.SolidKind));
        list.SetPipeline(_prepassMasked);
        BindView(list);
        BindPictures(list);
        list.SetVertexBuffer(0, _clusterVertices);
        list.SetIndexBuffer(_clusterIndices, IndexFormat.U32);
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Draw + phase * KindCount + GpuConstants.MaskedKind));
        list.EndPass();
    }

    private void BindMeshBuffers(CommandList list)
    {
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletData.Buffer);
        list.SetStorageBuffer(3, Pool.Vertices.Buffer);
    }

    private void PrepassMesh(CommandList list, uint phase)
    {
        list.BeginPass(PrepassTargets(phase));
        list.SetViewport(new Viewport(0, 0, _width, _height));
        for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
        {
            list.SetPipeline(kind == GpuConstants.SolidKind ? _meshPrepass : _meshPrepassMasked);
            BindView(list);
            BindPass(list, MeshletsSlot + (int)(phase * KindCount + kind));
            BindMeshBuffers(list);
            list.SetStorageBuffer(4, _items);
            list.SetStorageBuffer(5, _counters);
            list.SetStorageBuffer(6, Scene.Bounds.Buffer);
            list.SetStorageBuffer(7, _clusters);
            list.SetTexture(0, _pyramid, _point);
            if (kind == GpuConstants.MaskedKind) BindPictures(list);
            list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Items + phase * KindCount + kind));
        }
        list.EndPass();
    }

    private void BuildPyramid(CommandList list, uint phase)
    {
        list.SetPipeline(_pyramidFirst);
        BindView(list);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.SetStorageTexture(0, _pyramid, 0);
        list.Dispatch((_pyramidWidth + PyramidGroup - 1) / PyramidGroup, (_pyramidHeight + PyramidGroup - 1) / PyramidGroup);
        // Two levels a dispatch, and the last alone when the count left is odd.
        for (uint level = 1; level < _pyramidLevels; level += 2)
        {
            var two = level + 1 < _pyramidLevels;
            var coarsest = two ? level + 1 : level;
            list.Barrier(_pyramid, Access.Storage);
            list.SetPipeline(two ? _pyramidNextTwo : _pyramidNext);
            list.SetStorageTexture(0, _pyramid, level - 1);
            list.SetStorageTexture(1, _pyramid, level);
            if (two) list.SetStorageTexture(2, _pyramid, coarsest);
            var (width, height) = (Math.Max(_pyramidWidth >> (int)coarsest, 1), Math.Max(_pyramidHeight >> (int)coarsest, 1));
            list.Dispatch((width + PyramidGroup - 1) / PyramidGroup, (height + PyramidGroup - 1) / PyramidGroup);
        }
        if (phase == GpuConstants.SecondPhase) list.Timestamp(MarkCulled);
    }

    /// <summary>The frame's light, cleared to nothing drawn, over the prepass's depth.</summary>
    private PassDesc ShadeTarget()
    {
        var pass = new PassDesc { ColorCount = 2 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Clear, ClearColor = new Color4(0, 0, 0, 0) };
        // Where nothing is drawn nothing is reflected: as rough as a surface goes.
        pass.Colors[1] = new ColorAttachment { Texture = _surfaces, Load = LoadOp.Clear, ClearColor = new Color4(1, 1, 1, 1) };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        return pass;
    }

    private void BindLighting(CommandList list) => list.SetUniformBuffer(SlotLighting, _uniforms, LightingOffset, LightingBlock.Size);

    /// <summary>What the screen's GI passes read of the frame: the View and Lighting blocks and the exposure.</summary>
    private void BindScreenFrame(CommandList list)
    {
        BindView(list);
        BindLighting(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
    }

    /// <summary>What the lit passes read besides the materials: the lights and their bins, the tables, the exposure,
    /// for the <paramref name="opaque"/> ones the frame's mesh decals, and for the others the fog.</summary>
    private void BindLights(CommandList list, bool opaque = true)
    {
        BindLighting(list);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTiles, _graph.TextureOf(_gTiles), _point);
        list.SetTexture(SlotBins, _graph.TextureOf(_gBins), _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        if (opaque) list.SetTexture(SlotMeshDecals, _meshDecalsOn ? _graph.TextureOf(_gMeshDecals) : _meshDecals.Untouched1x1, _point);
        list.SetTexture(SlotSheets, opaque ? _characterDecals.Sheets : _characterDecals.Untouched1x1, _linear);
        BindGi(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
        _shadows.Bind(list);
        _sky.Bind(list);
        _toon.Bind(list, _point);
        if (!opaque) _fog.BindTransparent(list);
    }

    /// <summary>What the fog's cells are lit with: the lights, their spheres, the tables (with the profiles in them), the
    /// exposure, the shadows and the sky.</summary>
    private void BindFogLights(CommandList list)
    {
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        BindAir(list);
        _shadows.Bind(list);
    }

    /// <summary>What the fog's integration and its drawing read besides the grid: the exposure and the sky.</summary>
    private void BindAir(CommandList list)
    {
        list.SetTexture(SlotExposure, _exposureState, _point);
        _sky.Bind(list);
    }

    /// <summary>The light from everywhere the lit passes read: the world's, a second eye's and a render view's from
    /// their owner, or an empty block for a probe's faces.</summary>
    private void BindGi(CommandList list)
    {
        var viewing = !ViewOf.IsNone;
        if ((_stereo || viewing ? _gi ?? _owner?._gi : _gi) is { } gi)
        {
            gi.Bind(list, elsewhere: viewing);
            return;
        }
        list.SetUniformBuffer(GiRenderer3D.UniformSlot, _noGiBlock, 0, GiBlock.Size);
        list.SetTexture(GiRenderer3D.AtlasSlot, _noGiAtlas, _linear);
    }

    /// <summary>What the probes' rays are shaded with: what the lit passes bind for the lights, the materials and the sky.</summary>
    private void BindHitShading(CommandList list)
    {
        BindView(list);
        BindLighting(list);
        BindPictures(list);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        _sky.Bind(list);
    }

    private void ShadeCompute(CommandList list, bool overdraw)
    {
        list.BeginPass(ShadeTarget());
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(overdraw ? _overdraw : _frameHasExtras ? _shade : _plainShade);
        BindView(list);
        BindPictures(list);
        BindLights(list);
        list.SetVertexBuffer(0, _clusterVertices);
        list.SetIndexBuffer(_clusterIndices, IndexFormat.U32);
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.DrawAll + GpuConstants.SolidKind));
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.DrawAll + GpuConstants.MaskedKind));
        list.EndPass();
    }

    private void ShadeMesh(CommandList list, bool overdraw)
    {
        list.BeginPass(ShadeTarget());
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(overdraw ? _meshOverdraw : _frameHasExtras ? _meshShade : _plainShade);
        BindView(list);
        BindMeshBuffers(list);
        list.SetStorageBuffer(5, _counters);
        list.SetStorageBuffer(7, _clusters);
        BindPictures(list);
        BindLights(list);
        list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Drawn));
        list.EndPass();
    }

    /// <summary>The toon outlines' hulls: into the prepass's depth, normals and motion, or shaded over the frame's light
    /// where their prepass left them.</summary>
    private void Outlines(CommandList list, bool prepass)
    {
        if (prepass) list.BeginPass(PrepassTargets(GpuConstants.SecondPhase));
        else
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
            pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
            list.BeginPass(pass);
        }
        list.SetViewport(new Viewport(0, 0, _width, _height));
        _toon.UseOutlines(list, prepass);
        BindView(list);
        BindPictures(list);
        if (!prepass) BindLights(list);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        _toon.DrawOutlines(list);
        list.EndPass();
    }

    /// <summary>The toon characters' own shadows, each into its tile of the toon atlas.</summary>
    private void ToonShadows(CommandList list)
    {
        _toon.BeginShadows(list);
        BindView(list);
        BindPictures(list);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        _toon.DrawShadows(list);
    }

    /// <summary>Line art over the toon pixels of the frame's light, from the prepass.</summary>
    private void LineArt(CommandList list)
    {
        _toon.UseLineArt(list);
        BindView(list);
        BindLighting(list);
        _toon.DrawLineArt(list, _graph.TextureOf(_gDepth), _graph.TextureOf(_gPrepass), _graph.TextureOf(_gLight), _point, _width, _height, ImageGroup);
    }

    /// <summary>The sky over the pixels nothing was shaded on.</summary>
    private void DrawSky(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        BindView(list);
        BindLighting(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
        _sky.Draw(list);
        list.EndPass();
    }

    private void BoundDecals(CommandList list)
    {
        list.SetPipeline(_boundDecals);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _lights.Texture, _point);
        list.SetStorageBuffer(0, _decals.Bounds);
        list.SetStorageBuffer(1, _decals.Groups);
        list.Dispatch((uint)(_decals.VisibleCount + DecalList3D.DecalsPerGroup - 1) / DecalList3D.DecalsPerGroup);
    }

    private void BinByDepth(CommandList list)
    {
        list.SetPipeline(_binDepth);
        BindLighting(list);
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetStorageBuffer(1, _decals.Bounds);
        list.SetStorageBuffer(2, _decals.Groups);
        list.SetStorageTexture(0, _graph.TextureOf(_gBins));
        // A group of threads for each bin.
        list.Dispatch(DepthBins);
    }

    private void BinIntoTiles(CommandList list)
    {
        list.SetPipeline(_binTiles);
        BindView(list);
        BindLighting(list);
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetTexture(0, _pyramid, _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        list.Dispatch((TilesAcross * _texelsPerTile + ImageGroup - 1) / ImageGroup, (TilesDown + ImageGroup - 1) / ImageGroup);
    }

    private void BinDecalsIntoTiles(CommandList list)
    {
        list.SetPipeline(_binDecalTiles);
        BindView(list);
        BindLighting(list);
        list.SetStorageBuffer(0, _decals.Bounds);
        list.SetStorageBuffer(1, _decals.Groups);
        list.SetTexture(0, _pyramid, _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        // A group of threads for each tile.
        list.Dispatch(TilesAcross, TilesDown);
    }

    /// <summary>Temporal antialiasing at the drawn size, or upscaling to the picture's where the world was drawn smaller.</summary>
    private void Temporal(CommandList list)
    {
        list.SetPipeline(_upscaled ? _temporalUpscale : _temporal);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(2, _graph.TextureOf(_gPrepass), _point);
        list.SetTexture(3, _history[_parity ^ 1], _linear);
        list.SetTexture(4, _historyDepth[_parity ^ 1], _point);
        list.SetTexture(5, _historyToon[_parity ^ 1], _linear);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageTexture(0, _history[_parity]);
        list.SetStorageTexture(1, _historyDepth[_parity]);
        list.SetStorageTexture(2, _historyToon[_parity]);
        list.Dispatch((_outWidth + ImageGroup - 1) / ImageGroup, (_outHeight + ImageGroup - 1) / ImageGroup);
    }

    /// <summary>The prepass's motion on its own, and the sky's where nothing was drawn, as FSR reads it.</summary>
    private void FsrMotion(CommandList list)
    {
        list.SetPipeline(_fsrMotion);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(1, _graph.TextureOf(_gPrepass), _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gFsrMotion));
        list.Dispatch((_width + ImageGroup - 1) / ImageGroup, (_height + ImageGroup - 1) / ImageGroup);
    }

    /// <summary>The light gathered and upscaled by AMD's FSR 3.1: its motion is from where a pixel was to where it is
    /// in parts of the picture, which FSR wants the other way in drawn pixels.</summary>
    private void Fsr(CommandList list)
    {
        list.Upscale(new UpscaleDesc
        {
            Color = _graph.TextureOf(_gLight), Depth = _graph.TextureOf(_gDepth), Motion = _graph.TextureOf(_gFsrMotion), Output = _graph.TextureOf(_gFsrLight),
            RenderWidth = _width, RenderHeight = _height, JitterX = _camera.Jitter.X, JitterY = _camera.Jitter.Y,
            MotionScaleX = -(float)_width, MotionScaleY = -(float)_height, Sharpness = FsrSharpness, FrameSeconds = _frameSeconds,
            NearPlane = _fsrNear, FarPlane = _fsrFar, VerticalFov = _fsrFov,
            Flags = UpscaleFlags.Hdr | UpscaleFlags.DepthReversed | (_fsrBefore && _temporalFrames > 0 ? UpscaleFlags.None : UpscaleFlags.Reset),
        });
    }

    /// <summary>How much of each pixel the world covers, from temporal antialiasing, into FSR's light.</summary>
    private void FsrCoverage(CommandList list)
    {
        list.SetPipeline(_fsrCoverage);
        list.SetTexture(0, _history[_parity], _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gFsrLight));
        list.Dispatch((_outWidth + ImageGroup - 1) / ImageGroup, (_outHeight + ImageGroup - 1) / ImageGroup);
    }

    /// <summary>The materials' subsurface profiles written again where they changed, into a texture grown to hold them.</summary>
    private void WriteProfiles()
    {
        var profiles = Materials.Profiles;
        if (_profilesRevision == Materials.ProfilesRevision) return;
        _profilesRevision = Materials.ProfilesRevision;
        var width = (uint)BitOperations.RoundUpToPowerOf2((uint)profiles.Count);
        if (_profiles.IsNone || _device.InfoOf(_profiles).Width < width)
        {
            if (!_profiles.IsNone) _device.Destroy(_profiles);
            _profiles = _device.CreateTexture(new TextureDesc { Width = width, Height = 1, Format = Format.Rgba32Float, Usage = Usage.Sampled },
                label: "3D subsurface profiles");
            _profileFloats = new float[width * 4];
        }
        for (var slot = 0; slot < profiles.Count; slot++) profiles[slot].CopyTo(_profileFloats, slot * 4);
        _device.WriteTexture(_profiles, MemoryMarshal.AsBytes(_profileFloats.AsSpan(0, profiles.Count * 4)),
            new TextureRegion(0, 0, 0, 0, (uint)profiles.Count, 1, 1));
    }

    /// <summary>The light under the surfaces gathered as each one's profile spreads it, from the checkerboard the
    /// shading left.</summary>
    private void Subsurface(CommandList list)
    {
        list.SetPipeline(_subsurface);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(2, _profiles, _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gScattered));
        list.SetStorageBuffer(0, _subsurfaceDraws);
        list.SetStorageBuffer(1, _subsurfaceTiles);
        list.Dispatch((_width + ImageGroup - 1) / ImageGroup, (_height + ImageGroup - 1) / ImageGroup);
    }

    /// <summary>The gathered light drawn back into the frame's over the tiles the subsurface pass listed, where it wrote
    /// a pixel's; this frame's draw is the one of its parity.</summary>
    private void SubsurfaceBack(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_subsurfaceBack);
        BindView(list);
        list.SetTexture(0, _graph.TextureOf(_gScattered), _point);
        list.SetVertexBuffer(0, _subsurfaceTiles);
        list.DrawIndirect(_subsurfaceDraws, (uint)(_frame & 1) * SubsurfaceDrawWords * sizeof(uint));
        list.EndPass();
    }

    /// <summary>The colour pyramid's first level from the frame's light and depth by <paramref name="first"/>: the opaque
    /// frame's for the surfaces drawn after, or the whole frame's for the next frame's screen GI. The GPU makes the others.</summary>
    private void ColourPyramid(CommandList list, Pipeline first)
    {
        list.SetPipeline(first);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageTexture(0, _colourPyramid, 0);
        var (width, height) = ((_width + 1) / 2, (_height + 1) / 2);
        list.Dispatch((width + ImageGroup - 1) / ImageGroup, (height + ImageGroup - 1) / ImageGroup);
    }

    /// <summary>The colour pyramid's levels past the first, where the picture is large enough to have any.</summary>
    private void ColourLevels(CommandList list)
    {
        if (_device.InfoOf(_colourPyramid).MipLevels > 1) list.GenerateMips(_colourPyramid);
    }

    /// <summary>The surfaces drawn after the opaque ones, as <paramref name="mode"/> says: sorted over the frame's light,
    /// or weighted into the sums of their light or of what they hide, each started empty.</summary>
    private void DrawAfter(CommandList list, TransparentDraws3D.Mode mode)
    {
        var (target, pipeline) = mode switch
        {
            TransparentDraws3D.Mode.Sorted => (_gLight, _transparent),
            TransparentDraws3D.Mode.Accumulate => (_gAccumulated, _accumulate),
            _ => (_gRevealed, _reveal),
        };
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment
        {
            Texture = _graph.TextureOf(target), Load = mode == TransparentDraws3D.Mode.Sorted ? LoadOp.Keep : LoadOp.Clear,
            ClearColor = mode == TransparentDraws3D.Mode.Reveal ? new Color4(1, 1, 1, 1) : new Color4(0, 0, 0, 0),
        };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        BindTransparent(list, pipeline);
        if (mode != TransparentDraws3D.Mode.Sorted)
        {
            _after.Record(list, mode);
            list.EndPass();
            return;
        }
        // The sprites cut by their alpha first, as the solid surfaces; then the flat things among the sorted surfaces,
        // the farthest first.
        if (_billboards.DrawSolid(list, _characterDecals.Untouched1x1, _linear)) BindTransparent(list, pipeline);
        _after.Record(list, mode, _drawFlatFartherThan, _rebindTransparent);
        DrawFlatFartherThan(list, float.NegativeInfinity);
        list.EndPass();
    }

    /// <summary>What the surfaces drawn after the opaque ones read, bound with <paramref name="pipeline"/>: again after
    /// a flat thing drawn among them. A frame with no such surfaces may have no pipeline made for them yet.</summary>
    private void BindTransparent(CommandList list, Pipeline pipeline)
    {
        if (!pipeline.IsNone) list.SetPipeline(pipeline);
        BindView(list);
        BindPictures(list);
        BindLights(list, opaque: false);
        list.SetVertexBuffer(0, Pool.Vertices.Buffer);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        list.SetTexture(SlotColourPyramid, _colourPyramid, _trilinear);
    }

    /// <summary>The sprites, labels and emitters farther along the view than <paramref name="along"/> not drawn yet, the
    /// farthest first; whether any was drawn.</summary>
    private bool DrawFlatFartherThan(CommandList list, float along)
    {
        var drew = false;
        while (true)
        {
            var (sprite, emitter) = (_billboards.NextAlong, _particles.NextAlong);
            var farthest = MathF.Max(sprite, emitter);
            if (!(farthest > along)) return drew;
            if (sprite >= emitter) _billboards.DrawNext(list, _characterDecals.Untouched1x1, _linear);
            else _particles.DrawNext(list, _characterDecals.Untouched1x1, _linear);
            drew = true;
        }
    }

    /// <summary>The frame's sprites, labels and emitters, gathered where the frame is lit and not a probe's: their
    /// pictures put in the table, and the emitters' blocks written.</summary>
    private void GatherFlat(GameWorld world, Scene3D scene, in Camera3D lens, bool drawn)
    {
        var layers = drawn ? _viewLayers : 0;
        var row = LightList.ViewDepthRow(_camera.View);
        var far = float.IsFinite(lens.Far) ? MathF.Min(lens.Far, FarthestSort) : FarthestSort;
        _particles.Gather(world, scene.Transforms, _camera, world.Time.Alpha, layers, far, Materials, row);
        _billboards.Gather(world, scene.Transforms, _camera, world.Time.Alpha, layers, Materials, row, _viewPictures!);
        _shadows.FrameDepthWanted = _particles.Drawing;
    }

    /// <summary>The "particles" pass: the emitters moved on, lit and sorted.</summary>
    private void RecordParticles(CommandList list) => _particles.Record(list, BindParticleFrame, BindParticleLights);

    private void BindParticleFrame(CommandList list)
    {
        BindView(list);
        BindLighting(list);
    }

    private void BindParticleLights(CommandList list)
    {
        BindFogLights(list);
        _fog.Bind(list);
    }

    /// <summary>The pipeline sprites, labels and particles are drawn with, an instance a quad, blended as
    /// <paramref name="blend"/> says.</summary>
    private Pipeline MakeBillboardDraw(SpriteBlend blend, BillboardRenderer3D.DepthWay depth) =>
        Raster(Materials.Bindless ? "billboards" : "billboards-array", LightFormat,
            depth switch { BillboardRenderer3D.DepthWay.Written => CutInFront, BillboardRenderer3D.DepthWay.None => Everything, _ => InFront }, FlatBlend(blend),
            BillboardRenderer3D.Attributes, stride: BillboardRenderer3D.QuadBytes, step: VertexStep.PerInstance, topology: Topology.TriangleStrip);

    /// <summary>How a flat thing's light meets the frame's: over it, added, taken away, or multiplying it. Alpha adds up as
    /// the sorted surfaces' does, for how reactive a pixel is.</summary>
    private static BlendState FlatBlend(SpriteBlend blend) => blend switch
    {
        SpriteBlend.Additive => new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Add),
        SpriteBlend.Subtractive => new(true, BlendFactor.One, BlendFactor.One, BlendOp.ReverseSubtract, BlendFactor.Zero, BlendFactor.One, BlendOp.Add),
        SpriteBlend.Multiply => new(true, BlendFactor.DstColor, BlendFactor.Zero, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add),
        _ => Over,
    };

    /// <summary>The weighted surfaces' light, over their weights, drawn over the frame's as much as they hide it.</summary>
    private void Composite(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_composite);
        list.SetTexture(0, _graph.TextureOf(_gAccumulated), _point);
        list.SetTexture(1, _graph.TextureOf(_gRevealed), _point);
        list.Draw(3);
        list.EndPass();
    }

    /// <summary>The frame's light as temporal antialiasing gathered it, where it ran, at the picture's size.</summary>
    private Texture GatheredLight => _fsrOn ? _graph.TextureOf(_gFsrLight) : _temporalOn ? _history[_parity] : _graph.TextureOf(_gLight);

    /// <summary>The frame's light as the metering, the glow and the tone pass read it: motion-blurred where it is.</summary>
    private Texture FrameLight => _post.BlurOn ? _post.Blurred : GatheredLight;

    /// <summary>Whether the picture's target holds linear light, which SMAA finds edges in after a square root.</summary>
    private bool LinearTarget() => Toned == Output3D.ScRgb || HoldsLight();

    /// <summary>Whether the eight-bit picture is handed linear values: a target that encodes sRGB itself, and an eye's
    /// linear image, which the headset reads as light.</summary>
    private bool HoldsLight() => ToneOutput() is ToneIntoSrgb or ToneLinear;

    /// <summary>What tone.fxs makes of the picture: the output's kind, or for eight bits the values the target keeps.</summary>
    private float ToneOutput() => Toned != Output3D.Sdr ? (float)Toned
        : ToneFormat() is Format.Rgba8UnormSrgb or Format.Bgra8UnormSrgb ? ToneIntoSrgb
        : _stereo ? ToneLinear : (float)Output3D.Sdr;

    /// <summary>The output the frame is toned for: an eye's, like the window's mirror of it, is eight-bit.</summary>
    private Output3D Toned => _stereo ? Output3D.Sdr : Output;

    /// <summary>The format the tone pass writes: the output's, or the target's.</summary>
    private Format ToneFormat() => Toned switch
    {
        Output3D.ScRgb => Format.Rgba16Float,
        Output3D.Hdr10 => Format.Rgb10A2Unorm,
        _ => !_target.Texture.IsNone ? _device.InfoOf(_target.Texture).Format : GraphicsDevice.ColorFormat,
    };

    private void Histogram(CommandList list)
    {
        list.SetPipeline(_histogram);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, FrameLight, _point);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageBuffer(0, _histogramCounts);
        const uint across = HistogramGroup * HistogramPixels;
        list.Dispatch((_outWidth + across - 1) / across, (_outHeight + across - 1) / across);
    }

    private void LocalSplat(CommandList list)
    {
        list.SetPipeline(_localSplat);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, FrameLight, _point);
        list.SetStorageBuffer(0, _localCounts);
        list.Dispatch(_localWidth, _localHeight);
    }

    private void LocalBlur(CommandList list)
    {
        list.SetPipeline(_localBlur);
        BindLighting(list);
        list.SetStorageBuffer(0, _localCounts);
        list.SetStorageTexture(0, _localBlurred);
        list.Dispatch((_localWidth + LocalBlurGroup - 1) / LocalBlurGroup, (_localHeight + LocalBlurGroup - 1) / LocalBlurGroup,
            (LocalDepth + LocalBlurGroup - 1) / LocalBlurGroup);
    }

    private void Adapt(CommandList list)
    {
        list.SetPipeline(_adapt);
        BindLighting(list);
        list.SetStorageBuffer(0, _histogramCounts);
        list.SetStorageBuffer(1, _localCounts);
        list.SetStorageTexture(0, _exposureState);
        list.Dispatch(1);
    }

    /// <summary>Where <paramref name="pointer"/>, in the picture's pixels, meets the 2D worlds shown on meshes, through
    /// the camera of the frame drawn last: for their controls.</summary>
    internal void PointScreens(GameWorld world, Scene3D scene, Vector2 pointer) =>
        _screens?.Point(world, scene.Transforms, _camera, pointer, _outWidth, _outHeight);

    /// <summary>The "live pictures" pass, where the materials' pictures are layers of an array: each picture a view
    /// drew put into its layer (picture-layer.fxs).</summary>
    private void DrawPictureLayers(CommandList list)
    {
        if (_pictureLayer.IsNone)
        {
            var (shader, _) = _shaders.Create("picture-layer");
            _pictureLayer = _device.CreatePipeline(new PipelineSetup
            {
                Shader = shader, Depth = Everything, Cull = Cull.None, ColorFormats = [MaterialTable.LayerFormat], Label = "picture-layer",
            });
            _device.Destroy(shader);
        }
        Materials.DrawLive(list, _viewPictures!, _pictureLayer, _linear);
    }

    /// <summary>A depth at the picture's size for the layers over the world, made again when the picture's size
    /// changes.</summary>
    private void MakeOverlayDepth()
    {
        if (!_overlayDepth.IsNone)
        {
            var info = _device.InfoOf(_overlayDepth);
            if (info.Width == _outWidth && info.Height == _outHeight) return;
            _device.Destroy(_overlayDepth);
        }
        _overlayDepth = _device.CreateTexture(new TextureDesc
        {
            Width = _outWidth, Height = _outHeight, Format = DepthFormat, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D depth for overlays");
    }

    /// <summary>The "depth for overlays" pass: the world's depth drawn at the picture's size (overlay-depth.fxs).</summary>
    private void OverlayDepth(CommandList list)
    {
        if (_overlayDepthCopy.IsNone)
        {
            var (shader, _) = _shaders.Create("overlay-depth", depthOnly: true);
            _overlayDepthCopy = _device.CreatePipeline(new PipelineSetup
            {
                Shader = shader, Depth = Overwrite, Cull = Cull.None, ColorFormats = [], DepthFormat = DepthFormat, Label = "overlay-depth",
            });
            _device.Destroy(shader);
        }
        var pass = new PassDesc();
        pass.Depth = new DepthAttachment { Texture = _stereo ? _eye.Depth : _overlayDepth, Load = LoadOp.DontCare };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        list.SetPipeline(_overlayDepthCopy);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.Draw(3);
        // What the lens hides is handed to the headset as nothing, as the eye's depth is cleared.
        if (_lens.On) _lens.PaintDepth(list, DepthFormat);
        list.EndPass();
    }

    /// <summary>The picture into the layer's target, or for SMAA into a picture of the target's format that SMAA
    /// draws into the target: the tone pass's pipeline is made for the format the first time it is drawn into.</summary>
    private void Tone(CommandList list)
    {
        var format = ToneFormat();
        MakeTone(format);
        if (_post.SmaaOn)
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _post.TonedFor(format), Load = LoadOp.DontCare };
            list.BeginPass(pass);
        }
        else list.BeginPass(_target.Pass());
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        list.SetPipeline(_tone);
        BindTone(list);
        list.Draw(3);
        if (_lens.On && !_post.SmaaOn) _lens.PaintColour(list, _toneFormat);
        list.EndPass();
        if (!_post.SmaaOn) MarkShadedIn(list);
    }

    /// <summary>The tone pass's pipeline for pictures of <paramref name="format"/>, made where it is not yet.</summary>
    private void MakeTone(Format format)
    {
        if (!_tone.IsNone && format == _toneFormat) return;
        Replace(ref _tone, Raster("tone", format, Everything, default, [], depthTarget: false));
        _toneFormat = format;
        OutputsMade++;
    }

    /// <summary>Where the frame's picture is done: for the first eye of two, also as that eye's own end. What the lens
    /// hides is left at the clear colour, painted over the picture by the tone pass, or after SMAA drew it.</summary>
    private void MarkShadedIn(CommandList list)
    {
        if (_lens.On && _post.SmaaOn)
        {
            var pass = _target.Pass();
            pass.Colors[0].Load = LoadOp.Keep;
            list.BeginPass(pass);
            list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
            _lens.PaintColour(list, _toneFormat);
            list.EndPass();
        }
        list.Timestamp(MarkShaded);
        if (FirstEye) list.Timestamp(MarkFirstEyeShaded);
    }

    /// <summary>The "mirror" pass: the left eye toned again, into the picture the window shows while a headset shows
    /// the game, of the eye's format and the size the window shows it at, through the tone pass's own pipeline: the
    /// picture holds what the eye does.</summary>
    private void Mirror(CommandList list)
    {
        var size = _device.InfoOf(_mirrorPicture);
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _mirrorPicture, Load = LoadOp.DontCare };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, size.Width, size.Height));
        list.SetPipeline(_tone);
        BindTone(list, mirror: true);
        list.Draw(3);
        // The window shows what the eye does: black where the lens hides it.
        if (_lens.On) _lens.PaintColour(list, _toneFormat);
        list.EndPass();
    }

    /// <summary>What the tone pass reads, for the picture and the mirror alike (tone.fxs): the mirror reads the light
    /// filtered, between its pixels.</summary>
    private void BindTone(CommandList list, bool mirror = false)
    {
        BindView(list);
        BindLighting(list);
        if (mirror) _post.BindMirror(list);
        else _post.Bind(list);
        list.SetTexture(0, FrameLight, mirror ? _linear : _point);
        list.SetTexture(2, _tables.BlueNoise, _point);
        list.SetTexture(3, _localBlurred, _linear);
        list.SetTexture(4, _historyToon[_parity], _point);
        list.SetTexture(5, _post.Glow, _linear);
        list.SetTexture(6, _post.Lookup, _linear);
        _toon.BindBlock(list);
    }

    /// <summary>The picture the window mirrors the left eye from, of the eye's <paramref name="format"/> and the size the
    /// window last drawn shows it at, or the eye's before any window was, made again when either changes, and black until
    /// the mirror pass draws it.</summary>
    private void MakeMirrorPicture(Format format)
    {
        var place = MirrorPlace(_windowWidth, _windowHeight, _outWidth, _outHeight);
        var (width, height) = place.Width > 0 && place.Height > 0
            ? ((uint)Math.Max(MathF.Round(place.Width), 1), (uint)Math.Max(MathF.Round(place.Height), 1))
            : (_outWidth, _outHeight);
        if (!_mirrorPicture.IsNone)
        {
            var info = _device.InfoOf(_mirrorPicture);
            if (info.Width == width && info.Height == height && info.Format == format) return;
            _device.Destroy(_mirrorPicture);
        }
        _mirrorPicture = _device.CreateTexture(new TextureDesc
        {
            Width = width, Height = height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "3D mirror");
        OutputsMade++;
        _clearOnly.Clear();
        _clearOnly.BeginPass(new RenderTarget(default, _mirrorPicture, width, height, Color4.Black).Pass());
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    // --- What the frame did --------------------------------------------------------

    /// <summary>The last frame's counters, read back from the GPU (which waits for it), and its timings where the
    /// device keeps them.</summary>
    public Renderer3DStats ReadStats()
    {
        Span<uint> counters = stackalloc uint[Counter.Count];
        _device.ReadBuffer(_counters, 0, counters);
        double culling = 0, frame = 0;
        if (!_device.TryGetTimings(out _timings)) _timings = default;
        ref readonly var timings = ref _timings;
        if ((timings.Kept & (1u << (int)MarkCulled)) != 0)
        {
            culling = (timings.Marks[(int)MarkCulled] - timings.Marks[(int)MarkStart]) / NanosecondsPerMillisecond;
            if ((timings.Kept & (1u << (int)MarkShaded)) != 0)
                frame = (timings.Marks[(int)MarkShaded] - timings.Marks[(int)MarkStart]) / NanosecondsPerMillisecond;
        }
        Span<int> read = MemoryMarshal.Cast<uint, int>(counters);
        return new Renderer3DStats(
            Scene.Count, read[Counter.InstancesTested], read[Counter.InstancesSeen], read[Counter.InstancesSeenLate],
            read[Counter.MeshletsTested], read[Counter.MeshletsSeen],
            read[Counter.MeshletsDropped + (int)CullResult.OutsideFrustum], read[Counter.MeshletsDropped + (int)CullResult.FacingAway],
            read[Counter.MeshletsDropped + (int)CullResult.TooSmall], read[Counter.MeshletsDropped + (int)CullResult.Hidden],
            read[Counter.Clusters], read[Counter.Triangles], read[Counter.Overflow], culling, frame);
    }

    /// <summary>The GPU's time over the newest frame <see cref="RenderEyes"/> drew that the GPU has finished, in
    /// milliseconds: <paramref name="frame"/> from the first pass of the left eye's graph, the light from everywhere and
    /// the sky made once a frame among them, to the last of the right eye's, the window's mirror between; and
    /// <paramref name="eyes"/>, each eye's own from its start to its picture as <see cref="ReadStats"/> times a frame, added
    /// together. It never waits: false where the device keeps no timings or the frames finished since the device's timings
    /// were last read were not drawn for two eyes. Reading closes the timings of the frames drawn since, so it is read once
    /// a frame, after the eyes.</summary>
    public bool TryReadStereoMilliseconds(out double frame, out double eyes)
    {
        (frame, eyes) = (0, 0);
        if (!_device.TryGetTimings(out var timings) || (timings.Kept & StereoMarks) != StereoMarks) return false;
        var marks = timings.Marks;
        frame = (marks[(int)MarkFrameEnd] - marks[(int)MarkFrameStart]) / NanosecondsPerMillisecond;
        eyes = (marks[(int)MarkFirstEyeShaded] - marks[(int)MarkFirstEyeStart] + marks[(int)MarkShaded] - marks[(int)MarkStart]) / NanosecondsPerMillisecond;
        return true;
    }

    public void Dispose()
    {
        SecondEye?.Dispose();
        // A second eye's exposure is its owner's, let go of there.
        if (_owner?.SecondEye == this) _exposureState = default;
        _graph.Dispose();
        ReadOnlySpan<Pipeline> pipelines =
        [
            _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound,
            _cullMeshlets, _emit, _prepass, _prepassMasked, _shade, _plainShade, _overdraw, _meshPrepass, _meshPrepassMasked, _meshShade, _meshOverdraw,
            _binDepth, _binTiles, _histogram, _adapt, _localSplat, _localBlur, _temporal, _temporalUpscale, _fsrMotion, _fsrCoverage, _tone, _readTexels, _readVolume, _subsurface, _subsurfaceBack,
            _boundDecals, _binDecalTiles,
            _colourPyramidFirst, _giColourFirst, _composite, _transparent, _accumulate, _reveal, _overlayDepthCopy, _pictureLayer, _mirror,
        ];
        foreach (var pipeline in pipelines)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        ReadOnlySpan<GpuBuffer> buffers =
            [_uniforms, _counters, _arguments, _items, _retests, _clusters, _clusterVertices, _clusterIndices, _histogramCounts, _localCounts,
             _subsurfaceDraws, _subsurfaceTiles];
        foreach (var buffer in buffers)
            if (!buffer.IsNone) _device.Destroy(buffer);
        ReadOnlySpan<Texture> textures = [_overlayDepth, _mirrorPicture, _pyramid, _history[0], _history[1], _historyDepth[0], _historyDepth[1], _historyToon[0], _historyToon[1], _exposureState, _localBlurred, _profiles, _colourPyramid, _surfaces];
        foreach (var texture in textures)
            if (!texture.IsNone) _device.Destroy(texture);
        _lights.Dispose();
        _decals.Dispose();
        _meshDecals.Dispose();
        _characterDecals.Dispose();
        _shadows.Dispose();
        _tables.Dispose();
        _probes?.Dispose();
        _gi?.Dispose();
        _device.Destroy(_noGiBlock);
        _device.Destroy(_noGiAtlas);
        _sky.Dispose();
        _fog.Dispose();
        _post.Dispose();
        _device.Destroy(_point);
        _device.Destroy(_linear);
        _device.Destroy(_trilinear);
        _after.Dispose();
        _particles.Dispose();
        _billboards.Dispose();
        _views?.Dispose();
        _toon.Dispose();
        _lens.Dispose();
        if (_owner is not null) return;
        Scene.Dispose();
        Materials.Dispose();
        Pool.Dispose();
    }
}

/// <summary>What a meshlet's culling found, as the shaders count it.</summary>
internal enum CullResult { Seen, OutsideFrustum, FacingAway, TooSmall, Hidden }
