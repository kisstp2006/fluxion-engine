// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the screen's GI passes read of the frame: its depth, the prepass's normals, the surfaces the frame before
/// shaded (their roughness), the colour pyramid that still holds the frame before's light, the exposure, and how the
/// frame's View and Lighting blocks and exposure are bound.</summary>
internal readonly record struct ScreenInputs3D(GraphResource Depth, GraphResource Prepass, GraphResource Surfaces, GraphResource ColourPyramid,
                                               GraphResource Exposure, Action<CommandList> BindFrame);

/// <summary>The light from everywhere the screen shows, at half its size, kept in the GI atlas under the probes
/// (gi-screen.fxs lays it out): the frame's half-sized depths and a pyramid of their nearest (gi-screen-depth,
/// gi-screen-reduce); the light from nearby and how open each point is, by the sectors of the half circle its
/// neighbours hide (gi-screen-light); the reflections, traced through the pyramid (gi-screen-reflect) and, where they
/// leave what the screen shows, through the distance field (gi-reflect-trace, gi-reflect-shade); then both gathered
/// over space and frames (gi-screen-resolve). The atlas keeps this frame's pictures beside the frame before's, the two
/// sides swapping each frame.</summary>
internal sealed class ScreenGi3D : IDisposable
{
    /// <summary>The shortest the light and the reflections are looked for, in metres.</summary>
    private const float LeastRadius = 0.05f, LeastReflection = 0.1f;
    /// <summary>The format of the surfaces the shading pass hands the next frame: their roughness, and how far along
    /// the view each is.</summary>
    public const Format SurfaceFormat = Format.Rg16Float;
    /// <summary>How thick a surface the screen shows is taken to be, in metres: for the light from nearby, and for the
    /// reflections.</summary>
    public const float LightThickness = 0.5f, ReflectionThickness = 0.3f;
    /// <summary>The most steps a reflection takes through the pyramid.</summary>
    public const int MostReflectionSteps = 64;
    private const uint Group = 8;
    private const int RayBytes = 32;

    private readonly Device _device;
    private readonly Pipeline _depth, _reduce, _light, _reflect, _trace, _shade, _glow, _resolve;
    private readonly Sampler _point, _linear, _repeat;
    private Texture _nearest, _moved, _rawLight, _rawReflections;
    private GpuBuffer _rays;
    private GraphResource _gNearest, _gMoved, _gRawLight, _gRawReflections, _gRays;
    private int _depthPass, _lightPass, _reflectPass, _tracePass, _shadePass, _glowPass, _resolvePass;

