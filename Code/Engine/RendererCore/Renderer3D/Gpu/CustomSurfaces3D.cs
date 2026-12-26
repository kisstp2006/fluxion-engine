// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>
/// What runs the custom surface shaders of the solid surfaces: a small pipeline for each shader, drawn between the prepass and the shading, which reads
/// what the shaders left from three layers of the picture's size. So a shader that is new or changed is there in a moment, costs the others nothing, and
/// one that a graphics interface refuses keeps no other from being drawn. They are made on other threads beside the frames, which go on with what there is.
/// </summary>
/// <param name="name">The pass that runs one, for this device's way of drawing.</param>
/// <param name="setup">The pipeline of the shaders told as custom-surfaces.fxs says them (<see cref="ShaderLibrary3D.Surfaces"/>).</param>
internal sealed class CustomSurfaces3D(Device device, ShaderLibrary3D shaders, string name, Func<string, HlslOptimization, PipelineSetup> setup) : IDisposable
{
    /// <summary>The surface's colour, the light it gives off, and its shape and material (custom-surface-pixel.fxs).</summary>
    public const int Layers = 3;
    public const Format LayerFormat = Format.Rgba16Float;
    private const int LayerTexelBytes = 8;

    /// <summary>One shader's pipeline, and the next one of it on its way.</summary>
    private sealed class Runner(SurfaceShader3D shader, ShaderLibrary3D.Optimised compiled)
    {
        public readonly SurfaceShader3D Shader = shader;
        public readonly ShaderLibrary3D.Optimised Compiled = compiled;
        public PipelineInMaking? Making;
        public Shader MadeOf;
        public Pipeline Pipeline;
        /// <summary>Whether the pipeline there is, or the one on its way, is of the optimised shader.</summary>
        public bool IsOptimised;
        public bool IsOutdone => !IsOptimised && Compiled.IsOptimised;
    }

    private readonly Dictionary<int, Runner> _runners = [];
    private readonly HashSet<int> _ready = [];

    /// <summary>The numbers of the shaders that can be run now.</summary>
    public IReadOnlySet<int> Ready => _ready;

    /// <summary>Layers a texel across in which no shader ran: what the shading reads where there is nothing to run.</summary>
    public Texture Untouched1x1 { get; } = device.CreateTexture(LayersDesc(1, 1), new byte[Layers * LayerTexelBytes], "3D no custom surfaces");

    public static TextureDesc LayersDesc(uint width, uint height) => new()
    {
        Dimension = Dimension.D2Array, Width = width, Height = height, DepthOrLayers = Layers, Format = LayerFormat, Usage = Usage.RenderTarget | Usage.Sampled,
    };

    /// <summary>What a device compiles to run one.</summary>
    public static ShaderLibrary3D.Variant VariantOf(string pass, SurfaceShader3D shader) => new(pass, Surfaces: ShaderLibrary3D.Surfaces([shader]));

    /// <summary>Whether every one of <paramref name="asked"/> can be run.</summary>
    public bool CanRun(IReadOnlyList<SurfaceShader3D> asked)
    {
        foreach (var shader in asked)
            if (!_ready.Contains(shader.Number)) return false;
        return true;
    }

    /// <summary>Whether a shader's better compiled pipeline is still to come.</summary>
    public bool Improves => _runners.Values.Any(runner => runner.IsOutdone || runner is { Making: not null, Pipeline.IsNone: false });

