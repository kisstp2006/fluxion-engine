// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The fog of the world's <see cref="Environment3D"/> and its <see cref="FogVolume3D"/>s, and the lights' dust,
/// kept for the frames of a <see cref="SceneRenderer3D"/> in a grid of cells over the view (froxels, fog.fxs): how far
/// each cell is seen, the cells lit and gathered with the frames before, the grid integrated along the view with the
/// air's aerial perspective, and all of it, with the fog past the grid, drawn over the opaque frame. The renderer calls
/// <see cref="Update"/> once a frame, before the shadows are planned (the grid reads the moment shadows), then
/// <see cref="Enable"/> and <see cref="Upload"/>; <see cref="Build"/>'s passes run after the shadows, and the apply pass
/// after the opaque passes. For two eyes the first eye's cells can be seen through a <see cref="FogView"/> that holds
/// both eyes' frusta; a second eye's fog, made with the first's as its partner, then works out no cells of its own and
/// integrates its partner's along its own view, so that each eye sees the fog where it is.</summary>
internal sealed class FogRenderer3D : IDisposable
{
    public const uint UniformSlot = 8;
    /// <summary>The grid's slices, and the most volumes and suns a frame draws.</summary>
    public const uint Slices = 64, MostVolumes = 32, MostSuns = 4;
    public const uint LeastCellPixels = 4, MostCellPixels = 32;

    /// <summary>How many of the drawn picture's pixels a cell of the grid spans across and down: a power of two from four to
    /// thirty-two.</summary>
    public uint CellPixels { get; set; }

    private const uint ImageGroup = 8;
    /// <summary>Where the transparent passes have the integrated grid, in place of the opaque passes' decal buffer.</summary>
    private const uint TransparentGridSlot = 7;
    /// <summary>The apply pass's two draws' blocks at uniform slot 1, a constant buffer's alignment apart.</summary>
    private const uint DrawSlot = 1, DrawStride = 256, DrawBlockBytes = 16;
    /// <summary>How far along the view the slices are as thin as near the eye: past it they thicken with the distance.</summary>
    private const float SliceKnee = 2;
    /// <summary>How much of a cell is the new frame's once there is a history, and where a fast light lights it.</summary>
    private const float SettledShare = 0.08f, FastShare = 0.25f;
    private const float MostAnisotropy = 0.95f;
    /// <summary>The golden ratio's fraction: the blue noise's turn from one frame to the next, so each lands between the others.</summary>
    private const double NoiseTurn = 0.6180339887498949;
    /// <summary>The seconds after which the volumes' drift begins again, kept to the millisecond by a float.</summary>
    private const double DriftSeconds = 3600;

    private readonly Device _device;
    /// <summary>The first eye's fog, for a second eye's: whose cells this one integrates while they are seen around both
    /// eyes, and whose pipelines it draws with.</summary>
    private readonly FogRenderer3D? _partner;
    private readonly Pipeline _reach, _cells, _integrate, _apply, _backdrop;
    private readonly GpuBuffer _uniform, _cellsUniform, _draws;
    private readonly Sampler _point, _linear;
    private readonly Texture[] _history = new Texture[2], _importedHistory = new Texture[2];
    private readonly GraphResource[] _gHistory = new GraphResource[2];
    private readonly int[] _cellPasses = new int[2], _integratePasses = new int[2];
    /// <summary>The grid's textures, and those the graph has: a second eye's has its partner's cells.</summary>
    private Texture _reachMap, _integrated, _importedReach, _importedIntegrated;
    private GraphResource _gReach, _gIntegrated;
    private int _reachPass, _applyPass;
    private RenderGraph? _graph;
    /// <summary>What the integration and the passes that read the fog see, and, while the cells are seen through a
    /// <see cref="FogView"/>, what the cells are worked out with.</summary>
    private FogBlock _block, _cellsBlock;
    /// <summary>The integrated grid's cells across and down, the cells worked out this frame, and those their textures
    /// hold, which may be more.</summary>
    private uint _across = 1, _down = 1, _cellsAcross = 1, _cellsDown = 1, _heldAcross = 1, _heldDown = 1, _width = 1, _height = 1;
    /// <summary>Besides: whether the cells are seen through a <see cref="FogView"/> this frame, and whether a second eye's
    /// fog integrates its partner's.</summary>
    private bool _made, _cellsMade, _hasHistory, _sky, _shared, _borrowing;
    private int _now;
    private Vector4 _slicesBefore, _rowBefore;
    private Matrix4x4 _projectBefore;
    private uint _volumeCount;

    /// <summary>Binds the frame's view and lighting blocks: set by the renderer that owns it.</summary>
    public Action<CommandList>? BindFrame;

    /// <summary>Binds what the cells are lit with: the lights and their spheres, the lighting tables, the profiles, the
    /// exposure, the shadows and the sky. Set by the renderer that owns it.</summary>
    public Action<CommandList>? BindLights;

    /// <summary>Binds the exposure and the sky, all the integration and the apply pass read besides the grid: set by the
    /// renderer that owns it.</summary>
    public Action<CommandList>? BindAir;

