// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Renderer3D;

/// <summary>The air of a <see cref="Sky3D"/> as Hillaire's atmosphere (2020) has it, in kilometres: Rayleigh's scattering
/// by air, Mie's scattering and absorption by haze, and absorption by ozone, each by how far up it is; and what the CPU
/// needs of it, which is how much of a body's light reaches the camera.</summary>
internal readonly struct AtmosphereModel
{
    /// <summary>The most a haze throws light one way: at one, its phase function would have no width.</summary>
    private const float MostAnisotropy = 0.99f;
    /// <summary>What a clear day's air does per kilometre at sea level, for red, green and blue: Rayleigh's scattering,
    /// Mie's scattering, and the ozone's absorption at the middle of its layer.</summary>
    private static readonly Vector3 RayleighPerKilometre = new(5.802e-3f, 13.558e-3f, 33.1e-3f);
    private static readonly Vector3 OzonePerKilometre = new(0.650e-3f, 1.881e-3f, 0.085e-3f);
    private const float MieScatteringPerKilometre = 3.996e-3f;
    /// <summary>How far up the density of air and of haze falls to a share of e, and where the ozone layer's tent peaks,
    /// how wide it is on each side, in kilometres.</summary>
    public const float RayleighScaleHeight = 8, MieScaleHeight = 1.2f, OzonePeak = 25, OzoneHalfWidth = 15;
    private const int Steps = 48;

    public AtmosphereModel(in Sky3D sky)
    {
        Bottom = MathF.Max(sky.PlanetRadiusKm, 1);
        Top = Bottom + MathF.Max(sky.AtmosphereHeightKm, 1);
        Rayleigh = RayleighPerKilometre * MathF.Max(sky.AirDensity, 0) * sky.AirColor.LinearRgb;
        var haze = MathF.Max(sky.HazeDensity, 0);
        var colour = sky.HazeColor.LinearRgb;
        MieScattering = MieScatteringPerKilometre * haze * colour;
        MieExtinction = MieScatteringPerKilometre * (colour + new Vector3(MathF.Max(sky.HazeAbsorption, 0))) * haze;
        Ozone = OzonePerKilometre * MathF.Max(sky.OzoneDensity, 0);
        MieAnisotropy = Math.Clamp(sky.HazeAnisotropy, -MostAnisotropy, MostAnisotropy);
        GroundAlbedo = Math.Clamp(sky.GroundAlbedo, 0, 1);
    }

    public float Bottom { get; }
    public float Top { get; }
    public Vector3 Rayleigh { get; }
    public Vector3 MieScattering { get; }
    public Vector3 MieExtinction { get; }
    public Vector3 Ozone { get; }
    public float MieAnisotropy { get; }
    public float GroundAlbedo { get; }

    /// <summary>The ozone layer's density at a height in kilometres, nought to one.</summary>
    public static float OzoneDensity(float height) =>
        Math.Clamp(1 - MathF.Abs(height - OzonePeak) / OzoneHalfWidth, 0, 1);

    /// <summary>How much of the light going the way <paramref name="cosine"/> says from <paramref name="radius"/>
    /// kilometres from the planet's middle, up to the top of the air, gets through the air: nothing if the planet is in
    /// the way.</summary>
    public Vector3 TransmittanceToTop(float radius, float cosine)
    {
        if (cosine < 0 && radius * radius * (1 - cosine * cosine) < Bottom * Bottom) return Vector3.Zero;
        var length = MathF.Max(-radius * cosine + MathF.Sqrt(MathF.Max(radius * radius * (cosine * cosine - 1) + Top * Top, 0)), 0);
        var step = length / Steps;
        var depth = Vector3.Zero;
        for (var at = 0; at < Steps; at++)
        {
            var along = (at + 0.5f) * step;
            var height = MathF.Sqrt(along * along + 2 * radius * cosine * along + radius * radius) - Bottom;
            depth += (Rayleigh * MathF.Exp(-height / RayleighScaleHeight) + MieExtinction * MathF.Exp(-height / MieScaleHeight)
                + Ozone * OzoneDensity(height)) * step;
        }
        return new Vector3(MathF.Exp(-depth.X), MathF.Exp(-depth.Y), MathF.Exp(-depth.Z));
    }

    /// <summary>What reaches a camera <paramref name="radius"/> kilometres from the planet's middle of the light of a body
    /// toward <paramref name="toward"/> (the planet's up is +y), a disc <paramref name="angularRadius"/> radians wide:
    /// averaged over its height, so that it goes out as the horizon passes over it, not at once.</summary>
    public Vector3 BodyTransmittance(Vector3 toward, float angularRadius, float radius)
    {
        var elevation = MathF.Asin(Math.Clamp(toward.Y, -1, 1));
        var near = TransmittanceToTop(radius, MathF.Sin(elevation));
        var low = TransmittanceToTop(radius, MathF.Sin(elevation - angularRadius));
        var high = TransmittanceToTop(radius, MathF.Sin(elevation + angularRadius));
        return near * 0.5f + (low + high) * 0.25f;
    }
}

/// <summary>What a moon's light is by its phase: the real moon's brightness falls as its lit side turns from us, by
/// the astronomers' magnitude law, so that a quarter moon gives a tenth of a full one's light.</summary>
internal static class MoonPhase
{
    /// <summary>A magnitude is this power of ten less light.</summary>
    private const float TensPerMagnitude = 0.4f;
    /// <summary>The degrees of phase angle the law's two terms are written in, and their sizes.</summary>
    private const float LinearMagnitudePerDegree = 0.026f, QuarticMagnitudePerDegree4 = 4e-9f;

