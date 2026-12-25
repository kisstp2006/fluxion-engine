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
internal sealed class ScreenGi3D
{
    /// <summary>The shortest the light and the reflections are looked for, in metres.</summary>
    private const float LeastRadius = 0.05f, LeastReflection = 0.1f;
    /// <summary>The format of the surfaces the shading pass hands the next frame: their roughness, and how far along
    /// the view each is.</summary>
    public const Format SurfaceFormat = Format.Rg16Float;
    /// <summary>The least thickness a surface the screen shows is taken to have, in metres.</summary>
    private const float LeastThickness = 0.001f;
    private const uint Group = 8;

    private readonly ScreenWork3D _work;
    private GraphResource _gNearest, _gMoved, _gRawLight, _gRawReflections, _gRays;
    private int _depthPass, _lightPass, _reflectPass, _tracePass, _shadePass, _glowPass, _resolvePass;

    public ScreenGi3D(ScreenWork3D work) => _work = work;

    /// <summary>The half-sized pictures' width and height: half the screen's, rounded up.</summary>
    public int HalfWidth { get; private set; } = 1;
    public int HalfHeight { get; private set; } = 1;
    /// <summary>The pyramid of nearest depths' levels.</summary>
    public uint Levels { get; private set; } = 1;
    /// <summary>Which side of the atlas this frame's pictures are on.</summary>
    public int Parity { get; private set; }
    /// <summary>The texels the screen's pictures take under the probes, across and down: two of each of three.</summary>
    public int AtlasWidth => HalfWidth * 2;
    public int AtlasHeight => HalfHeight * 3;

    /// <summary>Binds the GI block; and, for the reflections' shading, what the probes' rays are shaded with.</summary>
    public Action<CommandList>? BindBlock, BindShading;

    /// <summary>Whether the colour pyramid holds what this eye saw the frame before, which its light and reflections are of.</summary>
    public bool ColourHeld { get; set; }

    /// <summary>Takes a screen <paramref name="width"/> by <paramref name="height"/>.</summary>
    public void Resize(int width, int height)
    {
        HalfWidth = Math.Max((width + 1) / 2, 1);
        HalfHeight = Math.Max((height + 1) / 2, 1);
        Levels = (uint)BitOperations.Log2((uint)Math.Max(HalfWidth, HalfHeight)) + 1;
        Parity = 0;
    }

    /// <summary>The screen's part of the GI block: its pictures' corners in the atlas, from row <paramref name="top"/>,
    /// this frame's side; how far it looks and reflects, and in how many steps.</summary>
    public void Fill(ref GiBlock block, int top, in GlobalIllumination3D settings, in QualityPreset3D preset)
    {
        Parity ^= 1;
        var side = Parity * HalfWidth;
        block.ScreenPlaces = new Vector4(side, top, side, top + HalfHeight);
        block.ScreenSize = new Vector4(side, top + 2 * HalfHeight, HalfWidth, HalfHeight);
        block.ScreenSettings = new Vector4(MathF.Max(settings.ScreenRadius, LeastRadius), MathF.Max(settings.ScreenIntensity, 0),
                                           MathF.Max(settings.ReflectionDistance, LeastReflection), Math.Clamp(settings.MaxReflectionRoughness, 0, 1));
        block.ScreenTrace = new Vector4(Levels, MathF.Max(settings.ScreenThickness, LeastThickness), MathF.Max(settings.ReflectionThickness, LeastThickness), preset.ReflectionSteps);
        block.ScreenGather = new Vector4(preset.ScreenLightSlices, preset.ScreenLightSteps, Kept(settings.ScreenHysteresis), Kept(settings.ReflectionHysteresis));
    }

    private static float Kept(float share) => Math.Clamp(share, 0, GiRenderer3D.MostHysteresis);