    /// <summary>The frame's depth and its depth pyramid, and the light the apply pass draws over: set by the renderer that
    /// owns it.</summary>
    public Func<Texture>? DepthOf, PyramidOf, LightOf;

    /// <summary>The fog of a renderer drawing into light of <paramref name="lightFormat"/>; a second eye's where
    /// <paramref name="partner"/>, the first eye's, is given, drawing into light of the same format with its partner's
    /// pipelines.</summary>
    public FogRenderer3D(Device device, ShaderLibrary3D shaders, Format lightFormat, FogRenderer3D? partner = null)
    {
        _device = device;
        _partner = partner;
        using var halfMade = new HalfMade(this);
        if (partner is not null)
            (_reach, _cells, _integrate, _apply, _backdrop) = (partner._reach, partner._cells, partner._integrate, partner._apply, partner._backdrop);
        else
        {
            var (applyShader, _) = shaders.Create("fog-apply");
            // What the way to the surface gives off is added; the surface is dimmed by how much still shows; the frame's
            // alpha, which marks toon and subsurface pixels and the temporal pass's reactive ones, is kept. Over the
            // backdrop the fog's layer is written as it is, its light and how much it covers.
            try
            {
                _apply = Apply(device, applyShader, lightFormat, new BlendState(true, BlendFactor.One, BlendFactor.SrcAlpha, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add));
                _backdrop = Apply(device, applyShader, lightFormat, default);
            }
            finally
            {
                device.Destroy(applyShader);
            }
            _reach = shaders.CreateCompute("fog-reach");
            _cells = shaders.CreateCompute("fog-inject");
            _integrate = shaders.CreateCompute("fog-integrate");
        }
        _point = device.CreateSampler(Samplers3D.Nearest);
        _linear = device.CreateSampler(Samplers3D.Linear);
        _draws = device.CreateBuffer(BufferKind.Uniform, DrawStride * 2, true, "3D fog draws");
        Span<uint> draw = [0, 0, 0, 0];
        device.UpdateBuffer<uint>(_draws, 0, draw);
        draw[0] = 1;
        device.UpdateBuffer<uint>(_draws, DrawStride, draw);
        _uniform = device.CreateBuffer(BufferKind.Uniform, FogBlock.Size, true, "3D fog");
        _cellsUniform = device.CreateBuffer(BufferKind.Uniform, FogBlock.Size, true, "3D fog cells");
        _reachMap = Reach(1, 1);
        _integrated = Grid(1, 1, 1, "3D fog integrated");
        for (var at = 0; at < 2; at++) _history[at] = Grid(1, 1, 1, "3D fog cells");
        halfMade.IsWhole();
    }

    /// <summary>Whether the grid is worked out this frame: the fog everywhere, a volume or a light's dust, seen through a
    /// perspective camera that is not a probe's.</summary>
    public bool GridOn { get; private set; }

    /// <summary>Whether the apply pass runs: the grid, the fog everywhere or the sky's air to draw.</summary>
    public bool ApplyOn { get; private set; }

    /// <summary>The volumes drawn this frame, for the tests.</summary>
    internal uint VolumeCount => _volumeCount;

    /// <summary>Whether the cells are worked out in this renderer's graph this frame: not where a second eye integrates
    /// its partner's.</summary>
    public bool CellsOn => GridOn && !_borrowing;

    /// <summary>Whose shadows the cells read: every light shows in fog, and but its own in the dust of a light.</summary>
    public MomentReaders ReadsShadows => !CellsOn ? MomentReaders.Nobody : (_block.Flags & (FogBlock.HasHeight | FogBlock.HasVolumes)) != 0 ? MomentReaders.Everything : MomentReaders.Dust;

    /// <summary>Whether the cells are seen around both eyes this frame, through a <see cref="FogView"/>.</summary>
    public bool SharesCells => GridOn && _shared;

    /// <summary>The cells worked out this frame, across and down: what the next frame's <see cref="FogView"/> keeps to.</summary>
    public (uint Across, uint Down) WorkedCells => (_cellsAcross, _cellsDown);

    /// <summary>Whether this fog is a second eye's, which can integrate its partner's cells, and whether it does this
    /// frame, for the tests.</summary>
    internal bool HasPartner => _partner is not null;
    internal bool Borrowing => _borrowing;

    /// <summary>How many times the grid's textures were made, for the tests.</summary>
    internal int GridsMade { get; private set; }

    internal ref readonly FogBlock Block => ref _block;

    private static Pipeline Apply(Device device, Shader shader, Format lightFormat, BlendState blend) => device.CreatePipeline(new PipelineSetup
    {
        Shader = shader, Attributes = [], Buffers = [], Depth = new DepthState(false, false), Cull = Cull.None, Blend = blend,
        ColorFormats = [lightFormat], DepthFormat = Format.None, Label = "fog",
    });

    private Texture Reach(uint width, uint height) => _device.CreateTexture(new TextureDesc
    {
        Width = width, Height = height, Format = Format.R32Float, Usage = Usage.Storage | Usage.Sampled,
    }, label: "3D fog reach");

