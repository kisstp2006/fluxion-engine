// SPDX-License-Identifier: MIT OR Apache-2.0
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
    /// <summary>What is drawn after the opaque surfaces, sorted or weighted, by a shader with the code of all their materials; none until a mesh is.</summary>
    public Pipeline Transparent, Accumulate, Reveal;
    /// <summary>The shading of each kind of material drawn after the opaque surfaces (<see cref="MaterialTable.AfterKindOf"/>) with no more code than it asks for:
    /// the same picture as <see cref="Transparent"/>'s or <see cref="Accumulate"/>'s. A pane over the whole picture is lit in half the time so.</summary>
    private readonly Dictionary<MaterialFeatures, Shading> _afterOfKind = [];
    /// <summary>The toon surfaces' outlines and own shadows; none until a material is toon.</summary>
    public Pipeline OutlinePrepass, Outline, OwnShadow;
    /// <summary>What glass does to the lights' shadows (<see cref="ShadowGlass3D"/>); none until something is drawn after the opaque surfaces.</summary>
    public Pipeline ShadowGlass, ShadowGlassClear;

    private readonly List<(BegunPipeline Begun, Action<Pipeline> Use)> _making = [];

    /// <summary>The material extensions these draw.</summary>
    public MaterialFeatures Features => features;
    /// <summary>How many times the custom surface shaders of what is drawn after the opaque surfaces had changed when these were made.</summary>
    public int SurfacesRevision => surfacesRevision;
    /// <summary>The custom surface shaders in what is drawn after the opaque surfaces, which run their own before (<see cref="CustomSurfaces3D"/>).</summary>
    public required IReadOnlyList<SurfaceShader3D> Surfaces { get; init; }
    /// <summary>The kinds of material drawn after the opaque surfaces that have a shading of their own.</summary>
    public required IReadOnlyList<MaterialFeatures> AfterKinds { get; init; }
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
    public bool IsReady => _making.TrueForAll(part => part.Begun.IsReady);

    /// <summary>Has a pipeline made on another thread, and given to <paramref name="use"/> with the rest; its shader is let go
    /// then.</summary>
    public void Begin(PipelineSetup setup, Action<Pipeline> use) => _making.Add((BegunPipeline.Begin(device, setup), use));

    /// <summary>Has the shadings of <see cref="AfterKinds"/> made that the last set did not have; <paramref name="setup"/> says one of a kind, with the code for what
    /// few frames have or without.</summary>
    public void BeginAfterKinds(Func<MaterialFeatures, bool, PipelineSetup> setup)
    {
        foreach (var kind in AfterKinds)
        {
            if (Kept?._afterOfKind.ContainsKey(kind) == true) continue;
            Begin(setup(kind, false), made => _afterOfKind[kind] = _afterOfKind.GetValueOrDefault(kind) with { Usual = made });
            Begin(setup(kind, true), made => _afterOfKind[kind] = _afterOfKind.GetValueOrDefault(kind) with { WithExtras = made });
        }
    }

    /// <summary>What draws a material of <paramref name="kind"/> after the opaque surfaces; none where it has no shading of its own.</summary>
    public Pipeline AfterOf(MaterialFeatures kind, bool extras) => _afterOfKind.GetValueOrDefault(kind).For(extras);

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
            Take(ref ShadowGlass, ref kept.ShadowGlass);
            Take(ref ShadowGlassClear, ref kept.ShadowGlassClear);
            foreach (var kind in AfterKinds)
                if (kept._afterOfKind.Remove(kind, out var made)) _afterOfKind.TryAdd(kind, made);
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
            var (begun, use) = _making[^1];
            _making.RemoveAt(_making.Count - 1);
            use(begun.Take(device));
        }
    }

    public void Dispose()
    {
        foreach (var (begun, _) in _making) begun.LetGo(device);
        _making.Clear();
        foreach (var (usual, withExtras) in _afterOfKind.Values.Select(made => (made.Usual, made.WithExtras)))
        {
            if (!usual.IsNone) device.Destroy(usual);
            if (!withExtras.IsNone) device.Destroy(withExtras);
        }
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)
                 [Plain.Usual, Plain.WithExtras, OpenBase.Usual, OpenBase.WithExtras, Extended.Usual, Extended.WithExtras,
                  Transparent, Accumulate, Reveal, OutlinePrepass, Outline, OwnShadow, ShadowGlass, ShadowGlassClear])
            if (!pipeline.IsNone) device.Destroy(pipeline);
    }
}
