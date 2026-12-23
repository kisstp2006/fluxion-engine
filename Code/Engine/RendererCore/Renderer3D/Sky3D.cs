// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a <see cref="DirectionalLight3D"/> is in the sky of a world that has a <see cref="Sky3D"/>: the sun, or
/// the moon. Such a light's <c>Illuminance</c> is its light above the air, and the air takes its share of it before it
/// reaches the camera.</summary>
public enum CelestialBody3D : byte { None, Sun, Moon }

/// <summary>How many steps the clouds' rays march and how much of the picture they are drawn at.</summary>
public enum CloudQuality3D : byte { Low, Medium, High }

/// <summary>The planet the world stands on and the air around it, as Hillaire's atmosphere (2020) has them, and what
/// is in the sky: the sun and moon (the directional lights that say they are), stars, the Milky Way, the glow of the
/// night air, and volumetric clouds. It lights everything: the air gives the sun its colour, the sky gives every surface
/// its diffuse and specular light, and distant things are seen through the air. One entity of the world has it; its
/// distances are in kilometres, as the atmosphere's are, unless a field says otherwise, and the world's up is +y.</summary>
[Component(Name = "Sky3D", SnakeCaseFields = true)]
public struct Sky3D
{
    /// <summary>The planet's radius and the air's height over it, in kilometres: the Earth's.</summary>
    [SavedAs("planet_radius")] public float PlanetRadiusKm = 6360;
    [SavedAs("atmosphere_height")] public float AtmosphereHeightKm = 100;
    /// <summary>How high above the planet's surface the world's origin is, in metres.</summary>
    public float Altitude;
    /// <summary>How much of the light that reaches the ground it gives back: one grey, as the Earth's is about 0.3.</summary>
    public float GroundAlbedo = 0.3f;
    /// <summary>How much air there is, how much haze (aerosols, which scatter forward by <see cref="HazeAnisotropy"/>),
    /// and how much ozone, each as a multiple of a clear day's.</summary>
    public float AirDensity = 1;
    public float HazeDensity = 1;
    public float HazeAnisotropy = 0.8f;
    /// <summary>How much haze absorbs, as a multiple of what it scatters: Hillaire's aerosols absorb 4.4 for each 3.996 they scatter.</summary>
    public float HazeAbsorption = 4.4f / 3.996f;
    public float OzoneDensity = 1;
    /// <summary>How far aerial perspective reaches, in kilometres.</summary>
    [SavedAs("aerial_range")] public float AerialRangeKm = 64;

    /// <summary>Whether the sun, and the moon, are drawn as discs: their size is their light's angular size.</summary>
    public bool SunDisc = true;
    public bool MoonDisc = true;
    /// <summary>How wide the moon looks across, in radians.</summary>
    public float MoonAngularSize = 0.0092f;
    /// <summary>The moon's phase from where the sun and the moon are, as the real one's is.</summary>
    public bool MoonPhaseFromSun = true;

    /// <summary>How bright the stars are, as a multiple of the real ones; the Milky Way, likewise.</summary>
    public float StarBrightness = 1;
    public float MilkyWay = 1;
    /// <summary>The glow of the night air in nits, which no star or moon is needed for: about 0.0004 on a clear night.</summary>
    public float AirglowNits = 0.0004f;

    /// <summary>The clouds: how much of the sky they cover (nought for none), how thick they are, and the layer they are
    /// in, in metres above the planet's surface, with how wide a cloud is across in metres.</summary>
    public float CloudCoverage = 0.45f;
    public float CloudDensity = 1;
    public float CloudBottom = 1200;
    public float CloudTop = 2800;
    public float CloudScale = 2500;
    /// <summary>The wind that moves them, in metres a second along an angle from +x toward -z, in radians.</summary>
    public float CloudWindSpeed = 8;
    public float CloudWindDirection;
    /// <summary>How much of the sun's light a cloud's shadow takes from the ground below it, and how far away the clouds
    /// are drawn, in metres.</summary>
    public float CloudShadows = 0.8f;
    public float CloudDistance = 40_000;
    public CloudQuality3D CloudQuality = CloudQuality3D.Medium;

    public Sky3D() { }

    /// <summary>The Earth's sky on a clear day.</summary>
    public static Sky3D Clear => new() { CloudCoverage = 0 };
}
