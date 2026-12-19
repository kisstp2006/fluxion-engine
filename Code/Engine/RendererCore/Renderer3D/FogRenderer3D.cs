// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The fog of the world's <see cref="Environment3D"/> and its <see cref="FogVolume"/>s, and the lights' dust,
/// kept for the frames of a <see cref="SceneRenderer3D"/> in a grid of cells over the view (froxels, fog.fxs): how far
/// each cell is seen, the cells lit and gathered with the frames before, the grid integrated along the view with the
/// air's aerial perspective, and all of it, with the fog past the grid, drawn over the opaque frame. The renderer calls
/// <see cref="Update"/> once a frame, before the shadows are planned (the grid reads the moment shadows), then
/// <see cref="Enable"/> and <see cref="Upload"/>; <see cref="Build"/>'s passes run after the shadows, and the apply pass
/// after the opaque passes.</summary>
internal sealed class FogRenderer3D : IDisposable
{
    public const uint UniformSlot = 8;
    /// <summary>The grid's slices, and the most volumes and suns a frame draws.</summary>
    public const uint Slices = 64, MostVolumes = 32, MostSuns = 4;
    private const uint LeastCellPixels = 4, MostCellPixels = 32;

    /// <summary>How many of the drawn picture's pixels a cell of the grid spans across and down: eight by default, a
    /// power of two from four to thirty-two.</summary>
    public uint CellPixels
    {
        get => _cellPixels;
        set => _cellPixels = BitOperations.RoundUpToPowerOf2(Math.Clamp(value, LeastCellPixels, MostCellPixels));
    }

    private uint _cellPixels = 8;
    private const uint ImageGroup = 8;
    /// <summary>Where the transparent passes have the integrated grid, in place of the opaque passes' decal buffer.</summary>
    private const uint TransparentGridSlot = 7;
    /// <summary>The apply pass's two draws' blocks at uniform slot 1, a constant buffer's alignment apart.</summary>
    private const uint DrawSlot = 1, DrawStride = 256, DrawBlockBytes = 16;
    /// <summary>How far along the view the slices are as thin as near the eye: past it they thicken with the distance.</summary>
    private const float SliceKnee = 2;
    /// <summary>How much of a cell is the new frame's once there is a history, and where a fast light lights it.</summary>
    private const float SettledShare = 0.08f, FastShare = 0.25f;
    /// <summary>How much light a metre of air throws back for each unit of a light's volumetric strength.</summary>
    private const float DustPerVolumetric = 0.02f;
    private const float MostAnisotropy = 0.95f;
    /// <summary>The golden ratio's fraction: the blue noise's turn from one frame to the next, so each lands between the others.</summary>
    private const double NoiseTurn = 0.6180339887498949;
    /// <summary>The seconds after which the volumes' drift begins again, kept to the millisecond by a float.</summary>
    private const double DriftSeconds = 3600;

    private readonly Device _device;
    private readonly Pipeline _reach, _cells, _integrate, _apply, _backdrop;
    private readonly GpuBuffer _uniform, _draws;
    private readonly Sampler _point, _linear;
    private readonly Texture[] _history = new Texture[2];
    private readonly GraphResource[] _gHistory = new GraphResource[2];
    private readonly int[] _cellPasses = new int[2], _integratePasses = new int[2];
    private Texture _reachMap, _integrated;
    private GraphResource _gReach, _gIntegrated;
    private int _reachPass, _applyPass;
    private RenderGraph? _graph;
    private FogBlock _block;
    private uint _across = 1, _down = 1, _width = 1, _height = 1;
    private bool _made, _remade, _hasHistory, _sky;
    private int _now;
    private Vector4 _slicesBefore;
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