    public ScreenGi3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        _device = device;
        _depth = shaders.CreateCompute("gi-screen-depth");
        _reduce = shaders.CreateCompute("gi-screen-reduce");
        _light = shaders.CreateCompute("gi-screen-light");
        _reflect = shaders.CreateCompute("gi-screen-reflect");
        _trace = shaders.CreateCompute("gi-reflect-trace");
        _shade = shaders.CreateCompute(bindless ? "gi-reflect-shade" : "gi-reflect-shade-array");
        _glow = shaders.CreateCompute("gi-reflect-glow");
        _resolve = shaders.CreateCompute("gi-screen-resolve");
        _point = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, MipFilter = MipFilter.Nearest });
        _linear = device.CreateSampler(new SamplerDesc
        {
            MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Linear, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp,
        });
        _repeat = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Repeat, WrapV = Wrap.Repeat, WrapW = Wrap.Repeat });
        Resize(1, 1);
    }

    /// <summary>The half-sized pictures' width and height: half the screen's, rounded up.</summary>
    public int HalfWidth { get; private set; }
    public int HalfHeight { get; private set; }
    /// <summary>The pyramid of nearest depths' levels.</summary>
    public uint Levels { get; private set; }
    /// <summary>Which side of the atlas this frame's pictures are on.</summary>
    public int Parity { get; private set; }
    /// <summary>The texels the screen's pictures take under the probes, across and down: two of each of three.</summary>
    public int AtlasWidth => HalfWidth * 2;
    public int AtlasHeight => HalfHeight * 3;

    /// <summary>Binds the GI block; and, for the reflections' shading, what the probes' rays are shaded with.</summary>
    public Action<CommandList>? BindBlock, BindShading;

    /// <summary>Makes the half-sized textures for a screen <paramref name="width"/> by <paramref name="height"/>.</summary>
    public void Resize(int width, int height)
    {
        HalfWidth = Math.Max((width + 1) / 2, 1);
        HalfHeight = Math.Max((height + 1) / 2, 1);
        Levels = (uint)BitOperations.Log2((uint)Math.Max(HalfWidth, HalfHeight)) + 1;
        if (!_nearest.IsNone)
        {
            foreach (var texture in (ReadOnlySpan<Texture>)[_nearest, _moved, _rawLight, _rawReflections]) _device.Destroy(texture);
            _device.Destroy(_rays);
        }
        _nearest = _device.CreateTexture(new TextureDesc
        {
            Width = (uint)HalfWidth, Height = (uint)HalfHeight, MipLevels = Levels, Format = Format.R32Float, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D GI nearest depths");
        _moved = _device.CreateTexture(new TextureDesc
        {
            Width = (uint)HalfWidth, Height = (uint)HalfHeight, Format = Format.Rg16Float, MipLevels = 1, Usage = Usage.Storage | Usage.Sampled,
        }, label: "3D GI what moved of itself");
        _rawLight = Half("3D GI light from nearby, unfiltered");
        _rawReflections = Half("3D GI reflections, unfiltered");
        // Nothing to begin with: each frame writes a ray before it reads it.
        _rays = _device.CreateBuffer(BufferKind.Storage, (nuint)(HalfWidth * HalfHeight * RayBytes), label: "3D GI reflection rays");
        Parity = 0;
    }

    private Texture Half(string label) => _device.CreateTexture(new TextureDesc
    {
        Width = (uint)HalfWidth, Height = (uint)HalfHeight, Format = Format.Rgba16Float, MipLevels = 1, Usage = Usage.Storage | Usage.Sampled,
    }, Nought.For(_device, HalfWidth * HalfHeight * 8), label);

    /// <summary>The screen's part of the GI block: its pictures' corners in the atlas, from row <paramref name="top"/>,
    /// this frame's side; and how far it looks and reflects.</summary>
    public void Fill(ref GiBlock block, int top, in GlobalIllumination3D settings)
    {
        Parity ^= 1;
        var side = Parity * HalfWidth;
        block.ScreenPlaces = new Vector4(side, top, side, top + HalfHeight);
        block.ScreenSize = new Vector4(side, top + 2 * HalfHeight, HalfWidth, HalfHeight);
        block.ScreenSettings = new Vector4(MathF.Max(settings.ScreenRadius, LeastRadius), MathF.Max(settings.ScreenIntensity, 0),
                                           MathF.Max(settings.ReflectionDistance, LeastReflection), Math.Clamp(settings.MaxReflectionRoughness, 0, 1));
        block.ScreenTrace = new Vector4(Levels, LightThickness, ReflectionThickness, MostReflectionSteps);
    }

    public void Build(RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas, DistanceFields3D fields, GraphResource skyAtlas, ProbeGi3D probes)
    {
        _gNearest = graph.Import(_nearest, "GI nearest depths", storage: true);
        _gMoved = graph.Import(_moved, "GI what moved of itself", storage: true);
        _gRawLight = graph.Import(_rawLight, "GI light from nearby", storage: true);
        _gRawReflections = graph.Import(_rawReflections, "GI reflections", storage: true);
        _gRays = graph.Import(_rays, "GI reflection rays");
        var inputs = frame;
        _depthPass = graph.AddPass("GI screen depths", list => Depths(list, graph, inputs, atlas))
            .Reads(frame.Depth).Reads(frame.Prepass).Reads(frame.Surfaces).Reads(frame.Exposure).Writes(atlas).Writes(_gNearest).Writes(_gMoved).Index;
        _lightPass = graph.AddPass("GI light from nearby", list => Light(list, graph, inputs, atlas))
            .Reads(atlas).Reads(_gMoved).Reads(frame.ColourPyramid).Reads(frame.Exposure).Writes(_gRawLight).Index;
        _reflectPass = graph.AddPass("GI screen reflections", list => Reflect(list, graph, inputs, atlas))
            .Reads(atlas).Reads(_gNearest).Reads(frame.Depth).Reads(frame.Prepass).Reads(frame.ColourPyramid).Reads(frame.Exposure).Writes(_gRawReflections).Writes(_gRays).Index;
        var trace = graph.AddPass("GI reflections through the field", list => Trace(list, graph, inputs, atlas, fields)).Reads(atlas).Reads(frame.Exposure).Writes(_gRays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) trace.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _tracePass = trace.Index;
        var shade = graph.AddPass("GI shade reflections", list => Shade(list, graph, atlas, fields)).Reads(atlas).Binds(_gRays).Writes(_gRawReflections)
            .Binds(fields.InstancesResource).Binds(fields.MeshFieldsResource).Binds(fields.MaterialsResource).Reads(fields.MeshSurfacesResource).Reads(skyAtlas).Writes(probes.ReadResource);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) shade.Reads(fields.DistancesResource(cascade));
        _shadePass = shade.Index;
        var glow = graph.AddPass("GI glows in reflections", list => Glow(list, graph, inputs, atlas, fields, probes)).Reads(atlas).Reads(frame.Exposure)
            .Binds(probes.GlowsResource).Binds(probes.GlowLightResource).Writes(_gRawReflections);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) glow.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _glowPass = glow.Index;
        _resolvePass = graph.AddPass("GI screen resolve", list => Resolve(list, graph, inputs, atlas))
            .Reads(_gRawLight).Reads(_gRawReflections).Reads(_gMoved).Reads(frame.Exposure).Writes(atlas).Index;
    }

    /// <summary>The textures and buffers made again since the graph was built, put in it in place of the old.</summary>
    public void Reimport(RenderGraph graph)
    {
        graph.Replace(_gNearest, _nearest);
        graph.Replace(_gMoved, _moved);
        graph.Replace(_gRawLight, _rawLight);
        graph.Replace(_gRawReflections, _rawReflections);
        graph.Replace(_gRays, _rays);
    }

    public void Enable(RenderGraph graph, bool light, bool reflections, bool field, bool glows)
    {
        var any = light || reflections;
        graph.SetEnabled(_depthPass, any);
        graph.SetEnabled(_lightPass, light);
        graph.SetEnabled(_reflectPass, reflections);
        graph.SetEnabled(_tracePass, reflections && field);
        graph.SetEnabled(_shadePass, reflections && field);
        graph.SetEnabled(_glowPass, reflections && field && glows);
        graph.SetEnabled(_resolvePass, any);
    }

    private (uint, uint) Groups => (ThreadGroups.For((uint)HalfWidth, Group), ThreadGroups.For((uint)HalfHeight, Group));

    private void Depths(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_depth);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.Depth), _point);
        list.SetTexture(1, graph.TextureOf(frame.Prepass), _point);
        list.SetTexture(2, graph.TextureOf(frame.Surfaces), _point);
        list.SetStorageTexture(0, graph.TextureOf(atlas));
        list.SetStorageTexture(1, _nearest, 0);
        list.SetStorageTexture(2, _moved);
        var (across, down) = Groups;
        list.Dispatch(across, down);
        list.SetPipeline(_reduce);
        for (uint level = 1; level < Levels; level++)
        {
            list.Barrier(_nearest, Access.Storage);
            list.SetStorageTexture(0, _nearest, level - 1);
            list.SetStorageTexture(1, _nearest, level);
            var (width, height) = ((uint)Math.Max(HalfWidth >> (int)level, 1), (uint)Math.Max(HalfHeight >> (int)level, 1));
            list.Dispatch(ThreadGroups.For(width, Group), ThreadGroups.For(height, Group));
        }
    }

    private void Light(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_light);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.ColourPyramid), _linear);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _point);
        list.SetTexture(1, _moved, _point);
        list.SetStorageTexture(0, _rawLight);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Reflect(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_reflect);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.ColourPyramid), _linear);
        list.SetTexture(1, _nearest, _point);
        list.SetTexture(2, graph.TextureOf(frame.Depth), _point);
        list.SetTexture(3, graph.TextureOf(frame.Prepass), _point);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _point);
        list.SetStorageTexture(0, _rawReflections);
        list.SetStorageBuffer(0, _rays);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Trace(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas, DistanceFields3D fields)
    {
        list.SetPipeline(_trace);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        BindFields(list, fields);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _point);
        list.SetStorageBuffer(0, _rays);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void BindFields(CommandList list, DistanceFields3D fields)
    {
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            list.SetTexture((uint)cascade, fields.Distances[cascade], _repeat);
            list.SetTexture((uint)(DistanceFields3D.Cascades + cascade), fields.Owners[cascade], _point);
        }
    }

    private void Glow(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas, DistanceFields3D fields, ProbeGi3D probes)
    {
        list.SetPipeline(_glow);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        BindFields(list, fields);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _point);
        list.SetStorageBuffer(0, fields.Glows.Parts.Buffer);
        list.SetStorageBuffer(1, probes.GlowLight);
        list.SetStorageTexture(0, _rawReflections);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Shade(CommandList list, RenderGraph graph, GraphResource atlas, DistanceFields3D fields)
    {
        list.SetPipeline(_shade);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _rays);
        list.SetStorageBuffer(2, fields.Instances.Buffer);
        list.SetStorageBuffer(3, fields.MeshFields.Buffer);
        list.SetStorageBuffer(6, fields.Materials.Buffer);
        list.SetTexture(7, fields.MeshSurfaces, _point);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)(10 + cascade), fields.Distances[cascade], _repeat);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _linear);
        list.SetStorageTexture(0, _rawReflections);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Resolve(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_resolve);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, _rawLight, _point);
        list.SetTexture(1, _rawReflections, _point);
        list.SetTexture(2, _moved, _point);
        list.SetStorageTexture(0, graph.TextureOf(atlas));
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    public void Dispose()
    {
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_depth, _reduce, _light, _reflect, _trace, _shade, _glow, _resolve]) _device.Destroy(pipeline);
        _device.Destroy(_point);
        _device.Destroy(_linear);
        _device.Destroy(_repeat);
        foreach (var texture in (ReadOnlySpan<Texture>)[_nearest, _moved, _rawLight, _rawReflections]) _device.Destroy(texture);
        _device.Destroy(_rays);
    }
}
