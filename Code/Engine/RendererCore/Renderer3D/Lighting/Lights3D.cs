// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a point or spot light's <c>Intensity</c> is in: lumens, all it gives out, or candela, how bright it
/// looks straight on. An area light's is in lumens or in nits, how bright its face is.</summary>
public enum LightUnit3D : byte { Lumens, Candela, Nits }

/// <summary>An area light's shape: a rectangle <c>Width</c> by <c>Height</c>, a disc as wide, or a tube
/// <c>Width</c> long and <c>Height</c> across.</summary>
public enum AreaShape3D : byte { Rectangle, Disc, Tube }

/// <summary>Light from far away along the entity's -z, as the sun's: <see cref="Illuminance"/> lux on a surface facing
/// it, from a disc <see cref="AngularSize"/> radians across.</summary>
[Component(Name = "DirectionalLight3D", SnakeCaseFields = true)]
[GraphNode("Sun", "Drawing", Icon = "sun", Words = "light directional day")]
public struct DirectionalLight3D
{
    /// <summary>The sun's on a clear noon, in lux.</summary>
    public const float NoonIlluminance = 100_000;
    [Handle(HandleShape.Color), Kelvin] public Color Color = Color.White;
    /// <summary>Lux on a surface facing it: about 100 000 for the sun at noon, 10 000 for an overcast day.</summary>
    [Unit("lx"), Usual(0, 130_000, IsCurved = true)] public float Illuminance = NoonIlluminance;
    /// <summary>How wide it looks across, in radians: the sun is about half a degree.</summary>
    [Unit("°")] public float AngularSize = 0.00935f;
    /// <summary>How much of its light a surface gives back as a gloss: one as the surface's roughness and metal say.</summary>
    [Usual(0, 2)] public float Specular = 1;
    /// <summary>How much dust in the air it shows in the fog, its own beyond the fog's: as many times
    /// <see cref="Environment3D.DustDensity"/> as this. Nought for none.</summary>
    [Usual(0, 4)] public float Volumetric;
    /// <summary>Whether it moves fast, as a flashlight in a hand does: the fog it lights leans on fewer of the frames
    /// before, so its beam leaves no trail.</summary>
    public bool FastMoving;
    /// <summary>What it is in the world's <see cref="Sky3D"/>: the sun or the moon, drawn there as a disc, its
    /// <see cref="Illuminance"/> the light above the air (about 128 000 lux for the sun, 0.3 for a full moon) and its
    /// <see cref="Color"/> the colour of that light, the air giving it the rest.</summary>
    public CelestialBody3D Body;

    public DirectionalLight3D() { }

    public static DirectionalLight3D Sun(float illuminance = NoonIlluminance) => new() { Illuminance = illuminance };
}

/// <summary>Light from the entity's place every way, from a sphere <see cref="Radius"/> across, reaching
/// <see cref="Range"/>: <see cref="Intensity"/> in <see cref="Unit"/>. An IES profile shapes it, and a cookie tints it
/// round the light as a sphere's map.</summary>
[Component(Name = "PointLight3D", SnakeCaseFields = true)]
[GraphNode("Point light", "Drawing", Icon = "lightbulb", Words = "lamp bulb glow")]
public struct PointLight3D
{
    [Handle(HandleShape.Color), Kelvin] public Color Color = Color.White;
    /// <summary>800 lumens is a 60 W incandescent bulb's.</summary>
    [Unit("lm"), Usual(0, 10_000, IsCurved = true)] public float Intensity = 800;
    public LightUnit3D Unit = LightUnit3D.Lumens;
    /// <summary>How far it reaches, in metres: it fades to nothing on the way, as light does.</summary>
    [Handle(HandleShape.Range), Unit("m")] public float Range = 10;
    /// <summary>The bulb's radius, in metres: its gloss on a smooth surface is as wide.</summary>
    [Handle(HandleShape.Radius), Unit("m")] public float Radius = 0.02f;
    [Usual(0, 2)] public float Specular = 1;
    public Handle<IesProfile> Profile;
    public Handle<Picture> Cookie;
    /// <summary>Whether it fades out as the camera moves away from it.</summary>
    public bool DistanceFade;
    [Unit("m")] public float DistanceFadeBegin = 40;
    [Unit("m")] public float DistanceFadeLength = 10;
    /// <summary>How much dust in the air it shows in the fog, as <see cref="DirectionalLight3D.Volumetric"/> says.</summary>
    [Usual(0, 4)] public float Volumetric;
    /// <summary>Whether it moves fast, as a flashlight in a hand does: the fog it lights leans on fewer of the frames
    /// before, so its beam leaves no trail.</summary>
    public bool FastMoving;

