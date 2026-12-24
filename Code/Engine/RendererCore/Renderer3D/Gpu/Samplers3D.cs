// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>How the renderer's own pictures are sampled. Each ends at its edges, but <see cref="Repeated"/>.</summary>
internal static class Samplers3D
{
    /// <summary>The nearest texel of the nearest level.</summary>
    public static SamplerDesc Nearest => new() { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, MipFilter = MipFilter.Nearest };

    /// <summary>Between the texels of the nearest level.</summary>
    public static SamplerDesc Linear => new() { MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Nearest };

    /// <summary>Between the texels and between the levels.</summary>
    public static SamplerDesc Trilinear => new() { MinFilter = Filter.Linear, MagFilter = Filter.Linear, MipFilter = MipFilter.Linear };

    /// <summary>The nearest texel of a picture's first level alone.</summary>
    public static SamplerDesc NearestOfFirst => new() { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest };

    /// <summary>Between the texels of a picture's first level alone.</summary>
    public static SamplerDesc LinearOfFirst => new() { MinFilter = Filter.Linear, MagFilter = Filter.Linear };

    /// <summary>Between the texels of a picture's first level alone, over and over past its edges.</summary>
    public static SamplerDesc Repeated =>
        new() { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Repeat, WrapV = Wrap.Repeat, WrapW = Wrap.Repeat };
}
