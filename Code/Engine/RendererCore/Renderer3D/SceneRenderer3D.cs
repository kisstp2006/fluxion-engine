// SPDX-License-Identifier: BSD-3-Clause
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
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

/// <summary>Draws a 3D world. Each frame the instances that changed are written; bent meshes are bent on the compute
/// queue; every instance is culled against the frustum and last frame's depth pyramid, the meshlets of those seen the
/// same way and by the way they face and how small they are, and what is left is drawn into depth, normals and motion.
/// The pyramid is built from that, what the first phase hid is culled again against it and drawn too, and the pyramid
/// is built again for the next frame. Then the meshlets drawn are shaded unlit, or as a debug view. Both drawing paths
/// cull with the same tests.</summary>
public sealed class SceneRenderer3D : RenderLayer, IDisposable
{
    private const int UniformSlot = 256;
    private const int InstanceSlots = 2, ArgumentSlots = 6, MeshletSlots = 4;
    private const int ArgumentsSlot = InstanceSlots, MeshletsSlot = ArgumentsSlot + ArgumentSlots;
    private const int PassSlotCount = MeshletsSlot + MeshletSlots;
    private const int StagesPerPhase = 3;
    private const int UniformBytes = ViewBlock.Size + PassSlotCount * UniformSlot;
    private const uint GroupSize = 64, PyramidGroup = 8;
    private const uint AfterInstances = 0, AfterMeshlets = 1, AfterEmission = 2;
    private const uint ItemsAtLeast = 4096, InstancesAtLeast = 1024, ClustersAtLeast = 1 << 14;
    private const uint ClusterLimit = 1 << 21, VertexLimit = 1 << 22, IndexLimit = 1 << 23;
    private const uint RegionCount = 4, KindCount = 2;
    private const uint WorkItemBytes = 16, ClusterBytes = 16, ClusterVertexStride = 48;
    private const uint MarkStart = 0, MarkCulled = 1, MarkShaded = 2, MarkFirstPass = 3;
    private const double NanosecondsPerMillisecond = 1e6;
    private const Format DepthFormat = Format.Depth32Float, PrepassFormat = Format.Rgba16Float, PyramidFormat = Format.R32Float;

    /// <summary>The prepass keeps the nearest (depth is reversed); shading draws only where the prepass left the same
    /// depth; the overdraw view adds up every layer.</summary>
    private static readonly DepthState Prepass = new(true, true, Compare.Greater);
    private static readonly DepthState Shading = new(true, false, Compare.Equal);
    private static readonly DepthState Everything = new(false, false);

    private static readonly VertexAttribute[] ClusterAttributes =
    [
        new(0, VertexFormat.Float3, 0), new(1, VertexFormat.Float3, 12), new(2, VertexFormat.UInt, 24),
        new(3, VertexFormat.Float2, 28), new(4, VertexFormat.UInt, 36), new(5, VertexFormat.UInt, 40),
    ];
    private const int PrepassAttributes = 3, MaskedAttributes = 5, ShadeAttributes = 6;

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly RenderGraph _graph;
    private readonly CommandList _clearOnly = new(4);
    private readonly Pipeline _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound;
    private readonly Pipeline _cullMeshlets, _emit, _prepass, _prepassMasked, _shade, _overdraw;
    private readonly Pipeline _meshPrepass, _meshPrepassMasked, _meshShade, _meshOverdraw;
    private readonly Sampler _point;
    private readonly GpuBuffer _uniforms, _counters, _arguments;
    private readonly byte[] _uniformBytes = new byte[UniformBytes];
    private GpuBuffer _items, _retests, _clusters, _clusterVertices, _clusterIndices;
    private Texture _pyramid;
    private uint _pyramidWidth, _pyramidHeight, _pyramidLevels;
    private bool _pyramidHolds, _built;
    private uint _itemCapacity, _clusterCapacity, _vertexCapacity, _indexCapacity, _instanceCapacity, _itemsNeeded;

    private GraphResource _gInstances, _gMeshes, _gMeshlets, _gMeshletData, _gPool, _gSkinVertices, _gMorphRanges, _gMorphDeltas;
    private GraphResource _gMeshletSkins, _gMeshletBones, _gBones, _gWeights, _gSkinJobs, _gBoundsJobs, _gBounds;
    private GraphResource _gLevels;
    private GraphResource _gCounters, _gArguments, _gItems, _gRetests, _gClusters, _gClusterVertices, _gClusterIndices;
    private GraphResource _gPyramid, _gDepth, _gPrepass, _gChanged, _gTargets;
    private int _scatterPass, _skinPass, _boundPass, _shadePass, _overdrawPass;