    private Texture Grid(uint width, uint height, uint depth, string label) => _device.CreateTexture(new TextureDesc
    {
        Dimension = Dimension.D3, Width = width, Height = height, DepthOrLayers = depth, Format = Format.Rgba16Float, Usage = Usage.Storage | Usage.Sampled,
    }, label: label);

    /// <summary>Reads the world's fog and its volumes and the frame's suns, and says which passes run: before the shadows are
    /// planned, after the lights are gathered. The grid is seen through <paramref name="camera"/>, on a picture
    /// <paramref name="width"/> by <paramref name="height"/>; its cells through it too, or through <paramref name="shared"/>
    /// where two eyes read them. A second eye's fog takes what its partner found this frame while it integrates its
    /// partner's cells.</summary>
    public void Update(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, LightList lights, bool sky,
                       bool lit, bool probe, long frame, uint width, uint height, in FogView? shared = null)
    {
        (_width, _height, _sky) = (width, height, sky);
        // A second eye's fog integrates its partner's cells while those are seen around both eyes, and keeps no history.
        var borrowing = _partner is { _shared: true };
        if (borrowing != _borrowing) _hasHistory = false;
        _borrowing = borrowing;
        if (borrowing)
        {
            Borrow(_partner!, camera, width, height);
            return;
        }
        var (view, cellsWidth, cellsHeight, back) = shared is { } both ? (both.Camera, both.Width, both.Height, both.Back) : (camera, width, height, 0f);
        // Cells seen from elsewhere are placed otherwise: their history is not these.
        if (_shared != shared.HasValue) _hasHistory = false;
        _shared = shared.HasValue;
        var environment = new Environment3D();
        foreach (var chunk in world.Entities.Query<Environment3D>())
            if (chunk.Length > 0)
            {
                environment = chunk.Column<Environment3D>(0)[0];
                break;
            }
        var heightFog = environment.Fog && (environment.FogDensity > 0 || environment.FogHeightDensity > 0);
        var far = MathF.Max(environment.FogDistance, SliceKnee);
        _volumeCount = lit ? GatherVolumes(world, transforms, view.Eye, far + back, alpha, world.Time.Elapsed) : 0;
        var dust = lights.HasVolumetric;
        GridOn = lit && !probe && !camera.Orthographic && (heightFog || dust || _volumeCount > 0);
        ApplyOn = lit && (GridOn || heightFog || sky);
        if (!GridOn) _hasHistory = false;
        if (!ApplyOn)
        {
            // What is drawn after the opaque passes reads the block whatever: it says there is no fog.
            (_block.Flags, _block.VolumeCount, _block.SunCount, _volumeCount) = (0, 0, 0, 0);
            return;
        }

        if (GridOn)
        {
            MakeIntegrated(CellsFor(width), CellsFor(height));
            var cells = (CellsFor(cellsWidth), CellsFor(cellsHeight));
            // The cells both eyes read are only ever made more, so that a narrower lens makes no textures again.
            MakeCells(cells.Item1, cells.Item2, atLeast: _shared);
            if (cells != (_cellsAcross, _cellsDown)) _hasHistory = false;
            (_cellsAcross, _cellsDown) = cells;
        }
        // The grid begins at the eye: the fog nearer than the near plane hides what is behind it too. Cells seen from
        // behind two eyes begin at the eyes, as far from their own place as that was set back: their slices lie along the
        // eyes as along an eye's own.
        var slices = new Vector4(0, far, SliceKnee, MathF.Log2(1 + far / SliceKnee));
        var cellsSlices = slices with { X = back, Y = far + back };
        var cellsProject = view.PlainViewProjection;
        var cellsRow = LightList.ViewDepthRow(view.View);
        ref var block = ref _block;
        block.Height = new Vector4(heightFog ? MathF.Max(environment.FogDensity, 0) : 0, environment.FogHeight, heightFog ? MathF.Max(environment.FogHeightDensity, 0) : 0,
            Math.Clamp(environment.FogAnisotropy, -MostAnisotropy, MostAnisotropy));
        block.Albedo = new Vector4(environment.FogColor.LinearRgb, MathF.Max(environment.DustDensity, 0));
        block.Ambient = new Vector4(sky ? Vector3.Zero : environment.AmbientColor.LinearRgb * environment.AmbientIntensity, 0);
        block.Temporal = new Vector4(SettledShare, FastShare, (float)(frame * NoiseTurn % 1.0), _hasHistory ? 1 : 0);
        block.Flags = (GridOn ? FogBlock.HasGrid : 0) | (heightFog ? FogBlock.HasHeight : 0) | (_volumeCount > 0 ? FogBlock.HasVolumes : 0) | (dust ? FogBlock.HasDust : 0)
            | (_shared ? FogBlock.Shared : 0);
        block.VolumeCount = _volumeCount;
        block.Frame = (uint)frame;
        var suns = Math.Min(lights.DirectionalCount, (int)MostSuns);
        block.SunCount = (uint)suns;
        for (var at = 0; at < suns; at++)
        {
            var (forward, lux) = lights.Sun(at);
            block.Suns[at * 2] = new Vector4(-forward, 0);
            block.Suns[at * 2 + 1] = new Vector4(lux, 0);
        }
        Place(ref block, camera, width, height, _across, _down, slices);
        PlaceCells(ref block, cellsProject, cellsRow, cellsWidth, cellsHeight, cellsSlices);
        if (_shared)
        {
            _cellsBlock = block;
            Place(ref _cellsBlock, view, cellsWidth, cellsHeight, _cellsAcross, _cellsDown, cellsSlices);
        }
        ref var cellsBlock = ref _shared ? ref _cellsBlock : ref block;
        cellsBlock.ProjectBefore = _hasHistory ? _projectBefore : cellsProject;
        cellsBlock.DepthRowBefore = _hasHistory ? _rowBefore : cellsRow;
        cellsBlock.SlicesBefore = _hasHistory ? _slicesBefore : cellsSlices;
        (_slicesBefore, _projectBefore, _rowBefore) = (cellsSlices, cellsProject, cellsRow);
    }

