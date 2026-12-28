// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A pipeline that was begun: made on another thread, or there already.</summary>
/// <param name="Shader">What it is made of, let go once it is there.</param>
internal readonly record struct BegunPipeline(Shader Shader, PipelineInMaking? Making, Pipeline Made = default)
{
    /// <summary>One begun on another thread, of a shader made for it alone.</summary>
    public static BegunPipeline Begin(Device device, PipelineSetup setup)
    {
        try
        {
            return new(setup.Shader, device.BeginPipeline(setup, BackgroundWork.Awaited));
        }
        catch (RhiException)
        {
            device.Destroy(setup.Shader);
            throw;
        }
    }

    public bool IsReady => Making?.IsReady ?? true;

    /// <summary>It, waited for, for who has it nowhere else any more; its shader is let go of.</summary>
    public Pipeline Take(Device device)
    {
        var begun = this;
        try
        {
            // One that opens in steps has the frames go on meanwhile.
            WorkInTurns.PauseUntil(() => begun.IsReady);
        }
        catch (WorkGivenUpException)
        {
            LetGo(device);
            throw;
        }
        try
        {
            return Making?.Finish() ?? Made;
        }
        finally
        {
            device.Destroy(Shader);
        }
    }

    /// <summary>Lets go of it, made or not, and of its shader.</summary>
    public void LetGo(Device device)
    {
        device.Destroy(Making?.FinishOrNone() ?? Made);
        device.Destroy(Shader);
    }
}

/// <summary>
/// What runs custom surface shaders in a pass of their own: a small pipeline for each. So a shader that is new or changed is there in a moment, costs the
/// others nothing, and one that a graphics interface refuses keeps no other from being drawn. They are made on other threads beside the frames, which go on
/// with what there is.
/// </summary>
/// <param name="name">The pass that runs one, for this device's way of drawing.</param>
/// <param name="told">A shader as the pass compiles it in.</param>
/// <param name="begin">The pipeline of a shader so told, begun.</param>
internal class ShaderRunners3D(Device device, ShaderLibrary3D shaders, string name, Func<SurfaceShader3D, string> told, Func<string, HlslOptimization, BegunPipeline> begin) : IDisposable
{
    /// <summary>One shader's pipeline, and the next one of it on its way.</summary>
    private sealed class Runner(SurfaceShader3D shader, ShaderLibrary3D.Optimised compiled)
    {
        public readonly SurfaceShader3D Shader = shader;
        public readonly ShaderLibrary3D.Optimised Compiled = compiled;
        public BegunPipeline? Making;
        public Pipeline Pipeline;
        /// <summary>Whether the pipeline there is, or the one on its way, is of the optimised shader.</summary>
        public bool IsOptimised;
        public bool IsOutdone => !IsOptimised && Compiled.IsOptimised;
    }

    private readonly Dictionary<int, Runner> _runners = [];
    private readonly HashSet<int> _ready = [];

    /// <summary>The numbers of the shaders that can be run now.</summary>
    public IReadOnlySet<int> Ready => _ready;

    /// <summary>What a device compiles to run one.</summary>
    public ShaderLibrary3D.Variant VariantOf(SurfaceShader3D shader) => new(name, Surfaces: told(shader));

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
                _runners.Add(shader.Number, new Runner(shader, shaders.Optimise(KeyOf(shader), [VariantOf(shader)], KeptWithin)));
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
    internal static readonly TimeSpan KeptWithin = TimeSpan.FromMilliseconds(50);

    private string KeyOf(SurfaceShader3D shader) => $"{name} {shader.Number}";

    /// <returns>What keeps its pipeline from being made; null while nothing does.</returns>
    private string? Continue(Runner runner, bool now, bool improves)
    {
        if (runner.Making is null)
        {
            if (!runner.Pipeline.IsNone && !(improves && runner.IsOutdone)) return null;
            if (now) WorkInTurns.Await(runner.Compiled.Usable);
            else if (!runner.Compiled.Usable.IsCompleted) return null;
            if (runner.Pipeline.IsNone && runner.Compiled.Problem is { } problem) return problem;
            runner.IsOptimised = runner.Compiled.IsOptimised;
            runner.Making = begin(told(runner.Shader), runner.IsOptimised ? HlslOptimization.Full : HlslOptimization.FastCompile);
        }
        if (!now && !runner.Making.Value.IsReady) return null;
        // Taken from the runner first, as a frame meanwhile may come by here too.
        var making = runner.Making.Value;
        runner.Making = null;
        var pipeline = making.Take(device);
        device.Replace(ref runner.Pipeline, pipeline);
        _ready.Add(runner.Shader.Number);
        return null;
    }

    /// <summary>Lets go of what runs shaders that nothing uses any more.</summary>
    public void LetGoUnless(Func<int, bool> isUsed)
    {
        foreach (var runner in _runners.Values.Where(runner => !isUsed(runner.Shader.Number)).ToArray()) LetGo(runner);
    }

    private void LetGo(Runner runner)
    {
        runner.Making?.LetGo(device);
        if (!runner.Pipeline.IsNone) device.Destroy(runner.Pipeline);
        _runners.Remove(runner.Shader.Number);
        _ready.Remove(runner.Shader.Number);
        shaders.Forget(KeyOf(runner.Shader), VariantOf(runner.Shader));
    }

    public int Count => _runners.Count;

    /// <summary>What runs the shader of this number; none while it is not there.</summary>
    public Pipeline Of(int number) => _runners.TryGetValue(number, out var runner) ? runner.Pipeline : default;

    /// <summary>What runs the shaders of these numbers, for the pass to draw with.</summary>
    public IEnumerable<Pipeline> Of(HashSet<int> numbers) => _runners.Values.Where(runner => numbers.Contains(runner.Shader.Number) && !runner.Pipeline.IsNone).Select(runner => runner.Pipeline);

    public virtual void Dispose()
    {
        foreach (var runner in _runners.Values.ToArray()) LetGo(runner);
    }
}
