// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer2D;

/// <summary>Materials of the 2D world made of nodes, <c>.graph2d</c>: a sprite, a text or a tile map wears one as it wears a <c>.mat2d</c>.</summary>
public static class Graph2D
{
    public const string Extension = ".graph2d";

    /// <summary>What such a graph is made into. Its place is counted from the foot of the thing, as MaterialX's are.</summary>
    public static GraphTarget Target { get; } = new(Extension, Shader2D.Kind, Material2D.Extension)
    {
        IsEncoded = static _ => true,
        InPixels = new Dictionary<GivenValue, string> { [GivenValue.Place] = Place, [GivenValue.Position] = Position, [GivenValue.Time] = "TIME" },
        InCorners = new Dictionary<GivenValue, string> { [GivenValue.Place] = Place, [GivenValue.Position] = Position, [GivenValue.Time] = "TIME" },
    };

    private const string Place = "vec2(BOX_UV.x, 1.0 - BOX_UV.y)", Position = "vec3(BOX_UV.x, 1.0 - BOX_UV.y, 0.0)";
}

internal sealed class Graph2DFiles : GraphFiles
{
    protected override GraphTarget Target => Graph2D.Target;
}
