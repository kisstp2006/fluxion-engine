// SPDX-License-Identifier: MIT OR Apache-2.0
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
    private const uint ItemsAtLeast = 4096, InstancesAtLeast = 1024, ClustersAtLeast = 1 << 14, CornersAtLeast = 1 << 15, IndicesAtLeast = 1 << 17;
    /// <summary>What the lists have room for without a guess, where the instances could draw so much: a crowd that comes at once is whole.</summary>
    private const uint AmpleClusters = 1 << 15, AmpleCorners = 3 << 19, AmpleIndices = 3 << 21;
    private const uint RegionCount = 4, KindCount = 2;
    private const uint WorkItemBytes = 16, ClusterBytes = 16, CornerBytes = 32;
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
    private const uint SlotLighting = 2, SlotMaterials = 1, SlotLights = 3, SlotTiles = 4, SlotCustomLayers = 5, SlotTables = 6;
    // Those of the light from everywhere, as light-around.fxs names them.
    private const string AroundName = "light-around";
    private const uint SlotNormals = 5, SlotSurfaces = 12, SlotDepth = 13;
    private static readonly uint[] LeftSlots = [7, 10, 11];
    private static readonly string[] LeftNames = ["left to scatter", "left to mirror", "left to the coat"];
    private const int FirstLeft = 2;
    /// <summary>The corners of the one triangle that covers a picture.</summary>
    private const uint WholePicture = 3;
    private const uint SlotMeshDecals = 7, SlotExposure = 9, SlotColourPyramid = 14, SlotSheets = 15;
    /// <summary>The colour pyramid's most levels, the first at half the picture's size: the last blurs the frame over
    /// 2^7 pixels, as far as a rough surface that lets light through blurs what is behind it (transparent-draw.fxs).</summary>
    private const uint ColourPyramidLevels = 7;
    /// <summary>The bytes of a texel of <see cref="ScreenGi3D.SurfaceFormat"/> and of
    /// <see cref="LightFormat"/>.</summary>
    private const int SurfaceBytes = 4, LightBytes = 8;
    /// <summary>What weighted blending keeps of what is behind: one channel.</summary>
    private const Format RevealFormat = Format.R16Float;
    /// <summary>What the shading leaves for the light from everywhere: how much of what scatters and of what mirrors counts,
    /// with the way the surface faces, and the coat's share.</summary>
    private const Format LeftFormat = Format.Rgba16Float;
    /// <summary>What the opaque surfaces' shading writes: the light, the surface for the next frame's screen reflections, and what
    /// is left for the light from everywhere (light-around.fxs).</summary>
    internal static readonly Format[] ShadeFormats = [LightFormat, ScreenGi3D.SurfaceFormat, LeftFormat, LeftFormat, LeftFormat];
    /// <summary>The seconds after which the shaders' clock begins again: an hour, kept to the millisecond by a float.</summary>
    private const double ClockSeconds = 3600;
    /// <summary>The subsurface pass's tiles' side in pixels, and the words of an indirect draw's arguments.</summary>
    private const uint SubsurfaceTileSide = 8, SubsurfaceDrawWords = 4;
    private const uint DepthBins = 512, TilePixels = 16, LightsPerTileTexel = 64, LocalCellPixels = 32, LocalDepth = 16, HistogramBins = 256;
    private const uint ImageGroup = 8, HistogramGroup = 16, LocalBlurGroup = 4;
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
    /// <summary>output.fxs's eight-bit outputs past <see cref="Output3D"/>'s: linear values into a target that encodes them
    /// as sRGB, and linear values kept as they are, in an eye's linear image.</summary>
    private const float ToneIntoSrgb = 3, ToneLinear = 4;
    /// <summary>What the tone pass writes for passes of the game's to go over: encoded, not quantised, with what is brighter than white.</summary>
    private const float ToneUnfinished = 5;
    /// <summary>The lighting block's flag past the kinds of light: local exposure is on; a headset's lens hides tiles of
    /// the eye drawn (LensMask3D).</summary>
    private const uint LocalExposureFlag = 8, SkyFlag = 32, MeshDecalsFlag = 128, StampsFlag = 256, TemporalFlag = 512, LensFlag = 1024,
        CoarseShadowsFlag = 2048, HiddenTooFlag = 4096, EveryLightFlag = 8192, BodiesFlag = 16384;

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
    /// <summary>Light added to the frame's, whose alpha is kept: it marks toon and subsurface pixels and the temporal pass's reactive ones.</summary>
    private static readonly BlendState Added = new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add);
    private static readonly BlendState Summed = new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Add);
    private static readonly BlendState Revealing = new(true, BlendFactor.Zero, BlendFactor.OneMinusSrcColor, BlendOp.Add, BlendFactor.Zero, BlendFactor.OneMinusSrcAlpha, BlendOp.Add);

    // A corner as types.fxs's ClusterCorner lays it out, and from a second stream what the full ones have besides.
    private static readonly VertexAttribute Place = new(0, VertexFormat.Float3, 0), PreviousPlace = new(1, VertexFormat.Float3, 0, Buffer: 1);
    private static readonly VertexAttribute Normal = new(2, VertexFormat.UInt, 12), PicturePlace = new(3, VertexFormat.Float2, 16);
    private static readonly VertexAttribute Facing = new(6, VertexFormat.UInt, 24), MaterialNumber = new(4, VertexFormat.UInt, 28);
    private static readonly VertexAttribute LightmapPlace = new(7, VertexFormat.UInt, 12, Buffer: 1);
    private static readonly VertexAttribute[] PrepassAttributes = [Place, PreviousPlace, Normal, Facing];
    private static readonly VertexAttribute[] MaskedAttributes = [Place, PreviousPlace, Normal, PicturePlace, MaterialNumber, Facing];
    private static readonly VertexAttribute[] ShadeAttributes = [Place, PreviousPlace, Normal, PicturePlace, MaterialNumber, Facing, LightmapPlace];
    /// <summary>What of a corner the passes of the custom surface shaders read (custom-surface-draw.fxs).</summary>
    private static readonly VertexAttribute[] CustomAttributes = [Place, Normal, PicturePlace, MaterialNumber, Facing];
    /// <summary>The pool's vertices as the surfaces drawn after the opaque ones read them: a place, a folded normal and a
    /// place on the pictures (GpuVertex).</summary>
    private static readonly VertexAttribute[] PoolAttributes =
        [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.UInt, 12), new(2, VertexFormat.Float2, 16), new(3, VertexFormat.UInt, 24)];
    private static readonly uint PoolVertexStride = (uint)Unsafe.SizeOf<GpuVertex>();

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly BufferCopy3D _bufferCopy;
    private readonly RenderGraph _graph;
    private readonly CommandList _clearOnly = new(4);
    private readonly Pipeline _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound;
    private readonly Pipeline _cullMeshlets, _emit, _prepass, _prepassMasked;
    private readonly Pipeline _meshPrepass, _meshPrepassMasked;
    private readonly Pipeline _binDepth, _binTiles, _histogram, _adapt, _localSplat, _localBlur, _temporal, _temporalUpscale;
    private readonly Pipeline _fsrMotion, _fsrCoverage;
    private readonly Pipeline _boundDecals, _binDecalTiles;
    private readonly PipelineOfEachFormat _tone, _toneLens;
    private Pipeline _readTexels, _readVolume;
    /// <summary>What the lit passes draw with, and what is being made to take its place, if anything is. A headset's second eye
    /// draws with its owner's.</summary>
    private LitPipelines3D _lit = null!;
    private LitPipelines3D? _litNext;
    private readonly bool _litByOwner;
    /// <summary>The surfaces counted over each other, and drawn as any other debug view, made as they are first asked for, and
    /// the lit passes each was made with.</summary>
    private Pipeline _overdraw, _viewed;
    private LitPipelines3D? _overdrawOf, _viewedOf;

    private MaterialFeatures _frameExtras;
    private ExactShadings3D? _exact;
    private readonly Pipeline _subsurfaceReset, _subsurface, _subsurfaceBack, _colourPyramidFirst, _giColourFirst, _composite, _aroundLight, _aroundLightWithProbes;
    private readonly TransparentDraws3D _after;
    private readonly ParticleRenderer3D _particles;
    private readonly BillboardRenderer3D _billboards;
    private readonly Func<CommandList, float, bool> _drawFlatFartherThan;
    private readonly Action<CommandList, MaterialFeatures> _drawAfterWith;
    private int _particlesPass;

    /// <summary>The emitters' particles on the GPU: for the tests.</summary>
    internal ParticleRenderer3D ParticleRenderer => _particles;
    private readonly ToonRenderer3D _toon;
    /// <summary>Whether the frame's light is written in place by a compute pass too (line art), once a material is toon.</summary>
    private bool _lightStorage;
    /// <summary>What the effects work in, each there while its effect is on: the frames temporal antialiasing gathers, FSR's motion and
    /// light, the light scattered under surfaces, the weighted transparent surfaces' light and what shows through them, and the levels of the
    /// light that refraction and the screen's light read.</summary>
    private readonly WorkTextures _gatheredTextures, _fsrTextures, _scatteredTextures, _weightedTextures, _colourTextures, _customTextures;
    /// <summary>What runs the custom surface shaders of the solid surfaces: the first renderer's, whose materials the others draw.</summary>
    private readonly CustomSurfaces3D _custom;
    /// <summary>What moves corners by custom surface shaders.</summary>
    private readonly ShaderRunners3D _movers;
    /// <summary>What leaves out the holes that custom surface shaders cut.</summary>
    private readonly CutOuts3D _cutOuts;
    internal CutOuts3D CutOuts => _cutOuts;
    private bool _customOn;
    /// <summary>The frame's light as line art and depth of field write it in place, made beside the frames before it takes the other's place.</summary>
    private readonly WorkTextures _writableLight;
    /// <summary>The opaque frame's light blurred level by level, each pixel's depth along the view in its alpha, for what
    /// is drawn after to read what is behind it from.</summary>
    private Texture _colourPyramid;
    /// <summary>The surfaces the shading pass hands the next frame's screen reflections: their roughness.</summary>
    private Texture _surfaces;
    /// <summary>The materials' subsurface profiles, a texel each, as the subsurface pass reads them; the revision of
    /// <see cref="MaterialTable.Profiles"/> they were written from, and the floats they were written through.</summary>
    private Texture _profiles;
    /// <summary>The subsurface pass's indirect draw, emptied each frame before its tiles are counted, and the tiles of eight by
    /// eight pixels it worked on, which the draw puts back into the light.</summary>
    private GpuBuffer _subsurfaceDraws, _subsurfaceTiles;
    private int _profilesRevision = -1;
    private float[] _profileFloats = [];
    private readonly Sampler _point, _linear, _trilinear;
    private readonly GpuBuffer _uniforms, _counters, _arguments, _histogramCounts;
    private GpuBuffer _localCounts;
    private readonly byte[] _uniformBytes = new byte[UniformBufferBytes];
    private readonly LightList _lights;
    private readonly DecalList3D _decals;
    private readonly MeshDecalRenderer3D _meshDecals;
    private readonly CharacterDecals3D _characterDecals;
    // BindPictures and BindView made delegates once, for the stamps and the mirrors that draw with them.
    private readonly Action<CommandList> _bindPictures, _bindView;
    private readonly LightingTables _tables;
    private readonly ShadowRenderer3D _shadows;
    private readonly SkyRenderer3D _sky;
    private readonly FogRenderer3D _fog;
    private readonly PostRenderer3D _post;
    private readonly ProbeRenderer3D? _probes;
    /// <summary>The light from everywhere, for a renderer that draws a camera's frames; a probe's faces are drawn with
    /// an empty block and atlas in its place.</summary>
    private readonly GiRenderer3D? _gi;
    /// <summary>That light as a second eye sees it, for the renderer of one.</summary>
    private readonly EyeGi3D? _eyeGi;
    private readonly PathTracer3D? _paths;
    /// <summary>The light from everywhere, for the tests to look into.</summary>
    internal GiRenderer3D? Gi => _gi;

    /// <summary>Starts baking <paramref name="world"/>'s lightmap with <paramref name="settings"/>, over its still
    /// instances whose meshes have lightmap UVs: each frame drawn after takes it further while the world has a
    /// <see cref="GlobalIllumination3D"/>, until <see cref="LightmapBake3D.Result"/> holds it.</summary>
    public LightmapBake3D BakeLightmap(GameWorld world, LightmapGI3D settings) =>
        _gi?.BakeLightmap(world, settings) ?? throw new InvalidOperationException("only a scene's own renderer bakes, not a capture's");
    private readonly GpuBuffer _noGiBlock;
    /// <summary>A black pixel, in place of what is not there.</summary>
    private readonly Texture _nothing;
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
    private readonly BodyShade3D _bodies;
    /// <summary>A frame has had figures whose shade is seen: the tiles' texture has the rows for it.</summary>
    private bool _tilesHoldBodies;
    private int _meshDecalPass, _stampPass;
    /// <summary>Whether the frame draws mesh decals into the decal buffer for the opaque passes to read.</summary>
    private bool _meshDecalsOn;
    private int _parity, _temporalFrames, _stillFrames, _unchangedFrames;
    private Vector4 _previousViewRow;
    private bool _temporalOn, _meteredOn, _meteredBefore;
    /// <summary>Whether the frame's exposure is set by hand, not metered; and whether each place of the picture has one of its own.</summary>
    private bool _exposedByHand, _exposesLocally;
    /// <summary>Whether the device has AMD's upscaler, whether this frame's light is gathered by it, and whether the
    /// last frame's was, so that its frames before are dropped when it starts again.</summary>
    private readonly bool _upscaler;
    private bool _fsrOn, _fsrBefore;
    private float _fsrNear, _fsrFar, _fsrFov, _frameSeconds;
    private GraphResource _gFsrMotion, _gFsrLight;
    private int _fsrMotionPass, _fsrPass, _fsrCoveragePass;
    private DebugView3D _debugView;
    /// <summary>What the frame draws, worked out anew in each: with as many of an item as there are regions, and of an index as there are
    /// kinds. The last two are used where the meshlets are drawn by compute shaders alone.</summary>
    private readonly GrowingBuffer _items, _retests, _clusters, _corners, _clusterIndices;
    private Texture _pyramid;
    private uint _pyramidWidth, _pyramidHeight, _pyramidLevels;
    private bool _pyramidHolds, _built;
    private uint _itemsNeeded;

    private GraphResource _gInstances, _gMeshes, _gMeshlets, _gMeshletData, _gPool, _gSkinVertices, _gMorphRanges, _gMorphDeltas;
    private GraphResource _gMeshletSkins, _gMeshletBones, _gBones, _gWeights, _gSkinJobs, _gBoundsJobs, _gBounds;
    private GraphResource _gLevels, _gAfterIndices, _gSubsurfaceDraws, _gSubsurfaceTiles;
    private GraphResource _gCounters, _gArguments, _gItems, _gRetests, _gClusters, _gCorners, _gClusterIndices;
    private GraphResource _gPyramid, _gDepth, _gPrepass, _gChanged, _gTargets;
    private GraphResource _gLight, _gTiles, _gSpheres, _gMeshDecals, _gSheets, _gScattered, _gCustomLayers, _gColourPyramid, _gAccumulated, _gRevealed, _gSurfaces;
    private GraphResource _gDecalBounds, _gDecalGroups;
    private readonly GraphResource[] _gHistory = new GraphResource[2], _gHistoryDepth = new GraphResource[2], _gHistoryToon = new GraphResource[2];
    private GraphResource _gExposure, _gHistogram, _gLocalCounts, _gLocalBlurred;
    /// <summary>What the shading leaves for the light from everywhere (<see cref="LightAround"/>), as <see cref="ShadeFormats"/> has them.</summary>
    private GraphResource[] _gLeft = [];
    private int _scatterPass, _skinPass, _movePass, _boundPass, _shadePass, _overdrawPass, _aroundPass;
    private int _skyDrawPass;
    private int _binDepthPass, _binTilesPass, _histogramPass, _localSplatPass, _localBlurPass, _adaptPass, _subsurfacePass, _customPass, _subsurfaceBackPass;
    private int _boundDecalsPass, _binDecalTilesPass, _bodiesPass;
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
    /// <summary>What the view says of the depth pyramid: that it holds no frame, that it holds one, and that what is hidden in it is left out.</summary>
    private const float NoPyramid = 0, PyramidHolds = 1, PyramidCulls = 2;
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
    /// probes and keeps none of its own. As the owner's <paramref name="secondEye"/>, or where it draws what
    /// one of the owner's <paramref name="mirrors"/> shows, it also reads the owner's sky, probes and exposure.</summary>
    internal SceneRenderer3D(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path, SceneRenderer3D? owner, bool secondEye = false, bool mirrors = false)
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
        _shaders = owner?._shaders ?? new ShaderLibrary3D(_device);
        using var halfMade = new HalfMade(this);
        _bufferCopy = owner?._bufferCopy ?? new BufferCopy3D(_device, _shaders);
        _items = new GrowingBuffer(_device, null, BufferKind.Storage, BufferUsage.None, "3D work items", (int)(RegionCount * WorkItemBytes));
        _retests = new GrowingBuffer(_device, null, BufferKind.Storage, BufferUsage.None, "3D retests", sizeof(uint));
        _clusters = new GrowingBuffer(_device, null, BufferKind.Storage, BufferUsage.None, "3D clusters", (int)ClusterBytes);
        _corners = new GrowingBuffer(_device, null, BufferKind.Vertex, BufferUsage.None, "3D cluster corners", (int)CornerBytes);
        _clusterIndices = new GrowingBuffer(_device, null, BufferKind.Index, BufferUsage.None, "3D cluster indices", sizeof(uint));
        Pool = owner?.Pool ?? new GeometryPool(_device, _bufferCopy);
        WorkInTurns.MayPause();
        Materials = owner?.Materials ?? new MaterialTable(_device, resources);
        Scene = owner?.Scene ?? new GpuScene(_device, Pool, Materials, resources, _bufferCopy);
        WorkInTurns.MayPause();
        if (owner is null) PrepareShaders();
        WorkInTurns.MayPause();
        _point = _device.CreateSampler(Samplers3D.Nearest);
        _linear = _device.CreateSampler(Samplers3D.Linear);
        _trilinear = _device.CreateSampler(Samplers3D.Trilinear);
        _after = new TransparentDraws3D(_device, Materials);
        WorkInTurns.MayPause();
        _toon = new ToonRenderer3D(_device, _shaders);
        if (owner is null) Scene.CharacterOf = _toon.CharacterOf;
        _uniforms = _device.CreateBuffer(BufferKind.Uniform, UniformBufferBytes, true, "3D view");
        _tables = new LightingTables(_device);
        WorkInTurns.MayPause();
        _lights = new LightList(_device, resources, Materials, _tables);
        WorkInTurns.MayPause();
        _decals = new DecalList3D(_device, resources, Materials);
        _bodies = new BodyShade3D(_device, _shaders);
        _meshDecals = new MeshDecalRenderer3D(_device, _shaders, resources, Materials);
        _characterDecals = new CharacterDecals3D(_device, _shaders, Materials);
        WorkInTurns.MayPause();
        _bindPictures = BindPictures;
        _bindView = BindView;
        _sky = new SkyRenderer3D(_device, _shaders, resources, secondEye || mirrors ? owner!._sky : null, mirrors ? SkyRenderer3D.MirroredAerial : SkyRenderer3D.SecondEyeAerial) { BindFrame = list => { BindView(list); BindLighting(list); }, DepthOf = () => _graph!.TextureOf(_gDepth) };
        _fog = new FogRenderer3D(_device, _shaders, LightFormat, secondEye && owner!.ShareFogGrid ? owner._fog : null)
        {
            BindFrame = list => { BindView(list); BindLighting(list); }, BindLights = BindFogLights, BindAir = BindAir,
            DepthOf = () => _graph!.TextureOf(_gDepth), PyramidOf = () => _graph!.TextureOf(_gPyramid), LightOf = () => _graph!.TextureOf(_gLight),
        };
        WorkInTurns.MayPause();
        _particles = new ParticleRenderer3D(_device, _shaders, MakeBillboardDraw);
        _billboards = new BillboardRenderer3D(_device, resources, MakeBillboardDraw);
        WorkInTurns.MayPause();
        _drawFlatFartherThan = DrawFlatFartherThan;
        _drawAfterWith = (list, kind) => BindTransparent(list, AfterPipeline(kind));
        _probes = owner is null ? new ProbeRenderer3D(_device, _shaders, _sky, resources, Path, this) : null;
        _views = owner is null ? new RenderViews3D(this, resources) : null;
        _mirrorViews = owner is null ? new MirrorViews3D(this, resources) : null;
        _screens = owner is null ? new WorldScreens3D(resources, Materials) : null;
        WorkInTurns.MayPause();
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
        if (secondEye) _eyeGi = owner!._gi!.MakeSecondEye(BindHitShading);
        _noGiBlock = _device.CreateBuffer<byte>(BufferKind.Uniform, new byte[GiBlock.Size], label: "3D no global illumination");
        _nothing = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Sampled },
            new byte[8], "3D nothing");
        _gatheredTextures = new WorkTextures(_device, GatheredShapes);
        _fsrTextures = new WorkTextures(_device, () => [(FsrMotionDesc(), "3D motion for FSR"), (FsrLightDesc(), "3D light FSR gathered")]);
        _scatteredTextures = new WorkTextures(_device, () => [(ScatteredDesc(), "3D light under the surfaces")]);
        _customTextures = new WorkTextures(_device, () => [(CustomSurfaces3D.LayersDesc(_width, _height), "3D custom surfaces")]);
        _custom = owner?._custom ?? new CustomSurfaces3D(_device, _shaders, CustomNameOf(Path, Materials.Bindless), CustomSetup);
        _movers = owner?._movers ?? new ShaderRunners3D(_device, _shaders, MovingNameOf(Materials.Bindless), shader => shader.MovingPart(),
            (moving, optimization) => new BegunPipeline(default, null, _shaders.CreateCompute(MovingNameOf(Materials.Bindless), moving, optimization)));
        _cutOuts = owner?._cutOuts ?? new CutOuts3D(_device, _shaders, CutOutVariant, CutOutSetup);
        _weightedTextures = new WorkTextures(_device, () => [(Attachment(LightFormat), "3D weighted light"), (Attachment(RevealFormat), "3D weighted revealage")]);
        _colourTextures = new WorkTextures(_device, () => [(ColourPyramidDesc(), "3D colour pyramid")]);
        _writableLight = new WorkTextures(_device, () => [(LightDesc(writable: true), "light")]);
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
        _subsurfaceReset = _shaders.CreateCompute("subsurface-reset");
        _subsurface = _shaders.CreateCompute("subsurface");
        _colourPyramidFirst = _shaders.CreateCompute("colour-pyramid");
        _giColourFirst = _shaders.CreateCompute("gi-colour-pyramid");
        if (Path == GeometryPath3D.Compute)
        {
            _cullMeshlets = _shaders.CreateCompute(CullMeshletsShader);
            _emit = _shaders.CreateCompute(EmitShader);
            _prepass = Raster("prepass", PrepassFormat, Prepass, default, PrepassAttributes);
            _prepassMasked = Raster(MaskedPrepassName, PrepassFormat, Prepass, default, MaskedAttributes);
        }
        else
        {
            _meshPrepass = Raster("mesh-prepass", PrepassFormat, Prepass, default, []);
            _meshPrepassMasked = Raster(MaskedPrepassName, PrepassFormat, Prepass, default, []);
        }
        _litByOwner = secondEye || mirrors;
        if (_litByOwner) UseLit(owner!._lit);
        else FinishShading(_litNext = BeginShading(Materials.Features & MaterialFeatures.Compiled));
        _subsurfaceBack = Raster("subsurface-back", LightFormat, Everything, default, [new VertexAttribute(0, VertexFormat.UInt, 0)], depthTarget: false,
            stride: sizeof(uint), step: VertexStep.PerInstance);
        _composite = Raster("weighted-composite", LightFormat, Everything, Over, [], depthTarget: false);
        _aroundLight = Raster(AroundName, LightFormat, Everything, Added, [], NoExtensions, depthTarget: false);
        _aroundLightWithProbes = Raster(AroundName, LightFormat, Everything, Added, [], (uint)MaterialFeatures.FrameProbes, depthTarget: false);
        _post = new PostRenderer3D(_device, _shaders, resources, _point, _linear, _nothing)
        {
            BindFrame = list => { BindView(list); BindLighting(list); },
            LightOf = () => _graph!.TextureOf(_gLight), DepthOf = () => _graph!.TextureOf(_gDepth), MotionsOf = () => _graph!.TextureOf(_gPrepass),
            GatheredOf = () => GatheredLight, FrameLightOf = () => FrameLight, SmaaBlendFor = format => Raster("smaa-blend", format, Everything, default, [], depthTarget: false),
        };
        (_tone, _toneLens, _pictureOut) = (OverPictures("tone"), OverPictures("tone-lens"), OverPictures("picture-out"));
        _passPipelines = owner?._passPipelines ?? new PassPipelines(graphics);
        _cameraPasses = new CameraPasses3D(graphics, resources, _passPipelines, () => (_owner ?? this).PassPictures?.Invoke(), _point, _linear,
            () => Raster("copy-light", LightFormat, Everything, default, [], depthTarget: false));
        _shadows = new ShadowRenderer3D(_device, _shaders, Path, Materials, _cutOuts, BindView, BindLighting, QualityPreset3D.Default.ShadowAtlasSize, secondEye ? owner!._shadows : null);
        Use(QualityPreset3D.Default);
        WorkInTurns.MayPause();
        _lens = new LensMask3D(_device, _shaders);
        WorkInTurns.MayPause();
        _lensEffects = new LensRenderer3D(_device);
        WorkInTurns.MayPause();
        // The scene's buffers are drawn by this renderer's captures and views too, each finding them read as it starts.
        _graph = new RenderGraph(_device) { RestsImports = true, PartsOf = mirrors ? "mirror" : "" };
        WorkInTurns.MayPause();
        _counters = _device.CreateBuffer(BufferKind.Storage, Counter.Words * sizeof(uint), false, "3D counters");
        _arguments = _device.CreateBuffer(BufferKind.Storage, ArgumentSlot.Count * ArgumentSlot.Stride, false, "3D arguments", BufferUsage.Indirect);
        _histogramCounts = _device.CreateBuffer<uint>(BufferKind.Storage, new uint[HistogramBins], false, HistogramBins * sizeof(uint), "3D exposure histogram");
        _subsurfaceDraws = _device.CreateBuffer(BufferKind.Storage, SubsurfaceDrawWords * sizeof(uint), false, "3D subsurface draws", BufferUsage.Indirect);
        ReadOnlySpan<float> starting = [Exposure(StartingEv100), Exposure(StartingEv100), Exposure(StartingEv100), StartingEv100];
        _exposureState = _device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = StateFormat, Usage = Usage.Storage | Usage.Sampled },
            MemoryMarshal.AsBytes(starting), "3D exposure");
        if (secondEye || mirrors) ReadExposureOf(owner!);
        WorkInTurns.MayPause();
        Resize(1, 1, 1, 1);
        WorkInTurns.MayPause();
        Size(0, 0, 0);
        WorkInTurns.MayPause();
        Build();
        if (owner is null) BegunForNothing = _shaders.LetGoOfBegun();
        halfMade.IsWhole();
    }

    /// <summary>What a nit is worth at an EV100.</summary>
    private static float Exposure(float ev100) => 1 / Exposures.NitsAt(ev100);

    public override int Order => RenderOrder.World;
    public override bool Surrounds => true;

    public GeometryPath3D Path { get; }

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

    /// <summary>Where that depth goes instead, for who draws several views and needs the depth of each: one that <see cref="CreatePictureDepth"/>
    /// gave for the size of the picture. None has the renderer keep its own.</summary>
    public Texture DepthInto { get; set; }

    public Texture CreatePictureDepth(uint width, uint height) => _device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = DepthFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    }, label: "3D depth for overlays");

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
    internal SkyRenderer3D Sky => _sky;
    internal FogRenderer3D Fog => _fog;
    internal ToonRenderer3D Toon => _toon;
    internal ProbeRenderer3D? Probes => _probes;

    /// <summary>The reflection probes captured again from the start: for light that changed, which a probe that is captured once
    /// would not see.</summary>
    public void CaptureProbesAgain() => _probes?.CaptureAgain();

    /// <summary>How a capturing renderer draws a probe's face, in place of the world's camera: set by the probes' renderer.</summary>
    internal ProbeCapture3D? Capture
    {
        get;
        set
        {
            field = value;
            _graph.PartsOf = "reflection probe";
        }
    }

    /// <summary>The camera a renderer that draws a render view sees through, in place of the world's: set by its owner,
    /// whose gathered and uploaded scene it draws after the owner's frame.</summary>
    internal EntityId ViewOf
    {
        get;
        set
        {
            field = value;
            _graph.PartsOf = "camera picture";
        }
    }

    /// <summary>While true the layer draws no world into its window but mirrors the left eye: the eyes are drawn by
    /// <see cref="RenderEyes"/>, so that the world is drawn once a frame for the left eye, whose frames it gathers, and
    /// toned beside it for the window, which shows it a frame late, letterboxed.</summary>
    public bool Mirroring { get; set; }

    /// <summary>The renderer that draws the right eye over this one's scene, with the world's light from everywhere, this
    /// one's sky, exposure and fog's cells: made by <see cref="PrepareEyes"/>, or else at the first <see cref="RenderEyes"/>.</summary>
    internal SceneRenderer3D? SecondEye { get; private set; }

    /// <summary>The left eye toned again for the window, of the eye's format and of the size the window last drawn shows
    /// it at, or the eye's before any window was: none until the eyes are prepared, or drawn while
    /// <see cref="Mirroring"/>.</summary>
    internal Texture MirrorPicture => _mirrorPicture;

    public void Dispose()
    {
        // Those of one that was given up as it was made.
        if (_owner is null) _shaders.LetGoOfBegun();
        SecondEye?.Dispose();
        _mirrorViews?.Dispose();
        if (_exposedByOwner) _exposureState = default;
        _graph?.Dispose();
        if (_readingLists) _device.Drop(_listsRead);
        ReadOnlySpan<Pipeline> pipelines =
        [
            _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound,
            _cullMeshlets, _emit, _prepass, _prepassMasked, _overdraw, _viewed, _meshPrepass, _meshPrepassMasked,
            _binDepth, _binTiles, _histogram, _adapt, _localSplat, _localBlur, _temporal, _temporalUpscale, _fsrMotion, _fsrCoverage, _readTexels, _readVolume, _subsurfaceReset, _subsurface, _subsurfaceBack,
            _boundDecals, _binDecalTiles,
            _colourPyramidFirst, _giColourFirst, _composite, _aroundLight, _aroundLightWithProbes, _overlayDepthCopy, _pictureLayer, _mirror,
        ];
        foreach (var pipeline in pipelines)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        if (!_litByOwner)
        {
            _litNext?.Dispose();
            _exact?.Dispose();
            _lit?.Dispose();
        }
        ReadOnlySpan<GpuBuffer> buffers =
            [_uniforms, _counters, _arguments, _histogramCounts, _localCounts,
             _subsurfaceDraws, _subsurfaceTiles];
        foreach (var buffer in buffers)
            if (!buffer.IsNone) _device.Destroy(buffer);
        ReadOnlySpan<Texture> textures = [_overlayDepth, _mirrorPicture, _pyramid, _exposureState, _localBlurred, _profiles, _surfaces];
        foreach (var texture in textures)
            if (!texture.IsNone) _device.Destroy(texture);
        // One half-made (HalfMade) has not all of these yet.
        _lights?.Dispose();
        _decals?.Dispose();
        _bodies?.Dispose();
        _meshDecals?.Dispose();
        _characterDecals?.Dispose();
        _shadows?.Dispose();
        _tables?.Dispose();
        _probes?.Dispose();
        if (_eyeGi is not null) _owner!._gi!.ReleaseSecondEye();
        _gi?.Dispose();
        _paths?.Dispose();
        _device.Destroy(_noGiBlock);
        _device.Destroy(_nothing);
        foreach (var held in (ReadOnlySpan<WorkTextures>)[_gatheredTextures, _fsrTextures, _scatteredTextures, _weightedTextures, _colourTextures, _customTextures, _writableLight]) held?.LetGo();
        _sky?.Dispose();
        _fog?.Dispose();
        _post?.Dispose();
        _cameraPasses?.Dispose();
        foreach (var each in (ReadOnlySpan<PipelineOfEachFormat>)[_tone, _toneLens, _pictureOut]) each?.Dispose();
        if (_owner is null) _passPipelines?.Dispose();
        _device.Destroy(_point);
        _device.Destroy(_linear);
        _device.Destroy(_trilinear);
        _after?.Dispose();
        _particles?.Dispose();
        _billboards?.Dispose();
        _views?.Dispose();
        _toon?.Dispose();
        if (_owner is null)
        {
            _custom?.Dispose();
            _movers?.Dispose();
            _cutOuts?.Dispose();
        }
        _lens?.Dispose();
        _lensEffects?.Dispose();
        foreach (var buffer in (ReadOnlySpan<GrowingBuffer>)[_items, _retests, _clusters, _corners, _clusterIndices]) buffer?.Dispose();
        if (_owner is not null) return;
        Scene?.Dispose();
        Materials?.Dispose();
        Pool?.Dispose();
        _bufferCopy?.Dispose();
    }
}

/// <summary>What a meshlet's culling found, as the shaders count it.</summary>
internal enum CullResult { Seen, OutsideFrustum, FacingAway, TooSmall, Hidden }
