// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The passes that leave out the holes of alpha-tested surfaces as they write their depth (holes.fxs).</summary>
internal enum CutOutPass3D
{
    /// <summary>The frame's own depth, the light's shadow, a toon outline's hull and a toon character's own shadow.</summary>
    Prepass, Shadow, Outline, OwnShadow,
}

/// <summary>
/// Those passes for the custom surface shaders that write ALPHA, which says where the holes of an alpha-tested surface are. One draw draws the surfaces of every
/// material, and so all of these shaders are compiled into each pass, beside the frames; a material is drawn with such a shader once its holes are too.
/// </summary>
/// <param name="variantOf">What a device compiles for a pass, given the shaders told as custom-surfaces.fxs says them (<see cref="ShaderLibrary3D.Surfaces"/>).</param>
/// <param name="setupOf">Its pipeline.</param>
internal sealed class CutOuts3D(Device device, ShaderLibrary3D shaders, Func<CutOutPass3D, string, ShaderLibrary3D.Variant> variantOf, Func<CutOutPass3D, string, HlslOptimization, PipelineSetup> setupOf)
    : IDisposable
{
    private static readonly CutOutPass3D[] Everywhere = [CutOutPass3D.Prepass, CutOutPass3D.Shadow], WithToon = [.. Everywhere, CutOutPass3D.Outline, CutOutPass3D.OwnShadow];

    /// <summary>The passes there are for: toon surfaces have more.</summary>
    public static IReadOnlyList<CutOutPass3D> PassesWith(bool toon) => toon ? WithToon : Everywhere;

    /// <summary>The passes for some shaders.</summary>
    private sealed class Passes(IReadOnlyList<SurfaceShader3D> shaders, CutOutPass3D[] kinds, string told, string key, ShaderLibrary3D.Optimised compiled)
    {
        public readonly IReadOnlyList<SurfaceShader3D> Shaders = shaders;
        public readonly HashSet<int> Numbers = [.. shaders.Select(shader => shader.Number)];
        public readonly CutOutPass3D[] Kinds = kinds;
        public readonly string Told = told, Key = key;
        public readonly ShaderLibrary3D.Optimised Compiled = compiled;
        public readonly List<BegunPipeline> Making = [];
        public readonly List<Pipeline> Made = [];
        public bool IsOptimised;
        public bool IsMade => Made.Count == Kinds.Length;

        /// <summary>What keeps them from being made, together.</summary>
        public string? Problem;

        /// <summary>Whether they are what <paramref name="asked"/> needs. Those that cannot be made may be without one that is asked for no more.</summary>
        public bool Suits(IReadOnlyList<SurfaceShader3D> asked, bool hasToon) =>
            (!hasToon || Kinds.Length == WithToon.Length) && asked.All(shader => Numbers.Contains(shader.Number)) && (Problem is null || asked.Count == Numbers.Count);
    }

    private static readonly HashSet<int> None = [];
    private Passes? _drawn, _next;

    /// <summary>The numbers of the shaders whose holes the passes leave out now.</summary>
    public IReadOnlySet<int> Runs => _drawn is { IsMade: true } ? _drawn.Numbers : None;

    /// <summary>The numbers of the shaders there is nothing to wait for: those, or those that cannot be compiled together, whose surfaces have their
    /// materials' own holes.</summary>
    public IReadOnlySet<int> Settled => _drawn?.Numbers ?? None;

    public bool HasSettled(IReadOnlyList<SurfaceShader3D> asked)
    {
        foreach (var shader in asked)
            if (!Settled.Contains(shader.Number)) return false;
        return true;
    }

    /// <summary>What a pass is drawn with: its own pipeline while there is one, else <paramref name="plain"/>.</summary>
    public Pipeline For(CutOutPass3D pass, Pipeline plain) => _drawn is { IsMade: true } drawn && Array.IndexOf(drawn.Kinds, pass) is >= 0 and var at ? drawn.Made[at] : plain;

    /// <summary>Whether better compiled ones are still to come.</summary>
    public bool Improves => _next is not null || IsOutdone;
    private bool IsOutdone => _drawn is { IsMade: true, IsOptimised: false, Compiled.IsOptimised: true };

    private ShaderLibrary3D.Variant[] VariantsOf(string told, CutOutPass3D[] kinds) => [.. kinds.Select(kind => variantOf(kind, told))];

    /// <summary>Has the passes for <paramref name="asked"/> there or on their way, waited for if <paramref name="now"/>.</summary>
    /// <param name="hasToon">Whether toon surfaces are drawn, which have passes more.</param>
    /// <param name="improves">Whether they are made again once their shaders are optimised.</param>
    /// <param name="standsAlone">Whether a shader is known to compile by itself: one that does not is refused elsewhere, and asked for no more.</param>
    public void Make(IReadOnlyList<SurfaceShader3D> asked, bool hasToon, bool now, bool improves, Func<SurfaceShader3D, bool> standsAlone)
    {
        if (asked.Count == 0)
        {
            LetGo(ref _next);
            LetGo(ref _drawn);
            return;
        }
        if (_next?.Suits(asked, hasToon) == false) LetGo(ref _next);
        if (_next is null && _drawn?.Suits(asked, hasToon) != true) _next = Begin(asked, hasToon ? WithToon : Everywhere);
        if (_next is null && improves && IsOutdone) _next = Begin(_drawn!.Shaders, _drawn.Kinds);
        if (_next is null) return;
        try
        {
            _next.Problem ??= Continue(_next, now);
        }
        catch (RhiException refusal)
        {
            _next.Problem = ShaderLibrary3D.ErrorsIn(refusal.Diagnostics);
        }
        if (_next.Problem is { } problem)
        {
            if (!asked.All(standsAlone)) return;
            Log.Error($"the holes of {string.Join(", ", _next.Shaders.Select(shader => shader.Name + SurfaceShader3D.Extension))} cannot be drawn together, and are their materials' own: {device.Backend}: {problem}");
        }
        else if (!_next.IsMade) return;
        var before = _drawn;
        (_drawn, _next) = (_next, null);
        LetGo(ref before);
    }

    private Passes Begin(IReadOnlyList<SurfaceShader3D> asked, CutOutPass3D[] kinds)
    {
        var told = ShaderLibrary3D.Surfaces(asked);
        var key = $"holes {kinds.Length} {string.Join(' ', asked.Select(shader => shader.Number))}";
        return new Passes([.. asked], kinds, told, key, shaders.Optimise(key, VariantsOf(told, kinds), ShaderRunners3D.KeptWithin));
    }

    /// <returns>What keeps them from being made; null while nothing does.</returns>
    private string? Continue(Passes passes, bool now)
    {
        if (now) WorkInTurns.Await(passes.Compiled.Usable);
        else if (!passes.Compiled.Usable.IsCompleted) return null;
        if (passes.Compiled.Problem is { } problem) return problem;
        if (passes.Making.Count == 0)
        {
            passes.IsOptimised = passes.Compiled.IsOptimised;
            foreach (var kind in passes.Kinds)
            {
                var setup = setupOf(kind, passes.Told, passes.IsOptimised ? HlslOptimization.Full : HlslOptimization.FastCompile);
                passes.Making.Add(new BegunPipeline(setup.Shader, device.BeginPipeline(setup, BackgroundWork.Awaited)));
            }
        }
        if (now || passes.Making.TrueForAll(making => making.IsReady)) Finish(passes);
        return null;
    }

    private void Finish(Passes passes)
    {
        while (passes.Making.Count > 0)
        {
            var making = passes.Making[0];
            passes.Making.RemoveAt(0);
            try
            {
                // One that opens in steps has the frames go on meanwhile.
                WorkInTurns.PauseUntil(() => making.IsReady);
                passes.Made.Add(making.Finish());
            }
            finally
            {
                device.Destroy(making.Shader);
            }
        }
    }

    private void LetGo(ref Passes? passes)
    {
        if (passes is not { } gone) return;
        passes = null;
        while (gone.Making.Count > 0)
        {
            try
            {
                Finish(gone);
            }
            catch (RhiException)
            {
                // One that cannot be made is not there to be let go of.
            }
        }
        foreach (var pipeline in gone.Made) device.Destroy(pipeline);
        // The better compiled ones of the same shaders are known by the same key.
        if (_drawn?.Key == gone.Key || _next?.Key == gone.Key) return;
        foreach (var variant in VariantsOf(gone.Told, gone.Kinds)) shaders.Forget(gone.Key, variant);
    }

    public void Dispose()
    {
        LetGo(ref _next);
        LetGo(ref _drawn);
    }
}