    public FogRenderer3D(Device device, ShaderLibrary3D shaders, Format lightFormat)
    {
        _device = device;
        _reach = shaders.CreateCompute("fog-reach");
        _cells = shaders.CreateCompute("fog-inject");
        _integrate = shaders.CreateCompute("fog-integrate");
        var (applyShader, _) = shaders.Create("fog-apply");
        // What the way to the surface gives off is added; the surface is dimmed by how much still shows; the frame's alpha,
        // which marks toon and subsurface pixels and the temporal pass's reactive ones, is kept. Over the backdrop the fog's
        // layer is written as it is, its light and how much it covers.
        _apply = Apply(device, applyShader, lightFormat, new BlendState(true, BlendFactor.One, BlendFactor.SrcAlpha, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add));
        _backdrop = Apply(device, applyShader, lightFormat, default);
        device.Destroy(applyShader);
        _point = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, MipFilter = MipFilter.Nearest });
        _linear = device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Nearest, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp,
        });
        _uniform = device.CreateBuffer(BufferKind.Uniform, FogBlock.Size, true, "3D fog");
        _draws = device.CreateBuffer(BufferKind.Uniform, DrawStride * 2, true, "3D fog draws");
        Span<uint> draw = [0, 0, 0, 0];
        device.UpdateBuffer<uint>(_draws, 0, draw);
        draw[0] = 1;
        device.UpdateBuffer<uint>(_draws, DrawStride, draw);
        _reachMap = Reach(1, 1);
        _integrated = Grid(1, 1, 1, "3D fog integrated");
        for (var at = 0; at < 2; at++) _history[at] = Grid(1, 1, 1, "3D fog cells");
    }

    /// <summary>Whether the grid is worked out this frame: the fog everywhere, a volume or a light's dust, seen through a
    /// perspective camera that is not a probe's.</summary>
    public bool GridOn { get; private set; }

    /// <summary>Whether the apply pass runs: the grid, the fog everywhere or the sky's air to draw.</summary>
    public bool ApplyOn { get; private set; }

    /// <summary>The volumes drawn this frame, for the tests.</summary>
    internal uint VolumeCount => _volumeCount;

    internal Texture Integrated => _integrated;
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
    /// planned, after the lights are gathered.</summary>
    public void Update(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, LightList lights, bool sky,
                       bool lit, bool probe, long frame, uint width, uint height)
    {
        var environment = new Environment3D();
        foreach (var chunk in world.Entities.Query<Environment3D>())
            if (chunk.Length > 0)
            {
                environment = chunk.Column<Environment3D>(0)[0];
                break;
            }
        var heightFog = environment.Fog && (environment.FogDensity > 0 || environment.FogHeightDensity > 0);
        var far = MathF.Max(environment.FogDistance, SliceKnee);
        _volumeCount = lit ? GatherVolumes(world, transforms, camera.Eye, far, alpha, world.Time.Elapsed) : 0;
        var dust = lights.HasVolumetric;
        GridOn = lit && !probe && !camera.Orthographic && (heightFog || dust || _volumeCount > 0);
        ApplyOn = lit && (GridOn || heightFog || sky);
        _sky = sky;
        if (!GridOn) _hasHistory = false;
        (_width, _height) = (width, height);
        if (!ApplyOn)
        {
            // What is drawn after the opaque passes reads the block whatever: it says there is no fog.
            (_block.Flags, _block.VolumeCount, _block.SunCount, _volumeCount) = (0, 0, 0, 0);
            return;
        }

        if (GridOn) MakeFor(width, height);
        // The grid begins at the eye: the fog nearer than the near plane hides what is behind it too.
        var slices = new Vector4(0, far, SliceKnee, MathF.Log2(1 + far / SliceKnee));
        var pixelAngle = 2 / (MathF.Max(MathF.Abs(camera.Projection.M22), 1e-6f) * height);
        ref var block = ref _block;
        block.Grid = new Vector4(_across, _down, Slices, CellPixels);
        block.Slices = slices;
        block.SlicesBefore = _hasHistory ? _slicesBefore : slices;
        block.Height = new Vector4(heightFog ? MathF.Max(environment.FogDensity, 0) : 0, environment.FogHeight, heightFog ? MathF.Max(environment.FogHeightDensity, 0) : 0,
            Math.Clamp(environment.FogAnisotropy, -MostAnisotropy, MostAnisotropy));
        block.Albedo = new Vector4(LightList.Linear(environment.FogColor), DustPerVolumetric);
        block.Ambient = new Vector4(sky ? Vector3.Zero : LightList.Linear(environment.AmbientColor) * environment.AmbientIntensity, pixelAngle * CellPixels);
        block.Temporal = new Vector4(SettledShare, FastShare, (float)(frame * NoiseTurn % 1.0), _hasHistory ? 1 : 0);
        block.Flags = (GridOn ? FogBlock.HasGrid : 0) | (heightFog ? FogBlock.HasHeight : 0) | (_volumeCount > 0 ? FogBlock.HasVolumes : 0) | (dust ? FogBlock.HasDust : 0);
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
        _slicesBefore = slices;
    }

    /// <summary>The volumes within the fog's reach of the eye, the first <see cref="MostVolumes"/> of them, into the block.</summary>
    private uint GatherVolumes(GameWorld world, Transforms3D transforms, Vector3 eye, float far, float alpha, double seconds)
    {
        var count = 0u;
        var drift = (float)(seconds % DriftSeconds);
        foreach (var chunk in world.Entities.Query<Transform3D, FogVolume>())
        {
            var places = chunk.Column<Transform3D>(0);
            var volumes = chunk.Column<FogVolume>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < volumes.Length && count < MostVolumes; row++)
            {
                ref readonly var volume = ref volumes[row];
                if (volume.Density <= 0 || !transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                var half = Vector3.Max(volume.Size * at.Scale * 0.5f, new Vector3(1e-3f));
                var radius = half.Length();
                if (Vector3.Distance(at.Position, eye) - radius > far) continue;
                var x = Vector3.Transform(Vector3.UnitX, at.Rotation) / half.X;
                var y = Vector3.Transform(Vector3.UnitY, at.Rotation) / half.Y;
                var z = Vector3.Transform(Vector3.UnitZ, at.Rotation) / half.Z;
                var vectors = _block.Volumes[(int)(count * FogBlock.VolumeVectors)..];
                vectors[0] = new Vector4(x, -Vector3.Dot(x, at.Position));
                vectors[1] = new Vector4(y, -Vector3.Dot(y, at.Position));
                vectors[2] = new Vector4(z, -Vector3.Dot(z, at.Position));
                vectors[3] = new Vector4(at.Position, radius);
                vectors[4] = new Vector4(LightList.Linear(volume.Color), volume.Density);
                vectors[5] = new Vector4(LightList.Linear(volume.EmissionColor) * MathF.Max(volume.EmissionIntensity, 0), MathF.Max(volume.Scattering, 0));
                vectors[6] = new Vector4(volume.Shape == FogShape3D.Ellipsoid ? 1 : 0, Math.Clamp(volume.EdgeFade, 0, 1),
                    volume.NoiseScale > 0 ? 1 / volume.NoiseScale : 0, Math.Clamp(volume.NoiseStrength, 0, 1));
                vectors[7] = new Vector4(-volume.Wind * drift, 0);
                count++;
            }
        }
        return count;
    }

    /// <summary>The grid for a picture <paramref name="width"/> by <paramref name="height"/>, made where it is not yet:
    /// each frame with fog, or ahead of the frames to come at that size.</summary>
    public void MakeFor(uint width, uint height) => Make((width + CellPixels - 1) / CellPixels, (height + CellPixels - 1) / CellPixels);

    /// <summary>The grid's textures, made when it is first wanted and again when the picture's size changes them.</summary>
    private void Make(uint across, uint down)
    {
        if (_made && across == _across && down == _down) return;
        _device.Destroy(_reachMap);
        _device.Destroy(_integrated);
        for (var at = 0; at < 2; at++) _device.Destroy(_history[at]);
        (_across, _down) = (across, down);
        _reachMap = Reach(across, down);
        _integrated = Grid(across, down, Slices, "3D fog integrated");
        for (var at = 0; at < 2; at++) _history[at] = Grid(across, down, Slices, "3D fog cells");
        _made = _remade = true;
        _hasHistory = false;
    }

    /// <summary>The passes that work out the grid, in <paramref name="graph"/>: after the shadows, before the opaque passes'
    /// light is drawn over. <paramref name="reads"/> adds what the cells read of the renderer's (the light spheres, the
    /// exposure, the sky's atlas, the shadows).</summary>
    public void Build(RenderGraph graph, GraphResource pyramid, Action<RenderGraph.PassBuilder> reads)
    {
        _graph = graph;
        _gReach = graph.Import(_reachMap, "fog reach", storage: true);
        _gIntegrated = graph.Import(_integrated, "fog integrated", storage: true);
        for (var at = 0; at < 2; at++) _gHistory[at] = graph.Import(_history[at], $"fog cells {at}", storage: true);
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

    /// <summary>Turns the passes on for a frame, the cells' and the integration's of the history written this frame.</summary>
    public void Enable(RenderGraph graph)
    {
        if (_remade)
        {
            graph.Replace(_gReach, _reachMap);
            graph.Replace(_gIntegrated, _integrated);
            for (var at = 0; at < 2; at++) graph.Replace(_gHistory[at], _history[at]);
            _remade = false;
        }
        if (GridOn) _now ^= 1;
        graph.SetEnabled(_reachPass, GridOn);
        for (var at = 0; at < 2; at++)
        {
            graph.SetEnabled(_cellPasses[at], GridOn && at == _now);
            graph.SetEnabled(_integratePasses[at], GridOn && at == _now);
        }
        graph.SetEnabled(_applyPass, ApplyOn);
    }

    /// <summary>The fog's numbers to the GPU, as far as the volumes drawn: before the frame's passes run. After it the grid's
    /// cells are a history the next frame gathers with.</summary>
    public void Upload()
    {
        var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref _block, 1));
        _device.UpdateBuffer<byte>(_uniform, 0, bytes[..(FogBlock.VolumesAt + (int)_volumeCount * FogBlock.VolumeBytes)]);
        _hasHistory = GridOn;
    }

    /// <summary>The Fog block, at uniform slot 8.</summary>
    public void Bind(CommandList list) => list.SetUniformBuffer(UniformSlot, _uniform, 0, FogBlock.Size);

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
        list.Dispatch((_across + ImageGroup - 1) / ImageGroup, (_down + ImageGroup - 1) / ImageGroup);
    }

    private void Cells(CommandList list, int written)
    {
        list.SetPipeline(_cells);
        BindFrame!(list);
        BindLights!(list);
        Bind(list);
        list.SetTexture(2, _reachMap, _point);
        list.SetTexture(4, _history[written ^ 1], _linear);
        list.SetStorageTexture(0, _history[written]);
        list.Dispatch((_across + ImageGroup - 1) / ImageGroup, (_down + ImageGroup - 1) / ImageGroup, Slices);
    }

    private void Integrate(CommandList list, int written)
    {
        list.SetPipeline(_integrate);
        BindFrame!(list);
        BindAir!(list);
        Bind(list);
        list.SetTexture(4, _history[written], _point);
        list.SetStorageTexture(0, _integrated);
        // A group eight columns along a row (fog-integrate.fxs).
        list.Dispatch((_across + ImageGroup - 1) / ImageGroup, _down);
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
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_reach, _cells, _integrate, _apply, _backdrop]) _device.Destroy(pipeline);
        foreach (var texture in (ReadOnlySpan<Texture>)[_reachMap, _integrated, _history[0], _history[1]]) _device.Destroy(texture);
        _device.Destroy(_uniform);
        _device.Destroy(_draws);
        _device.Destroy(_point);
        _device.Destroy(_linear);
    }
}

/// <summary>The fog's numbers as fog.fxs's uniform block at slot 8 lays them out.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FogBlock
{
    public const int Size = 4352, VolumesAt = 256, VolumeVectors = 8, VolumeBytes = VolumeVectors * 16;
    public const uint HasGrid = 1, HasHeight = 2, HasVolumes = 4, HasDust = 8;

    public Vector4 Grid, Slices, SlicesBefore, Height, Albedo, Ambient, Temporal;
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
