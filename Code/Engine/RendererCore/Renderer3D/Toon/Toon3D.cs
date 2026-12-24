// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>That the entity it is on is the root of a toon character, whose toon surfaces (<see cref="ToonSurface"/>)
/// under it take its extras: its face's light shaped round its head's ellipsoid, in the space of its head bone, with
/// its front +z and its top +y; and its own sharp shadow from its main light, drawn over a sphere round it as tall as
/// it is, which its face does not cast, so that on its face it is its hair's shadow. Import puts one on each VRM
/// avatar.</summary>
[Component(Name = "ToonCharacter3D", SnakeCaseFields = true)]
public struct ToonCharacter3D
{
    /// <summary>Its head bone; none for a character without one, whose face is lit as its normals say.</summary>
    public EntityId Head;
    /// <summary>The middle of its head's ellipsoid, its turn and its half sizes, in the head bone's space.</summary>
    public Vector3 HeadCenter;
    public Quaternion HeadRotation = Quaternion.Identity;
    public Vector3 HeadRadii = new(0.09f, 0.11f, 0.1f);
    /// <summary>How tall it is, in metres from its root up, for its own shadow.</summary>
    public float Height = 1.7f;
    public bool OwnShadow = true;

    public ToonCharacter3D() { }
}

/// <summary>A toon character's own lights, beside its <see cref="ToonCharacter3D"/>: a key light with its own sharp
/// shadow, a rim light from behind and a fill from everywhere, which take the place of the scene's light on it as far
/// as <see cref="Override"/> says. Their ways are toward the light, in the camera's space (x right, y up, z toward the
/// eye) where <see cref="FollowCamera"/>, else in the world's.</summary>
[Component(Name = "CharacterLightRig3D", SnakeCaseFields = true)]
public struct CharacterLightRig3D
{
    /// <summary>From nought, the scene's light alone, to one, the rig's alone.</summary>
    public float Override = 1;
    public bool FollowCamera = true;
    public Vector3 KeyDirection = new(0.5f, 0.6f, 0.62f);
    public Color KeyColor = Color.White;
    /// <summary>Lux.</summary>
    public float KeyIlluminance = 1000;
    public Vector3 RimDirection = new(-0.6f, 0.3f, -0.74f);
    public Color RimColor = Color.White;
    public float RimIlluminance = 600;
    public Color FillColor = Color.White;
    /// <summary>Nits: the light from everywhere it takes.</summary>
    public float FillIntensity = 120;

    public CharacterLightRig3D() { }
}

/// <summary>How the world's toon surfaces are lit and drawn, on one entity of the world: the light stepped into bands
/// of <see cref="Bands"/> stops, as anime paints a room lit by a lamp; kept over <see cref="Floor"/> once exposed, so
/// that a dark scene's characters stay readable; their own tone curve; and the line art drawn over them from the
/// prepass. A world without one takes these defaults.</summary>
[Component(Name = "ToonLighting3D", SnakeCaseFields = true)]
public struct ToonLighting3D
{
    /// <summary>The stops a band of light spans; nought for none.</summary>
    public float Bands;
    /// <summary>The least light a toon surface shows once exposed, a share of white; nought for none.</summary>
    public float Floor = 0.03f;
    /// <summary>Whether toon surfaces take <see cref="Tonemap"/> in place of the world's curve.</summary>
    public bool OwnTonemap = true;
    public Tonemap3D Tonemap = Tonemap3D.Neutral;
    public bool LineArt = true;
    /// <summary>The line's width in pixels a metre away, narrower further, and the widest it is drawn.</summary>
    public float LineWidth = 1.5f;
    [SavedAs("line_widest")] public float MaxLineWidth = 2;
    /// <summary>The share of the depth something nearer must be in front by to make a line.</summary>
    public float LineDepth = 0.04f;
    /// <summary>The turn between two normals that makes a crease's line, one less its cosine; nought for none.</summary>
    public float LineCrease = 0.35f;
    /// <summary>How far the line darkens what it is drawn over, from nought to one, and its colour as the screen shows
    /// it.</summary>
    public float LineStrength = 0.85f;
    public Color LineColor = new(0.08f, 0.05f, 0.05f);

    public ToonLighting3D() { }
}