    /// <summary>A second eye's fog this frame, while its partner's cells are seen around both eyes: its partner's numbers,
    /// with its own grid of a picture <paramref name="width"/> by <paramref name="height"/> seen through its own
    /// <paramref name="camera"/>, integrated from its partner's cells.</summary>
    private void Borrow(FogRenderer3D partner, in CameraView3D camera, uint width, uint height)
    {
        (GridOn, ApplyOn, _volumeCount) = (partner.GridOn, partner.ApplyOn, partner._volumeCount);
        _block = partner._block;
        if (!ApplyOn) return;
        if (GridOn) MakeIntegrated(CellsFor(width), CellsFor(height));
        Place(ref _block, camera, width, height, _across, _down, partner._block.Slices);
    }

    /// <summary>Into <paramref name="block"/>, the camera a grid of <paramref name="across"/> by <paramref name="down"/>
    /// cells over a picture <paramref name="width"/> by <paramref name="height"/> is seen through, and its slices.</summary>
    private void Place(ref FogBlock block, in CameraView3D view, uint width, uint height, uint across, uint down, Vector4 slices)
    {
        var plain = view.PlainViewProjection;
        Matrix4x4.Invert(plain, out block.Unproject);
        block.Project = plain;
        block.DepthRow = LightList.ViewDepthRow(view.View);
        block.Eye = new Vector4(view.Eye, 0);
        block.Forward = new Vector4(view.Forward, 0);
        block.Screen = new Vector4(width, height, 1f / width, 1f / height);
        block.Grid = new Vector4(across, down, Slices, CellPixels);
        block.Slices = slices;
        var pixelAngle = 2 / (MathF.Max(MathF.Abs(view.Projection.M22), Least.Length) * height);
        block.Ambient.W = pixelAngle * CellPixels;
    }

    /// <summary>Into <paramref name="block"/>, where the integration finds the cells: onto their picture
    /// <paramref name="width"/> by <paramref name="height"/> through <paramref name="project"/>, how far along it by
    /// <paramref name="row"/>, their slices, and the cells their textures hold and those worked out.</summary>
    private void PlaceCells(ref FogBlock block, in Matrix4x4 project, Vector4 row, uint width, uint height, Vector4 slices)
    {
        block.CellsProject = project;
        block.CellsDepthRow = row;
        block.CellsScreen = new Vector4(width, height, 1f / width, 1f / height);
        block.CellsSlices = slices;
        block.CellsGrid = new Vector4(_heldAcross, _heldDown, _cellsAcross, _cellsDown);
    }

    private uint CellsFor(uint pixels) => ThreadGroups.For(pixels, CellPixels);

    private readonly record struct NearVolume(FogVolume3D Volume, Transform3D Placed, Vector3 Half);

    private readonly NearestFew<NearVolume> _volumesNear = new(static places => $"Fog volumes are limited to {places} per frame. Only the nearest are drawn.");

