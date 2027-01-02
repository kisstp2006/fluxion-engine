// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A piece of a shadow view to draw, as shadow-types.fxs lays it out: its clip rows, frustum, light, place in
/// the atlas and detail.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuShadowJob
{
    public Vector4 ClipX, ClipY, ClipZ, ClipW;
    public FrustumPlanes Planes;
    public Vector4 Light, Piece;
    public float Detail;
    public uint View, Flags;
    private readonly uint _unused;
}

/// <summary>A round's uniform block, and a draw's: its jobs, the lists' room, the still casters' coarse depth, and the
/// drawn job's rows.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ShadowRoundBlock
{
    public uint FirstJob, JobCount, Round, InstanceCount;
    public uint ItemCapacity, ClusterCapacity, VertexCapacity, IndexCapacity;
    public Vector4 Hiz;
    public uint DrawnJob, DrawnKind, MeshPath;
    /// <summary>1 where the lists were made larger: the reset forgets that they ran out.</summary>
    public uint ForgetOverflow;
    public Vector4 DrawnX, DrawnY, DrawnZ, DrawnW;
    public uint MeasureDepth;
}

/// <summary>What the last frame's shadows drew that the GPU has told: views and pieces, meshlets tested and kept, and
/// triangles, of the still casters and of those that move; the lamps the camera sees that ask for a shadow and went
/// without one (the atlas had no room, or <see cref="SceneRenderer3D.MostShadowedLights"/> is nought), whose light goes through walls; how many texels
/// of the moments this frame made, and to how many of the atlas's it copied the still casters, to draw what moves over them.</summary>
public readonly record struct ShadowStatistics3D(int Views, int LampsWithout, int StillPieces, int MoverPieces, uint StillMeshlets, uint StillKept, uint StillTriangles,
                                                 uint MoverMeshlets, uint MoverKept, uint MoverTriangles, long MomentTexels, long CopiedTexels);

/// <summary>The 3D renderer's shadows: an atlas of every shadowed light's views (ShadowPlanner), its casters culled on
/// the GPU against each piece's frustum and through its meshlets as the camera's view is, on the mesh shader path or the compute path,
/// drawn in two rounds: the still casters into the still atlas where it changed, then, over a copy of it, those that
/// move into the atlas the lit passes read, culled also against the still casters' coarse depth. Then the moment atlas
/// where it changed, and the frame's depth for contact shadows. A second eye's, made with the first eye's as its lender,
/// draws nothing but its own frame's depth while the lender's views are planned for both eyes, and reads its atlas.</summary>
internal sealed class ShadowRenderer3D : IDisposable
{
    private const int FirstMovingWords = 1024;
    /// <summary>The last texel's place in a piece of the coarse depth: added before dividing, a piece begun counts.</summary>
    private const int HizLast = (1 << HizShift) - 1;
    /// <summary>Where in a round's words its overflow and its counts are.</summary>
    private const int Overflowed = 3, MeshletsWord = 4, KeptWord = 5, TrianglesWord = 6;
    private const int MostJobs = 1024, MostCopies = 8192, MostPieces = 4096, RoundCount = 2, UniformSlot = 256;
    /// <summary>The corners of a square as a strip, and the bytes of what it is told of: <see cref="_copyPlaces"/>.</summary>
    private const int SquareCorners = 4, CopyBytes = 16;
    /// <summary>The coarse depth and the moments are made in squares of theirs at most so wide.</summary>
    private const int SquareSide = 64;
    private const int ShadowsBlockFloats = ShadowPlanner.MostViews * 29 + 12, ShadowsBlockBytes = ShadowsBlockFloats * sizeof(float);
    /// <summary>Where the shaders find the Shadows block (shadow-views.fxs).</summary>
    private const uint ShadowsSlot = 3;
    private const int ShadowsBlockSlot = (ShadowsBlockBytes + UniformSlot - 1) / UniformSlot * UniformSlot;
    private const int LookupsAt = 0, TilesAt = ShadowPlanner.MostViews * 16, InfoAt = TilesAt + ShadowPlanner.MostViews * 4;
    private const int GlassAt = InfoAt + ShadowPlanner.MostViews * 4, AtlasAt = GlassAt + ShadowPlanner.MostViews * 4, FrameAt = AtlasAt + 4, ContactAt = FrameAt + 4, MoversAt = ContactAt + 4;
    private const int RoundsAt = ShadowsBlockSlot, JobsAt = RoundsAt + RoundCount * UniformSlot;
    private const int UniformBytes = JobsAt + MostJobs * 2 * UniformSlot;
    private const uint CounterWords = 8224, ReadBackWords = 32, RoundWords = 8, SeenNearest = 16, SeenFarthest = 17;
    private const uint ArgumentSlots = 4 + MostJobs * 2, ArgumentStride = 32, DrawSlots = 4;
    private const uint ItemBytes = 16, ClusterBytes = 16, VertexBytes = 24, GroupSize = 64, ImageGroup = 8;
    private const uint ItemsAtFirst = 1 << 15, ClustersAtFirst = 1 << 16, VerticesAtFirst = 1 << 20, IndicesAtFirst = 3 << 20;
    private const uint ItemLimit = GpuConstants.MostMeshGroups, ClusterLimit = 1 << 21, VertexLimit = 1 << 23, IndexLimit = 1 << 25;
    /// <summary>Frames between asking the counters back: each ask costs the device a buffer and a submission, and what
    /// it tells (the depth seen, whether a list ran out, what was drawn) keeps on the GPU until read.</summary>
    private const int HizShift = ShadowAtlas3D.HizShift, MomentShift = ShadowAtlas3D.MomentShift, ReadBackEvery = 8;
    private const float CountedPerUnit = 256, SlopeBias = -1.5f;
    private const double GoldenTurn = 0.6180339887498949;
    private const uint SolidKind = 0, MaskedKind = 1;

    private static readonly VertexAttribute[] CasterAttributes =
        [new(0, VertexFormat.Float3, 0), new(1, VertexFormat.Float2, 12), new(2, VertexFormat.Float, 20)];

    private readonly Device _device;
    /// <summary>The first eye's shadows, for a second eye's; whether they are read in place of its own; and whether it has an
    /// atlas and lists of its own, made only once it needs them.</summary>
    private readonly ShadowRenderer3D? _lender;
    private bool _borrowing, _owns;
    private readonly GeometryPath3D _path;
    private readonly MaterialTable _materials;
    private readonly CutOuts3D _cutOuts;
    private readonly Action<CommandList> _bindView, _bindLighting;
    private readonly Pipeline _reset, _cullInstances, _arguments, _layout, _hiz, _reduce, _reducePieces, _frameDepthPipeline, _moments;
    private readonly Pipeline _cullMeshlets, _emit, _sort, _drawSolid, _drawMasked, _clear, _copy;
    private readonly Sampler _point, _compare;
    private readonly GpuBuffer _uniforms, _counters, _argumentBuffer, _jobs, _hizPieces, _momentPieces, _copies;
    private GpuBuffer _items, _sorted, _clusters, _vertices, _indices, _moving;
    /// <summary>Its own, or the lender's.</summary>
    private ShadowAtlas3D _atlas = null!;
    /// <summary>The shadows the graph knows.</summary>
    private Texture _liveInGraph, _momentsInGraph;
    private Texture _frameDepth;
    private uint _itemCapacity, _clusterCapacity, _vertexCapacity, _indexCapacity, _movingWords;
    private readonly byte[] _uniformBytes = new byte[UniformBytes];
    private readonly float[] _shadowsBlock = new float[ShadowsBlockFloats];
    private readonly GpuShadowJob[] _jobList = new GpuShadowJob[MostJobs];
    private readonly (int View, TexelRect Atlas)[] _jobPlaces = new (int, TexelRect)[MostJobs];
    private readonly Vector4[] _hizPieceList = new Vector4[MostPieces], _momentPieceList = new Vector4[MostPieces * 2];
    private readonly TexelRect[] _clearRects = new TexelRect[MostJobs];
    /// <summary>Where the still casters are copied to: the left, top, right and bottom of each rectangle as shares of the atlas.</summary>
    private readonly Vector4[] _copyPlaces = new Vector4[MostCopies];
    private long _copiedTexels;
    /// <summary>Where the atlas was changed in each view, in texels of the moments, so that no two pieces write the same one.</summary>
    private readonly TexelRects[] _changed = new TexelRects[ShadowPlanner.MostViews];
    private readonly List<Vector4> _squares = [];
    private Readback _readBack;
    private bool _toldOfLists, _reading, _forgetOverflow;
    private long _askedAt = -ReadBackEvery, _grownAt = -1, _planned;
    private readonly uint[] _readWords = new uint[ReadBackWords];
    private readonly ShadowCasters _casters = new();
    private readonly ShadowGlass3D _glass;
    private ShadowPlanner _planner;
    private int _stillJobs, _moverJobs, _copyCount, _clearCount, _hizCount, _momentCount;
    private bool _hizHolds, _grow, _areMomentsGone;
    private uint _width = 1, _height = 1;
    private float _seenNearest, _seenFarthest;

