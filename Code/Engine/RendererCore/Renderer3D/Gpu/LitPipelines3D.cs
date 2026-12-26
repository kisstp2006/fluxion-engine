// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// The pipelines the lit passes draw with, for the material extensions and custom surfaces there are. A driver takes tens of
/// milliseconds for each, so a new set is made on other threads beside the frames, which draw with the last until all of the
/// new are there and take its place in one frame. What of the last set, <c>before</c>, is still right is taken over from it.
/// </summary>
internal sealed class LitPipelines3D(Device device, MaterialFeatures features, int surfacesRevision, ShaderLibrary3D.Optimised shaders, LitPipelines3D? before)
    : IDisposable
{
    /// <summary>A shading without the code for what few frames have, and with it. Made together, so that neither is waited
    /// for in the middle of a game.</summary>
    public struct Shading
    {
        public Pipeline Usual, WithExtras;
        public readonly bool IsNone => Usual.IsNone;
        public readonly Pipeline For(bool extras) => extras ? WithExtras : Usual;
    }

    /// <summary>The shading of the surfaces whose materials have no extension, of those OpenPBR draws with no more than its
    /// base, and of the rest, each where there may be any: the same picture as one shading of all, drawn faster.</summary>
    public Shading Plain, OpenBase, Extended;
    /// <summary>What is drawn after the opaque surfaces, sorted or weighted; none until a mesh is.</summary>
    public Pipeline Transparent, Accumulate, Reveal;
    /// <summary>The toon surfaces' outlines and own shadows; none until a material is toon.</summary>
    public Pipeline OutlinePrepass, Outline, OwnShadow;

    private readonly List<(PipelineInMaking Making, Shader Shader, Action<Pipeline> Use)> _making = [];

    /// <summary>The material extensions these draw.</summary>
    public MaterialFeatures Features => features;
    /// <summary>How many times the custom surface shaders of what is drawn after the opaque surfaces had changed when these were made.</summary>
    public int SurfacesRevision => surfacesRevision;
    /// <summary>The custom surface shaders in what is drawn after the opaque surfaces, which run their own before (<see cref="CustomSurfaces3D"/>).</summary>
    public required IReadOnlyList<SurfaceShader3D> Surfaces { get; init; }
    /// <summary>How well Direct3D 11's shaders are optimised: quickly compiled until the optimised are there
    /// (<see cref="ShaderLibrary3D.Optimised"/>).</summary>
    public HlslOptimization Optimization { get; } = shaders.IsOptimised ? HlslOptimization.Full : HlslOptimization.FastCompile;
    /// <summary>Whether the optimised shaders have come since these were made.</summary>
    public bool Outdone => Optimization != HlslOptimization.Full && shaders.IsOptimised;

    /// <summary>The last set where its pipelines are compiled as well as these; else null, and all are made again.</summary>
    public LitPipelines3D? Kept => before is not null && before.Optimization == Optimization ? before : null;
    /// <summary><see cref="Kept"/> where it also draws the same opaque materials, which have their custom surface shaders run before.</summary>
    public LitPipelines3D? KeptOpaque => Kept is { } kept && ((kept.Features ^ Features) & ~MaterialFeatures.Custom) == 0 ? kept : null;

    /// <summary>Whether all are made, so that <see cref="Finish"/> returns at once.</summary>
    public bool IsReady => _making.TrueForAll(part => part.Making.IsReady);

    /// <summary>Has a pipeline made on another thread, and given to <paramref name="use"/> with the rest; its shader is let go
    /// then.</summary>
    public void Begin(PipelineSetup setup, Action<Pipeline> use) => _making.Add((device.BeginPipeline(setup, BackgroundWork.Awaited), setup.Shader, use));

    /// <summary>Waits for those not made yet, and puts these in the last set's place, which is let go.</summary>
    public void Finish()
    {
        EndMaking();
        if (Kept is { } kept)
        {
            Take(ref Plain.Usual, ref kept.Plain.Usual);
            Take(ref Plain.WithExtras, ref kept.Plain.WithExtras);
            Take(ref OpenBase.Usual, ref kept.OpenBase.Usual);
            Take(ref OpenBase.WithExtras, ref kept.OpenBase.WithExtras);
            Take(ref OutlinePrepass, ref kept.OutlinePrepass);
            Take(ref OwnShadow, ref kept.OwnShadow);
        }
        if (KeptOpaque is { } whole)
        {
            Take(ref Extended.Usual, ref whole.Extended.Usual);
            Take(ref Extended.WithExtras, ref whole.Extended.WithExtras);
            Take(ref Outline, ref whole.Outline);
        }
        before?.Dispose();
        before = null;
    }

    private static void Take(ref Pipeline mine, ref Pipeline earlier)
    {
        if (mine.IsNone) (mine, earlier) = (earlier, default);
    }

    private void EndMaking()
    {
        while (_making.Count > 0)
        {
            var (making, shader, use) = _making[^1];
            _making.RemoveAt(_making.Count - 1);
            // One that opens in steps has the frames go on meanwhile.
            while (!making.IsReady && WorkInTurns.Pause()) { }
            use(making.Finish());
            device.Destroy(shader);
        }
    }

    public void Dispose()
    {
        EndMaking();
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)
                 [Plain.Usual, Plain.WithExtras, OpenBase.Usual, OpenBase.WithExtras, Extended.Usual, Extended.WithExtras,
                  Transparent, Accumulate, Reveal, OutlinePrepass, Outline, OwnShadow])
            if (!pipeline.IsNone) device.Destroy(pipeline);
    }
}
