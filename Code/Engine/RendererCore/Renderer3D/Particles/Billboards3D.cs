// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>How a flat picture in the world turns: as its entity does, toward the camera, or toward the camera only
/// about its up.</summary>
public enum Billboard3D : byte { Disabled, Enabled, YOnly }

/// <summary>Where a particle starts: at the emitter, anywhere in a sphere or on its surface, in a box, or on a ring about
/// the emitter's y.</summary>
public enum EmissionShape3D : byte { Point, Sphere, SphereSurface, Box, Ring }

/// <summary>How a particle's scale or colour goes from its start to its end: evenly, slowly first, slowly last, or
/// slowly at both.</summary>
public enum Curve3D : byte { Linear, EaseIn, EaseOut, EaseInOut }

/// <summary>A picture in the 3D world: a <see cref="Region"/> of <see cref="Picture"/>, or of its frames, each texel
/// <see cref="PixelSize"/> metres across, turned as the entity is or toward the camera. One cut by its alpha
/// (<see cref="AlphaCut"/>) is drawn with the solid surfaces; the others with the see-through ones, the farthest first.</summary>
[Component(Name = "Sprite3D", SnakeCaseFields = true)]
public struct Sprite3D
{
    public Handle<Picture> Picture;
    public Color Tint = Color.White;
    public Region Region = Region.Full;
    /// <summary>A sheet of frames <see cref="FramesAcross"/> by <see cref="FramesDown"/>, of the region, and the one
    /// shown, counted across and then down.</summary>
    public ushort FramesAcross = 1, FramesDown = 1;
    public uint Frame;
    /// <summary>Metres a texel is across.</summary>
    public float PixelSize = 0.01f;
    /// <summary>The point of it, from nought to one across and up, that sits on its transform.</summary>
    public float PivotX = 0.5f, PivotY = 0.5f;
    public bool FlipX, FlipY;
    public Billboard3D Billboard;
    public SpriteBlend Blend;
    /// <summary>For an alpha-blended sprite, the alpha under which nothing is drawn: above nought it is drawn solid, with
    /// the opaque surfaces, and writes depth.</summary>
    public float AlphaCut;
    /// <summary>Whether it shows from behind too; one turned toward the camera always shows.</summary>
    public bool DoubleSided = true;
    /// <summary>Drawn over everything, whatever is in front of it.</summary>
    public bool NoDepthTest;
    /// <summary>The render layers it is on.</summary>
    [SavedAs("layers"), LayersOf(Core.Project.LayerKind.Render3D)] public uint RenderLayers = 1;

    public Sprite3D() { }

    public static Sprite3D Of(Handle<Picture> picture, float pixelSize = 0.01f) => new() { Picture = picture, PixelSize = pixelSize };
}

/// <summary>Words in the 3D world, laid out as a <see cref="Text2D"/>'s are, each pixel of the font's
/// <see cref="Size"/> <see cref="PixelSize"/> metres across, turned as the entity is or toward the camera, drawn with
/// the see-through surfaces. What it says is the world's <see cref="Texts2D"/>: <c>entity.SetText("Exit")</c>.</summary>
[Component(Name = "Label3D", SnakeCaseFields = true)]
[GraphNode("Text (3D)", "Text", Icon = "documentWords", Words = "write label")]
public struct Text3D
{
    public FontId Font;
    /// <summary>Pixels to the em: how finely the letters are drawn. Their size in the world is this times
    /// <see cref="PixelSize"/>.</summary>
    public float Size = 32;
    public Color Color = Color.White;
    public TextAlignment Alignment = TextAlignment.Center;
    public float LineSpacing = 1;
    /// <summary>Lines break at the last space before this many pixels; nought breaks them only where the words do.</summary>
    public float WrapWidth;
    public float PixelSize = 0.005f;
    /// <summary>The point of its box, from nought to one across and up, that sits on its transform.</summary>
    public float PivotX = 0.5f, PivotY = 0.5f;
    public Billboard3D Billboard;
    /// <summary>Whether it shows from behind too; one turned toward the camera always shows.</summary>
    public bool DoubleSided = true;
    public bool NoDepthTest;
    [SavedAs("layers"), LayersOf(Core.Project.LayerKind.Render3D)] public uint RenderLayers = 1;

    public Text3D() { }
}

#pragma warning disable CA2255 // A scene reads a label's words once this assembly is loaded, however it was reached.
file static class LabelTextRegistration
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Register() => TextInScenes<Text3D>.Register();
}
#pragma warning restore CA2255

/// <summary>Particles in 3D: rain, sparks, smoke, dust, embers, many small pictures the entity lets go of, each moving on
/// its own for a while, facing the camera, scaling and fading as it goes; moved and drawn on the GPU.
///
/// The cycle is a <see cref="Lifetime"/> long. Each of <see cref="Amount"/> places starts a particle once a cycle, the
/// starts spread over it, or bunched at its beginning by <see cref="Explosiveness"/>. <see cref="OneShot"/> stops after
/// one cycle, says <see cref="Particles3D.Finished"/> once the last is gone, and turns <see cref="Emitting"/> off.
/// <see cref="Particles3DWorld.Burst"/> lets go of more at once, and <see cref="Particles3DWorld.Restart"/> starts
/// again. In metres and seconds: a particle starts at the emitter, in a sphere, on its surface, in a box or on a ring,
/// and goes along <see cref="Direction"/>, turned by up to <see cref="Spread"/> from it, at a speed from
/// <see cref="MinSpeed"/> to <see cref="MaxSpeed"/>. <see cref="Gravity"/> pulls it, its own acceleration pushes it along
/// its way, away from the emitter or round its y, and damping slows it.
///
/// What is mixed by alpha takes the light where it is, as dust and smoke do: the light from everywhere, the suns and
/// the lamps, past their shadows. <see cref="Unshaded"/> makes it give its own colour, as a flame; what adds, takes away
/// or multiplies always does.</summary>
[Component(Name = "Particles3D", SnakeCaseFields = true)]
[GraphNode("Particles", "Drawing", Icon = "star", Words = "smoke fire sparks effect")]
public struct Particles3D
{
    /// <summary>The most places an emitter has, and the most particles it lets go of at once besides.</summary>
    public const uint MaxAmount = 100_000;

