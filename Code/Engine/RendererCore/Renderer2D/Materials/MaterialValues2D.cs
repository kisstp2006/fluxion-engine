// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>What this sprite, text or map of tiles alone has otherwise than the material that it wears, which others may wear too: one that is hit flashes white, one of many has another
/// value of their shader. It needs no material for the first. A script or a track of a timeline may change it at any time.
/// <code>enemy.Add(new MaterialValues2D { Cover = Color.White });</code></summary>
[Component(Name = "MaterialValues2D", SnakeCaseFields = true)]
[GraphNode("Material values 2D", "Drawing", Icon = "paper", Words = "flash hit cover colour own")]
public struct MaterialValues2D
{
    /// <summary>A colour laid over all that is seen of it, whose alpha says how much of it is covered: 1 for a flash that shows nothing but its shape, 0 for none.</summary>
    public Color Cover = new(1, 1, 1, 0);
    /// <summary>Values for the shader of its material, by the names that the shader has for them.</summary>
    public NamedValues Values;

    public MaterialValues2D() { }

    /// <summary>Whether anything of it is otherwise.</summary>
    internal readonly bool IsAnything
    {
        get
        {
            if (Cover.A > 0) return true;
            for (var at = 0; at < NamedValues.Most; at++)
                if (!Values[at].Name.IsNone) return true;
            return false;
        }
    }
}
