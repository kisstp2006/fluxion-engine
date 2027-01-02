// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using Fluxion.Core.Graphics;
using Fluxion.Core.Threading;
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
                            Format second = Format.None, Format third = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full) =>
        _device.MakePipeline(RasterSetup(name, color, depth, blend, attributes, features, depthTarget, surfaces, stride, step, second, third, topology, optimization));

    private static VertexBufferLayout[] StreamsOf(VertexAttribute[] attributes, uint stride, VertexStep step)
    {
        if (attributes.Length == 0) return [];
        var layout = new VertexBufferLayout(stride, step);
        return attributes.Any(attribute => attribute.Buffer == 1) ? [layout, layout] : [layout];
    }

    private PipelineSetup RasterSetup(string name, Format color, DepthState depth, BlendState blend, VertexAttribute[] attributes, uint features,
                                      bool depthTarget = true, string? surfaces = null, uint stride = CornerBytes, VertexStep step = VertexStep.PerVertex,
                                      Format second = Format.None, Format third = Format.None, Topology topology = Topology.Triangles, HlslOptimization optimization = HlslOptimization.Full,
                                      Format[]? colours = null)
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
            ColorFormats = colours is not null ? colours : second == Format.None ? [color] : third == Format.None ? [color, second] : [color, second, third],
            DepthFormat = depthTarget ? DepthFormat : Format.None,
            Label = name,
        };
    }

    /// <summary>The lit passes' pipelines with the material extensions <paramref name="features"/> names, and in what is drawn after the
    /// opaque surfaces the custom surface shaders of the materials there. Their shaders are the quickly compiled ones until the optimised are there
    /// (<see cref="ShaderLibrary3D.Optimised"/>).</summary>
    private LitPipelines3D BeginShading(MaterialFeatures features)
    {
        var shaders = CompileShading(features);
        WorkInTurns.Await(shaders.Usable);
        var lit = new LitPipelines3D(_device, features, Materials.SurfacesRevision, shaders, _lit)
        {
            Surfaces = [.. Materials.AfterShaders], AfterKinds = [.. AfterKinds],
        };
        using var halfMade = new HalfMade(lit);
        BeginPipelines(lit);
        halfMade.IsWhole();
        return lit;
    }

    /// <summary>Begins the lit passes' pipelines where the materials ask for others and the shaders are there. Should the custom surface shaders of what is drawn
    /// after the opaque surfaces not compile together, each is compiled alone beside the frames, and those at fault are refused; the frames go on with the
    /// pipelines there are.</summary>
    private void BeginAsked(MaterialFeatures features, bool waits)
    {
        var shaders = CompileShading(features);
        if (waits) WorkInTurns.Await(shaders.Usable);
        if (!shaders.Usable.IsCompleted) return;
        if (shaders.Problem is not { } together)
        {
            _litNext = BeginShading(features);
            return;
        }
        string KeyOf(SurfaceShader3D shader) => $"{TransparentName} {features} {shader.Number}";
        ShaderLibrary3D.Variant Alone(SurfaceShader3D shader) => AfterShader(features, [shader]);
        var alone = Materials.AfterShaders.Select(shader => (Shader: shader, Compiled: _shaders.Optimise(KeyOf(shader), [Alone(shader)]))).ToArray();
        if (waits) Array.ForEach(alone, static one => WorkInTurns.Await(one.Compiled.Usable));
        if (!Array.TrueForAll(alone, one => one.Compiled.Usable.IsCompleted)) return;
        var atFault = Array.FindAll(alone, one => one.Compiled.Problem is not null);
        // Where each does alone, there are too many of them.
        foreach (var (shader, compiled) in atFault.Length > 0 ? atFault : alone) _custom.Refuse(shader, compiled.Problem ?? together);
        foreach (var (shader, _) in alone) _shaders.Forget(KeyOf(shader), Alone(shader));
    }

    private void FinishShading(LitPipelines3D next)
    {
        next.Finish();
        _litNext = null;
        LitPipelines3D? last = _lit;
        UseLit(next);
        // A shader that is being written is another one again and again.
        if (last is { Surfaces.Count: > 0 } && last.SurfacesRevision != next.SurfacesRevision)
            _shaders.Forget(ShadingKey(last.Features, last.SurfacesRevision, isAfter: true, last.AfterKinds), AfterShader(last.Features, last.Surfaces));
    }

    private static string ShadingKey(MaterialFeatures features, int surfacesRevision, bool isAfter, IReadOnlyList<MaterialFeatures> afterKinds) =>
        $"{features} {surfacesRevision} {isAfter} {string.Join('|', afterKinds)}";

    /// <summary>The kinds of material drawn after the opaque surfaces that get a shading of their own, once there is such a surface. Direct3D 11's compiler takes
    /// minutes to optimise each, and draws them all by one.</summary>
    private IReadOnlyList<MaterialFeatures> AfterKinds => Pool.AfterIndices.Count > 0 && _device.Backend != Backend.D3D11 ? Materials.AfterKinds : [];

    /// <summary>What draws a material of <paramref name="kind"/> after the opaque surfaces: the shading of its own, or what has the code of all where it has none.</summary>
    private Pipeline AfterPipeline(MaterialFeatures kind)
    {
        var own = ShadersByKind ? _lit.AfterOf(kind, _frameExtras != 0) : default;
        return !own.IsNone ? Exact(TransparentName, kind) is { IsNone: false } exact ? exact : own : (kind & MaterialFeatures.WeightedBlend) != 0 ? _lit.Accumulate : _lit.Transparent;
    }

    /// <summary>What draws the opaque surfaces that <paramref name="features"/> name in this frame: with the code for no more of the rare things than it has,
    /// or for all of them, <paramref name="shading"/>'s, until that is made.</summary>
    private Pipeline ShadingOf(in LitPipelines3D.Shading shading, MaterialFeatures features) =>
        Exact(ShadeName, features) is { IsNone: false } exact ? exact : shading.For(_frameExtras != 0);

    /// <summary>The shading with the code for just this frame's rare things; none while there is none, and where all or nothing of them is asked for. Direct3D 11's
    /// compiler takes minutes for each, and what is to be the same in each run does not change its shaders on the way.</summary>
    private Pipeline Exact(string shader, MaterialFeatures features)
    {
        if (!ShadersByKind || _frameExtras is MaterialFeatures.None or MaterialFeatures.FrameExtras || _device.Backend == Backend.D3D11) return default;
        var exact = ExactShadings;
        return Repeatable && !exact.Waits ? default : exact.Of(new(shader, features | _frameExtras));
    }

    /// <summary>Both eyes draw with the same.</summary>
    internal ExactShadings3D ExactShadings => _owner?.ExactShadings ?? (_exact ??= new(_device, asked => _shaders.Optimise($"exact {asked.Shader} {asked.Features}", [asked.Variant]).Usable, ExactSetup));

    private PipelineSetup ExactSetup(ExactShadings3D.Asked asked) => asked.Shader == ShadeName
        ? ShadeSetup(Shading, default, asked.Variant.Features, HlslOptimization.Full)
        : AfterSetup(asked.Features, asked.Variant.Features, HlslOptimization.Full);

    /// <summary>What draws a kind of material after the opaque surfaces, by the shader with the code <paramref name="compiled"/> names.</summary>
    private PipelineSetup AfterSetup(MaterialFeatures kind, uint compiled, HlslOptimization optimization) => RasterSetup(TransparentName, LightFormat, InFront,
        (kind & MaterialFeatures.WeightedBlend) != 0 ? Summed : Over, PoolAttributes, compiled, optimization: optimization, stride: PoolVertexStride);

    private ShaderLibrary3D.Variant AfterKindShader(MaterialFeatures kind, bool extras) =>
        new(TransparentName, (uint)(kind & MaterialFeatures.Compiled | (extras ? MaterialFeatures.FrameExtras : 0)));

    /// <summary>What draws the surfaces after the opaque ones, with the custom surface shaders they run.</summary>
    private ShaderLibrary3D.Variant AfterShader(MaterialFeatures features, IReadOnlyList<SurfaceShader3D> surfaces) =>
        new(TransparentName, (uint)(features | MaterialFeatures.FrameExtras), Told(surfaces));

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
        // The materials are the first renderer's, and so is what runs their shaders.
        if (_owner is null)
        {
            _custom.Make(Materials.SolidShaders, waits, improves: !Repeatable);
            _movers.Make(Materials.Movers, waits, improves: !Repeatable);
            _cutOuts.Make(Materials.Cutters, HasToon, waits, improves: !Repeatable, shader => _custom.Ready.Contains(shader.Number));
        }
        if (_litNext is null)
        {
            var features = _lit.Features | (Materials.Features & MaterialFeatures.Compiled);
            var asked = features != _lit.Features || !ShadesAsAsked;
            if (asked) BeginAsked(features, waits);
            else if (_lit.Outdone && !Repeatable) _litNext = BeginShading(features);
        }
        if (_litNext is { } next && (waits || next.IsReady)) FinishShading(next);
        if (_owner is not null) return;
        Materials.RunWith(_custom.Ready, _lit.Surfaces, _movers.Ready, _cutOuts);
        if (_custom.Count > Materials.SolidShaders.Count) _custom.LetGoUnless(Materials.RunsOnSolids);
        if (_movers.Count > Materials.Movers.Count) _movers.LetGoUnless(Materials.RunsOnCorners);
    }

    /// <summary>Whether every custom surface shader that has a pass of its own can be run.</summary>
    private bool CustomShadersRun => _custom.CanRun(Materials.SolidShaders) && _movers.CanRun(Materials.Movers) && _cutOuts.HasSettled(Materials.Cutters);
    private bool CustomShadersImprove => _custom.Improves || _movers.Improves || _cutOuts.Improves;

    private bool HasToon => (Materials.Features & MaterialFeatures.Toon) != 0;

    /// <summary>Whether what the frame asks for is waited for, and not made beside the frames: before the first there is nothing to hold up.</summary>
    internal bool MakesNow => Repeatable || _frame <= 1 && !NeverWaits;

    /// <summary>Whether the lit passes have the custom surfaces and the transparency there are now.</summary>
    private bool ShadesAsAsked => _lit.SurfacesRevision == Materials.SurfacesRevision
        && (Pool.AfterIndices.Count == 0 || !_lit.Transparent.IsNone && _lit.AfterKinds.Count == AfterKinds.Count);

    /// <summary>The custom surface shaders of what is drawn after the opaque surfaces, as the shaders are told; null for none.</summary>
    private static string? Told(IReadOnlyList<SurfaceShader3D> surfaces) => surfaces.Count > 0 ? ShaderLibrary3D.Surfaces(surfaces) : null;

    /// <summary>The pipeline that runs one custom surface shader on the solid surfaces, where the prepass left them.</summary>
    private PipelineSetup CustomSetup(string surfaces, HlslOptimization optimization) => RasterSetup(CustomNameOf(Path, Materials.Bindless), CustomSurfaces3D.LayerFormat, Shading, default,
        Path == GeometryPath3D.Compute ? CustomAttributes : [], ShaderLibrary3D.AllFeatures, surfaces: surfaces, second: CustomSurfaces3D.LayerFormat, third: CustomSurfaces3D.LayerFormat,
        optimization: optimization);

    /// <summary>The passes with holes, with the custom surface shaders that cut them.</summary>
    private ShaderLibrary3D.Variant CutOutVariant(CutOutPass3D pass, string surfaces) => CutOutVariant(Path, pass, surfaces);

    private ShaderLibrary3D.Variant CutOutVariant(GeometryPath3D path, CutOutPass3D pass, string surfaces) => pass switch
    {
        CutOutPass3D.Prepass => new(MaskedPrepassNameOf(path, Materials.Bindless), Surfaces: surfaces),
        CutOutPass3D.Shadow => ShadowRenderer3D.MaskedVariant(path, Materials.Bindless, surfaces),
        CutOutPass3D.Outline => ToonRenderer3D.OutlinePrepassOf(Materials.Bindless, surfaces),
        _ => ToonRenderer3D.OwnShadowOf(Materials.Bindless, surfaces),
    };

    private PipelineSetup CutOutSetup(CutOutPass3D pass, string surfaces, HlslOptimization optimization) => pass switch
    {
        CutOutPass3D.Prepass => RasterSetup(MaskedPrepassName, PrepassFormat, Prepass, default, Path == GeometryPath3D.Compute ? MaskedAttributes : [], ShaderLibrary3D.AllFeatures, surfaces: surfaces, optimization: optimization),
        CutOutPass3D.Shadow => ShadowRenderer3D.MaskedSetup(_shaders, Path, Materials.Bindless, surfaces, optimization),
        CutOutPass3D.Outline => _toon.OutlinePrepassSetup(CutOutVariant(pass, surfaces), optimization, PrepassFormat, DepthFormat),
        _ => _toon.OwnShadowSetup(CutOutVariant(pass, surfaces), optimization),
    };

    private IEnumerable<ShaderLibrary3D.Variant> CustomShaders(GeometryPath3D path) =>
        Materials.SolidShaders.Select(shader => new ShaderLibrary3D.Variant(CustomNameOf(path, Materials.Bindless), Surfaces: ShaderLibrary3D.Surfaces([shader])))
            .Concat(Materials.Movers.Select(_movers.VariantOf))
            .Concat(CutOuts3D.PassesWith(HasToon).Where(_ => Materials.Cutters.Count > 0).Select(pass => CutOutVariant(path, pass, ShaderLibrary3D.Surfaces(Materials.Cutters))));

    /// <summary>The lit passes' shaders for <paramref name="features"/> being compiled, or compiled already.</summary>
    private ShaderLibrary3D.Optimised CompileShading(MaterialFeatures features) =>
        _shaders.Optimise(ShadingKey(features, Materials.SurfacesRevision, isAfter: Pool.AfterIndices.Count > 0, AfterKinds),
            ShadingShaders((uint)features, (uint)(features | MaterialFeatures.FrameExtras)));

    private void BeginPipelines(LitPipelines3D lit)
    {
        const uint Extras = (uint)MaterialFeatures.FrameExtras;
        var extensions = (uint)(lit.Features & ~MaterialFeatures.Custom);
        var features = extensions | Extras;
        PipelineSetup Lit(uint compiled) => ShadeSetup(Shading, default, compiled, lit.Optimization);
        if (lit.Kept is not { Plain.IsNone: false })
        {
            lit.Begin(Lit(NoExtensions), made => lit.Plain.Usual = made);
            lit.Begin(Lit(Extras), made => lit.Plain.WithExtras = made);
        }
        if ((extensions & OpenBase) != 0 && lit.Kept is not { OpenBase.IsNone: false })
        {
            lit.Begin(Lit(OpenBase), made => lit.OpenBase.Usual = made);
            lit.Begin(Lit(OpenBase | Extras), made => lit.OpenBase.WithExtras = made);
        }
        if ((extensions & ~OpenBase) != 0 && lit.KeptOpaque is null)
        {
            lit.Begin(Lit(extensions), made => lit.Extended.Usual = made);
            lit.Begin(Lit(features), made => lit.Extended.WithExtras = made);
        }
        if ((extensions & (uint)MaterialFeatures.Toon) != 0) _toon.BeginPipelines(lit, features, Materials.Bindless, PrepassFormat, LightFormat, DepthFormat);
        if (Pool.AfterIndices.Count == 0) return;
        PipelineSetup After(Format colour, BlendState blend) => RasterSetup(TransparentName, colour, InFront, blend, PoolAttributes, (uint)lit.Features | Extras,
            surfaces: Told(lit.Surfaces), optimization: lit.Optimization, stride: PoolVertexStride);
        lit.Begin(After(LightFormat, Over), made => lit.Transparent = made);
        lit.Begin(After(LightFormat, Summed), made => lit.Accumulate = made);
        lit.Begin(After(RevealFormat, Revealing), made => lit.Reveal = made);
        lit.BeginAfterKinds((kind, withExtras) => AfterSetup(kind, AfterKindShader(kind, withExtras).Features, lit.Optimization));
        ShadowGlass3D.BeginPipelines(lit, _shaders, Materials.Bindless);
    }

    /// <summary>The surfaces counted over each other, with the material extensions the lit passes have.</summary>
    private void MakeOverdraw() => MakeViewed(ref _overdraw, ref _overdrawOf, Everything, BlendState.Additive);

    /// <summary>A shading of all the surfaces with the code of the debug views, which only a frame that shows one is drawn with.</summary>
    private void MakeViewed(ref Pipeline viewed, ref LitPipelines3D? madeOf, DepthState depth, BlendState blend)
    {
        if (madeOf == _lit) return;
        madeOf = _lit;
        _device.Replace(ref viewed, _device.MakePipeline(ShadeSetup(depth, blend,
            (uint)(_lit.Features & ~MaterialFeatures.Custom | MaterialFeatures.FrameExtras | MaterialFeatures.DebugViews), _lit.Optimization)));
    }

    /// <summary>A shading of the opaque surfaces with the code <paramref name="features"/> names.</summary>
    private PipelineSetup ShadeSetup(DepthState depth, BlendState blend, uint features, HlslOptimization optimization) => RasterSetup(ShadeName, LightFormat, depth, blend,
        Path == GeometryPath3D.Compute ? ShadeAttributes : [], features, optimization: optimization, colours: ShadeFormats);

    /// <summary>Every shader the renderer may want compiled together on all the cores before it makes the first, which a
    /// game's first start on a machine would wait a minute for one after another. Those of the lit and the toon passes
    /// are begun with the material extensions drawn (<see cref="CompileShading"/>), and a bake's as it starts.</summary>
    private void PrepareShaders()
    {
        CompileShading(Materials.Features & MaterialFeatures.Compiled);
        var passes = PassShaders(_device, Path);
        _shaders.Prepare(passes);
        _shaders.BeginComputes([.. passes.Where(pass => !MadeWhenNeeded.Contains(pass.Name))]);
    }

    /// <summary>What sorts out the pieces of meshes where no mesh shaders do.</summary>
    private const string CullMeshletsShader = "cull-meshlets", EmitShader = "emit-clusters";

    /// <summary>The compute shaders among the passes' whose pipelines wait until something needs them.</summary>
    private static readonly string[] MadeWhenNeeded = ["read-texels", "read-volume", ToonRenderer3D.LineArtShader, BodyShade3D.Shader, .. PathTracer3D.Shaders];

    /// <summary>For the tests: the pipelines that were begun for the renderer as it opened and that it did not ask for.</summary>
    internal IReadOnlyList<string> BegunForNothing { get; private set; } = [];

    /// <summary>The shaders of every pass but the lit ones, for each kind of device: found once in the process, as it takes reading all
    /// the shaders there are.</summary>
    private static readonly ConcurrentDictionary<(bool Bindless, bool RayQueries, GeometryPath3D Path), ShaderLibrary3D.Variant[]> PassShadersOf = new();

    private static ShaderLibrary3D.Variant[] PassShaders(Device device, GeometryPath3D path) =>
        PassShadersOf.GetOrAdd(((device.Caps.Features & Features.Bindless) != 0, (device.Caps.Features & Features.RayQueries) != 0, path), FindPassShaders);

    private static ShaderLibrary3D.Variant[] FindPassShaders((bool Bindless, bool RayQueries, GeometryPath3D Path) kind)
    {
        var (bindless, rayQueries, path) = kind;
        string[] ofOtherPath = [.. ShadowRenderer3D.ShadersWithout(path), .. path == GeometryPath3D.Compute ? Array.Empty<string>() : [CullMeshletsShader, EmitShader]];
        var (glass, noGlass) = ShadowGlass3D.Shaders(bindless);
        string[] others = [ShadeNameOf(path, bindless), AroundName, CustomNameOf(path, bindless), MovingNameOf(bindless), TransparentNameOf(bindless), .. ToonRenderer3D.Shaders(NoExtensions, bindless).Select(shader => shader.Name),
            .. LightmapBaker3D.Shaders(bindless), .. ofOtherPath, .. rayQueries ? Array.Empty<string>() : [PathTracer3D.ByCardShader], glass, noGlass];
        return [.. ShaderLibrary3D.Whole(bindless, path == GeometryPath3D.MeshShaders).Except(others).Select(name => new ShaderLibrary3D.Variant(name)),
            new(AroundName, NoExtensions), new(AroundName, (uint)MaterialFeatures.FrameProbes)];
    }

    /// <summary>The shaders <see cref="BeginPipelines"/> and <see cref="MakeOverdraw"/> ask for, to compile ahead together.</summary>
    private ShaderLibrary3D.Variant[] ShadingShaders(uint extensions, uint features)
    {
        const uint Extras = (uint)MaterialFeatures.FrameExtras, Custom = (uint)MaterialFeatures.Custom;
        var (opaque, withExtras) = (extensions & ~Custom, features & ~Custom);
        var wanted = new List<ShaderLibrary3D.Variant> { new(ShadeName, NoExtensions), new(ShadeName, Extras), new(ShadeName, withExtras) };
        if ((opaque & OpenBase) != 0) wanted.AddRange([new(ShadeName, OpenBase), new(ShadeName, OpenBase | Extras)]);
        if ((opaque & ~OpenBase) != 0) wanted.Add(new(ShadeName, opaque));
        if ((features & (uint)MaterialFeatures.Toon) != 0) wanted.AddRange(ToonRenderer3D.Shaders(withExtras, Materials.Bindless));
        if (Pool.AfterIndices.Count > 0)
        {
            var (glass, noGlass) = ShadowGlass3D.Shaders(Materials.Bindless);
            wanted.AddRange([AfterShader((MaterialFeatures)features, Materials.AfterShaders), new(glass), new(noGlass)]);
        }
        foreach (var kind in AfterKinds) wanted.AddRange([AfterKindShader(kind, extras: false), AfterKindShader(kind, extras: true)]);
        return [.. wanted];
    }

    /// <summary>The shaders the opaque surfaces and those drawn after them are shaded by.</summary>
    private string TransparentName => TransparentNameOf(Materials.Bindless);
    private string ShadeName => ShadeNameOf(Path, Materials.Bindless);
    private string MaskedPrepassName => MaskedPrepassNameOf(Path, Materials.Bindless);
    private static string TransparentNameOf(bool bindless) => bindless ? "transparent" : "transparent-array";
    private static string ShadeNameOf(GeometryPath3D path, bool bindless) => path != GeometryPath3D.Compute ? "mesh-shade" : bindless ? "shade" : "shade-array";
    private static string CustomNameOf(GeometryPath3D path, bool bindless) =>
        path != GeometryPath3D.Compute ? "mesh-custom-surface" : bindless ? "custom-surface" : "custom-surface-array";

    private static string MaskedPrepassNameOf(GeometryPath3D path, bool bindless) =>
        path != GeometryPath3D.Compute ? "mesh-prepass-masked" : bindless ? "prepass-masked" : "prepass-masked-array";

    private static string MovingNameOf(bool bindless) => bindless ? "move-vertices" : "move-vertices-array";

    private const uint NoExtensions = (uint)MaterialFeatures.None, OpenBase = (uint)MaterialFeatures.OpenPbr;
}