    /// <summary>Whether places start particles. Turned on again, the cycle starts from its beginning.</summary>
    public bool Emitting = true;
    public uint Amount = 64;
    /// <summary>How long a particle lives, and so how long a cycle is, in seconds.</summary>
    public float Lifetime = 1;
    public bool OneShot;
    /// <summary>Seconds run through before it is first shown: rain already falling.</summary>
    public float Preprocess;
    [SavedAs("speed_scale")] public float Speed = 1;
    /// <summary>How far the starts are bunched at the beginning of the cycle, from nought to one.</summary>
    public float Explosiveness;
    /// <summary>How much of its lifetime a particle may lose, at random, from nought to one.</summary>
    public float Randomness;
    /// <summary>Whether particles move with the emitter, or stay where they were let go of.</summary>
    public bool LocalCoords;
    /// <summary>The same particles every time for any but nought; others each time.</summary>
    public uint Seed;

    public EmissionShape3D EmissionShape;
    /// <summary>A sphere's and a ring's radius, in metres.</summary>
    public float EmissionRadius = 1;
    /// <summary>Half the box's size, in metres.</summary>
    public Vector3 EmissionExtents = Vector3.One;

    /// <summary>The way particles go, turned with the emitter.</summary>
    public Vector3 Direction = Vector3.UnitY;
    /// <summary>How far from <see cref="Direction"/> a particle may go, in radians: a cone.</summary>
    public float Spread = 0.4f;
    [SavedAs("speed_min")] public float MinSpeed = 2;
    [SavedAs("speed_max")] public float MaxSpeed = 4;
    /// <summary>In metres a second each second, the world's way.</summary>
    public Vector3 Gravity = new(0, -9.8f, 0);
    /// <summary>Along its way: forward above nought, back below.</summary>
    [SavedAs("linear_accel_min")] public float MinLinearAccel;
    [SavedAs("linear_accel_max")] public float MaxLinearAccel;
    /// <summary>Away from the emitter above nought, toward it below.</summary>
    [SavedAs("radial_accel_min")] public float MinRadialAccel;
    [SavedAs("radial_accel_max")] public float MaxRadialAccel;
    /// <summary>Round the emitter's y, anticlockwise from above above nought.</summary>
    [SavedAs("tangential_accel_min")] public float MinTangentialAccel;
    [SavedAs("tangential_accel_max")] public float MaxTangentialAccel;
    /// <summary>Speed lost each second.</summary>
    [SavedAs("damping_min")] public float MinDamping;
    [SavedAs("damping_max")] public float MaxDamping;
    /// <summary>How its picture is turned when it starts, in radians, and how fast it turns, in radians a second.</summary>
    [SavedAs("angle_min")] public float MinAngle;
    [SavedAs("angle_max")] public float MaxAngle;
    [SavedAs("spin_min")] public float MinSpin;
    [SavedAs("spin_max")] public float MaxSpin;
    /// <summary>Lies along the way it goes rather than turned by its angle: a streak of rain, a spark's trail.</summary>
    public bool AlignToVelocity;
    /// <summary>With <see cref="AlignToVelocity"/>, how much longer it is for each metre a second it goes, in
    /// seconds.</summary>
    public float Stretch;

    /// <summary>How big a particle is at a scale of one, in metres across.</summary>
    public float Size = 0.1f;
    /// <summary>None is a soft round dot.</summary>
    public Handle<Picture> Picture;
    /// <summary>The frames its picture holds across and down, for an animated particle.</summary>
    public ushort FramesAcross = 1, FramesDown = 1;
    /// <summary>How many times its frames play through over its life; for nought, each shows one of its own at random.</summary>
    public float FrameSpeed = 1;
    [SavedAs("scale_min")] public float MinScale = 1;
    [SavedAs("scale_max")] public float MaxScale = 1;
    /// <summary>What its scale is multiplied by at the end of its life, and how it gets there.</summary>
    public float ScaleEnd = 1;
    public Curve3D ScaleCurve;
    /// <summary>A particle's colour starts as <see cref="Color"/> times a colour somewhere between white and
    /// <see cref="ColorRandom"/>, so that white keeps every particle the same.</summary>
    public Color Color = Color.White;
    public Color ColorRandom = Color.White;
    /// <summary>What its colour is multiplied by at the end of its life: an alpha of nought fades it out.</summary>
    public Color ColorEnd = new(1, 1, 1, 0);
    public Curve3D ColorCurve;
    public SpriteBlend Blend;
    /// <summary>Gives its own colour whatever light is on it, as a flame.</summary>
    public bool Unshaded;
    /// <summary>How many metres from what is behind it a particle fades out over, so it does not cut into it; nought
    /// for a hard edge.</summary>
    public float SoftDistance = 0.25f;
    public Billboard3D Billboard = Billboard3D.Enabled;
    public bool NoDepthTest;
    [SavedAs("layers"), LayersOf(Core.Project.LayerKind.Render3D)] public uint RenderLayers = 1;

    public Particles3D() { }

    /// <summary>A one-shot <see cref="Particles3D"/>'s burst is over: its last particle is gone, and it emits no more.</summary>
    [GraphNode("Particle system finished", "Drawing", Icon = "star", Words = "finished ended effect")]
    [Message] public readonly record struct Finished;
}