    /// <summary>How much of a full moon's light a moon gives, <paramref name="towardSun"/> and
    /// <paramref name="towardMoon"/> the ways the sun and the moon are from the camera.</summary>
    public static float Brightness(Vector3 towardSun, Vector3 towardMoon)
    {
        var apart = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(towardSun), Vector3.Normalize(towardMoon)), -1, 1));
        // Seen from the moon, the sun and the camera are the phase angle apart: nought at full moon.
        var degrees = (MathF.PI - apart) * (180 / MathF.PI);
        var squared = degrees * degrees;
        return MathF.Pow(10, -TensPerMagnitude * (LinearMagnitudePerDegree * degrees + QuarticMagnitudePerDegree4 * squared * squared));
    }
}

/// <summary>What shading a moon's disc has by its phase: Lommel and Seeliger's law over a ball lit from the sun's way,
/// of which the disc's brightness is a share, so that the whole disc gives the moon's light and no more.</summary>
internal static class MoonDisc
{
    private const int Grid = 24;

    /// <summary>The mean over the disc of the law's shading, for the sun and the moon the ways given from the camera.</summary>
    public static float MeanShading(Vector3 towardSun, Vector3 towardMoon)
    {
        var right = Vector3.Normalize(Vector3.Cross(towardMoon, Vector3.UnitY));
        var up = Vector3.Cross(right, towardMoon);
        var (sum, covered) = (0f, 0);
        for (var row = 0; row < Grid; row++)
            for (var column = 0; column < Grid; column++)
            {
                var (x, y) = ((column + 0.5f) / Grid * 2 - 1, (row + 0.5f) / Grid * 2 - 1);
                var across = x * x + y * y;
                if (across >= 1) continue;
                var depth = MathF.Sqrt(1 - across);
                var incoming = Vector3.Dot(right * x + up * y - towardMoon * depth, towardSun);
                sum += incoming > 0 ? incoming / (incoming + depth + Least.Near) : 0;
                covered++;
            }
        return covered == 0 ? 0 : sum / covered;
    }
}

/// <summary>The sky's numbers as sky.fxs's uniform block at slot 5 lays them out.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SkyBlock
{
    public const int Size = 384;

    /// <summary>The planet's radius, the air's top, the camera's distance from the planet's middle and how far aerial
    /// perspective reaches, in kilometres.</summary>
    public Vector4 Planet;
    /// <summary>Per kilometre at sea level: Rayleigh's scattering (and, in w, one over its scale height), Mie's
    /// scattering (and one over its scale height), its extinction (and its anisotropy), the ozone's absorption.</summary>
    public Vector4 Rayleigh, MieScattering, MieExtinction, OzoneAbsorption;
    public Vector4 GroundAlbedo;
    /// <summary>The sun and the moon: the way to each (xyz) and its angular radius (w), and the light each gives above the
    /// air in lux (rgb) and whether its disc is drawn (w).</summary>
    public Vector4 SunToward, SunLux, MoonToward, MoonLux;
    /// <summary>The moon's disc: what its phase's shading averages to over it (x).</summary>
    public Vector4 MoonDisc;
    /// <summary>The night's air in nits (rgb), and how bright its stars are (w); the Milky Way's strength (x of the next) and how many
    /// stars there are against the real ones (y); its colour; and the turn that takes a way in the world to one among the stars.</summary>
    public Vector4 Night, Galaxy, MilkyWayColour;
    public Quaternion StarsTurn;
    /// <summary>The clouds' layer (bottom and top in metres up the world's y axis, coverage, how much light a metre of the
    /// thickest takes), their wind and size (the wind's offset in metres, one over the coverage picture's width, the shadows'
    /// strength), and how they are marched (steps along a ray, steps toward the light, how far in metres, the share of a
    /// frame that replaces the history).</summary>
    public Vector4 CloudLayer, CloudWind, CloudMarch;
    /// <summary>What the clouds throw on of each colour of the light.</summary>
    public Vector4 CloudColour;
    /// <summary>The sky's atlas's height in texels, the side of a probe's block in it, and how many probes a row has.</summary>
    public Vector4 ProbeLayout;
    /// <summary>The time in seconds, the cloud picture's width and height in texels, and how high the planet's ground is
    /// up the world's y axis, in metres.</summary>
    public Vector4 Clock;
    /// <summary>The picture that is the sky: the light of a one of it in nits, and how bright any part of it lights at most, in nits; and its turn (the
    /// cosine and the sine) and its width in texels.</summary>
    public Vector4 PictureLight, PictureTurn;
    /// <summary>The frame's flags and number, the atlas's row the camera's aerial perspective is in, and which stars there are.</summary>
    public uint Flags, Frame, AerialTop, StarSeed;

    /// <summary>Whether the world has a sky at all, the sun's disc is drawn, the moon's is, clouds are, the moon has a
    /// picture, the sky is one, and it is held to what it lights with.</summary>
    public const uint HasSky = 1, SunDrawn = 2, MoonDrawn = 4, HasClouds = 8, MoonPictured = 16, IsPicture = 32, IsPictureHeld = 64;
}
