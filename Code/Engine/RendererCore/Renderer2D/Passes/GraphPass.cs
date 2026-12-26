// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer2D;

/// <summary>Picture passes made of nodes, <c>.graphpass</c>: a camera names one as it names a <c>.matpass</c>.</summary>
public static class GraphPass
{
    public const string Extension = ".graphpass";

    /// <summary>What such a graph is made into. Its place is counted from the foot of the picture, as MaterialX's are.</summary>
    public static GraphTarget Target { get; } = new(Extension, PassShader.Kind, PicturePass.Extension)
    {
        // Before the tone there is light in the picture, and no colours yet.
        IsEncoded = static end => end?.Input("at")?.Text is null or "after_tone",
        InPixels = new Dictionary<GivenValue, string> { [GivenValue.Place] = Place, [GivenValue.Position] = "vec3(VIEW_UV.x, 1.0 - VIEW_UV.y, 0.0)", [GivenValue.Time] = "TIME" },
    };

    private const string Place = "vec2(VIEW_UV.x, 1.0 - VIEW_UV.y)";
}

internal sealed class GraphPassFiles : GraphFiles
{
    protected override GraphTarget Target => GraphPass.Target;
}