    /// <summary>The volumes within the fog's reach of the eye, the nearest <see cref="MostVolumes"/> of them, into the block.</summary>
    private uint GatherVolumes(GameWorld world, Transforms3D transforms, Vector3 eye, float far, float alpha, double seconds)
    {
        _volumesNear.Clear();
        var drift = (float)(seconds % DriftSeconds);
        foreach (var chunk in world.Entities.Query<Transform3D, FogVolume3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var volumes = chunk.Column<FogVolume3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < volumes.Length; row++)
            {
                ref readonly var volume = ref volumes[row];
                if (volume.Density <= 0 || !transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                var half = Vector3.Max(volume.Size * at.Scale * 0.5f, new Vector3(Least.Size));
                var distance = Vector3.Distance(at.Position, eye) - half.Length();
                if (distance <= far) _volumesNear.Add(new NearVolume(volume, at, half), distance);
            }
        }
        var count = 0;
        foreach (ref readonly var near in _volumesNear.Take((int)MostVolumes))
        {
            var (volume, placed, half) = near;
            var x = Vector3.Transform(Vector3.UnitX, placed.Rotation) / half.X;
            var y = Vector3.Transform(Vector3.UnitY, placed.Rotation) / half.Y;
            var z = Vector3.Transform(Vector3.UnitZ, placed.Rotation) / half.Z;
            var vectors = _block.Volumes[(count++ * (int)FogBlock.VolumeVectors)..];
            vectors[0] = new Vector4(x, -Vector3.Dot(x, placed.Position));
            vectors[1] = new Vector4(y, -Vector3.Dot(y, placed.Position));
            vectors[2] = new Vector4(z, -Vector3.Dot(z, placed.Position));
            vectors[3] = new Vector4(placed.Position, half.Length());
            vectors[4] = new Vector4(volume.Color.LinearRgb, volume.Density);
            vectors[5] = new Vector4(volume.EmissionColor.LinearRgb * MathF.Max(volume.EmissionIntensity, 0), MathF.Max(volume.Scattering, 0));
            vectors[6] = new Vector4(volume.Shape == FogShape3D.Ellipsoid ? 1 : 0, Math.Clamp(volume.EdgeFade, 0, 1),
                volume.NoiseScale > 0 ? 1 / volume.NoiseScale : 0, Math.Clamp(volume.NoiseStrength, 0, 1));
            vectors[7] = new Vector4(-volume.Wind * drift, 0);
        }
        return (uint)count;
    }

    /// <summary>The grid for a picture <paramref name="width"/> by <paramref name="height"/>, its cells and their
    /// integration, made where it is not yet: each frame with fog, or ahead of the frames to come at that size.</summary>
    public void MakeFor(uint width, uint height)
    {
        MakeIntegrated(CellsFor(width), CellsFor(height));
        MakeCells(CellsFor(width), CellsFor(height), atLeast: false);
    }

    /// <summary>Ahead of the frames to come, the integrated grid alone for a picture <paramref name="width"/> by
    /// <paramref name="height"/>: a second eye's that integrates its partner's cells, or the first eye's whose cells both
    /// eyes read.</summary>
    public void MakeIntegratedFor(uint width, uint height) => MakeIntegrated(CellsFor(width), CellsFor(height));

    /// <summary>Ahead of the frames to come, textures for at least <paramref name="across"/> by <paramref name="down"/>
    /// cells that both eyes read.</summary>
    public void HoldCells(uint across, uint down) => MakeCells(across, down, atLeast: true);

    /// <summary>The integrated grid, made when it is first wanted and again when the picture's size changes it.</summary>
    private void MakeIntegrated(uint across, uint down)
    {
        if (_made && across == _across && down == _down) return;
        _device.Destroy(_integrated);
        (_across, _down) = (across, down);
        _integrated = Grid(across, down, Slices, "3D fog integrated");
        _made = true;
        GridsMade++;
    }

    /// <summary>The cells' textures and the map of how far they are seen, of <paramref name="across"/> by
    /// <paramref name="down"/> cells, or where <paramref name="atLeast"/> of at least as many in each way: made when first
    /// wanted and again when that changes them.</summary>
    private void MakeCells(uint across, uint down, bool atLeast)
    {
        if (atLeast) (across, down) = (Math.Max(across, _heldAcross), Math.Max(down, _heldDown));
        if (_cellsMade && across == _heldAcross && down == _heldDown) return;
        _device.Destroy(_reachMap);
        for (var at = 0; at < 2; at++) _device.Destroy(_history[at]);
        (_heldAcross, _heldDown) = (across, down);
        _reachMap = Reach(across, down);
        for (var at = 0; at < 2; at++) _history[at] = Grid(across, down, Slices, "3D fog cells");
        _cellsMade = true;
        _hasHistory = false;
        GridsMade++;
    }

    /// <summary>The cells the integration reads of the frame that wrote <paramref name="at"/>: a second eye's partner's
    /// while it reads those.</summary>
    private Texture CellsOf(int at) => _borrowing ? _partner!._history[at] : _history[at];

    /// <summary>The passes that work out the grid, in <paramref name="graph"/>: after the shadows, before the opaque passes'
    /// light is drawn over. <paramref name="reads"/> adds what the cells read of the renderer's (the light spheres, the
    /// exposure, the sky's atlas, the shadows).</summary>
    public void Build(RenderGraph graph, GraphResource pyramid, Action<RenderGraph.PassBuilder> reads)
    {
        _graph = graph;
        _gReach = graph.Import(_importedReach = _reachMap, "fog reach", storage: true);
        _gIntegrated = graph.Import(_importedIntegrated = _integrated, "fog integrated", storage: true);
        for (var at = 0; at < 2; at++) _gHistory[at] = graph.Import(_importedHistory[at] = CellsOf(at), $"fog cells {at}", storage: true);
        _reachPass = graph.AddPass("fog reach", Reach).Reads(pyramid).Writes(_gReach).Index;
        for (var at = 0; at < 2; at++)
        {
            var written = at;
            var cells = graph.AddPass("fog cells", list => Cells(list, written)).Reads(_gReach).Reads(_gHistory[at ^ 1]).Writes(_gHistory[at]);
            reads(cells);
            _cellPasses[at] = cells.Index;
            var integration = graph.AddPass("fog integration", list => Integrate(list, written)).Reads(_gHistory[at]).Writes(_gIntegrated);
            reads(integration);
            _integratePasses[at] = integration.Index;
        }
    }

