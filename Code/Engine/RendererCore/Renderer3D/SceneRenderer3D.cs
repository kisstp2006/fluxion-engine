// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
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
public sealed partial class SceneRenderer3D : RenderLayer, IDisposable
{
    private const int UniformSlot = 256;
    private const int InstanceSlots = 2, ArgumentSlots = 6, MeshletSlots = 4;
    private const int ArgumentsSlot = InstanceSlots, MeshletsSlot = ArgumentsSlot + ArgumentSlots;
    private const int ShadeSlot = MeshletsSlot + MeshletSlots, PassSlotCount = ShadeSlot + GpuConstants.ShadedKinds;
    private const int StagesPerPhase = 3;
    private const int UniformBytes = ViewBlock.Size + PassSlotCount * UniformSlot;
    private const int LightingOffset = (UniformBytes + UniformSlot - 1) / UniformSlot * UniformSlot;
    private const int UniformBufferBytes = LightingOffset + LightingBlock.Size;
    private const uint GroupSize = 64, PyramidGroup = 8, VolumeGroup = 4;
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
    private const Format LightFormat = Format.Rgba16Float, HistoryDepthFormat = Format.R32Float, HistoryToonFormat = Format.Rg16Float, StateFormat = Format.Rgba32Float;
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
    private const uint LocalExposureFlag = 8, SkyFlag = 32, MeshDecalsFlag = 128, StampsFlag = 256, TemporalFlag = 512, LensFlag = 1024,
        CoarseShadowsFlag = 2048, HiddenTooFlag = 4096;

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
    private Pipeline _tone, _toneLens, _readTexels, _readVolume;
    /// <summary>What the lit passes draw with, and what is being made to take its place, if anything is. A headset's second eye
    /// draws with its owner's.</summary>
    private LitPipelines3D _lit = null!;
    private LitPipelines3D? _litNext;
    private readonly bool _litByOwner;
    /// <summary>The surfaces counted over each other, and drawn as any other debug view, made as they are first asked for, and
    /// the lit passes each was made with.</summary>
    private Pipeline _overdraw, _viewed;
    private LitPipelines3D? _overdrawOf, _viewedOf;

    private bool _frameHasExtras;
    private readonly Pipeline _subsurface, _subsurfaceBack, _colourPyramidFirst, _giColourFirst, _composite;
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
    private float[] _profileFloats = [];
    private Format _toneFormat, _toneLensFormat;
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
    private readonly PathTracer3D? _paths;
    /// <summary>The light from everywhere, for the tests to look into.</summary>
    internal GiRenderer3D? Gi => _gi;