    /// <summary>The views planned for the last frame, for the tests.</summary>
    internal int PlannedViews => _borrowing ? 0 : _planner.ViewCount;
    internal int ViewSide(int view) => (int)_planner.Views[view].Info.X;
    internal ShadowPlanner Planner => _planner;
    private RenderGraph? _graph;
    private GraphResource _gStill, _gLive, _gHiz, _gMoments, _gFrameDepth, _gCounters, _gArguments, _gItems, _gSorted, _gClusters;
    private GraphResource _gVertices, _gIndices, _gJobs, _gMoving, _gHizPieces, _gMomentPieces;
    private int _framePass, _resetPass, _hizPass, _livePass, _momentPass, _glassPass;
    private readonly List<int>[] _roundPasses = [new(), new()];

    public ShadowRenderer3D(Device device, ShaderLibrary3D shaders, GeometryPath3D path, MaterialTable materials, CutOuts3D cutOuts,
                            Action<CommandList> bindView, Action<CommandList> bindLighting, int atlasSide, ShadowRenderer3D? lender = null)
    {
        _device = device;
        _lender = lender;
        _path = path;
        _materials = materials;
        _cutOuts = cutOuts;
        (_bindView, _bindLighting) = (bindView, bindLighting);
        using var halfMade = new HalfMade(this);
        _point = device.CreateSampler(Samplers3D.Nearest);
        _compare = device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Nearest, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp,
            Compare = Compare.GreaterEqual,
        });
        _uniforms = device.CreateBuffer(BufferKind.Uniform, UniformBytes, true, "3D shadows");
        _counters = device.CreateBuffer(BufferKind.Storage, CounterWords * sizeof(uint), false, "3D shadow counters");
        _argumentBuffer = device.CreateBuffer(BufferKind.Storage, ArgumentSlots * ArgumentStride, false, "3D shadow arguments", BufferUsage.Indirect);
        _jobs = device.CreateBuffer(BufferKind.Storage, (nuint)(MostJobs * Marshal.SizeOf<GpuShadowJob>()), false, "3D shadow jobs");
        _hizPieces = device.CreateBuffer(BufferKind.Storage, (nuint)(MostPieces * 16), false, "3D shadow coarse pieces");
        _momentPieces = device.CreateBuffer(BufferKind.Storage, (nuint)(MostPieces * 32), false, "3D shadow moment pieces");
        _copies = device.CreateBuffer(BufferKind.Vertex, MostCopies * CopyBytes, true, "3D shadow copies");
        _moving = device.CreateBuffer(BufferKind.Storage, FirstMovingWords * sizeof(uint), false, "3D moving casters");
        _movingWords = FirstMovingWords;
        _planner = new ShadowPlanner(atlasSide);
        _glass = new ShadowGlass3D(device, materials);
        _frameDepth = MakeFrameDepth(1, 1);
        if (lender is not null)
        {
            (_reset, _cullInstances, _arguments, _layout, _hiz, _reduce, _reducePieces, _frameDepthPipeline, _moments) =
                (lender._reset, lender._cullInstances, lender._arguments, lender._layout, lender._hiz, lender._reduce, lender._reducePieces, lender._frameDepthPipeline, lender._moments);
            (_cullMeshlets, _emit, _sort, _drawSolid, _drawMasked, _clear, _copy) =
                (lender._cullMeshlets, lender._emit, lender._sort, lender._drawSolid, lender._drawMasked, lender._clear, lender._copy);
            TakeLent();
            halfMade.IsWhole();
            return;
        }
        _reset = shaders.CreateCompute("shadow-reset");
        _cullInstances = shaders.CreateCompute("shadow-cull-instances");
        _arguments = shaders.CreateCompute("shadow-arguments");
        _layout = shaders.CreateCompute("shadow-layout");
        _hiz = shaders.CreateCompute("shadow-hiz");
        (_reduce, _reducePieces) = (shaders.CreateCompute("hiz-reduce"), shaders.CreateCompute("shadow-hiz-reduce"));
        _frameDepthPipeline = shaders.CreateCompute("frame-depth");
        _moments = shaders.CreateCompute("shadow-moments-make");
        var always = new DepthState(true, true, Compare.Always);
        if (path == GeometryPath3D.Compute)
        {
            _cullMeshlets = shaders.CreateCompute(CullMeshletsShader);
            _emit = shaders.CreateCompute(EmitShader);
            _drawSolid = Raster(shaders, "shadow-draw", Casters, CasterAttributes);
        }
        else
        {
            _sort = shaders.CreateCompute(SortShader);
            _drawSolid = Raster(shaders, "shadow-mesh", Casters, []);
        }
        _drawMasked = _device.MakePipeline(MaskedSetup(shaders, path, materials.Bindless));
        _clear = Raster(shaders, "shadow-clear", always, []);
        _copy = device.MakePipeline(Setup(shaders, "shadow-copy", always with { Compare = Compare.NotEqual }, [new(0, VertexFormat.Float4)],
            stream: new(CopyBytes, VertexStep.PerInstance), topology: Topology.TriangleStrip));
        MakeOwn();
        halfMade.IsWhole();
    }

    private const string CullMeshletsShader = "shadow-cull-meshlets", EmitShader = "shadow-emit", SortShader = "shadow-sort";

    /// <summary>The compute shaders of the shadows that are for the other way to draw geometry.</summary>
    internal static string[] ShadersWithout(GeometryPath3D path) => path == GeometryPath3D.Compute ? [SortShader] : [CullMeshletsShader, EmitShader];

    /// <summary>An atlas and lists of its own, the atlas a small one until a light casts a shadow.</summary>
    private void MakeOwn()
    {
        _owns = true;
        _atlas = new ShadowAtlas3D(_device, SideWithoutShadows);
        (_hizHolds, _areMomentsGone) = (false, true);
        MakeLists(ItemsAtFirst, ClustersAtFirst, VerticesAtFirst, IndicesAtFirst);
    }

    /// <summary>The lender's atlas and lists in place of its own, which are let go of.</summary>
    private void TakeLent()
    {
        var lender = _lender!;
        DestroyOwn();
        _atlas = lender._atlas;
        (_items, _sorted, _clusters, _vertices, _indices) = (lender._items, lender._sorted, lender._clusters, lender._vertices, lender._indices);
    }

    private void DestroyOwn()
    {
        if (!_owns) return;
        _owns = false;
        // None yet where its making did not come to an end.
        _atlas?.Dispose();
        DestroyLists();
    }

    private void DestroyLists()
    {
        _device.Release(ref _items);
        _device.Release(ref _sorted);
        _device.Release(ref _clusters);
        _device.Release(ref _vertices);
        _device.Release(ref _indices);
    }

    /// <summary>The atlas's side in texels.</summary>
    public int AtlasSide => _planner.AtlasSide;
    public ShadowFilter3D ShadowFilter { get; set; }
    public int MostShadowedLights { get; set; }
    /// <summary>The part of the atlas the lamps' shadows may take, from nought to one.</summary>
    public float LampsShare { get; set; } = ShadowPlanner.UsualLampsShare;
    private bool _warnedWithout;
    /// <summary>The most views a sun's shadow is split into, whatever its <see cref="Shadow3D.Cascades"/> ask.</summary>
    public int MostSunCascades { get; set; }
    /// <summary>Whether short rays through the frame's depth add the shadows too fine for the atlas, where a light's
    /// <see cref="Shadow3D.ContactLength"/> asks.</summary>
    public bool ContactShadows { get; set; }
    /// <summary>The most steps a contact shadow's ray and the most readings a soft edge take in a picture drawn alone.</summary>
    public int ContactShadowSteps { get; set; } = QualityPreset3D.Default.ContactShadowSteps;
    public int SoftShadowSamples { get; set; } = QualityPreset3D.Default.SoftShadowSamples;
    /// <summary>The readings a soft edge takes together (shadows.fxs's group_taps), and how many times fewer steps and readings a frame
    /// takes where frames are gathered.</summary>
    private const int GroupReadings = 4, StepsGathered = 2, GroupsGathered = 8;
    /// <summary>Whether a light of the frame casts a shadow.</summary>
    public bool Active => (_borrowing ? _lender!._planner : _planner).ViewCount > 0;
    /// <summary>Whether a pass besides the shadows' reads the frame's depth (texture 13), such as one refracting through
    /// it: it is then written every frame, a shadow cast or not.</summary>
    public bool FrameDepthWanted { get; set; }
    public ShadowStatistics3D Statistics { get; private set; }
    /// <summary>The nearest along the view the camera saw a surface, a frame or two ago, in metres; nought before it was
    /// measured.</summary>
    public float NearestSeen => _seenNearest;
    public Texture Live => _atlas.Live;
    public Texture Moments => _atlas.Moments;

    private static readonly DepthState Casters = new(true, true, Compare.Greater, 0, SlopeBias);

    /// <summary>What draws the alpha-tested casters, with the custom surface shaders that say where the holes of some are.</summary>
    public static ShaderLibrary3D.Variant MaskedVariant(GeometryPath3D path, bool bindless, string? surfaces = null) =>
        new(path != GeometryPath3D.Compute ? "shadow-mesh-masked" : bindless ? "shadow-draw-masked" : "shadow-draw-masked-array", Surfaces: surfaces, DepthOnly: true);

    public static PipelineSetup MaskedSetup(ShaderLibrary3D shaders, GeometryPath3D path, bool bindless, string? surfaces = null, HlslOptimization optimization = HlslOptimization.Full) =>
        Setup(shaders, MaskedVariant(path, bindless).Name, Casters, path == GeometryPath3D.Compute ? CasterAttributes : [], surfaces, optimization);

    private Pipeline Raster(ShaderLibrary3D shaders, string name, DepthState depth, VertexAttribute[] attributes) => _device.MakePipeline(Setup(shaders, name, depth, attributes));

    private static PipelineSetup Setup(ShaderLibrary3D shaders, string name, DepthState depth, VertexAttribute[] attributes, string? surfaces = null, HlslOptimization optimization = HlslOptimization.Full,
                                       VertexBufferLayout? stream = null, Topology topology = Topology.Triangles)
    {
        var (shader, _) = shaders.Create(name, surfaces: surfaces, depthOnly: true, optimization: optimization);
        return new PipelineSetup
        {
            Shader = shader,
            Attributes = attributes,
            Buffers = attributes.Length > 0 ? [stream ?? new VertexBufferLayout(VertexBytes)] : [],
            Topology = topology,
            Depth = depth,
            Cull = Cull.None,
            ColorFormats = [],
            DepthFormat = Format.Depth32Float,
            Label = name,
        };
    }

    /// <summary>The side of an atlas with no shadow in it yet.</summary>
    private const int SideWithoutShadows = 64;
    private Texture MakeFrameDepth(uint width, uint height) => _device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = Format.R32Float, Usage = Usage.Storage | Usage.Sampled,
    }, default, "3D frame depth");

    private void MakeLists(uint items, uint clusters, uint vertices, uint indices)
    {
        (_itemCapacity, _clusterCapacity, _vertexCapacity, _indexCapacity) = (items, clusters, vertices, indices);
        _items = _device.CreateBuffer(BufferKind.Storage, (nuint)items * ItemBytes, false, "3D shadow work items");
        if (_path == GeometryPath3D.Compute)
        {
            _clusters = _device.CreateBuffer(BufferKind.Storage, (nuint)clusters * ClusterBytes, false, "3D shadow clusters");
            _vertices = _device.CreateBuffer(BufferKind.Vertex, (nuint)vertices * VertexBytes, false, "3D shadow vertices", BufferUsage.Storage);
            _indices = _device.CreateBuffer(BufferKind.Index, (nuint)indices * sizeof(uint), false, "3D shadow indices", BufferUsage.Storage);
        }
        else _sorted = _device.CreateBuffer(BufferKind.Storage, (nuint)items * ItemBytes, false, "3D shadow sorted items");
    }

    /// <summary>The frame's depth copy as large as the frame.</summary>
    public void Resize(uint width, uint height)
    {
        (_width, _height) = (width, height);
        _device.Release(ref _frameDepth);
        _frameDepth = MakeFrameDepth(width, height);
        _graph?.Replace(_gFrameDepth, _frameDepth);
    }

    /// <summary>The atlas <paramref name="side"/> texels wide from the next frame with a shadow on, every view drawn again.</summary>
    public void ResizeAtlas(int side)
    {
        if (side == _planner.AtlasSide) return;
        _planner = new ShadowPlanner(side);
    }

    /// <summary>Has the atlas made at its size beside the frames, before a light casts the first shadow; called until
    /// <see cref="IsReadied"/>.</summary>
    public void Prepare()
    {
        if (!_owns) return;
        _atlas.Ask(_planner.AtlasSide);
        if (_atlas.Step(0, now: false)) TakeAtlas();
    }

    public bool IsReadied => !_owns || _atlas.Side == _planner.AtlasSide;

    /// <summary>An atlas in place of another, with nothing drawn in it yet.</summary>
    private void TakeAtlas()
    {
        (_hizHolds, _areMomentsGone) = (false, true);
        if (_graph is not null) ReplaceAtlas(_graph);
    }

    private void ReplaceAtlas(RenderGraph graph)
    {
        _liveInGraph = _atlas.Live;
        graph.Replace(_gStill, _atlas.Still);
        graph.Replace(_gLive, _atlas.Live);
        graph.Replace(_gHiz, _atlas.Hiz);
        ReplaceMoments(graph);
    }

    private void ReplaceMoments(RenderGraph graph)
    {
        _momentsInGraph = _atlas.Moments;
        graph.Replace(_gMoments, _atlas.Moments);
    }

    // --- The frame's plan ------------------------------------------------------

    /// <summary>The frame's views, jobs and pieces for the lights' requests, written into their records, the uniforms
    /// and the job list; then which passes run. <paramref name="camera"/> is what sees them, or one that sees all that both
    /// eyes do; the sun's cascades then reach as far as <paramref name="alsoSeen"/>'s eye saw too.</summary>
    public void Plan(LightList lights, GpuScene scene, in CameraView3D camera, float cameraNear, bool temporal, long frame, ShadowRenderer3D? alsoSeen = null)
    {
        _planned++;
        TakeReadBack();
        _borrowing = false;
        if (!_owns)
        {
            MakeOwn();
            _planner.Forget();
            if (_graph is not null)
            {
                ReplaceAtlas(_graph);
                ReplaceLists(_graph);
            }
        }
        _forgetOverflow = false;
        if (_grow && _itemCapacity >= ItemLimit && _clusterCapacity >= ClusterLimit && _vertexCapacity >= VertexLimit && _indexCapacity >= IndexLimit)
        {
            _grow = false;
            if (!_toldOfLists) Log.Warning("The shadows contain more geometry than the 3D renderer can draw. Some shadows are incomplete. Reduce MostShadowedLights.");
            _toldOfLists = true;
        }
        if (_grow)
        {
            (_grow, _forgetOverflow, _grownAt) = (false, true, _planned);
            DestroyLists();
            MakeLists(Math.Min(_itemCapacity * 2, ItemLimit), Math.Min(_clusterCapacity * 2, ClusterLimit), Math.Min(_vertexCapacity * 2, VertexLimit),
                Math.Min(_indexCapacity * 2, IndexLimit));
            _planner.Forget();
            if (_graph is not null) ReplaceLists(_graph);
        }
        _casters.Update(scene);
        if (_casters.UploadWords > _movingWords)
        {
            _device.Release(ref _moving);
            _movingWords = (uint)Math.Max(_casters.UploadWords, (int)_movingWords * 2);
            _moving = _device.CreateBuffer(BufferKind.Storage, _movingWords * sizeof(uint), false, "3D moving casters");
            _graph?.Replace(_gMoving, _moving);
        }
        if (_casters.BitsChanged || _casters.AllChanged) _device.UpdateBuffer<uint>(_moving, 0, _casters.Pack());
        var (seenNearest, seenFarthest) = alsoSeen is { _seenFarthest: > 0 } other
            ? (MathF.Min(_seenNearest, other._seenNearest), MathF.Max(_seenFarthest, other._seenFarthest)) : (_seenNearest, _seenFarthest);
        _planner.LampsShare = LampsShare;
        _planner.MomentReaders = ShadowFilter == ShadowFilter3D.Moments ? MomentReaders.Everything : MomentReaders;
        _planner.Plan(lights, camera, cameraNear, seenNearest, seenFarthest, MostShadowedLights, MostSunCascades, ContactShadows, _casters, scene);
        if (_planner.LampsWithout > 0 && !_warnedWithout)
        {
            _warnedWithout = true;
            Log.Warning(MostShadowedLights > 0
                ? $"The shadow atlas has no room for the shadows of {_planner.LampsWithout} visible lights, which shine through walls. Its side is {AtlasSide}."
                : $"{_planner.LampsWithout} visible lights have no shadow and shine through walls. MostShadowedLights is 0.");
        }
        // On its way as soon as a light would cast a shadow, wherever it is, and made at once where one falls in view first.
        if (Active || !lights.ShadowRequests.IsEmpty) _atlas.Ask(_planner.AtlasSide);
        if (_atlas.Step(0, now: Active || SceneRenderer3D.Repeatable)) TakeAtlas();
        if (!Active)
        {
            DrawNone();
            return;
        }
        lights.MarkShadows();
        PlanGlass(scene, camera);
        var views = _planner.Views;
        WriteShadowsBlock(views, camera, temporal, frame);
        _stillJobs = AddJobs(_planner.StillPieces, views, 0, _clearRects, out _clearCount);
        _moverJobs = AddJobs(_planner.MoverPieces, views, _stillJobs, null, out _);
        (_copyCount, _copiedTexels) = (0, 0);
        for (var at = 0; at < views.Length; at++) _changed[at].Clear();
        Span<(TexelRect Window, TexelRect Atlas)> parts = stackalloc (TexelRect, TexelRect)[4];
        foreach (var piece in _planner.CopyPieces)
        {
            var count = ShadowPlanner.Wrapped(views[piece.View], piece.Rect, parts);
            for (var at = 0; at < count && _copyCount < MostCopies; at++)
            {
                var rect = parts[at].Atlas;
                _copyPlaces[_copyCount++] = new Vector4(rect.Left, rect.Top, rect.Right, rect.Bottom) / _planner.AtlasSide;
                _copiedTexels += rect.Area;
                if (views[piece.View].HasMoments) _changed[piece.View].Add(Outward(rect, MomentShift), TexelRects.Most);
            }
        }
        // The still casters' coarse depth where the still atlas changed; the moments where the read one did.
        _hizCount = 0;
        foreach (var rect in _clearRects.AsSpan(0, _clearCount))
            foreach (var square in Squares(Outward(rect, HizShift)))
                if (_hizCount < MostPieces) _hizPieceList[_hizCount++] = square;
        _momentCount = 0;
        for (var at = 0; at < views.Length; at++)
        {
            ref readonly var view = ref views[at];
            if (view.HasMoments && (view.MomentsAnew || _areMomentsGone))
            {
                var (x, y, side) = ((int)view.Tile.X, (int)view.Tile.Y, (int)view.Info.X);
                AddMomentPieces(Outward(new TexelRect(x, y, x + side, y + side), MomentShift), view);
            }
            // What moves is drawn nowhere but where the atlas was copied.
            else foreach (var rect in _changed[at].All) AddMomentPieces(rect, view);
        }
        _areMomentsGone = false;
        if (_copyCount > 0) _device.UpdateBuffer<Vector4>(_copies, 0, _copyPlaces.AsSpan(0, _copyCount));
        if (_hizCount > 0) _device.UpdateBuffer<Vector4>(_hizPieces, 0, _hizPieceList.AsSpan(0, _hizCount));
        if (_momentCount > 0) _device.UpdateBuffer<Vector4>(_momentPieces, 0, _momentPieceList.AsSpan(0, _momentCount * 2));
        var jobs = _stillJobs + _moverJobs;
        if (jobs > 0) _device.UpdateBuffer<GpuShadowJob>(_jobs, 0, _jobList.AsSpan(0, jobs));
        WriteRounds(scene, jobs);
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes.AsSpan(0, JobsAt + jobs * 2 * UniformSlot));
    }

    /// <summary>What glass does to the views' light, once there is glass and what draws it.</summary>
    private void PlanGlass(GpuScene scene, in CameraView3D camera)
    {
        _glass.Begin(camera);
        if (Lit?.ShadowGlass.IsNone != false) return;
        scene.OfferDrawnAfter(_glass);
        if (_glass.IsThere && _atlas.MakeRoomForGlass(now: SceneRenderer3D.Repeatable))
        {
            _areMomentsGone = true;
            if (_graph is not null) ReplaceMoments(_graph);
        }
        if (_atlas.HasGlass) _glass.Plan(_planner, _areMomentsGone);
    }

    /// <summary>The lit passes' pipelines, which the glass in the shadows is drawn with too.</summary>
    public LitPipelines3D? Lit { get; set; }

    /// <summary>The frame's shadows read from the lender's atlas, planned for both eyes this frame, seen by
    /// <paramref name="camera"/>.</summary>
    public void Borrow(GpuScene scene, in CameraView3D camera, bool temporal, long frame)
    {
        _planned++;
        TakeReadBack();
        var lender = _lender!;
        if (_owns || _liveInGraph != lender._atlas.Live || _momentsInGraph != lender._atlas.Moments || _items != lender._items)
        {
            TakeLent();
            if (_graph is not null)
            {
                ReplaceAtlas(_graph);
                ReplaceLists(_graph);
            }
        }
        _borrowing = true;
        DrawNone();
        if (!Active) return;
        WriteShadowsBlock(lender._planner.Views, camera, temporal, frame);
        WriteRounds(scene, 0);
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes.AsSpan(0, JobsAt));
    }

    /// <summary>No view is drawn this frame.</summary>
    private void DrawNone() => _stillJobs = _moverJobs = _copyCount = _clearCount = _hizCount = _momentCount = 0;

    /// <summary>Whose shadows something besides the lit passes reads by their moments: the fog, and the particles that are lit.</summary>
    public MomentReaders MomentReaders { get; set; }

    private void AddMomentPieces(TexelRect rect, in ShadowView view)
    {
        var info = new Vector4(view.Info.Z, view.Info.W, view.Perspective ? 1 : 0, 0);
        foreach (var square in Squares(rect))
            if (_momentCount < MostPieces) (_momentPieceList[_momentCount * 2], _momentPieceList[_momentCount * 2 + 1], _momentCount) = (square, info, _momentCount + 1);
    }

    /// <summary>A rectangle cut into squares: left, top, width and height. The card works on every piece as long as on the largest, so no piece is much larger than another.</summary>
    private ReadOnlySpan<Vector4> Squares(TexelRect rect)
    {
        _squares.Clear();
        for (var top = rect.Top; top < rect.Bottom; top += SquareSide)
            for (var left = rect.Left; left < rect.Right; left += SquareSide)
                _squares.Add(new Vector4(left, top, Math.Min(SquareSide, rect.Right - left), Math.Min(SquareSide, rect.Bottom - top)));
        return CollectionsMarshal.AsSpan(_squares);
    }

    /// <summary>A rectangle in texels 2 to the power of <paramref name="shift"/> as large, all that it touches.</summary>
    private static TexelRect Outward(TexelRect rect, int shift)
    {
        var last = (1 << shift) - 1;
        return new TexelRect(rect.Left >> shift, rect.Top >> shift, (rect.Right + last) >> shift, (rect.Bottom + last) >> shift);
    }

    /// <summary>What few frames have of what this frame's shadows need: <see cref="MaterialFeatures.FrameExtras"/>.</summary>
    public MaterialFeatures Extras { get; private set; }

    private void WriteShadowsBlock(ReadOnlySpan<ShadowView> views, in CameraView3D camera, bool temporal, long frame)
    {
        var block = _shadowsBlock.AsSpan();
        Extras = temporal ? MaterialFeatures.None : MaterialFeatures.FrameAlone;
        for (var at = 0; at < views.Length; at++)
        {
            MemoryMarshal.Write(MemoryMarshal.AsBytes(block.Slice(LookupsAt + at * 16, 16)), in views[at].Lookup);
            Write(block, TilesAt + at * 4, views[at].Tile);
            Write(block, InfoAt + at * 4, views[at].Info);
            block[MoversAt + at] = views[at].Moves ? 1 : 0;
            var glass = views[at].Glass;
            // What is mixed of four texels of the glass reaches one of them further than it is drawn.
            const int round = 1 << MomentShift;
            Write(block, GlassAt + at * 4, glass.IsEmpty ? default : new Vector4(glass.Left - round, glass.Top - round, glass.Right + round, glass.Bottom + round));
            if (!glass.IsEmpty) Extras |= MaterialFeatures.FrameGlass;
            if (views[at].Perspective) Extras |= MaterialFeatures.FrameLampShadows;
        }
        // Gathered frames smooth what one leaves as grain, with fewer steps and readings each.
        float contactSteps = temporal ? Math.Max(ContactShadowSteps / StepsGathered, 1) : ContactShadowSteps;
        float softGroups = Math.Max(SoftShadowSamples / GroupReadings / (temporal ? GroupsGathered : 1), temporal ? 1 : 2);
        var side = _planner.AtlasSide;
        Write(block, AtlasAt, new Vector4(1f / side, side, (Extras & MaterialFeatures.FrameGlass) != 0 ? 1 : 0, (float)ShadowFilter));
        Write(block, FrameAt, new Vector4(temporal ? 1 : 0, temporal ? (float)(frame * GoldenTurn % 1.0) : 0, contactSteps, softGroups));
        Write(block, ContactAt, new Vector4(camera.Projection.M33, camera.Projection.M43, camera.Orthographic ? 1 : 0, MathF.Sqrt(2) / camera.Projection.M22));
        MemoryMarshal.AsBytes(block).CopyTo(_uniformBytes);
    }

    private static void Write(Span<float> block, int at, Vector4 value)
    {
        block[at] = value.X;
        block[at + 1] = value.Y;
        block[at + 2] = value.Z;
        block[at + 3] = value.W;
    }

    /// <summary>A job for each atlas rectangle of each piece, from <paramref name="first"/>; how many were added.</summary>
    private int AddJobs(List<ShadowPiece> pieces, ReadOnlySpan<ShadowView> views, int first, TexelRect[]? rects, out int rectCount)
    {
        Span<(TexelRect Window, TexelRect Atlas)> parts = stackalloc (TexelRect, TexelRect)[4];
        Span<Vector4> planes = stackalloc Vector4[CameraView3D.FrustumPlanes];
        var job = first;
        rectCount = 0;
        foreach (var piece in pieces)
        {
            ref readonly var view = ref views[piece.View];
            var count = ShadowPlanner.Wrapped(view, piece.Rect, parts);
            for (var at = 0; at < count && job < MostJobs; at++)
            {
                var (window, atlas) = parts[at];
                var side = view.Info.X;
                // The window's clip space cropped to the part: its x from left to right, y from top to bottom, to -1 and 1.
                var (low, high) = (window.Left / side * 2 - 1, window.Right / side * 2 - 1);
                var (top, bottom) = (1 - window.Top / side * 2, 1 - window.Bottom / side * 2);
                var (scaleX, scaleY) = (2 / (high - low), 2 / (top - bottom));
                var crop = new Matrix4x4(scaleX, 0, 0, 0, 0, scaleY, 0, 0, 0, 0, 1, 0, -(low + high) * 0.5f * scaleX, -(top + bottom) * 0.5f * scaleY, 0, 1);
                var matrix = view.ViewProjection * crop;
                CameraView3D.Planes(matrix, planes);
                ref var gpu = ref _jobList[job];
                GpuScene.Rows(matrix, out gpu.ClipX, out gpu.ClipY, out gpu.ClipZ);
                gpu.ClipW = new Vector4(matrix.M14, matrix.M24, matrix.M34, matrix.M44);
                for (var plane = 0; plane < CameraView3D.FrustumPlanes; plane++) gpu.Planes[plane] = planes[plane];
                gpu.Light = view.Light;
                gpu.Piece = new Vector4(atlas.Left, atlas.Top, atlas.Width, atlas.Height);
                gpu.Detail = view.Detail;
                gpu.View = (uint)piece.View;
                _jobPlaces[job] = (piece.View, atlas);
                if (rects is not null && rectCount < rects.Length) rects[rectCount++] = atlas;
                job++;
            }
        }
        return job - first;
    }

    private void WriteRounds(GpuScene scene, int jobs)
    {
        var hiz = new Vector4(_planner.AtlasSide >> HizShift, _planner.AtlasSide >> HizShift, _atlas.HizLevels, _hizHolds ? 1 : 0);
        for (uint round = 0; round < RoundCount; round++)
        {
            var block = Round(scene, round, hiz);
            MemoryMarshal.Write(_uniformBytes.AsSpan(RoundsAt + (int)round * UniformSlot), in block);
        }
        for (var job = 0; job < jobs; job++)
        {
            var block = Round(scene, job < _stillJobs ? 0u : 1u, hiz);
            block.DrawnJob = (uint)job;
            ref readonly var gpu = ref _jobList[job];
            (block.DrawnX, block.DrawnY, block.DrawnZ, block.DrawnW) = (gpu.ClipX, gpu.ClipY, gpu.ClipZ, gpu.ClipW);
            for (uint kind = SolidKind; kind <= MaskedKind; kind++)
            {
                block.DrawnKind = kind;
                MemoryMarshal.Write(_uniformBytes.AsSpan(JobsAt + (job * 2 + (int)kind) * UniformSlot), in block);
            }
        }
    }

    private bool ReadBackDue => !_reading && _planned - _askedAt >= ReadBackEvery;

    private ShadowRoundBlock Round(GpuScene scene, uint round, Vector4 hiz) => new()
    {
        FirstJob = round == 0 ? 0 : (uint)_stillJobs, JobCount = (uint)(round == 0 ? _stillJobs : _moverJobs), Round = round,
        InstanceCount = (uint)(round == 0 ? scene.Count : _casters.Moving.Count), ItemCapacity = _itemCapacity, ClusterCapacity = _clusterCapacity, VertexCapacity = _vertexCapacity,
        IndexCapacity = _indexCapacity, Hiz = hiz, MeshPath = _path == GeometryPath3D.MeshShaders ? 1u : 0u,
        ForgetOverflow = _forgetOverflow ? 1u : 0u, MeasureDepth = ReadBackDue ? 1u : 0u,
    };

    /// <summary>What the GPU told of frames past: the depth the camera saw, whether a list ran out since the lists were
    /// last made larger, what the last still round and the moving casters drew.</summary>
    private void TakeReadBack()
    {
        if (!_reading || !SceneRenderer3D.TryTake(_device, _readBack, _readWords)) return;
        _reading = false;
        if (_readWords[SeenFarthest] >= _readWords[SeenNearest] && _readWords[SeenNearest] != uint.MaxValue)
            (_seenNearest, _seenFarthest) = (_readWords[SeenNearest] / CountedPerUnit, _readWords[SeenFarthest] / CountedPerUnit);
        if (_askedAt > _grownAt && (_readWords[Overflowed] != 0 || _readWords[RoundWords + Overflowed] != 0)) _grow = true;
        Statistics = Statistics with
        {
            StillMeshlets = _readWords[MeshletsWord], StillKept = _readWords[KeptWord], StillTriangles = _readWords[TrianglesWord],
            MoverMeshlets = _readWords[RoundWords + MeshletsWord], MoverKept = _readWords[RoundWords + KeptWord], MoverTriangles = _readWords[RoundWords + TrianglesWord],
        };
    }

    /// <summary>After the frame is submitted: its counters asked back, every few frames.</summary>
    public void AfterFrame()
    {
        long moments = 0;
        for (var at = 0; at < _momentCount; at++) moments += (long)(_momentPieceList[at * 2].Z * _momentPieceList[at * 2].W);
        Statistics = Statistics with
        {
            Views = PlannedViews, LampsWithout = _planner.LampsWithout, StillPieces = _stillJobs, MoverPieces = _moverJobs, MomentTexels = moments,
            CopiedTexels = _copyCount > 0 ? _copiedTexels : 0,
        };
        if (!Active) return;
        if (ReadBackDue)
        {
            _readBack = _device.ReadBufferLater(_counters, 0, ReadBackWords * sizeof(uint));
            (_reading, _askedAt) = (true, _planned);
        }
        if (_hizCount > 0) _hizHolds = true;
    }

    // --- The graph ----------------------------------------------------------------

    /// <summary>What the shadow passes read of the frame's other resources.</summary>
    public readonly record struct Inputs(GraphResource Instances, GraphResource Meshes, GraphResource Levels, GraphResource Meshlets,
                                         GraphResource MeshletData, GraphResource Pool, GraphResource AfterIndices, GraphResource Bounds, GraphResource Depth,
                                         GpuScene Scene, GeometryPool Geometry);

    private Inputs _inputs;

    /// <summary>The shadow passes, after the frame's depth is drawn and before it is lit.</summary>
    public void AddPasses(RenderGraph graph, in Inputs inputs)
    {
        _graph = graph;
        _inputs = inputs;
        (_liveInGraph, _momentsInGraph) = (_atlas.Live, _atlas.Moments);
        _gStill = graph.Import(_atlas.Still, "still shadows");
        _gLive = graph.Import(_atlas.Live, "shadows");
        _gHiz = graph.Import(_atlas.Hiz, "still shadows' coarse depth", storage: true);
        _gMoments = graph.Import(_atlas.Moments, "shadow moments", storage: true);
        _gFrameDepth = graph.Import(_frameDepth, "frame depth", storage: true);
        _gCounters = graph.Import(_counters, "shadow counters");
        _gArguments = graph.Import(_argumentBuffer, "shadow arguments");
        _gJobs = graph.Import(_jobs, "shadow jobs");
        _gMoving = graph.Import(_moving, "moving casters");
        _gHizPieces = graph.Import(_hizPieces, "shadow coarse pieces");
        _gMomentPieces = graph.Import(_momentPieces, "shadow moment pieces");
        _gItems = graph.Import(_items, "shadow work items");
        if (_path == GeometryPath3D.Compute)
        {
            _gClusters = graph.Import(_clusters, "shadow clusters");
            _gVertices = graph.Import(_vertices, "shadow vertices");
            _gIndices = graph.Import(_indices, "shadow indices");
        }
        else _gSorted = graph.Import(_sorted, "shadow sorted items");
        _resetPass = graph.AddPass("shadow reset", Reset).Writes(_gCounters).Index;
        _framePass = graph.AddPass("frame depth", RecordFrameDepth).Reads(inputs.Depth).Writes(_gFrameDepth).Writes(_gCounters).Index;
        AddRound(graph, 0, _gStill);
        _hizPass = graph.AddPass("still shadows' coarse depth", RecordHiz).Reads(_gStill).Binds(_gHizPieces).Writes(_gHiz).Index;
        AddRound(graph, 1, _gLive);
        var live = graph.AddPass("shadows", RecordLive).Reads(_gStill).Draws(_gLive).Reads(_gArguments).Binds(_gJobs);
        if (_path == GeometryPath3D.Compute) live.Reads(_gVertices).Reads(_gIndices);
        else live.Binds(_gSorted).Binds(_gCounters).Binds(inputs.Instances).Binds(inputs.Meshlets).Binds(inputs.MeshletData).Binds(inputs.Pool)
            .Binds(inputs.Bounds).Reads(_gHiz);
        _livePass = live.Index;
        _momentPass = graph.AddPass("shadow moments", RecordMoments).Reads(_gLive).Binds(_gMomentPieces).Writes(_gMoments).Index;
        _glassPass = graph.AddPass("glass in shadows", RecordGlass).Reads(inputs.Pool).Reads(inputs.AfterIndices).Draws(_gMoments).Index;
    }

    private void RecordGlass(CommandList list) => _glass.Record(list, _atlas.Moments, Lit!, _inputs.Geometry, BindMaterials);

    private void BindMaterials(CommandList list)
    {
        _bindView(list);
        _bindLighting(list);
        list.SetTexture(1, _materials.MaterialTexture, _point);
        if (_materials.Bindless) list.SetBindless(_materials.Table);
        else list.SetTexture(2, _materials.PictureArray, _materials.ArraySampler);
    }

    private void AddRound(RenderGraph graph, uint round, GraphResource target)
    {
        var still = round == 0;
        var passes = _roundPasses[round];
        var inputs = _inputs;
        var cull = graph.AddPass(still ? "cull still shadow casters" : "cull moving shadow casters", list => RecordCull(list, round))
            .Binds(inputs.Instances).Binds(inputs.Meshes).Binds(inputs.Levels).Binds(_gJobs).Binds(_gMoving).Writes(_gCounters).Writes(_gItems);
        cull.Reads(_gHiz);
        passes.Add(cull.Index);
        if (_path == GeometryPath3D.Compute)
        {
            passes.Add(graph.AddPass(still ? "arguments for still shadow meshlets" : "arguments for moving shadow meshlets", list => RecordArguments(list, round))
                .Writes(_gCounters).Writes(_gArguments).Index);
            var meshlets = graph.AddPass(still ? "cull still shadow meshlets" : "cull moving shadow meshlets", list => RecordCullMeshlets(list, round))
                .Binds(inputs.Instances).Binds(inputs.Meshlets).Binds(inputs.Bounds).Binds(_gJobs).Reads(_gArguments).Binds(_gItems)
                .Writes(_gCounters).Writes(_gClusters);
            meshlets.Reads(_gHiz);
            passes.Add(meshlets.Index);
            passes.Add(graph.AddPass(still ? "lay out still shadows" : "lay out moving shadows", list => RecordLayout(list, round))
                .Writes(_gCounters).Writes(_gArguments).Index);
            passes.Add(graph.AddPass(still ? "emit still shadows" : "emit moving shadows", list => RecordEmit(list, round))
                .Binds(inputs.Instances).Binds(inputs.Meshlets).Binds(inputs.MeshletData).Binds(inputs.Pool).Binds(_gClusters).Reads(_gArguments)
                .Writes(_gCounters).Writes(_gVertices).Writes(_gIndices).Index);
        }
        else
        {
            passes.Add(graph.AddPass(still ? "lay out still shadows" : "lay out moving shadows", list => RecordLayout(list, round))
                .Writes(_gCounters).Writes(_gArguments).Index);
            passes.Add(graph.AddPass(still ? "sort still shadow items" : "sort moving shadow items", list => RecordSort(list, round))
                .Binds(_gItems).Reads(_gArguments).Writes(_gCounters).Writes(_gSorted).Index);
        }
        if (!still) return;
        var draw = graph.AddPass("still shadows", RecordStill).Draws(target).Reads(_gArguments).Binds(_gJobs);
        if (_path == GeometryPath3D.Compute) draw.Reads(_gVertices).Reads(_gIndices);
        else draw.Binds(_gSorted).Binds(_gCounters).Binds(inputs.Instances).Binds(inputs.Meshlets).Binds(inputs.MeshletData).Binds(inputs.Pool)
            .Binds(inputs.Bounds).Reads(_gHiz);
        passes.Add(draw.Index);
    }

    private void ReplaceLists(RenderGraph graph)
    {
        graph.Replace(_gItems, _items);
        if (_path == GeometryPath3D.Compute)
        {
            graph.Replace(_gClusters, _clusters);
            graph.Replace(_gVertices, _vertices);
            graph.Replace(_gIndices, _indices);
        }
        else graph.Replace(_gSorted, _sorted);
    }

    /// <summary>The lit passes read the atlas, the moments and the frame's depth.</summary>
    public void ReadBy(RenderGraph.PassBuilder pass) => pass.Reads(_gLive).Reads(_gMoments).Reads(_gFrameDepth);

    /// <summary>Whether the still casters' coarse depth says what they hide wholly: once it was drawn, and unless the
    /// shadows are read by their moments, which let some light through where there is none.</summary>
    public bool CoarseTells => Active && ShadowFilter != ShadowFilter3D.Moments && (_borrowing ? _lender! : this)._hizHolds;

    /// <summary>What reads the still casters' coarse depth, and the texture.</summary>
    public void CoarseReadBy(RenderGraph.PassBuilder pass) => pass.Reads(_gHiz);
    public Texture Coarse => _atlas.Hiz;
    /// <summary>The views as the shaders know them, without the atlas.</summary>
    public void BindViews(CommandList list) => list.SetUniformBuffer(ShadowsSlot, _uniforms, 0, ShadowsBlockBytes);

    /// <summary>Which shadow passes run this frame.</summary>
    public void SetEnabled(RenderGraph graph)
    {
        var active = Active;
        graph.SetEnabled(_resetPass, active || FrameDepthWanted);
        graph.SetEnabled(_framePass, active || FrameDepthWanted);
        foreach (var pass in _roundPasses[0]) graph.SetEnabled(pass, _stillJobs > 0);
        foreach (var pass in _roundPasses[1]) graph.SetEnabled(pass, _moverJobs > 0);
        graph.SetEnabled(_hizPass, _hizCount > 0);
        graph.SetEnabled(_livePass, _copyCount > 0 || _moverJobs > 0);
        graph.SetEnabled(_momentPass, _momentCount > 0);
        graph.SetEnabled(_glassPass, active && !_borrowing && _glass.ViewsDrawn > 0);
    }

    /// <summary>What the lit passes bind: the Shadows block, the atlas compared and as it is, the moments and the
    /// frame's depth. Their blue noise is in the lighting tables.</summary>
    public void Bind(CommandList list)
    {
        BindViews(list);
        list.SetTexture(10, _atlas.Live, _compare);
        list.SetTexture(11, _atlas.Live, _point);
        list.SetTexture(12, _atlas.Moments, _point);
        list.SetTexture(13, _frameDepth, _point);
    }

    // --- The passes ---------------------------------------------------------------

    private void BindRound(CommandList list, uint round) => list.SetUniformBuffer(1, _uniforms, (uint)(RoundsAt + round * UniformSlot), UniformSlot);

    private void BindJob(CommandList list, int job, uint kind) =>
        list.SetUniformBuffer(1, _uniforms, (uint)(JobsAt + (job * 2 + kind) * UniformSlot), UniformSlot);

    private static (uint Across, uint Down) Groups(uint groups) =>
        (Math.Clamp(groups, 1, GpuConstants.DispatchWidth), Math.Max(ThreadGroups.For(groups, GpuConstants.DispatchWidth), 1));

    private static uint Slot(uint slot) => slot * ArgumentStride;

    private void Reset(CommandList list)
    {
        list.SetPipeline(_reset);
        BindRound(list, 0);
        list.SetStorageBuffer(0, _counters);
        list.Dispatch(ThreadGroups.For(CounterWords, GroupSize));
    }

    private void RecordFrameDepth(CommandList list)
    {
        list.SetPipeline(_frameDepthPipeline);
        _bindView(list);
        _bindLighting(list);
        BindRound(list, 0);
        list.SetTexture(0, _graph!.TextureOf(_inputs.Depth), _point);
        list.SetStorageTexture(0, _frameDepth, 0);
        list.SetStorageBuffer(0, _counters);
        list.Dispatch(ThreadGroups.For(_width, ImageGroup), ThreadGroups.For(_height, ImageGroup));
    }

    private void RecordCull(CommandList list, uint round)
    {
        var scene = _inputs.Scene;
        list.SetPipeline(_cullInstances);
        BindRound(list, round);
        list.SetStorageBuffer(0, scene.Instances.Buffer);
        list.SetStorageBuffer(1, _inputs.Geometry.Meshes.Buffer);
        list.SetStorageBuffer(2, _counters);
        list.SetStorageBuffer(3, _items);
        list.SetStorageBuffer(4, _inputs.Geometry.Levels.Buffer);
        list.SetStorageBuffer(5, _jobs);
        list.SetStorageBuffer(6, _moving);
        list.SetTexture(0, _atlas.Hiz, _point);
        var count = round == 0 ? scene.Count : _casters.Moving.Count;
        var (across, down) = Groups(ThreadGroups.For((uint)count, GroupSize));
        list.Dispatch(across, down, (uint)(round == 0 ? _stillJobs : _moverJobs));
    }

    private void RecordArguments(CommandList list, uint round)
    {
        list.SetPipeline(_arguments);
        BindRound(list, round);
        list.SetStorageBuffer(0, _counters);
        list.SetStorageBuffer(1, _argumentBuffer);
        list.Dispatch(1);
    }

    private void RecordCullMeshlets(CommandList list, uint round)
    {
        list.SetPipeline(_cullMeshlets);
        BindRound(list, round);
        list.SetStorageBuffer(0, _inputs.Scene.Instances.Buffer);
        list.SetStorageBuffer(1, _inputs.Geometry.Meshlets.Buffer);
        list.SetStorageBuffer(2, _items);
        list.SetStorageBuffer(3, _counters);
        list.SetStorageBuffer(4, _clusters);
        list.SetStorageBuffer(5, _inputs.Scene.Bounds.Buffer);
        list.SetStorageBuffer(6, _jobs);
        list.SetTexture(0, _atlas.Hiz, _point);
        list.DispatchIndirect(_argumentBuffer, Slot(round * 2));
    }

    private void RecordLayout(CommandList list, uint round)
    {
        list.SetPipeline(_layout);
        BindRound(list, round);
        list.SetStorageBuffer(0, _counters);
        list.SetStorageBuffer(1, _argumentBuffer);
        list.Dispatch(1);
    }

    private void RecordEmit(CommandList list, uint round)
    {
        list.SetPipeline(_emit);
        BindRound(list, round);
        list.SetStorageBuffer(0, _inputs.Scene.Instances.Buffer);
        list.SetStorageBuffer(1, _inputs.Geometry.Meshlets.Buffer);
        list.SetStorageBuffer(2, _inputs.Geometry.MeshletData.Buffer);
        list.SetStorageBuffer(3, _inputs.Geometry.Vertices.Buffer);
        list.SetStorageBuffer(4, _clusters);
        list.SetStorageBuffer(5, _counters);
        list.SetStorageBuffer(6, _vertices);
        list.SetStorageBuffer(7, _indices);
        list.DispatchIndirect(_argumentBuffer, Slot(round * 2 + 1));
    }

    private void RecordSort(CommandList list, uint round)
    {
        list.SetPipeline(_sort);
        BindRound(list, round);
        list.SetStorageBuffer(0, _items);
        list.SetStorageBuffer(1, _counters);
        list.SetStorageBuffer(2, _sorted);
        list.DispatchIndirect(_argumentBuffer, Slot(round * 2 + 1));
    }

    private static PassDesc AtlasPass(Texture atlas) => new() { ColorCount = 0, Depth = new DepthAttachment { Texture = atlas, Load = LoadOp.Keep } };

    private static void Place(CommandList list, TexelRect rect)
    {
        list.SetViewport(new Viewport(rect.Left, rect.Top, rect.Width, rect.Height));
        list.SetScissor(new Rect(rect.Left, rect.Top, (uint)rect.Width, (uint)rect.Height));
    }

    private void RecordStill(CommandList list)
    {
        list.BeginPass(AtlasPass(_atlas.Still));
        list.SetPipeline(_clear);
        for (var at = 0; at < _clearCount; at++)
        {
            Place(list, _clearRects[at]);
            list.Draw(3);
        }
        DrawJobs(list, 0, _stillJobs);
        list.NoScissor();
        list.EndPass();
    }

    private void RecordLive(CommandList list)
    {
        list.BeginPass(AtlasPass(_atlas.Live));
        if (_copyCount > 0)
        {
            Place(list, TexelRect.Whole(_planner.AtlasSide));
            list.SetPipeline(_copy);
            list.SetTexture(0, _atlas.Still, _point);
            list.SetVertexBuffer(0, _copies);
            list.Draw(SquareCorners, (uint)_copyCount);
        }
        DrawJobs(list, _stillJobs, _moverJobs);
        list.NoScissor();
        list.EndPass();
    }

    private void DrawJobs(CommandList list, int first, int count)
    {
        for (var kind = SolidKind; kind <= MaskedKind; kind++)
        {
            list.SetPipeline(kind == SolidKind ? _drawSolid : _cutOuts.For(CutOutPass3D.Shadow, _drawMasked));
            if (kind == MaskedKind) BindMaterials(list);
            if (_path == GeometryPath3D.Compute)
            {
                list.SetVertexBuffer(0, _vertices);
                list.SetIndexBuffer(_indices, IndexFormat.U32);
            }
            else
            {
                list.SetStorageBuffer(0, _inputs.Scene.Instances.Buffer);
                list.SetStorageBuffer(1, _inputs.Geometry.Meshlets.Buffer);
                list.SetStorageBuffer(2, _inputs.Geometry.MeshletData.Buffer);
                list.SetStorageBuffer(3, _inputs.Geometry.Vertices.Buffer);
                list.SetStorageBuffer(4, _sorted);
                list.SetStorageBuffer(5, _counters);
                list.SetStorageBuffer(6, _inputs.Scene.Bounds.Buffer);
                list.SetStorageBuffer(7, _jobs);
                list.SetTexture(0, _atlas.Hiz, _point);
            }
            for (var job = first; job < first + count; job++)
            {
                Place(list, _jobPlaces[job].Atlas);
                BindJob(list, job, kind);
                var slot = Slot(DrawSlots + (uint)job * 2 + kind);
                if (_path == GeometryPath3D.Compute) list.DrawIndexedIndirect(_argumentBuffer, slot);
                else list.DrawMeshIndirect(_argumentBuffer, slot);
            }
        }
    }

    private void RecordHiz(CommandList list)
    {
        list.SetPipeline(_hiz);
        list.SetTexture(0, _atlas.Still, _point);
        list.SetStorageTexture(0, _atlas.Hiz, 0);
        list.SetStorageBuffer(0, _hizPieces);
        var most = 1u;
        for (var at = 0; at < _hizCount; at++) most = Math.Max(most, (uint)Math.Max(_hizPieceList[at].Z, _hizPieceList[at].W));
        list.Dispatch(ThreadGroups.For(most, ImageGroup), ThreadGroups.For(most, ImageGroup), (uint)_hizCount);
        var side = (uint)_planner.AtlasSide >> HizShift;
        for (var level = 1; level < _atlas.HizLevels; level++)
        {
            var size = Math.Max(side >> level, 1);
            var (whole, across) = (ThreadGroups.For(size, ImageGroup), ThreadGroups.For(WidestAt(most, level), ImageGroup));
            var isPieces = across * across * (uint)_hizCount < whole * whole * 2;
            list.Barrier(_atlas.Hiz, Access.Storage);
            list.SetPipeline(isPieces ? _reducePieces : _reduce);
            list.SetStorageTexture(0, _atlas.Hiz, (uint)level - 1);
            list.SetStorageTexture(1, _atlas.Hiz, (uint)level);
            if (isPieces)
            {
                list.SetTexture(0, _atlas.Still, _point);
                list.SetStorageBuffer(0, _hizPieces);
                list.Dispatch(across, across, (uint)_hizCount);
            }
            else list.Dispatch(ThreadGroups.For(size * 2, ImageGroup), whole);
        }
    }

    /// <summary>How many texels of a level a piece of the finest touches at most, wherever it begins.</summary>
    private static uint WidestAt(uint side, int level) => (side >> level) + 2;

    private void RecordMoments(CommandList list)
    {
        list.SetPipeline(_moments);
        list.SetTexture(0, _atlas.Live, _point);
        list.SetStorageTexture(0, _atlas.Moments, 0);
        list.SetStorageBuffer(0, _momentPieces);
        var most = 1u;
        for (var at = 0; at < _momentCount; at++)
            most = Math.Max(most, (uint)Math.Max(_momentPieceList[at * 2].Z, _momentPieceList[at * 2].W));
        list.Dispatch(ThreadGroups.For(most, ImageGroup), ThreadGroups.For(most, ImageGroup), (uint)_momentCount);
    }

    public void Dispose()
    {
        if (_reading) _device.Drop(_readBack);
        DestroyOwn();
        if (_lender is null)
            foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_reset, _cullInstances, _arguments, _layout, _hiz, _reduce, _reducePieces, _frameDepthPipeline, _moments,
                         _cullMeshlets, _emit, _sort, _drawSolid, _drawMasked, _clear, _copy])
                if (!pipeline.IsNone) _device.Destroy(pipeline);
        _glass.Dispose();
        _device.Destroy(_point);
        _device.Destroy(_compare);
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_uniforms, _counters, _argumentBuffer, _jobs, _hizPieces, _momentPieces, _copies, _moving])
            _device.Destroy(buffer);
        _device.Destroy(_frameDepth);
    }
}