    /// <summary>The pass that draws the fog over the opaque frame's <paramref name="light"/>, reading its
    /// <paramref name="depth"/>.</summary>
    public void BuildApply(RenderGraph graph, GraphResource light, GraphResource depth, Action<RenderGraph.PassBuilder> reads)
    {
        var apply = graph.AddPass("fog", Apply).Reads(_gIntegrated).Reads(depth).Draws(light);
        reads(apply);
        _applyPass = apply.Index;
    }

    /// <summary>Turns the passes on for a frame, the cells' and the integration's of the history written this frame: a
    /// second eye's integration alone while it reads its partner's cells, those its partner wrote this frame. Its graph
    /// has those cells in place of its own; the first eye's graph runs before and leaves them to be read.</summary>
    public void Enable(RenderGraph graph)
    {
        if (_importedReach != _reachMap) graph.Replace(_gReach, _importedReach = _reachMap);
        if (_importedIntegrated != _integrated) graph.Replace(_gIntegrated, _importedIntegrated = _integrated);
        for (var at = 0; at < 2; at++)
            if (_importedHistory[at] != CellsOf(at)) graph.Replace(_gHistory[at], _importedHistory[at] = CellsOf(at));
        if (CellsOn) _now ^= 1;
        var now = _borrowing ? _partner!._now : _now;
        // Cells seen from behind two eyes are worked out to the grid's end: one eye's depth does not say how far the other
        // sees.
        graph.SetEnabled(_reachPass, CellsOn && !_shared);
        for (var at = 0; at < 2; at++)
        {
            graph.SetEnabled(_cellPasses[at], CellsOn && at == now);
            graph.SetEnabled(_integratePasses[at], GridOn && at == now);
        }
        graph.SetEnabled(_applyPass, ApplyOn);
    }

    /// <summary>The next frame gathers its cells anew: what the last ones hold was seen from elsewhere.</summary>
    public void ForgetFrames() => _hasHistory = false;

    /// <summary>The fog's numbers to the GPU, as far as the volumes drawn: before the frame's passes run. After it the grid's
    /// cells are a history the next frame gathers with.</summary>
    public void Upload()
    {
        Put(_uniform, _block);
        if (_shared) Put(_cellsUniform, _cellsBlock);
        _hasHistory = CellsOn;
    }

    private void Put(GpuBuffer buffer, in FogBlock block)
    {
        var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in block, 1));
        _device.UpdateBuffer<byte>(buffer, 0, bytes[..(FogBlock.VolumesAt + (int)_volumeCount * FogBlock.VolumeBytes)]);
    }

    /// <summary>The Fog block, at uniform slot 8.</summary>
    public void Bind(CommandList list) => list.SetUniformBuffer(UniformSlot, _uniform, 0, FogBlock.Size);

    /// <summary>The block the cells are worked out with: the eye's own, or that of the view round both eyes.</summary>
    private void BindCells(CommandList list) => list.SetUniformBuffer(UniformSlot, _shared ? _cellsUniform : _uniform, 0, FogBlock.Size);

    /// <summary>What a transparent pass reads of the fog: the Fog block and the integrated grid (fog-read.fxs).</summary>
    public void BindTransparent(CommandList list)
    {
        Bind(list);
        list.SetTexture(TransparentGridSlot, _integrated, _linear);
    }

    /// <summary>Marks <paramref name="pass"/>, a transparent one, as reading the integrated grid.</summary>
    public void ReadBy(RenderGraph.PassBuilder pass) => pass.Reads(_gIntegrated);

    // --- The passes ---------------------------------------------------------------

    private void Reach(CommandList list)
    {
        list.SetPipeline(_reach);
        BindFrame!(list);
        Bind(list);
        list.SetTexture(0, PyramidOf!(), _point);
        list.SetStorageTexture(0, _reachMap);
        list.Dispatch(ThreadGroups.For(_cellsAcross, ImageGroup), ThreadGroups.For(_cellsDown, ImageGroup));
    }

    private void Cells(CommandList list, int written)
    {
        list.SetPipeline(_cells);
        BindFrame!(list);
        BindLights!(list);
        BindCells(list);
        list.SetTexture(2, _reachMap, _point);
        list.SetTexture(4, _history[written ^ 1], _linear);
        list.SetStorageTexture(0, _history[written]);
        list.Dispatch(ThreadGroups.For(_cellsAcross, ImageGroup), ThreadGroups.For(_cellsDown, ImageGroup), Slices);
    }

    private void Integrate(CommandList list, int written)
    {
        list.SetPipeline(_integrate);
        BindFrame!(list);
        BindAir!(list);
        Bind(list);
        // A second eye's integration reads its partner's cells between their texels (fog-integrate.fxs).
        list.SetTexture(4, CellsOf(written), _linear);
        list.SetStorageTexture(0, _integrated);
        // A group eight columns along a row (fog-integrate.fxs).
        list.Dispatch(ThreadGroups.For(_across, ImageGroup), _down);
    }

    private void Apply(CommandList list)
    {
        var light = LightOf!();
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = light, Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_apply);
        BindFrame!(list);
        BindAir!(list);
        Bind(list);
        list.SetTexture(1, DepthOf!(), _point);
        list.SetTexture(4, _integrated, _linear);
        list.SetUniformBuffer(DrawSlot, _draws, 0, DrawBlockBytes);
        list.Draw(3);
        // Where there is no sky, a second draw lays the fog over the backdrop alone (fog-apply.fxs).
        if (!_sky)
        {
            list.SetPipeline(_backdrop);
            list.SetUniformBuffer(DrawSlot, _draws, DrawStride, DrawBlockBytes);
            list.Draw(3);
        }
        list.EndPass();
    }

    public void Dispose()
    {
        // A second eye's fog draws with its partner's pipelines.
        if (_partner is null)
            foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_reach, _cells, _integrate, _apply, _backdrop]) _device.Destroy(pipeline);
        foreach (var texture in (ReadOnlySpan<Texture>)[_reachMap, _integrated, _history[0], _history[1]]) _device.Destroy(texture);
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_uniform, _cellsUniform, _draws]) _device.Destroy(buffer);
        _device.Destroy(_point);
        _device.Destroy(_linear);
    }
}

