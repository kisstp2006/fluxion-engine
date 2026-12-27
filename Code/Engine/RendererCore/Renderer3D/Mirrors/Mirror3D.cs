// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>A flat mirror beside a <c>Transform3D</c>: a pane of glass in its x and y, seen from the side its z points to, that shows the
/// world as it is mirrored in it, drawn for whoever looks into it, and for each eye of a headset on its own, so that what it shows is as
/// deep as what stands before it. Each mirror in sight draws the world once more for each eye that sees it, and only what shows in the part
/// of the glass that is seen; one that nobody sees draws nothing. A mirror seen in a mirror, or in the picture of a
/// <see cref="RenderView3D"/>, is left out there, and so is every mirror for a camera without perspective.</summary>
[Component(Name = "Mirror3D", SnakeCaseFields = true)]
public struct Mirror3D
{
    /// <summary>How wide and how high the glass is, before its transform's scale.</summary>
    [Handle(HandleShape.Width), Unit("m")] public float Width = 1;
    [Handle(HandleShape.Height), Unit("m")] public float Height = 1;
    /// <summary>How many pixels high the picture of what the glass shows is, and as many times as wide as the glass is: all of them are on
    /// the part of it that is seen. More is finer from nearby and takes longer to draw.</summary>
    [Unit("px")] public uint PixelsHigh = 1024;
    /// <summary>The render layers it shows, whichever its viewer's camera draws.</summary>
    [LayersOf(Core.Project.LayerKind.Render3D)] public uint Layers = uint.MaxValue;
    /// <summary>How far from its viewer's place in it what it shows ends, or nought for as far as the viewer's camera sees.</summary>
    [Unit("m")] public float Reach;
    /// <summary>How much of each colour the glass throws back.</summary>
    [Handle(HandleShape.Color)] public Color Tint = Color.White;
    /// <summary>Whether there is glass: without it nothing is drawn of it or for it.</summary>
    [SavedAs("active")] public bool Enabled = true;

    public Mirror3D() { }

    public static Mirror3D Of(float width, float height) => new() { Width = width, Height = height };
}

/// <summary>Where the world is drawn from in place of a camera of its own: how a viewer sees it through a mirror's glass.</summary>
/// <param name="Lens">How it sees, its near plane the glass.</param>
/// <param name="Placed">The viewer mirrored in the glass, looking straight out of it.</param>
/// <param name="Angles">The edges of the part of the glass that is seen, from there.</param>
/// <param name="Viewer">The camera's entity, whose exposure the picture has.</param>
internal readonly record struct MirroredCamera3D(Camera3D Lens, Core.Spatial.Transform3D Placed, FieldOfView3D Angles, Core.World.Entity Viewer);
