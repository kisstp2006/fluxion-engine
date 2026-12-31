// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What this thing alone has otherwise than the materials that it wears, which others may wear too: one lamp of ten glows, one crate of a hundred is red. A script or a
/// track of a timeline may change it at any time. <code>lamp.Add(new MaterialValues3D { EmissionLuminance = 4000 });</code></summary>
[Component(Name = "MaterialValues3D", SnakeCaseFields = true)]
[GraphNode("Material values", "Drawing", Icon = "paper", Words = "colour glow flash own surface")]
public struct MaterialValues3D
{
    /// <summary>Times the colour of its materials, and times how much of them is seen where they are blended.</summary>
    [SavedAs("color")] public Color Tint = Color.White;
    /// <summary>Times the light that its materials give out: 0 for none of it.</summary>
    [Usual(0, 4)] public float EmissionScale = 1;
    /// <summary>The colour of the light that it gives out besides.</summary>
    [SavedAs("emission")] public Color EmissionColor = Color.White;
    /// <summary>How bright that light is where its colour is white: a screen has 300, the glass of a lamp many thousands.</summary>
    [Usual(0, 20_000, IsCurved = true), Unit("cd/m²")] public float EmissionLuminance;
    /// <summary>Values for the shader of its materials, by the names that the shader has for them.</summary>
    public NamedValues Values;

    public MaterialValues3D() { }
}
