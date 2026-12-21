// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The probes round the camera that hold the light from everywhere (Majercik et al. 2019's dynamic diffuse
/// global illumination): cascades of 16x8x16 probes, each twice as far apart as the last, kept wrapped round in their
/// slots so that a probe stays put in the world as the camera moves. Each frame the nearest cascade and one of the
/// others are lit again: every probe sends 64 rays through the distance field (gi-probe-trace), each shaded where it
/// ended (gi-probe-shade), and the probe takes them into its irradiance and distances and is pushed out of what it
/// stands in (gi-probe-blend); then they are put in the GI atlas (gi-probe-publish).</summary>
internal sealed class ProbeGi3D : IDisposable
{
    public const int Cascades = 4, Across = 16, Up = 8, Deep = 16, PerCascade = Across * Up * Deep, Count = PerCascade * Cascades, Rays = 64;
    public const int IrradianceTexels = 36, MomentTexels = 196, IrradianceSide = 8, VisibilitySide = 16;
    public const int ProbesPerRow = 256, PairsPerRow = 128, DataPerRow = 2048;
    public const int IrradianceHeight = Count / ProbesPerRow * IrradianceSide, VisibilityHeight = Count / 2 / PairsPerRow * VisibilitySide;
    public const int DataHeight = Count / DataPerRow;
    /// <summary>The texels the probes take in the atlas, across and down.</summary>
    public const int Width = ProbesPerRow * IrradianceSide, Height = IrradianceHeight + VisibilityHeight + DataHeight;
    /// <summary>Probes lit a frame: the nearest cascade's and one other's.</summary>
    public const int Updated = 2 * PerCascade;
    private const int StateBytes = 32, RayBytes = 16, IrradianceBytes = 16, MomentBytes = 8, AtlasTexelBytes = 8;

    private readonly Device _device;
    private readonly Pipeline _trace, _shade, _blend, _publish;
    private readonly Sampler _repeat, _point;
    private readonly GpuBuffer _states, _rays, _irradiance, _moments;
    /// <summary>The probes' states, rays and irradiance, for the tests to look into.</summary>
    internal GpuBuffer States => _states;
    internal GpuBuffer RayResults => _rays;
    internal GpuBuffer Irradiance => _irradiance;
    internal GpuBuffer Moments => _moments;
    internal Vector4 CascadePlace(int cascade) => _cascades[cascade];
    private readonly Vector4[] _cascades = new Vector4[Cascades];
    private int _first, _second;
    private uint _frames;
    private GraphResource _gStates, _gRays, _gIrradiance, _gMoments;
    private int _tracePass, _shadePass, _blendPass, _publishPass;