    /// <summary>Has what runs <paramref name="asked"/> there or on its way, waited for if <paramref name="now"/>. One that cannot be made is refused
    /// (<see cref="SurfaceShader3D.Refuse"/>).</summary>
    /// <param name="improves">Whether pipelines are made again once their shaders are optimised.</param>
    public void Make(IReadOnlyList<SurfaceShader3D> asked, bool now, bool improves)
    {
        foreach (var shader in asked)
            if (!_runners.ContainsKey(shader.Number))
                _runners.Add(shader.Number, new Runner(shader, shaders.Optimise(KeyOf(shader), [VariantOf(name, shader)], KeptWithin)));
        List<Runner>? refused = null;
        foreach (var runner in _runners.Values)
        {
            string? problem;
            try
            {
                problem = Continue(runner, now, improves);
            }
            catch (RhiException refusal)
            {
                problem = ShaderLibrary3D.ErrorsIn(refusal.Diagnostics);
            }
            if (problem is null) continue;
            Refuse(runner.Shader, problem);
            (refused ??= []).Add(runner);
        }
        if (refused is null) return;
        foreach (var runner in refused) LetGo(runner);
    }

    /// <summary>Has a shader the language takes and this device does not drawn no more, and says why.</summary>
    public void Refuse(SurfaceShader3D shader, string problem)
    {
        if (shader.Problem is null) Log.Error($"{shader.Name}{SurfaceShader3D.Extension}: {device.Backend}: {problem}");
        shader.Refuse($"{device.Backend}: {problem}");
    }

    /// <summary>A small shader is optimised about as soon as it is compiled at all.</summary>
    private static readonly TimeSpan KeptWithin = TimeSpan.FromMilliseconds(50);

    private string KeyOf(SurfaceShader3D shader) => $"{name} {shader.Number}";

    /// <returns>What keeps its pipeline from being made; null while nothing does.</returns>
    private string? Continue(Runner runner, bool now, bool improves)
    {
        if (runner.Making is null)
        {
            if (!runner.Pipeline.IsNone && !(improves && runner.IsOutdone)) return null;
            if (now) runner.Compiled.Usable.Wait();
            else if (!runner.Compiled.Usable.IsCompleted) return null;
            if (runner.Pipeline.IsNone && runner.Compiled.Problem is { } problem) return problem;
            runner.IsOptimised = runner.Compiled.IsOptimised;
            var made = setup(ShaderLibrary3D.Surfaces([runner.Shader]), runner.IsOptimised ? HlslOptimization.Full : HlslOptimization.FastCompile);
            runner.MadeOf = made.Shader;
            runner.Making = device.BeginPipeline(made, BackgroundWork.Awaited);
        }
        if (!now && !runner.Making.IsReady) return null;
        var pipeline = Finish(runner);
        device.Replace(ref runner.Pipeline, pipeline);
        _ready.Add(runner.Shader.Number);
        return null;
    }

    private Pipeline Finish(Runner runner)
    {
        var making = runner.Making!;
        runner.Making = null;
        try
        {
            // One that opens in steps has the frames go on meanwhile.
            while (!making.IsReady && WorkInTurns.Pause()) { }
            return making.Finish();
        }
        finally
        {
            device.Destroy(runner.MadeOf);
            runner.MadeOf = default;
        }
    }

    /// <summary>Lets go of what runs shaders that nothing uses any more.</summary>
    public void LetGoUnless(Func<int, bool> isUsed)
    {
        foreach (var runner in _runners.Values.Where(runner => !isUsed(runner.Shader.Number)).ToArray()) LetGo(runner);
    }

    private void LetGo(Runner runner)
    {
        if (runner.Making is not null) device.Destroy(Finish(runner));
        if (!runner.Pipeline.IsNone) device.Destroy(runner.Pipeline);
        _runners.Remove(runner.Shader.Number);
        _ready.Remove(runner.Shader.Number);
        shaders.Forget(KeyOf(runner.Shader), VariantOf(name, runner.Shader));
    }

    public int Count => _runners.Count;

    /// <summary>What runs the shaders of these numbers, for the pass to draw with.</summary>
    public IEnumerable<Pipeline> Of(HashSet<int> numbers) => _runners.Values.Where(runner => numbers.Contains(runner.Shader.Number) && !runner.Pipeline.IsNone).Select(runner => runner.Pipeline);

    public void Dispose()
    {
        foreach (var runner in _runners.Values.ToArray()) LetGo(runner);
        device.Destroy(Untouched1x1);
    }
}