/// <summary>The fog's numbers as fog.fxs's uniform block at slot 8 lays them out.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FogBlock
{
    public const int Size = 4752, VolumesAt = 656, VolumeVectors = 8, VolumeBytes = VolumeVectors * 16;
    /// <summary>The flags; the last says the cells are seen through a camera behind two eyes (fog.fxs's fog_shared).</summary>
    public const uint HasGrid = 1, HasHeight = 2, HasVolumes = 4, HasDust = 8, Shared = 16;

    public Vector4 Grid, Slices, SlicesBefore, Height, Albedo, Ambient, Temporal;
    /// <summary>The camera the grid is seen through: back from its screen into the world, onto its screen, and last
    /// frame's onto it; how far along its view a point is, and last frame's; where it is, which way it looks, and its
    /// picture's size and one over it.</summary>
    public Matrix4x4 Unproject, Project, ProjectBefore;
    public Vector4 DepthRow, DepthRowBefore, Eye, Forward, Screen;
    /// <summary>Where the integration finds the cells: onto their picture, how far along it, its size and one over it,
    /// their slices, and the cells their textures hold and those worked out.</summary>
    public Matrix4x4 CellsProject;
    public Vector4 CellsDepthRow, CellsScreen, CellsSlices, CellsGrid;
    public uint Flags, VolumeCount, SunCount, Frame;
    public FogSuns Suns;
    public FogVolumes Volumes;
}

[InlineArray((int)FogRenderer3D.MostSuns * 2)]
internal struct FogSuns
{
    private Vector4 _first;
}

[InlineArray((int)FogRenderer3D.MostVolumes * FogBlock.VolumeVectors)]
internal struct FogVolumes
{
    private Vector4 _first;
}