    public PointLight3D() { }

    public static PointLight3D Of(float lumens, float range = 10) => new() { Intensity = lumens, Range = range };
}

/// <summary>A point light whose light is a cone along the entity's -z, <see cref="Angle"/> from its axis to its edge,
/// softening toward it over <see cref="Blend"/> of the cone, as Blender's spot does. Lumens are what a point light
/// would give out, as in Blender; a cookie is drawn across the cone.</summary>
[Component(Name = "SpotLight3D", SnakeCaseFields = true)]
[GraphNode("Spot light", "Drawing", Icon = "lightning", Words = "lamp torch cone")]
public struct SpotLight3D
{
    [Handle(HandleShape.Color), Kelvin] public Color Color = Color.White;
    [Unit("lm"), Usual(0, 10_000, IsCurved = true)] public float Intensity = 800;
    public LightUnit3D Unit = LightUnit3D.Lumens;
    [Handle(HandleShape.Range), Unit("m")] public float Range = 10;
    [Handle(HandleShape.Radius), Unit("m")] public float Radius = 0.02f;
    [Usual(0, 2)] public float Specular = 1;
    /// <summary>From the middle of the cone to its edge, in radians.</summary>
    [Handle(HandleShape.Cone), Unit("°"), Range(0, MathF.PI / 2)] public float Angle = MathF.PI / 4;
    /// <summary>How much of the cone, from its edge in, it softens over: nought a hard edge, one all of it.</summary>
    [Range(0, 1)] public float Blend = 0.15f;
    public Handle<IesProfile> Profile;
    public Handle<Picture> Cookie;
    public bool DistanceFade;
    [Unit("m")] public float DistanceFadeBegin = 40;
    [Unit("m")] public float DistanceFadeLength = 10;
    /// <summary>How much dust in the air it shows in the fog, as <see cref="DirectionalLight3D.Volumetric"/> says.</summary>
    [Usual(0, 4)] public float Volumetric;
    /// <summary>Whether it moves fast, as a flashlight in a hand does: the fog it lights leans on fewer of the frames
    /// before, so its beam leaves no trail.</summary>
    public bool FastMoving;

    public SpotLight3D() { }

    public static SpotLight3D Of(float lumens, float angle = MathF.PI / 4, float range = 10) => new() { Intensity = lumens, Angle = angle, Range = range };
}

/// <summary>Light from a shape facing the entity's -z: a rectangle <see cref="Width"/> along +x by
/// <see cref="Height"/> along +y, a disc, or a tube along +x; <see cref="Intensity"/> in lumens, all it gives out, or
/// in nits, how bright its face is. A cookie is drawn on its face.</summary>
[Component(Name = "AreaLight3D", SnakeCaseFields = true)]
public struct AreaLight3D
{
    [Handle(HandleShape.Color), Kelvin] public Color Color = Color.White;
    [Unit("lm"), Usual(0, 10_000, IsCurved = true)] public float Intensity = 800;
    public LightUnit3D Unit = LightUnit3D.Lumens;
    public AreaShape3D Shape;
    [Handle(HandleShape.Width), Unit("m")] public float Width = 1;
    [Handle(HandleShape.Height), Unit("m")] public float Height = 1;
    [Handle(HandleShape.Range), Unit("m")] public float Range = 10;
    [Usual(0, 2)] public float Specular = 1;
    public Handle<Picture> Cookie;
    public bool DistanceFade;
    [Unit("m")] public float DistanceFadeBegin = 40;
    [Unit("m")] public float DistanceFadeLength = 10;
    /// <summary>How much dust in the air it shows in the fog, as <see cref="DirectionalLight3D.Volumetric"/> says.</summary>
    [Usual(0, 4)] public float Volumetric;
    /// <summary>Whether it moves fast, as a flashlight in a hand does: the fog it lights leans on fewer of the frames
    /// before, so its beam leaves no trail.</summary>
    public bool FastMoving;

