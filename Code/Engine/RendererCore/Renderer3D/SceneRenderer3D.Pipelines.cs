// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

// The pipelines and shaders the frame is drawn with: those of the lit passes, made again as materials ask more of them, the
// debug views', and every pass's shaders compiled ahead together.
public sealed partial class SceneRenderer3D
{
    private static GeometryPath3D FastestPath(Device device) =>
        (device.Caps.Features & Features.MeshShaders) != 0 && device.Backend != Backend.D3D11 ? GeometryPath3D.MeshShaders : GeometryPath3D.Compute;

    private Pipeline Raster(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features = ShaderLibrary3D.AllFeatures,
                            bool depthTarget = true, string? surfaces = null, uint stride = CornerBytes, VertexStep step = VertexStep.PerVertex,
                            Format second = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full)
    {
        var setup = RasterSetup(name, color, depth, blend, attributes, features, depthTarget, surfaces, stride, step, second, topology, optimization);
        var pipeline = _device.CreatePipeline(setup);
        _device.Destroy(setup.Shader);
        return pipeline;
    }

    private static VertexBufferLayout[] StreamsOf(VertexAttribute[] attributes, uint stride, VertexStep step)
    {
        if (attributes.Length == 0) return [];
        var layout = new VertexBufferLayout(stride, step);
        return attributes.Any(attribute => attribute.Buffer == 1) ? [layout, layout] : [layout];
    }

    private PipelineSetup RasterSetup(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features,
                                      bool depthTarget = true, string? surfaces = null, uint stride = CornerBytes, VertexStep step = VertexStep.PerVertex,
                                      Format second = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full)
    {
        var (shader, _) = _shaders.Create(name, features, surfaces, optimization: optimization);
        return new PipelineSetup
        {
            Shader = shader,
            Attributes = attributes,
            Buffers = StreamsOf(attributes, stride, step),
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
        var waits = MakesNow;
        if (_litNext is null)
        {
            var features = _lit.Features | (Materials.Features & MaterialFeatures.Compiled);
            var asked = features != _lit.Features || !ShadesAsAsked;
            if (asked ? waits || CompileShading(features).Usable.IsCompleted : _lit.Outdone && !Repeatable) _litNext = BeginShading(features);
        }
        if (_litNext is { } next && (waits || next.IsReady)) FinishShading(next);
    }

    /// <summary>Whether what the frame asks for is waited for, and not made beside the frames: before the first there is nothing to hold up.</summary>
    private bool MakesNow => Repeatable || _frame <= 1 && !NeverWaits;

    /// <summary>Whether the lit passes have the custom surfaces and the transparency there are now.</summary>
    private bool ShadesAsAsked => _lit.SurfacesRevision == Materials.SurfacesRevision && (!_lit.Transparent.IsNone || Pool.AfterIndices.Count == 0);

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
        _device.Replace(ref viewed, Raster(ShadeName, LightFormat, depth, blend, Path == GeometryPath3D.Compute ? ShadeAttributes : [],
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

    /// <summary>The shaders the opaque surfaces and those drawn after them are shaded by.</summary>
    private string TransparentName => TransparentNameOf(Materials.Bindless);
    private string ShadeName => ShadeNameOf(Path, Materials.Bindless);
    private static string TransparentNameOf(bool bindless) => bindless ? "transparent" : "transparent-array";
    private static string ShadeNameOf(GeometryPath3D path, bool bindless) => path != GeometryPath3D.Compute ? "mesh-shade" : bindless ? "shade" : "shade-array";

    private const uint NoExtensions = (uint)MaterialFeatures.None, OpenBase = (uint)MaterialFeatures.OpenPbr;
}
