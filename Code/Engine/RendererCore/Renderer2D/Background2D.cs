// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>What is behind everything of a 2D world: the colour its picture is cleared to. Of several the one with the
/// highest <see cref="Priority"/> is seen, so that a level loaded over another brings its own.</summary>
[Component(Name = "Background2D", SnakeCaseFields = true)]
public struct Background2D
{
    public Color Color = Color.Black;
    public int Priority;

    public Background2D() { }
}
