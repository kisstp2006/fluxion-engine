// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Core.Scripting;

namespace Fluxion.Renderer3D;

/// <summary>How the lit passes filter a shadow's edge: two by two texels smoothed (sharp), a disc as wide as the
/// light's size makes it where it falls (percentage closer soft shadows), or by the moments the fog and what lets light
/// through read (soft, and never a bias to tune).</summary>
public enum ShadowFilter3D : byte { Hard, Soft, Moments }

/// <summary>Beside a light, the shadow it casts: of everything a <see cref="MeshInstance3D"/> with
/// <c>CastShadow</c> draws, from the light's place, its own size softening the shadow as it falls further from what
/// casts it. A sun's shadow reaches <see cref="MaxDistance"/> from the camera in <see cref="Cascades"/> views, each
/// twice as far as the last; a point or area light's is a cube's six views, a spot's one.</summary>
[Component(Name = "Shadow3D", SnakeCaseFields = true)]
public struct Shadow3D
{
    /// <summary>Whether it casts a shadow at all.</summary>
    [SavedAs("active")] public bool Enabled = true;
    /// <summary>How far a surface's point is moved toward the light before it is compared, in the shadow's texels.</summary>
    public float Bias = 1;
    /// <summary>How far it is moved along a surface that leans from the light, in texels: what keeps a grazing light
    /// off its own surface.</summary>
    public float NormalBias = 1.5f;
    /// <summary>How wide the edge is at least, in texels, however near what casts it is.</summary>
    public float Blur = 1;
    /// <summary>How much of the light the shadow takes away: at one all of it, at nought none.</summary>
    [Range(0, 1)] public float Strength = 1;
    /// <summary>How many times as wide the edge grows with distance as the light's size makes it: at nought it stays sharp.</summary>
    [Usual(0, 4)] public float Softness = 1;
    /// <summary>A sun's views, one to four: more keep the shadow sharp further away.</summary>
    [UsedBeside(typeof(DirectionalLight3D)), Range(1, 4)] public int Cascades = 4;
    /// <summary>How the views share the way to <see cref="MaxDistance"/>: at nought each is as deep as the next, at one each reaches as many
    /// times as far as the one before, which keeps the finest for what is near. Lower for a camera high above what it looks at.</summary>
    [UsedBeside(typeof(DirectionalLight3D)), Range(0, 1)] public float CascadeSplit = 0.75f;
    /// <summary>How far from the camera a sun's shadow reaches, in metres.</summary>
    [UsedBeside(typeof(DirectionalLight3D)), Unit("m")] public float MaxDistance = 150;
    /// <summary>How long a short ray toward the light through the frame's depth is, in metres, for the contact
    /// shadows the atlas is too coarse for: nought for none.</summary>
    [Unit("m")] public float ContactLength = 0.1f;

    public Shadow3D() { }
}
