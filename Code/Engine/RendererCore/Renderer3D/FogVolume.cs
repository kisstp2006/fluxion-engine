// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>The shape a <see cref="FogVolume3D"/> fills.</summary>
public enum FogShape3D : byte
{
    Box,
    Ellipsoid,
}

/// <summary>Fog in a place of the 3D world, beside a <c>Transform3D</c>: mist in a hollow, smoke in a room, the glow of a
/// cloud of embers. It fills a box or an ellipsoid of <see cref="Size"/> along the transform's axes, thinning over the
/// last <see cref="EdgeFade"/> of the way to its edge, in clumps where <see cref="NoiseStrength"/> says, the clumps
/// drifting with <see cref="Wind"/>. It hides what is behind it as <see cref="Density"/> says, throws back the light
/// reaching it in <see cref="Color"/> (the light from everywhere, and the suns' and lamps' past their shadows by
/// <see cref="Scattering"/>), and gives off light of its own. Up to 32 are drawn, those within the environment's fog
/// distance of the camera.</summary>
[Component(Name = "FogVolume", SnakeCaseFields = true)]
public struct FogVolume3D
{
    /// <summary>Its whole size along its own axes, in metres, before its transform's scale.</summary>
    public Vector3 Size = new(4, 2, 4);
    public FogShape3D Shape;
    /// <summary>How much of the way a metre of it hides, where it is thickest.</summary>
    public float Density = 0.5f;
    /// <summary>How much of each colour of the light reaching it it throws back.</summary>
    public Color Color = new(0.75f, 0.78f, 0.82f);
    /// <summary>The light it gives off of its own, <see cref="EmissionIntensity"/> nits of this colour where it is too thick to
    /// see through.</summary>
    public Color EmissionColor = Color.Black;
    public float EmissionIntensity;
    /// <summary>The share of the way from its middle to its edge over which it thins to nothing.</summary>
    public float EdgeFade = 0.25f;
    /// <summary>How wide its clumps are, in metres.</summary>
    public float NoiseScale = 1.5f;
    /// <summary>How much of it is clumped: nought even, one clumps with nothing between them.</summary>
    public float NoiseStrength;
    /// <summary>How fast its clumps drift, in metres a second.</summary>
    public Vector3 Wind;
    /// <summary>How much of the suns' and lamps' light it throws back, against the light from everywhere's.</summary>
    public float Scattering = 1;

    public FogVolume3D() { }
}