    public AreaLight3D() { }

    public static AreaLight3D Rectangle(float width, float height, float lumens) => new() { Width = width, Height = height, Intensity = lumens };
}

/// <summary>The curve that brings the light into the picture.</summary>
public enum Tonemap3D : byte
{
    /// <summary>Sobotka's AgX: highlights go toward white as film does, and saturated lights do not skew in hue.</summary>
    AgX,
    /// <summary>Khronos PBR Neutral: a material's colour is kept as it is up to where it must be compressed.</summary>
    Neutral,
    /// <summary>ACES's reference transforms, as Hill fits them.</summary>
    Aces,
    /// <summary>Hable's filmic curve.</summary>
    Filmic,
    /// <summary>None: the light clipped at white.</summary>
    Clip,
    /// <summary>AgX as Blender's own view transform shows it, for a scene to look as it does there: the shadows darker than
    /// <see cref="AgX"/>'s, and a coloured light nearer its own hue.</summary>
    AgXBlender,
}

/// <summary>How the 3D world around everything looks, on one entity of the world: the light from everywhere, until the
/// sky gives it, the fog and the tone curve.</summary>
[Component(Name = "Environment", SnakeCaseFields = true)]
public struct Environment3D
{
    /// <summary>Light from everywhere, what a shadow is lit by, times <see cref="AmbientIntensity"/> nits.</summary>
    public Color AmbientColor = Color.White;
    [Unit("cd/m²")] public float AmbientIntensity = 1000;
    public Tonemap3D Tonemap = Tonemap3D.AgX;
    /// <summary>Fog, thicker the further, and below <see cref="FogHeight"/> the deeper: lit by the light from everywhere
    /// and by the suns and lamps where their shadows let them reach it, in shafts.</summary>
    public bool Fog;
    /// <summary>How much of each colour of the light reaching it the fog throws back: never brighter than the light there.</summary>
    public Color FogColor = new(0.6f, 0.65f, 0.72f);
    /// <summary>How much of the way a metre of fog hides, everywhere.</summary>
    public float FogDensity = 0.02f;
    /// <summary>Below this height, in metres, the fog thickens by <see cref="FogHeightDensity"/> a metre further down.</summary>
    [Unit("m")] public float FogHeight;
    public float FogHeightDensity;
    /// <summary>How much more of the light the fog throws on than back, from -1 to 1: brighter looking toward a light the
    /// higher it is (Henyey and Greenstein's g).</summary>
    [Range(-1, 1)] public float FogAnisotropy = 0.35f;
    /// <summary>How much of the light passing through it a metre of dusty air throws aside, and so hides of what is behind
    /// it, where a light of one <see cref="PointLight3D.Volumetric"/> shows its dust, with fog or without: 0.02 is
    /// mist, a room's dust a fifth of it or less.</summary>
    public float DustDensity = 0.02f;
    /// <summary>How far from the camera, in metres, the fog is worked out in cells, its shafts and lamps' glow and its
    /// volumes with it; past it the fog is reckoned as a whole, by its height alone.</summary>
    [Unit("m")] public float FogDistance = 96;
    /// <summary>Glow round what is bright: <see cref="GlowIntensity"/> of the light spread wide and mixed back in its
    /// place, which keeps its sum, so that the brighter a thing is the more it glows and nothing is made brighter than
    /// the light that was there.</summary>
    public bool Glow;
    [Range(0, 1)] public float GlowIntensity = 0.04f;
    /// <summary>How far the glow spreads, from nought to one: one is the widest.</summary>
    [Range(0, 1)] public float GlowSpread = 0.7f;
    /// <summary>The light graded before its tone curve: how colourful and how contrasting round middle grey (one keeps it
    /// as it is), warmer or cooler from -1 to 1, and its dark and its bright each multiplied by a colour of its own.</summary>
    public float Saturation = 1;
    public float Contrast = 1;
    [Range(-1, 1)] public float Temperature;
    public Color ShadowTint = Color.White;
    public Color HighlightTint = Color.White;
    /// <summary>A picture the finished colours are looked up in, after the tone curve: a strip of squares, as many as each is texels high (32 of
    /// 32 by 32, 1024 by 32 in all), red to the right in a square, green down it and blue from square to square. Any painting program grades it:
    /// what is done to a strip that changes nothing is done to the game's picture. Best imported uncompressed.</summary>
    public Handle<Picture> ColorLookup;
    /// <summary>How much of it there is: nought leaves the colours as they are.</summary>
    [Range(0, 1)] public float ColorLookupStrength = 1;