    public void Build(RenderGraph graph, in ScreenInputs3D frame, GiSources3D sources, DistanceFields3D fields, ProbeGi3D probes)
    {
        var atlas = sources.Atlas;
        _gNearest = graph.Import(_work.Nearest, "GI nearest depths", storage: true);
        _gMoved = graph.Import(_work.Moved, "GI what moved of itself", storage: true);
        _gRawLight = graph.Import(_work.RawLight, "GI light from nearby", storage: true);
        _gRawReflections = graph.Import(_work.RawReflections, "GI reflections", storage: true);
        _gRays = graph.Import(_work.Rays, "GI reflection rays");
        var inputs = frame;
        _depthPass = graph.AddPass("GI screen depths", list => Depths(list, graph, inputs, atlas))
            .Reads(frame.Depth).Reads(frame.Prepass).Reads(frame.Surfaces).Reads(frame.Exposure).Writes(atlas).Writes(_gNearest).Writes(_gMoved).Index;
        _lightPass = graph.AddPass("GI light from nearby", list => Light(list, graph, inputs, atlas))
            .Reads(atlas).Reads(_gMoved).Reads(frame.ColourPyramid).Reads(frame.Exposure).Writes(_gRawLight).Index;
        _reflectPass = graph.AddPass("GI screen reflections", list => Reflect(list, graph, inputs, atlas))
            .Reads(atlas).Reads(_gNearest).Reads(frame.Depth).Reads(frame.Prepass).Reads(frame.ColourPyramid).Reads(frame.Exposure).Writes(_gRawReflections).Writes(_gRays).Index;
        var trace = graph.AddPass("GI reflections through the field", list => Trace(list, graph, inputs, atlas, fields)).Reads(atlas).Reads(frame.Exposure).Writes(_gRays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) trace.Reads(sources.Distances[cascade]).Reads(sources.Owners[cascade]);
        _tracePass = trace.Index;
        var shade = graph.AddPass("GI shade reflections", list => Shade(list, graph, atlas, fields)).Reads(atlas).Binds(_gRays).Writes(_gRawReflections)
            .Binds(sources.Instances).Binds(sources.MeshFields).Binds(sources.Materials).Reads(sources.MeshSurfaces).Reads(sources.SkyAtlas).Writes(sources.ReadMarks);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) shade.Reads(sources.Distances[cascade]);
        _shadePass = shade.Index;
        var glow = graph.AddPass("GI glows in reflections", list => Glow(list, graph, inputs, atlas, fields, probes)).Reads(atlas).Reads(frame.Exposure)
            .Binds(sources.Glows).Binds(sources.GlowLight).Writes(_gRawReflections);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) glow.Reads(sources.Distances[cascade]).Reads(sources.Owners[cascade]);
        _glowPass = glow.Index;
        _resolvePass = graph.AddPass("GI screen resolve", list => Resolve(list, graph, inputs, atlas))
            .Reads(_gRawLight).Reads(_gRawReflections).Reads(_gMoved).Binds(_gRays).Reads(frame.Exposure).Writes(atlas).Index;
    }

    /// <summary>The textures and buffers made again since the graph was built, put in it in place of the old.</summary>
    public void Reimport(RenderGraph graph)
    {
        graph.Replace(_gNearest, _work.Nearest);
        graph.Replace(_gMoved, _work.Moved);
        graph.Replace(_gRawLight, _work.RawLight);
        graph.Replace(_gRawReflections, _work.RawReflections);
        graph.Replace(_gRays, _work.Rays);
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
        list.SetPipeline(_work.Depth);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.Depth), _work.Point);
        list.SetTexture(1, graph.TextureOf(frame.Prepass), _work.Point);
        list.SetTexture(2, graph.TextureOf(frame.Surfaces), _work.Point);
        list.SetStorageTexture(0, graph.TextureOf(atlas));
        list.SetStorageTexture(1, _work.Nearest, 0);
        list.SetStorageTexture(2, _work.Moved);
        var (across, down) = Groups;
        list.Dispatch(across, down);
        list.SetPipeline(_work.Reduce);
        for (uint level = 1; level < Levels; level++)
        {
            list.Barrier(_work.Nearest, Access.Storage);
            list.SetStorageTexture(0, _work.Nearest, level - 1);
            list.SetStorageTexture(1, _work.Nearest, level);
            var (width, height) = ((uint)Math.Max(HalfWidth >> (int)level, 1), (uint)Math.Max(HalfHeight >> (int)level, 1));
            list.Dispatch(ThreadGroups.For(width, Group), ThreadGroups.For(height, Group));
        }
    }

    private void Light(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_work.Light);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.ColourPyramid), _work.Linear);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _work.Point);
        list.SetTexture(1, _work.Moved, _work.Point);
        list.SetStorageTexture(0, _work.RawLight);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Reflect(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_work.Reflect);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, graph.TextureOf(frame.ColourPyramid), _work.Linear);
        list.SetTexture(1, _work.Nearest, _work.Point);
        list.SetTexture(2, graph.TextureOf(frame.Depth), _work.Point);
        list.SetTexture(3, graph.TextureOf(frame.Prepass), _work.Point);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _work.Point);
        list.SetStorageTexture(0, _work.RawReflections);
        list.SetStorageBuffer(0, _work.Rays);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Trace(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas, DistanceFields3D fields)
    {
        list.SetPipeline(_work.Trace);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        BindFields(list, fields);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _work.Point);
        list.SetStorageBuffer(0, _work.Rays);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void BindFields(CommandList list, DistanceFields3D fields)
    {
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            list.SetTexture((uint)cascade, fields.Distances[cascade], _work.Repeat);
            list.SetTexture((uint)(DistanceFields3D.Cascades + cascade), fields.Owners[cascade], _work.Point);
        }
    }

    private void Glow(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas, DistanceFields3D fields, ProbeGi3D probes)
    {
        list.SetPipeline(_work.Glow);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        BindFields(list, fields);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _work.Point);
        list.SetStorageBuffer(0, fields.Glows.Parts.Buffer);
        list.SetStorageBuffer(1, probes.GlowLight);
        list.SetStorageTexture(0, _work.RawReflections);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Shade(CommandList list, RenderGraph graph, GraphResource atlas, DistanceFields3D fields)
    {
        list.SetPipeline(_work.Shade);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetStorageBuffer(0, _work.Rays);
        list.SetStorageBuffer(2, fields.Instances.Buffer);
        list.SetStorageBuffer(3, fields.MeshFields.Buffer);
        list.SetStorageBuffer(6, fields.Materials.Buffer);
        list.SetTexture(7, fields.MeshSurfaces, _work.Point);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)(10 + cascade), fields.Distances[cascade], _work.Repeat);
        list.SetTexture(GiRenderer3D.AtlasSlot, graph.TextureOf(atlas), _work.Linear);
        list.SetStorageTexture(0, _work.RawReflections);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }

    private void Resolve(CommandList list, RenderGraph graph, in ScreenInputs3D frame, GraphResource atlas)
    {
        list.SetPipeline(_work.Resolve);
        frame.BindFrame(list);
        BindBlock?.Invoke(list);
        list.SetTexture(0, _work.RawLight, _work.Point);
        list.SetTexture(1, _work.RawReflections, _work.Point);
        list.SetTexture(2, _work.Moved, _work.Point);
        list.SetStorageTexture(0, graph.TextureOf(atlas));
        list.SetStorageBuffer(0, _work.Rays);
        var (across, down) = Groups;
        list.Dispatch(across, down);
    }
}