    /// <summary>Starts baking <paramref name="world"/>'s lightmap with <paramref name="settings"/>, over its still
    /// instances whose meshes have lightmap UVs: each frame drawn after takes it further while the world has a
    /// <see cref="GlobalIllumination3D"/>, until <see cref="LightmapBake3D.Result"/> holds it.</summary>
    public LightmapBake3D BakeLightmap(GameWorld world, LightmapGI3D settings) =>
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
    /// <summary>How long a metre of the eyes' play space is in the world: the scale of the rig the camera hangs from.</summary>
    private float _worldPerMetre = 1;
    /// <summary>The other eye, while the first is drawn: what the fog's grid both eyes read is seen around.</summary>
    private StereoEye3D? _pairedEye;
    /// <summary>Whether the frame's lights and shadows are both eyes'.</summary>
    private bool _sharesShadows;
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
    private readonly LensRenderer3D _lensEffects;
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
        _graphics = graphics;
        _device = graphics.Device;
        var features = _device.Caps.Features;
        if ((features & (Features.Compute | Features.Indirect)) != (Features.Compute | Features.Indirect))
            throw new NotSupportedException($"the 3D renderer needs compute shaders and indirect draws, which {_device.Backend} does not have");
        var fastest = FastestPath(_device);
        _upscaler = (features & Features.Upscale) != 0;
        Path = path ?? fastest;
        if (Path == GeometryPath3D.MeshShaders && fastest != GeometryPath3D.MeshShaders) throw new NotSupportedException("this GPU draws no mesh shaders");
        Resources3D.MakeKeepable(resources);
        _resources = resources;
        _owner = owner;
        Pool = owner?.Pool ?? new GeometryPool(_device);
        WorkInTurns.MayPause();
        Materials = owner?.Materials ?? new MaterialTable(_device, resources);
        Scene = owner?.Scene ?? new GpuScene(_device, Pool, Materials, resources);
        WorkInTurns.MayPause();
        _shaders = owner?._shaders ?? new ShaderLibrary3D(_device);
        if (owner is null) PrepareShaders();
        WorkInTurns.MayPause();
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
        WorkInTurns.MayPause();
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
        _rebindTransparent = list => BindTransparent(list, _lit.Transparent);
        _probes = owner is null ? new ProbeRenderer3D(_device, _shaders, _sky, resources, Path, this) : null;
        _views = owner is null ? new RenderViews3D(this, resources) : null;
        _screens = owner is null ? new WorldScreens3D(resources, Materials) : null;
        if (owner is not null) _toon.ShareCharacters(owner._toon);
        if (owner is null)
        {
            _gi = new GiRenderer3D(_device, _shaders, resources, Materials.Bindless) { BindShading = BindHitShading };
            _paths = new PathTracer3D(_device, _shaders, Materials.Bindless)
            {
                BindShading = list =>
                {
                    BindHitShading(list);
                    list.SetTexture(SlotExposure, _exposureState, _point);
                },
                LightOf = () => _graph!.TextureOf(_gLight),
            };
        }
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
        _litByOwner = secondEye;
        if (secondEye) UseLit(owner!._lit);
        else FinishShading(BeginShading(Materials.Features & MaterialFeatures.Compiled));
        _subsurfaceBack = Raster("subsurface-back", LightFormat, Everything, default, [new VertexAttribute(0, VertexFormat.UInt, 0)], depthTarget: false,
            stride: sizeof(uint), step: VertexStep.PerInstance);
        _composite = Raster("weighted-composite", LightFormat, Everything, Over, [], depthTarget: false);
        _post = new PostRenderer3D(_device, _shaders, _point, _linear)
        {
            BindFrame = list => { BindView(list); BindLighting(list); },
            LightOf = () => _graph!.TextureOf(_gLight), DepthOf = () => _graph!.TextureOf(_gDepth), MotionsOf = () => _graph!.TextureOf(_gPrepass),
            GatheredOf = () => GatheredLight, SmaaBlendFor = format => Raster("smaa-blend", format, Everything, default, [], depthTarget: false),
        };
        _shadows = new ShadowRenderer3D(_device, _shaders, Path, Materials, BindView, BindLighting, DefaultShadowAtlas, secondEye ? owner!._shadows : null);
        _lens = new LensMask3D(_device, _shaders);
        _lensEffects = new LensRenderer3D(_device);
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
        WorkInTurns.MayPause();
        Resize(1, 1, 1, 1);
        WorkInTurns.MayPause();
        Size(0, 0, 0);
        WorkInTurns.MayPause();
        Build();
    }

    private static GeometryPath3D FastestPath(Device device) =>
        (device.Caps.Features & Features.MeshShaders) != 0 && device.Backend != Backend.D3D11 ? GeometryPath3D.MeshShaders : GeometryPath3D.Compute;

    private Pipeline Raster(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features = ShaderLibrary3D.AllFeatures,
                            bool depthTarget = true, string? surfaces = null, uint stride = ClusterVertexStride, VertexStep step = VertexStep.PerVertex,
                            Format second = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full)
    {
        var setup = RasterSetup(name, color, depth, blend, attributes, features, depthTarget, surfaces, stride, step, second, topology, optimization);
        var pipeline = _device.CreatePipeline(setup);
        _device.Destroy(setup.Shader);
        return pipeline;
    }

    private PipelineSetup RasterSetup(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features,
                                      bool depthTarget = true, string? surfaces = null, uint stride = ClusterVertexStride, VertexStep step = VertexStep.PerVertex,
                                      Format second = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full)
    {
        var (shader, _) = _shaders.Create(name, features, surfaces, optimization: optimization);
        return new PipelineSetup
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
        };
    }

    /// <summary>The lit passes' pipelines with the material extensions <paramref name="features"/> names and the
    /// custom surface shaders the materials have, begun; should those not compile together, as each did alone, without
    /// them, their materials drawn plain. Their shaders are the quickly compiled ones until the optimised are there
    /// (<see cref="ShaderLibrary3D.Optimised"/>).</summary>
    private LitPipelines3D BeginShading(MaterialFeatures features)
    {
        var shaders = CompileShading(features);
        shaders.Usable.Wait();
        LitPipelines3D Begun(string? surfaces)
        {
            var lit = new LitPipelines3D(_device, features, Materials.SurfacesRevision, shaders, _lit) { Surfaces = surfaces };
            try
            {
                BeginPipelines(lit);
                return lit;
            }
            catch (ShaderException)
            {
                lit.Dispose();
                throw;
            }
        }
        var custom = CustomSurfaces();
        try
        {
            return Begun(custom);
        }
        catch (ShaderException) when (custom is not null)
        {
            return Begun(null);
        }
    }

    private void FinishShading(LitPipelines3D next)
    {
        next.Finish();
        _litNext = null;
        UseLit(next);
    }

    private void UseLit(LitPipelines3D lit)
    {
        _lit = lit;
        _toon.UsePipelines(lit);
    }

    /// <summary>The lit passes made again where materials ask more of them, or their optimised shaders are there. What the
    /// materials ask for is compiled, and its pipelines made, beside the frames, which draw it plain until then. A headset's
    /// second eye takes its owner's as it is drawn after it, so that both show the same.</summary>
    private void RemakeShading()
    {
        if (_litByOwner)
        {
            UseLit(_owner!._lit);
            return;
        }
        // Before the first frame there is nothing to hold up.
        var waits = Repeatable || _frame <= 1 && !NeverWaits;
        if (_litNext is null)
        {
            var features = _lit.Features | (Materials.Features & MaterialFeatures.Compiled);
            var asked = features != _lit.Features || !ShadesAsAsked;
            if (asked ? waits || CompileShading(features).Usable.IsCompleted : _lit.Outdone && !Repeatable) _litNext = BeginShading(features);
        }
        if (_litNext is { } next && (waits || next.IsReady)) FinishShading(next);
    }

    /// <summary>Whether the lit passes have the custom surfaces and the transparency there are now.</summary>
    private bool ShadesAsAsked => _lit.SurfacesRevision == Materials.SurfacesRevision && (!_lit.Transparent.IsNone || Pool.AfterIndices.Count == 0);

    /// <summary>For the tests, which hold pictures against each other to the last bit: a frame hangs on nothing that comes
    /// when it is ready. No shaders are changed between two frames, those the materials ask for are waited for, and so is
    /// what the GPU tells of the frame before.</summary>
    internal static bool Repeatable;

    /// <summary>What the GPU copied for <paramref name="readback"/>, where it has, or once it has where frames are
    /// <see cref="Repeatable"/>.</summary>
    internal static bool TryTake(Device device, Readback readback, Span<uint> into)
    {
        if (device.TryTake(readback, into)) return true;
        if (!Repeatable) return false;
        device.Flush();
        while (!device.TryTake(readback, into)) Thread.Yield();
        return true;
    }

    private string? CustomSurfaces() => Materials.Surfaces.Count > 0 ? ShaderLibrary3D.Surfaces(Materials.Surfaces) : null;

    /// <summary>The lit passes' shaders for <paramref name="features"/> being compiled, or compiled already.</summary>
    private ShaderLibrary3D.Optimised CompileShading(MaterialFeatures features) =>
        _shaders.Optimise($"{features} {Materials.SurfacesRevision} {Pool.AfterIndices.Count > 0}",
            ShadingShaders((uint)features, (uint)(features | MaterialFeatures.FrameExtras), CustomSurfaces()));

    private void BeginPipelines(LitPipelines3D lit)
    {
        const uint Extras = (uint)MaterialFeatures.FrameExtras;
        var extensions = (uint)lit.Features;
        var features = extensions | Extras;
        PipelineSetup Lit(uint compiled, string? surfaces) => RasterSetup(ShadeName, LightFormat, Shading, default,
            Path == GeometryPath3D.Compute ? ShadeAttributes : [], compiled, surfaces: surfaces, optimization: lit.Optimization, second: ScreenGi3D.SurfaceFormat);
        if (lit.Kept is not { Plain.IsNone: false })
        {
            lit.Begin(Lit(NoExtensions, null), made => lit.Plain.Usual = made);
            lit.Begin(Lit(Extras, null), made => lit.Plain.WithExtras = made);
        }
        if ((extensions & OpenBase) != 0 && lit.Kept is not { OpenBase.IsNone: false })
        {
            lit.Begin(Lit(OpenBase, null), made => lit.OpenBase.Usual = made);
            lit.Begin(Lit(OpenBase | Extras, null), made => lit.OpenBase.WithExtras = made);
        }
        if ((extensions & ~OpenBase) != 0 && lit.KeptWhole is null)
        {
            lit.Begin(Lit(extensions, lit.Surfaces), made => lit.Extended.Usual = made);
            lit.Begin(Lit(features, lit.Surfaces), made => lit.Extended.WithExtras = made);
        }
        if ((extensions & (uint)MaterialFeatures.Toon) != 0) _toon.BeginPipelines(lit, features, Materials.Bindless, PrepassFormat, LightFormat, DepthFormat);
        if (Pool.AfterIndices.Count == 0) return;
        PipelineSetup After(Format colour, BlendState blend) => RasterSetup(TransparentName, colour, InFront, blend, PoolAttributes, features,
            surfaces: lit.Surfaces, optimization: lit.Optimization, stride: PoolVertexStride);
        lit.Begin(After(LightFormat, Over), made => lit.Transparent = made);
        lit.Begin(After(LightFormat, Summed), made => lit.Accumulate = made);
        lit.Begin(After(RevealFormat, Revealing), made => lit.Reveal = made);
    }

    /// <summary>The surfaces counted over each other, with the material extensions and custom surfaces the lit passes have.</summary>
    private void MakeOverdraw() => MakeViewed(ref _overdraw, ref _overdrawOf, Everything, BlendState.Additive);

    /// <summary>A shading of all the surfaces with the code of the debug views, which only a frame that shows one is drawn with.</summary>
    private void MakeViewed(ref Pipeline viewed, ref LitPipelines3D? madeOf, DepthState depth, BlendState blend)
    {
        if (madeOf == _lit) return;
        madeOf = _lit;
        Replace(ref viewed, Raster(ShadeName, LightFormat, depth, blend, Path == GeometryPath3D.Compute ? ShadeAttributes : [],
            (uint)(_lit.Features | MaterialFeatures.FrameExtras | MaterialFeatures.DebugViews), surfaces: _lit.Surfaces, optimization: _lit.Optimization,
            second: ScreenGi3D.SurfaceFormat));
    }

    /// <summary>Every shader the renderer may want compiled together on all the cores before it makes the first, which a
    /// game's first start on a machine would wait a minute for one after another. Those of the lit and the toon passes
    /// are begun with the material extensions drawn (<see cref="CompileShading"/>), and a bake's as it starts.</summary>
    private void PrepareShaders()
    {
        CompileShading(Materials.Features & MaterialFeatures.Compiled);
        _shaders.Prepare(PassShaders(_device, Path));
    }

    /// <summary>The shaders of every pass but the lit ones, for each kind of device: found once in the process, as it takes reading all
    /// the shaders there are.</summary>
    private static readonly ConcurrentDictionary<(bool Bindless, bool RayQueries, GeometryPath3D Path), ShaderLibrary3D.Variant[]> PassShadersOf = new();

    private static ShaderLibrary3D.Variant[] PassShaders(Device device, GeometryPath3D path) =>
        PassShadersOf.GetOrAdd(((device.Caps.Features & Features.Bindless) != 0, (device.Caps.Features & Features.RayQueries) != 0, path), FindPassShaders);

    private static ShaderLibrary3D.Variant[] FindPassShaders((bool Bindless, bool RayQueries, GeometryPath3D Path) kind)
    {
        var (bindless, rayQueries, path) = kind;
        string[] others = [ShadeNameOf(path, bindless), TransparentNameOf(bindless), .. ToonRenderer3D.Shaders(NoExtensions, null, bindless).Select(shader => shader.Name),
            .. LightmapBaker3D.Shaders(bindless), .. rayQueries ? Array.Empty<string>() : [PathTracer3D.ByCardShader]];
        return [.. ShaderLibrary3D.Whole(bindless, path == GeometryPath3D.MeshShaders).Except(others).Select(name => new ShaderLibrary3D.Variant(name))];
    }

    /// <summary>Compiles, beside the frames of <paramref name="graphics"/>, what a renderer made there waits for: a program whose
    /// window must not stand still makes its renderer once this is done, and gives it <see cref="NeverWaits"/>. Nothing is left to
    /// do where an earlier run on the machine kept them.</summary>
    public static Task CompileAhead(GraphicsDevice graphics)
    {
        var device = graphics.Device;
        var path = FastestPath(device);
        var library = new ShaderLibrary3D(device);
        const uint Extras = (uint)MaterialFeatures.FrameExtras;
        var shade = ShadeNameOf(path, (device.Caps.Features & Features.Bindless) != 0);
        var lit = library.Optimise(shade, [new(shade, NoExtensions), new(shade, Extras)]);
        return Task.WhenAll(lit.Usable, Task.Factory.StartNew(() => library.Prepare(PassShaders(device, path)), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default), BackgroundWork.Run(LightingTables.MakeAhead));
    }

    /// <summary>A renderer on its way for a program whose window must not stand still: <see cref="RendererOpening3D.Continue"/> is asked each
    /// frame and says when it is there.</summary>
    public static RendererOpening3D Begin(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path = null)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        return new RendererOpening3D(graphics, resources, path);
    }

    /// <summary>For a program whose window must not stand still: the first frames too are drawn plain while the shaders their materials
    /// ask for are compiled. A game waits for them there, as nothing is seen of it before.</summary>
    public bool NeverWaits { get; set; }

    /// <summary>The shaders <see cref="BeginPipelines"/> and <see cref="MakeOverdraw"/> ask for, to compile ahead together.</summary>
    private ShaderLibrary3D.Variant[] ShadingShaders(uint extensions, uint features, string? surfaces)
    {
        const uint Extras = (uint)MaterialFeatures.FrameExtras;
        var wanted = new List<ShaderLibrary3D.Variant> { new(ShadeName, NoExtensions), new(ShadeName, Extras), new(ShadeName, features, surfaces) };
        if ((extensions & OpenBase) != 0) wanted.AddRange([new(ShadeName, OpenBase), new(ShadeName, OpenBase | Extras)]);
        if ((extensions & ~OpenBase) != 0) wanted.Add(new(ShadeName, extensions, surfaces));
        if ((features & (uint)MaterialFeatures.Toon) != 0) wanted.AddRange(ToonRenderer3D.Shaders(features, surfaces, Materials.Bindless));
        if (Pool.AfterIndices.Count > 0) wanted.Add(new(TransparentName, features, surfaces));
        return [.. wanted];
    }

    /// <summary>The pictures of <paramref name="model"/> made ready for this renderer's device, on any thread, so that the
    /// first frame the model is in does not wait for them.</summary>
    public void Ready(ModelDrawing3D model) => Materials.Ready(model.Pictures);

    /// <summary>The shaders the opaque surfaces and those drawn after them are shaded by.</summary>
    private string TransparentName => TransparentNameOf(Materials.Bindless);
    private string ShadeName => ShadeNameOf(Path, Materials.Bindless);
    private static string TransparentNameOf(bool bindless) => bindless ? "transparent" : "transparent-array";
    private static string ShadeNameOf(GeometryPath3D path, bool bindless) => path != GeometryPath3D.Compute ? "mesh-shade" : bindless ? "shade" : "shade-array";

    private const uint NoExtensions = (uint)MaterialFeatures.None, OpenBase = (uint)MaterialFeatures.OpenPbr;

    private void Replace(ref Pipeline kept, Pipeline made)
    {
        if (!kept.IsNone) _device.Destroy(kept);
        kept = made;
    }

    /// <summary>What a nit is worth at an EV100.</summary>
    private static float Exposure(float ev100) => 1 / Exposures.NitsAt(ev100);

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

    /// <summary>The camera the world is seen through in place of its own, from outside it; none, as it starts, is the
    /// world's current camera.</summary>
    public ViewCamera3D? Through { get; set; }

    /// <summary>Draws <paramref name="world"/> as <paramref name="camera"/> sees it into <paramref name="target"/>, a picture
    /// of <see cref="GraphicsDevice.ColorFormat"/>, for a tool's window to show; the world need not be the running state's.
    /// What the renderer draws otherwise, and what is drawn over the game's own world, stay as they are. False where the world
    /// has no 3D side.
    /// <code>
    /// using var renderer = new SceneRenderer3D(graphics, resources);
    /// settings.ApplyTo(renderer);
    /// // After the camera, the world or the picture's size changed, and then until it has come to rest:
    /// if (changed || !renderer.Settled) renderer.Render(world, camera, new RenderTarget(default, picture, width, height, Color4.Black));
    /// </code></summary>
    public bool Render(GameWorld world, ViewCamera3D camera, in RenderTarget target)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(camera);
        var (drawn, through, into) = (_world, Through, _intoPicture);
        (_world, Through, _intoPicture) = (world, camera, true);
        try
        {
            return Draw(_graphics, target);
        }
        finally
        {
            (_world, Through, _intoPicture) = (drawn, through, into);
        }
    }

    /// <summary>Whether the depth of what is seen is kept beside each picture of <see cref="Render(GameWorld, ViewCamera3D, in RenderTarget)"/>,
    /// for a tool to hide its own lines behind the world.</summary>
    public bool DepthWanted { get; set; }

    /// <summary>That depth, as large as the last picture and with near things at the greater numbers; none until one was drawn
    /// with it wanted. The renderer makes another one for another size.</summary>
    public Texture PictureDepth => _overlayDepth;

    private readonly GraphicsDevice _graphics;
    /// <summary>Whether the frame goes into a picture of <see cref="Render(GameWorld, ViewCamera3D, in RenderTarget)"/>, which
    /// nothing else is drawn over.</summary>
    private bool _intoPicture;
    /// <summary>The world the last frame showed.</summary>
    private GameWorld? _lastWorld;

    internal Func<GameWorld?>? Source { get; set; }
    internal GeometryPool Pool { get; }
    internal MaterialTable Materials { get; }
    internal GpuScene Scene { get; }
    /// <summary>The sprites and labels drawn last frame, for the tests.</summary>
    internal int FlatDrawn => _billboards.Drawn;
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

    /// <summary>The renderers of the render views, for the tests.</summary>
    internal IEnumerable<SceneRenderer3D>? Views => _views?.Renderers;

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
    /// <summary>Whether the graphics card itself followed the last frame's paths.</summary>
    internal bool PathsByCard => _paths is { ByCard: true };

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
        list.Dispatch(ThreadGroups.For(info.Width, ImageGroup), ThreadGroups.For(info.Height, ImageGroup));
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
        list.Dispatch(ThreadGroups.For(info.Width, VolumeGroup), ThreadGroups.For(info.Height, VolumeGroup), ThreadGroups.For(info.DepthOrLayers, VolumeGroup));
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

    /// <summary>Whether both eyes read shadows this renderer draws once, and light with the lights it gathered, while their
    /// view is not too wide to share: for the tests to weigh against each eye drawing its own.</summary>
    internal bool ShareShadows { get; set; } = true;
    /// <summary>Whether the opaque surfaces are shaded by the lights hidden from their tiles too, which changes nothing
    /// but the time it takes: for the tests.</summary>
    internal bool LightsHiddenToo { get; set; }

    /// <summary>The left eye toned again for the window, of the eye's format and of the size the window last drawn shows
    /// it at, or the eye's before any window was: none until the eyes are prepared, or drawn while
    /// <see cref="Mirroring"/>.</summary>
    internal Texture MirrorPicture => _mirrorPicture;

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
            Scene.Taken, read[Counter.InstancesTested], read[Counter.InstancesSeen], read[Counter.InstancesSeenLate],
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
            _cullMeshlets, _emit, _prepass, _prepassMasked, _overdraw, _viewed, _meshPrepass, _meshPrepassMasked,
            _binDepth, _binTiles, _histogram, _adapt, _localSplat, _localBlur, _temporal, _temporalUpscale, _fsrMotion, _fsrCoverage, _tone, _toneLens, _readTexels, _readVolume, _subsurface, _subsurfaceBack,
            _boundDecals, _binDecalTiles,
            _colourPyramidFirst, _giColourFirst, _composite, _overlayDepthCopy, _pictureLayer, _mirror,
        ];
        foreach (var pipeline in pipelines)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        if (!_litByOwner)
        {
            _litNext?.Dispose();
            _lit.Dispose();
        }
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
        _paths?.Dispose();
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
        _lensEffects.Dispose();
        if (_owner is not null) return;
        Scene.Dispose();
        Materials.Dispose();
        Pool.Dispose();
    }
}

/// <summary>What a meshlet's culling found, as the shaders count it.</summary>
internal enum CullResult { Seen, OutsideFrustum, FacingAway, TooSmall, Hidden }