    public Environment3D() { }

    /// <summary>Whether the grading changes the light at all.</summary>
    public readonly bool Graded => Saturation != 1 || Contrast != 1 || Temperature != 0 || ShadowTint != Color.White || HighlightTint != Color.White;
}

public enum ExposureMode3D : byte
{
    /// <summary>From the frame's light, as a camera's meter would set it.</summary>
    Automatic,
    /// <summary>From the camera's aperture, shutter and ISO.</summary>
    Camera,
    /// <summary>The EV100 given.</summary>
    Fixed,
}

public enum Metering3D : byte
{
    /// <summary>Every pixel alike.</summary>
    Average,
    /// <summary>The middle of the picture weighing most.</summary>
    CentreWeighted,
    /// <summary>Only a spot in the middle.</summary>
    Spot,
}

/// <summary>How the camera beside it exposes: automatically from the frame's light, from its aperture, shutter and
/// ISO, or as said; and how local exposure keeps a dark room and a bright window both readable. A camera without one
/// exposes automatically, as these defaults say.</summary>
[Component(Name = "Exposure3D", SnakeCaseFields = true)]
public struct Exposure3D
{
    public ExposureMode3D Mode;
    /// <summary>Stops brighter than the meter says.</summary>
    [Unit("EV")] public float Compensation;
    /// <summary>The EV100 a <see cref="ExposureMode3D.Fixed"/> exposure is.</summary>
    [Unit("EV")] public float Ev100 = 10;
    public Metering3D Metering = Metering3D.CentreWeighted;
    /// <summary>The darkest and the brightest scene automatic exposure follows, in EV100.</summary>
    [Unit("EV")] [SavedAs("minimum_ev100")] public float MinEv100 = -6;
    [Unit("EV")] [SavedAs("maximum_ev100")] public float MaxEv100 = 18;
    /// <summary>The shares of the picture the meter leaves out, its darkest and its brightest: more of the brightest for dark halls with
    /// small bright windows.</summary>
    [Range(0, 0.9)] public float DarkestIgnored = 0.1f;
    [Range(0, 0.9)] public float BrightestIgnored = 0.1f;
    /// <summary>How fast it follows the light as the scene brightens, and as it darkens: an eye's are quicker to the
    /// bright than to the dark.</summary>
    public float AdaptToBright = 3;
    public float AdaptToDark = 1;
    /// <summary>Local exposure: how much of the highlights' and of the shadows' distance from middle grey is kept (one:
    /// all, as without), and how much of the detail on them.</summary>
    public bool Local = true;
    [Range(0, 1)] public float HighlightContrast = 0.6f;
    [Range(0, 1)] public float ShadowContrast = 0.8f;
    public float Detail = 1;

    public Exposure3D() { }

    public static Exposure3D FromCamera => new() { Mode = ExposureMode3D.Camera, Local = false };

    public static Exposure3D At(float ev100) => new() { Mode = ExposureMode3D.Fixed, Ev100 = ev100, Local = false };
}
