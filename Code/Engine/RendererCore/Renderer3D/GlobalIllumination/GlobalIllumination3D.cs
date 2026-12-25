// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>How a <see cref="MeshInstance3D"/> takes part in the light from everywhere.</summary>
public enum GiMode3D : byte
{
    /// <summary>For what never moves: the light on it is held in the lightmap where its mesh has lightmap UVs, and it
    /// stands in the way of light and bounces it. One without lightmap UVs is lit by the probes.</summary>
    Static,
    /// <summary>For what moves: lit by the probes round it, left out of the bake; it stands in the way of the light the
    /// probes see as it moves.</summary>
    Dynamic,
    /// <summary>Left out of the light from everywhere: it neither stops nor bounces light, and is lit as it would be
    /// without it.</summary>
    Off,
}

/// <summary>The light from everywhere as it is now, on one entity of the world: light bounced off what the lights
/// and the sky light, found every frame by probes round the camera tracing rays through a distance field of the world,
/// and near the camera by what the screen shows, with reflections from the screen where the screen has them. A world
/// without one is lit by its sky, its probes and its <see cref="Environment3D"/>'s ambient light as before.</summary>
[Component(Name = "GlobalIllumination3D", SnakeCaseFields = true)]
public struct GlobalIllumination3D
{
    /// <summary>How far apart the nearest probes are, in metres: each cascade further out has them twice as far apart.</summary>
    public float ProbeSpacing = 1;
    /// <summary>What the light from everywhere is multiplied by.</summary>
    public float Intensity = 1;
    /// <summary>Whether light bounces on from what it lit, frame after frame: off, it bounces once.</summary>
    public bool Bounce = true;
    /// <summary>How much of the last frame's light the probes keep each frame: smoother, slower to follow a light switched.</summary>
    public float Hysteresis = 0.97f;
    /// <summary>How far a surface is moved off itself along its normal before it reads the probes, as a share of <see cref="ProbeSpacing"/>:
    /// more keeps a wall from reading its own shade, less keeps the light of the other side out where walls are thin.</summary>
    [Range(0, 1)] public float ProbeNormalBias = 0.15f;
    /// <summary>How far it is moved toward the eye besides, as a share of <see cref="ProbeSpacing"/>.</summary>
    [Range(0, 2)] public float ProbeViewBias = 0.6f;
    /// <summary>How many lamps at the most light what the probes' rays meet, the strongest near the eye: more light far corners of a place
    /// with many lamps, and take the graphics card longer.</summary>
    [Range(0, GiRenderer3D.MostHitLights)] public int BounceLights = 16;
    /// <summary>Whether what the screen shows adds the light from nearby and its shade, near the camera (temporal
    /// antialiasing on).</summary>
    public bool ScreenSpace = true;
    /// <summary>How far the screen's light from nearby looks, in metres: best under the nearest probes' spacing, as the
    /// probes see what is farther and it would be shaded twice.</summary>
    public float ScreenRadius = 0.75f;
    /// <summary>What the screen's light from nearby is multiplied by.</summary>
    public float ScreenIntensity = 1;
    /// <summary>How deep a surface the screen shows is taken to be behind what is seen of it, in metres: more shades a thick wall's foot
    /// better, and leaves dark edges round what is thin.</summary>
    [Usual(0.01, 5)] public float ScreenThickness = 0.5f;
    /// <summary>How much of the last frame's light from nearby each frame keeps: smoother, slower to follow what changes.</summary>
    [Range(0, 0.995)] public float ScreenHysteresis = 0.9f;
    /// <summary>Whether smooth surfaces reflect what the screen shows, then the distance field, then the probes (temporal
    /// antialiasing on).</summary>
    public bool Reflections = true;
    /// <summary>How far a reflection is followed, in metres.</summary>
    public float ReflectionDistance = 30;
    /// <summary>The roughest surface a traced reflection is followed on; rougher ones read the probes alone.</summary>
    [SavedAs("roughest_reflection")] public float MaxReflectionRoughness = 0.6f;
    /// <summary>How deep a surface the screen shows is taken to be where a reflection passes behind it, in metres.</summary>
    [Usual(0.01, 5)] public float ReflectionThickness = 0.3f;
    /// <summary>How much of the last frame's reflections each frame keeps: smoother, slower to follow what changes.</summary>
    [Range(0, 0.995)] public float ReflectionHysteresis = 0.85f;

    public GlobalIllumination3D() { }
}

/// <summary>The light from everywhere at every pixel inside a box of the world, beside a transform: a grid of probes
/// over the box, each holding how lit a surface facing any way is there, eight read round each pixel, only those that
/// see it. Baked with the world's <see cref="LightmapGI3D"/>; realtime, lit again every frame from what its probes' rays
/// met at the bake. Its box is along the world's axes.</summary>
[Component(Name = "ProbeVolume3D", SnakeCaseFields = true)]
public struct ProbeVolume3D
{
    public enum QualityLevel : byte { Low, Medium, High }
    public enum UpdateMode : byte
    {
        /// <summary>Its light as the bake found it.</summary>
        Baked,
        /// <summary>Lit again every frame, as the lights are now.</summary>
        Realtime,
    }

    /// <summary>Half its box's size along the world's axes, in metres, before its transform's scale.</summary>
    public Vector3 Extents = new(8, 3, 8);
    /// <summary>How far apart its probes are, in metres.</summary>
    public float Spacing = 1.5f;
    /// <summary>How many rays each probe sends at the bake: 32, 64 or 128.</summary>
    public QualityLevel Quality = QualityLevel.Medium;
    public UpdateMode Mode;
    public float Intensity = 1;
    /// <summary>Realtime: how much of the last frame's light each frame keeps.</summary>
    public float Hysteresis = 0.85f;
    /// <summary>Realtime: whether light bounces on from what it lit, frame after frame.</summary>
    public bool Bounce = true;

    public ProbeVolume3D() { }

    public readonly int Rays => Quality switch { QualityLevel.Low => 32, QualityLevel.High => 128, _ => 64 };
}

/// <summary>The light from everywhere baked once and read back: on the meshes that never move
/// (<see cref="GiMode3D.Static"/>) held in a lightmap over their lightmap UVs, and in the world's
/// <see cref="ProbeVolume3D"/>s for what moves. The first one found with its data is the world's.</summary>
[Component(Name = "LightmapGI", SnakeCaseFields = true)]
public struct LightmapGI3D
{
    public enum MaxSizeLevel : byte { X512, X1024, X2048, X4096, X8192 }
    public enum QualityLevel : byte { Low, Medium, High, Ultra }

    /// <summary>What was baked.</summary>
    public Handle<Lightmap3D> Data;
    /// <summary>What its light is multiplied by.</summary>
    [SavedAs("energy")] public float Intensity = 1;
    /// <summary>How many texels a unit of surface has, across.</summary>
    public float TexelsPerUnit = 8;
    public MaxSizeLevel MaxSize = MaxSizeLevel.X2048;
    public uint Bounces = 3;
    public QualityLevel Quality = QualityLevel.Medium;
    /// <summary>Whether what is baked is smoothed where few rays leave it grainy.</summary>
    public bool Denoise = true;
    /// <summary>How far apart the probes that light what moves are, in metres.</summary>
    public float ProbeSpacing = 2;

    public LightmapGI3D() { }

    public readonly int MaxTexels => 512 << (int)MaxSize;
    public readonly int Rays => 16 << (2 * (int)Quality);
}