    public ProbeGi3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        _device = device;
        _trace = shaders.CreateCompute("gi-probe-trace");
        _shade = shaders.CreateCompute(bindless ? "gi-probe-shade" : "gi-probe-shade-array");
        _blend = shaders.CreateCompute("gi-probe-blend");
        _publish = shaders.CreateCompute("gi-probe-publish");
        _repeat = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Repeat, WrapV = Wrap.Repeat, WrapW = Wrap.Repeat });
        _point = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp });
        // Nought everywhere: no probe has been anywhere yet.
        _states = device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * StateBytes], label: "3D probe states");
        _rays = device.CreateBuffer(BufferKind.Storage, (nuint)(Updated * Rays * RayBytes), label: "3D probe rays");
        _irradiance = device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * IrradianceTexels * IrradianceBytes], label: "3D probe irradiance");
        _moments = device.CreateBuffer<byte>(BufferKind.Storage, new byte[Count * MomentTexels * MomentBytes], label: "3D probe distances");
    }

    /// <summary>Forgets every probe's light, distances and place, and their texels in <paramref name="atlas"/> (its
    /// first rows): each is lit next as if it had never been anywhere, as when the probes begin.</summary>
    public void Forget(Texture atlas)
    {
        var nought = new byte[Math.Max(Count * MomentTexels * MomentBytes, Width * Height * AtlasTexelBytes)];
        _device.UpdateBuffer<byte>(_states, 0, nought.AsSpan(0, Count * StateBytes));
        _device.UpdateBuffer<byte>(_irradiance, 0, nought.AsSpan(0, Count * IrradianceTexels * IrradianceBytes));
        _device.UpdateBuffer<byte>(_moments, 0, nought.AsSpan(0, Count * MomentTexels * MomentBytes));
        _device.WriteTexture(atlas, nought.AsSpan(0, Width * Height * AtlasTexelBytes), new TextureRegion(0, 0, 0, 0, Width, Height, 1));
    }

    private const int MostSpread = 8;

    /// <summary>Over how many frames each probe's update is spread: one lights every probe of the frame's two cascades
    /// each frame, two half of them, four a quarter and eight an eighth, their pairs taken in turn. The probes keep as
    /// much of their light a frame as they would.</summary>
    public int Spread
    {
        get => _spread;
        set => _spread = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(value, 1, MostSpread));
    }

    private int _spread = 1;

    /// <summary>How many probes are lit this frame.</summary>
    private uint LitNow => (uint)(Updated / _spread);

    /// <summary>Binds the GI block; and, for the shading pass, what the lit passes bind for the lights, the materials,
    /// their pictures and the sky.</summary>
    public Action<CommandList>? BindBlock, BindShading;

    /// <summary>Each cascade's first probe in the world and its spacing, and the frame's lit cascades, round
    /// <paramref name="eye"/> with the nearest probes <paramref name="spacing"/> apart.</summary>
    public void Update(Vector3 eye, float spacing)
    {
        for (var cascade = 0; cascade < Cascades; cascade++)
        {
            var apart = spacing * (1 << cascade);
            // One more layer above the eye than below: a floor is nearer the eye than a ceiling.
            var first = new Vector3(MathF.Floor(eye.X / apart) - Across / 2, MathF.Floor(eye.Y / apart) - (Up / 2 - 1), MathF.Floor(eye.Z / apart) - Deep / 2);
            _cascades[cascade] = new Vector4(first * apart, apart);
        }
        (_first, _second) = (0, 1 + (int)(_frames % (Cascades - 1)));
        _frames++;
    }

    /// <summary>The probes' part of the GI block, their texels from row <paramref name="top"/> of the atlas.</summary>
    public void Fill(ref GiBlock block, int top, float normalBias, float viewBias, float reach, float edge)
    {
        for (var cascade = 0; cascade < Cascades; cascade++) block.ProbeCascades[cascade] = _cascades[cascade];
        block.ProbeGrid = new Vector4(Across, Up, Deep, Cascades);
        block.ProbePlaces = new Vector4(0, top, 0, top + IrradianceHeight);
        block.ProbeRows = new Vector4(0, top + IrradianceHeight + VisibilityHeight, ProbesPerRow, PairsPerRow);
        block.ProbeSettings = new Vector4(normalBias, viewBias, reach, edge);
        block.ProbeUpdate = new GiWords((uint)_first, (uint)_second, LitNow, _frames);
    }

    public void Build(RenderGraph graph, GraphResource atlas, DistanceFields3D fields, GraphResource skyAtlas)
    {
        _gStates = graph.Import(_states, "probe states");
        _gRays = graph.Import(_rays, "probe rays");
        _gIrradiance = graph.Import(_irradiance, "probe irradiance");
        _gMoments = graph.Import(_moments, "probe distances");
        var trace = graph.AddPass("trace probes", Trace).Binds(_gStates).Writes(_gRays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) trace.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _tracePass = trace.Index;
        var shade = graph.AddPass("shade probe rays", list => Shade(list, fields)).Binds(_gStates).Writes(_gRays).Binds(fields.InstancesResource)
            .Binds(fields.MeshFieldsResource).Reads(fields.MeshSurfacesResource).Reads(atlas).Reads(skyAtlas);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) shade.Reads(fields.DistancesResource(cascade));
        _shadePass = shade.Index;
        _blendPass = graph.AddPass("blend probes", Blend).Writes(_gStates).Binds(_gRays).Writes(_gIrradiance).Writes(_gMoments).Index;
        _publishPass = graph.AddPass("publish probes", list => Publish(list, graph.TextureOf(atlas)))
            .Binds(_gStates).Binds(_gIrradiance).Binds(_gMoments).Writes(atlas).Index;
        Fields = fields;
    }

    private DistanceFields3D? Fields { get; set; }

    public void Enable(RenderGraph graph, bool on)
    {
        graph.SetEnabled(_tracePass, on);
        graph.SetEnabled(_shadePass, on && !TraceOnly);
        graph.SetEnabled(_blendPass, on && !TraceOnly);
        graph.SetEnabled(_publishPass, on && !TraceOnly);
    }

    /// <summary>Whether the rays are only traced, their ends left in the rays buffer: for the tests to look into.</summary>
    internal bool TraceOnly { get; set; }

    private void Trace(CommandList list)
    {
        list.SetPipeline(_trace);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            list.SetTexture((uint)cascade, Fields!.Distances[cascade], _repeat);
            list.SetTexture((uint)(DistanceFields3D.Cascades + cascade), Fields.Owners[cascade], _point);
        }
        list.Dispatch(LitNow);
    }

    private void Shade(CommandList list, DistanceFields3D fields)
    {
        list.SetPipeline(_shade);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        list.SetStorageBuffer(2, fields.Instances.Buffer);
        list.SetStorageBuffer(3, fields.MeshFields.Buffer);
        list.SetTexture(7, fields.MeshSurfaces, _point);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)(10 + cascade), fields.Distances[cascade], _repeat);
        list.Dispatch(LitNow);
    }

    private void Blend(CommandList list)
    {
        list.SetPipeline(_blend);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _rays);
        list.SetStorageBuffer(2, _irradiance);
        list.SetStorageBuffer(3, _moments);
        list.Dispatch(LitNow);
    }

    private void Publish(CommandList list, Texture atlas)
    {
        list.SetPipeline(_publish);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _states);
        list.SetStorageBuffer(1, _irradiance);
        list.SetStorageBuffer(2, _moments);
        list.SetStorageTexture(0, atlas);
        list.Dispatch(LitNow / 2);
    }

    public void Dispose()
    {
        _device.Destroy(_trace);
        _device.Destroy(_shade);
        _device.Destroy(_blend);
        _device.Destroy(_publish);
        _device.Destroy(_repeat);
        _device.Destroy(_point);
        _device.Destroy(_states);
        _device.Destroy(_rays);
        _device.Destroy(_irradiance);
        _device.Destroy(_moments);
    }
}