    private RenderTarget _target;
    private Vector4 _background;
    private CameraView3D _camera;
    private Matrix4x4 _previousPlain, _cullingPlain, _cullingPrevious;
    private Vector3 _cullingEye, _cullingForward;
    /// <summary>How many pixels a unit of error covers a unit from the culling camera, over how many are too many.</summary>
    private float _cullingDetail;
    private bool _cullingOrthographic, _hasPrevious;
    private uint _viewLayers = uint.MaxValue;
    private long _frame;
    private uint _width, _height;
    private GameWorld? _world;
    private bool _profiling;
    private Timings _timings;

    /// <summary>A renderer drawing with <paramref name="graphics"/>, its meshes, materials and pictures from
    /// <paramref name="resources"/>, along <paramref name="path"/> or, for none, the fastest the GPU has.</summary>
    public SceneRenderer3D(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path = null)
    {
        _device = graphics.Device;
        var features = _device.Caps.Features;
        if ((features & (Features.Compute | Features.Indirect)) != (Features.Compute | Features.Indirect))
            throw new NotSupportedException("the 3D renderer needs compute shaders and indirect draws");
        var meshShaders = (features & Features.MeshShaders) != 0 && _device.Backend != Backend.D3D11;
        Path = path ?? (meshShaders ? GeometryPath3D.MeshShaders : GeometryPath3D.Compute);
        if (Path == GeometryPath3D.MeshShaders && !meshShaders) throw new NotSupportedException("this GPU draws no mesh shaders");
        Resources3D.MakeKeepable(resources);
        Pool = new GeometryPool(_device);
        Materials = new MaterialTable(_device, resources);
        Scene = new GpuScene(_device, Pool, Materials, resources);
        _shaders = new ShaderLibrary3D(_device);
        _point = _device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, MipFilter = MipFilter.Nearest });
        _uniforms = _device.CreateBuffer(BufferKind.Uniform, UniformBytes, true, "3D view");
        _reset = _shaders.CreateCompute("reset");
        _scatter = _shaders.CreateCompute("scatter");
        _cullInstances = _shaders.CreateCompute("cull-instances");
        _argumentsPipeline = _shaders.CreateCompute("arguments");
        _pyramidFirst = _shaders.CreateCompute("hiz-depth");
        _pyramidNext = _shaders.CreateCompute("hiz-reduce");
        _pyramidNextTwo = _shaders.CreateCompute("hiz-reduce-two");
        _skin = _shaders.CreateCompute("skin");
        _bound = _shaders.CreateCompute("skin-bounds");
        var bindless = Materials.Bindless;
        if (Path == GeometryPath3D.Compute)
        {
            _cullMeshlets = _shaders.CreateCompute("cull-meshlets");
            _emit = _shaders.CreateCompute("emit-clusters");
            _prepass = Raster("prepass", PrepassFormat, Prepass, default, PrepassAttributes);
            _prepassMasked = Raster(bindless ? "prepass-masked" : "prepass-masked-array", PrepassFormat, Prepass, default, MaskedAttributes);
            _shade = Raster(bindless ? "shade" : "shade-array", GraphicsDevice.ColorFormat, Shading, default, ShadeAttributes);
            _overdraw = Raster(bindless ? "shade" : "shade-array", GraphicsDevice.ColorFormat, Everything, BlendState.Additive, ShadeAttributes);
        }
        else
        {
            _meshPrepass = Raster("mesh-prepass", PrepassFormat, Prepass, default, 0);
            _meshPrepassMasked = Raster("mesh-prepass-masked", PrepassFormat, Prepass, default, 0);
            _meshShade = Raster("mesh-shade", GraphicsDevice.ColorFormat, Shading, default, 0);
            _meshOverdraw = Raster("mesh-shade", GraphicsDevice.ColorFormat, Everything, BlendState.Additive, 0);
        }
        _graph = new RenderGraph(_device);
        _counters = _device.CreateBuffer(BufferKind.Storage, Counter.Count * sizeof(uint), false, "3D counters");
        _arguments = _device.CreateBuffer(BufferKind.Storage, ArgumentSlot.Count * ArgumentSlot.Stride, false, "3D arguments", BufferUsage.Indirect);
        Resize(1, 1);
        Size(0, 0, 0);
        Build();
    }

    private Pipeline Raster(string name, Format color, DepthState depth, BlendState blend, int attributes)
    {
        var (shader, _) = _shaders.Create(name);
        var pipeline = _device.CreatePipeline(new PipelineSetup
        {
            Shader = shader,
            Attributes = ClusterAttributes[..attributes],
            Buffers = attributes > 0 ? [new VertexBufferLayout(ClusterVertexStride)] : [],
            Depth = depth,
            Blend = blend,
            Cull = Cull.None,
            ColorFormats = [color],
            DepthFormat = DepthFormat,
            Label = name,
        });
        _device.Destroy(shader);
        return pipeline;
    }

    public override int Order => RenderOrder.World;

    public GeometryPath3D Path { get; }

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
            _graph.Profile(value ? (int)MarkFirstPass : -1);
        }
    }

    /// <summary>The GPU's time over each pass of the frame <see cref="ReadStats"/> last read, while
    /// <see cref="ProfilePasses"/>.</summary>
    public List<(string Pass, double Milliseconds)> ReadPassTimings() => _graph.PassTimings(_timings, (int)MarkStart);

    /// <summary>The depth pyramid's levels and the size of its first, for the tests.</summary>
    internal (uint Width, uint Height, uint Levels) PyramidSize => (_pyramidWidth, _pyramidHeight, _pyramidLevels);

    /// <summary>A level of the depth pyramid as the last frame left it, for the tests: as the device reads a texture
    /// back, eight bits a channel, the depth in red.</summary>
    internal void ReadPyramid(uint level, Span<byte> rgba) => _device.ReadTexture(_pyramid, rgba, new Subresource(level, 0));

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

    public override void Render(GraphicsDevice graphics, in RenderTarget target)
    {
        var started = Stopwatch.GetTimestamp();
        _frame++;
        _target = target;
        var world = World;
        Camera3D lens = default;
        Core.Spatial.Transform3D placed = default;
        var scene = world is not null && world.TryGetModule<Scene3D>(out var found) ? found : null;
        var hasCamera = scene is not null && scene.TryFindCamera(out _, out lens, out placed);
        _background = scene?.Background ?? new World3D().Background;
        if (world is null || scene is null || !hasCamera)
        {
            ClearOnly(target);
            return;
        }
        if (target.Width != _width || target.Height != _height) Resize(target.Width, target.Height);
        Scene.Gather(world, world.Time.Alpha);
        Pool.Streaming.Update(Scene, CameraView3D.From(lens, placed, _width, _height, _frame), scene.LodErrorPixels, _height);
        var remade = Pool.Upload();
        remade |= Scene.Upload();
        Materials.Upload();
        _itemsNeeded = ItemsNeeded();
        remade |= Size(Scene.Count, Pool.Meshlets.Count, _itemsNeeded);
        if (remade) Reimport();
        _viewLayers = lens.CullMask;
        _camera = CameraView3D.From(lens, placed, _width, _height, _frame);
        scene.Seen = _camera;
        WriteView(scene);
        _graph.SetEnabled(_scatterPass, Scene.Instances.ScatteredCount > 0);
        _graph.SetEnabled(_skinPass, Scene.SkinJobs.Count > 0);
        _graph.SetEnabled(_boundPass, Scene.BoundsJobs.Count > 0);
        _graph.SetEnabled(_shadePass, scene.DebugView != DebugView3D.Overdraw);
        _graph.SetEnabled(_overdrawPass, scene.DebugView == DebugView3D.Overdraw);
        _device.UpdateBuffer<byte>(_uniforms, 0, _uniformBytes);
        _graph.Execute();
        CpuMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _pyramidHolds = true;
        _previousPlain = _camera.PlainViewProjection;
        _hasPrevious = true;
    }

    private void ClearOnly(in RenderTarget target)
    {
        _clearOnly.Clear();
        var pass = target.Pass();
        if (target.Clear is not null) pass.Colors[0].ClearColor = Encoded(_background);
        _clearOnly.BeginPass(pass);
        _clearOnly.EndPass();
        _device.Submit(_clearOnly);
    }

    /// <summary>A linear colour as the eight-bit picture keeps it.</summary>
    private static Color4 Encoded(Vector4 linear)
    {
        static float Channel(float value) => value <= 0.0031308f ? value * 12.92f : 1.055f * MathF.Pow(value, 1 / 2.4f) - 0.055f;
        return new Color4(Channel(linear.X), Channel(linear.Y), Channel(linear.Z), linear.W);
    }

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

    private void Resize(uint width, uint height)
    {
        (_width, _height) = (Math.Max(width, 1), Math.Max(height, 1));
        _pyramidWidth = Math.Max((_width + 1) / 2, 1);
        _pyramidHeight = Math.Max((_height + 1) / 2, 1);
        _pyramidLevels = (uint)BitOperations.Log2(Math.Max(_pyramidWidth, _pyramidHeight)) + 1;
        if (!_pyramid.IsNone) _device.Destroy(_pyramid);
        _pyramid = _device.CreateTexture(new TextureDesc
        {
            Width = _pyramidWidth, Height = _pyramidHeight, MipLevels = _pyramidLevels, Format = PyramidFormat, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D depth pyramid");
        _pyramidHolds = false;
        if (!_built) return;
        _graph.Replace(_gPyramid, _pyramid);
        _graph.Resize(_gDepth, Attachment(DepthFormat));
        _graph.Resize(_gPrepass, Attachment(PrepassFormat));
    }

    private TextureDesc Attachment(Format format) => new() { Width = _width, Height = _height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled };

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
            graph.AddPass(first ? "depth pyramid" : "depth pyramid for the next frame", list => BuildPyramid(list, at)).Reads(_gDepth).Writes(_gPyramid);
        }
        if (Path == GeometryPath3D.Compute)
        {
            _shadePass = graph.AddPass("shade", list => ShadeCompute(list, _shade))
                .Reads(_gClusterVertices).Reads(_gClusterIndices).Reads(_gArguments).Draws(_gDepth).Index;
            _overdrawPass = graph.AddPass("overdraw", list => ShadeCompute(list, _overdraw))
                .Reads(_gClusterVertices).Reads(_gClusterIndices).Reads(_gArguments).Draws(_gDepth).Index;
        }
        else
        {
            _shadePass = graph.AddPass("shade", list => ShadeMesh(list, _meshShade))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Draws(_gDepth).Index;
            _overdrawPass = graph.AddPass("overdraw", list => ShadeMesh(list, _meshOverdraw))
                .Binds(_gInstances).Binds(_gMeshlets).Binds(_gMeshletData).Binds(_gPool).Binds(_gCounters).Binds(_gClusters).Reads(_gArguments)
                .Draws(_gDepth).Index;
        }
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
            _cullingDetail = _camera.Projection.M22 * _height / 2 / MathF.Max(scene.LodErrorPixels, Scene3D.LeastLodErrorPixels);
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
        list.SetPipeline(_reset);
        list.SetStorageBuffer(0, _counters);
        list.Dispatch(1);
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

    private PassDesc ShadeTarget()
    {
        var pass = _target.Pass();
        if (_target.Clear is not null) pass.Colors[0].ClearColor = Encoded(_background);
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        return pass;
    }

    private void ShadeCompute(CommandList list, Pipeline pipeline)
    {
        list.BeginPass(ShadeTarget());
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(pipeline);
        BindView(list);
        BindPictures(list);
        list.SetVertexBuffer(0, _clusterVertices);
        list.SetIndexBuffer(_clusterIndices, IndexFormat.U32);
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.DrawAll + GpuConstants.SolidKind));
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.DrawAll + GpuConstants.MaskedKind));
        list.EndPass();
        list.Timestamp(MarkShaded);
    }

    private void ShadeMesh(CommandList list, Pipeline pipeline)
    {
        list.BeginPass(ShadeTarget());
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(pipeline);
        BindView(list);
        BindMeshBuffers(list);
        list.SetStorageBuffer(5, _counters);
        list.SetStorageBuffer(7, _clusters);
        BindPictures(list);
        list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Drawn));
        list.EndPass();
        list.Timestamp(MarkShaded);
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

    public void Dispose()
    {
        _graph.Dispose();
        ReadOnlySpan<Pipeline> pipelines =
        [
            _reset, _scatter, _cullInstances, _argumentsPipeline, _pyramidFirst, _pyramidNext, _pyramidNextTwo, _skin, _bound,
            _cullMeshlets, _emit, _prepass, _prepassMasked, _shade, _overdraw, _meshPrepass, _meshPrepassMasked, _meshShade, _meshOverdraw,
        ];
        foreach (var pipeline in pipelines)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        ReadOnlySpan<GpuBuffer> buffers = [_uniforms, _counters, _arguments, _items, _retests, _clusters, _clusterVertices, _clusterIndices];
        foreach (var buffer in buffers)
            if (!buffer.IsNone) _device.Destroy(buffer);
        if (!_pyramid.IsNone) _device.Destroy(_pyramid);
        _device.Destroy(_point);
        Scene.Dispose();
        Materials.Dispose();
        Pool.Dispose();
    }
}

/// <summary>What a meshlet's culling found, as the shaders count it.</summary>
internal enum CullResult { Seen, OutsideFrustum, FacingAway, TooSmall, Hidden }