/// <summary>The camera the fog's cells that two eyes read are seen through, the size of its picture in pixels and in
/// cells, and how far it is set back behind the eyes. Seen from an eye a cell is as wide as the eye's own at a distance
/// d times (d + set-back) / d: for the Quest 2's 2.5 cm, 5 % wider at half a metre and 1 % at two and a half.</summary>
internal readonly record struct FogView(CameraView3D Camera, uint Width, uint Height, float Back, (uint Across, uint Down) Cells)
{
    /// <summary>The tangent of the widest angle the view takes on any side, about 76 degrees, and of the narrowest.</summary>
    private const float MostTangent = 4, LeastTangent = 1 / MostTangent;
    /// <summary>How much of a pixel the picture's size may run over a whole number and still be rounded down to it: what
    /// the floats leave.</summary>
    private const float SizeSlack = 0.01f;
    /// <summary>How many cells more than the eyes want the view keeps before it is made smaller.</summary>
    private const uint ShrinkCells = 2;
    /// <summary>How much wider and taller than an eye's own the cells are likely to be: more than the Quest 2's eighth
    /// wider and its same height, for headsets whose eyes look further apart or are turned out.</summary>
    private const float LikelyWider = 1.25f, LikelyTaller = 1.0625f;

    /// <summary>Whether <paramref name="eye"/> sees anything: a headset's eyes see nothing before its first frame.</summary>
    public static bool Sees(in StereoEye3D eye) => eye.Lens.Right > eye.Lens.Left && eye.Lens.Up > eye.Lens.Down && eye.Width > 0 && eye.Height > 0;

    /// <summary>The cells two eyes, each drawn on a picture <paramref name="width"/> by <paramref name="height"/>, are
    /// likely to want of cells <paramref name="cellPixels"/> across, before the runtime says what they see.</summary>
    public static (uint Across, uint Down) Likely(uint width, uint height, uint cellPixels) =>
        ((uint)MathF.Ceiling(ThreadGroups.For(width, cellPixels) * LikelyWider), (uint)MathF.Ceiling(ThreadGroups.For(height, cellPixels) * LikelyTaller));

    /// <summary>The view for <paramref name="left"/> and <paramref name="right"/>, as placed about
    /// <paramref name="head"/>, through <paramref name="lens"/>'s planes: turned halfway between the eyes, as wide on each
    /// side as the wider eye sees there, and set back as far as it takes for both eyes' frusta to lie inside its own. Its
    /// picture has as many pixels to a unit of tangent as the finer eye has, each eye drawn at <paramref name="drawn"/> of
    /// its size across and down, so that its cells of <paramref name="cellPixels"/> are as fine as an eye's own. It keeps
    /// to the <paramref name="held"/> cells where those are enough and no more than <see cref="ShrinkCells"/> too many,
    /// widened to fill them. None where an eye sees farther to a side than <see cref="MostTangent"/>: each eye then keeps
    /// a grid of its own.</summary>
    public static FogView? Between(in Camera3D lens, in Transform3D head, in StereoEye3D left, in StereoEye3D right, Vector2 drawn, long frame,
        (uint Across, uint Down) held, uint cellPixels)
    {
        var turn = Quaternion.Normalize(Quaternion.Slerp(left.Rotation, right.Rotation, 0.5f));
        var back = Quaternion.Conjugate(turn);
        var (low, high, density) = (new Vector2(MostTangent), new Vector2(-MostTangent), Vector2.Zero);
        foreach (var eye in (ReadOnlySpan<StereoEye3D>)[left, right])
        {
            var (tanLeft, tanRight, tanUp, tanDown) = (MathF.Tan(eye.Lens.Left), MathF.Tan(eye.Lens.Right), MathF.Tan(eye.Lens.Up), MathF.Tan(eye.Lens.Down));
            density = Vector2.Max(density, new Vector2(eye.Width / (tanRight - tanLeft), eye.Height / (tanUp - tanDown)) * drawn);
            var into = back * eye.Rotation;
            foreach (var corner in (ReadOnlySpan<Vector2>)[new(tanLeft, tanUp), new(tanRight, tanUp), new(tanLeft, tanDown), new(tanRight, tanDown)])
            {
                var way = Vector3.Transform(new Vector3(corner, -1), into);
                if (-way.Z < LeastTangent) return null;
                var tangent = new Vector2(way.X, way.Y) / -way.Z;
                if (MathF.Abs(tangent.X) > MostTangent || MathF.Abs(tangent.Y) > MostTangent) return null;
                (low, high) = (Vector2.Min(low, tangent), Vector2.Max(high, tangent));
            }
        }
        low = Vector2.Min(low, new Vector2(-LeastTangent));
        high = Vector2.Max(high, new Vector2(LeastTangent));
        var wanted = new Vector2(MathF.Ceiling(density.X * (high.X - low.X) - SizeSlack), MathF.Ceiling(density.Y * (high.Y - low.Y) - SizeSlack));
        var cells = (Kept((uint)wanted.X, held.Across, cellPixels), Kept((uint)wanted.Y, held.Down, cellPixels));
        // Widened on both sides to the cells kept, its pixels as many to a unit of tangent.
        var spread = (new Vector2(cells.Item1, cells.Item2) * cellPixels / density - (high - low)) / 2;
        (low, high) = (low - spread, high + spread);
        // Each side of the view passes behind each eye: it is set back by as much as an eye stands out past a side.
        var middle = (left.Position + right.Position) / 2;
        var setBack = 0f;
        foreach (var place in (ReadOnlySpan<Vector3>)[left.Position, right.Position])
        {
            var at = Vector3.Transform(place - middle, back);
            setBack = MathF.Max(setBack, MathF.Max(MathF.Max(at.X / high.X, at.X / low.X), MathF.Max(at.Y / high.Y, at.Y / low.Y)) + at.Z);
        }
        var placed = Transform3D.Compose(head, Transform3D.At(middle + Vector3.Transform(new Vector3(0, 0, setBack), turn)) with { Rotation = turn });
        var (width, height) = (cells.Item1 * cellPixels, cells.Item2 * cellPixels);
        var angles = new FieldOfView3D(MathF.Atan(low.X), MathF.Atan(high.X), MathF.Atan(high.Y), MathF.Atan(low.Y));
        return new FogView(CameraView3D.From(lens with { Jitter = false }, placed, width, height, frame, offAxis: angles), width, height, setBack, cells);
    }

    /// <summary>The cells kept for a picture <paramref name="pixels"/> wide of cells <paramref name="cellPixels"/>
    /// across: the <paramref name="held"/> ones where they are enough and no more than <see cref="ShrinkCells"/> too
    /// many, else as many as it needs.</summary>
    private static uint Kept(uint pixels, uint held, uint cellPixels)
    {
        var needed = ThreadGroups.For(pixels, cellPixels);
        return needed <= held && held - needed < ShrinkCells ? held : needed;
    }
}
